<#
Prints the notes of one version from CHANGELOG.md, for the GitHub release.

    powershell -File tools/release-notes.ps1 -Version 0.1.0

Fails when the version isn't there.
#>
param([Parameter(Mandatory = $true)][string]$Version)

$text = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot "../CHANGELOG.md")
$section = [regex]::Match($text, "(?ms)^## $([regex]::Escape($Version))\s*$\r?\n(.*?)(?=^## |\z)")
if (-not $section.Success) { throw "Version $Version isn't in CHANGELOG.md" }
$section.Groups[1].Value.Trim()
