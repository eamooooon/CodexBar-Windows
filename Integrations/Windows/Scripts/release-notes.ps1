# Prints the Integrations\Windows\CHANGELOG.md section for one version (the "## <version>" block).
param(
    [Parameter(Mandatory)]
    [string]$Version
)
$ErrorActionPreference = 'Stop'

$changelog = Join-Path $PSScriptRoot '..\CHANGELOG.md'
$lines = Get-Content $changelog -Encoding utf8
$start = [Array]::FindIndex($lines, [Predicate[string]] { param($line) $line -match "^## \[?$([regex]::Escape($Version))\]?(\s|$)" })
if ($start -lt 0) {
    throw "CHANGELOG.md has no section for $Version."
}
$end = [Array]::FindIndex($lines, $start + 1, [Predicate[string]] { param($line) $line -match '^## ' })
if ($end -lt 0) {
    $end = $lines.Count
}
($lines[($start + 1)..($end - 1)] -join "`n").Trim()
