# Imports the MSVC x64 developer environment and the Swift toolchain into the current PowerShell session.
# Dot-source it: `. .\Integrations\Windows\Scripts\Enter-BuildEnvironment.ps1`
$ErrorActionPreference = 'Stop'

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path $vswhere)) {
    throw 'vswhere.exe not found. Install Visual Studio Build Tools with the "Desktop development with C++" workload.'
}
$vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 `
    -property installationPath
if (-not $vsPath) {
    throw 'No Visual Studio installation with the MSVC x64 toolset was found.'
}
$vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvars64.bat'

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
cmd /c "`"$vcvars`" >nul 2>&1 && set" | ForEach-Object {
    if ($_ -match '^([^=]+)=(.*)$') {
        [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process')
    }
}
# vcvars rebuilds PATH from the machine scope; keep per-user tools such as the Swift toolchain reachable.
$env:Path = "$env:Path;$userPath"

if (-not $env:SDKROOT) {
    $env:SDKROOT = [Environment]::GetEnvironmentVariable('SDKROOT', 'User')
}
if (-not (Get-Command swift -ErrorAction SilentlyContinue)) {
    throw 'swift.exe not found. Install the Swift toolchain: winget install --id Swift.Toolchain -e'
}
if (-not $env:SDKROOT) {
    throw 'SDKROOT is not set. Reinstall the Swift toolchain or open a new shell.'
}

# The CSQLite3 module map links "sqlite3"; Windows ships the same API as winsqlite3.dll.
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$sqliteLibDir = Join-Path $repoRoot '.build\windows-sqlite'
$winSqliteLib = Join-Path $env:WindowsSdkDir "Lib\$env:WindowsSDKLibVersion\um\x64\winsqlite3.lib"
if (-not (Test-Path $winSqliteLib)) {
    throw "winsqlite3.lib not found at $winSqliteLib. Install the Windows 10/11 SDK."
}
New-Item -ItemType Directory -Force $sqliteLibDir | Out-Null
Copy-Item $winSqliteLib (Join-Path $sqliteLibDir 'sqlite3.lib') -Force
$env:CODEXBAR_SQLITE3_LIB_DIR = $sqliteLibDir
