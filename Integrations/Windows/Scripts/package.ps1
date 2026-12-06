# Builds a portable CodexBar for Windows: the WPF desktop app plus the Swift `codexbar` CLI, its SwiftPM resource
# bundles and the Swift runtime, in one folder and a zip under .build\windows-dist.
param(
    # Defaults to Integrations\Windows\VERSION, the single source for the app, package and release tag.
    [string]$Version,
    # Swift 6.4.3 for Windows crashes in the -O BoundsCheckOpts pass on CostUsageScanner; debug builds are verified.
    [ValidateSet('debug', 'release')]
    [string]$CliConfiguration = 'debug'
)
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if (-not $Version) {
    $Version = (Get-Content (Join-Path $repoRoot 'Integrations\Windows\VERSION') -Raw).Trim()
}
$appProject = Join-Path $repoRoot 'Integrations\Windows\CodexBar.Windows\CodexBar.Windows.csproj'
$distRoot = Join-Path $repoRoot '.build\windows-dist'
$stage = Join-Path $distRoot "CodexBar-Windows-$Version"
$zip = Join-Path $distRoot "CodexBar-Windows-$Version-x64.zip"

& (Join-Path $PSScriptRoot 'build-cli.ps1') -Configuration $CliConfiguration
if ($LASTEXITCODE -ne 0) { throw 'CLI build failed' }
$cliBuild = Join-Path $repoRoot ".build\windows\x86_64-unknown-windows-msvc\$CliConfiguration"

# Overwrite in place: a shell or Explorer window may hold the folder open.
New-Item -ItemType Directory -Force $stage | Out-Null

dotnet publish $appProject -c Release -r win-x64 --self-contained true -p:Version=$Version -o $stage -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

$cliDir = Join-Path $stage 'cli'
New-Item -ItemType Directory -Force $cliDir | Out-Null
Copy-Item (Join-Path $cliBuild 'CodexBarCLI.exe') (Join-Path $cliDir 'codexbar.exe') -Force
Get-ChildItem $cliBuild -Directory -Filter '*.resources' | ForEach-Object {
    Copy-Item $_.FullName $cliDir -Recurse -Force
}
# The installer lays out <root>\Toolchains\<ver>\usr\bin\swift.exe next to <root>\Runtimes\<ver>.
$swiftRoots = @()
$swiftExe = (Get-Command swift -ErrorAction SilentlyContinue).Source
if ($swiftExe) {
    $swiftRoots += (Resolve-Path (Join-Path (Split-Path $swiftExe) '..\..\..\..')).Path
}
$swiftRoots += (Join-Path $env:LOCALAPPDATA 'Programs\Swift'), (Join-Path $env:ProgramFiles 'Swift')
$runtime = $swiftRoots | ForEach-Object { Join-Path $_ 'Runtimes' } | Where-Object { Test-Path $_ } |
    ForEach-Object { Get-ChildItem $_ -Directory } | Sort-Object Name -Descending | Select-Object -First 1
if (-not $runtime) { throw 'Swift runtime not found; install the Swift toolchain.' }
Copy-Item (Join-Path $runtime.FullName 'usr\bin\*.dll') $cliDir -Force

# Smoke test: the bundled CLI must start without the toolchain on PATH.
$savedPath = $env:Path
$env:Path = "$env:SystemRoot\System32;$env:SystemRoot"
try {
    $catalog = & (Join-Path $cliDir 'codexbar.exe') config catalog --format json
    if ($LASTEXITCODE -ne 0 -or -not ($catalog -join '').TrimStart().StartsWith('[')) {
        throw 'Bundled CLI smoke test failed'
    }
} finally {
    $env:Path = $savedPath
}

if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Output "App:  $(Join-Path $stage 'CodexBar.exe')"
Write-Output "Zip:  $zip"
