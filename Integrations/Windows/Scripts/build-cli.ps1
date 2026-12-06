# Builds the Swift `codexbar` CLI (CodexBarCLI) for Windows.
param(
    [ValidateSet('debug', 'release')]
    [string]$Configuration = 'debug'
)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'Enter-BuildEnvironment.ps1')
# SwiftPM writes warnings to stderr; Windows PowerShell 5 would treat them as terminating errors.
$ErrorActionPreference = 'Continue'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$scratch = Join-Path $repoRoot '.build\windows'
Push-Location $repoRoot
try {
    swift build --build-system native -c $Configuration --product CodexBarCLI --scratch-path $scratch
    if ($LASTEXITCODE -ne 0) { throw "swift build failed with exit code $LASTEXITCODE" }
    $binPath = (swift build --build-system native -c $Configuration --scratch-path $scratch --show-bin-path).Trim()
    Write-Output "CodexBarCLI: $(Join-Path $binPath 'CodexBarCLI.exe')"
} finally {
    Pop-Location
}
