# Copies the canonical agent guidance in skills/atoll/ into every dotnet new template.
# Run after editing skills/atoll/AGENTS.md or skills/atoll/SKILL.md.
# A test in Atoll.Integration.Tests fails when the copies drift.

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$source = Join-Path $repoRoot 'skills/atoll'

Get-ChildItem (Join-Path $repoRoot 'templates') -Directory -Filter 'atoll-*' | ForEach-Object {
    Copy-Item (Join-Path $source 'AGENTS.md') (Join-Path $_.FullName 'AGENTS.md') -Force
    $skillDir = Join-Path $_.FullName '.github/skills/atoll'
    New-Item -ItemType Directory -Force $skillDir | Out-Null
    Copy-Item (Join-Path $source 'SKILL.md') (Join-Path $skillDir 'SKILL.md') -Force
    Write-Host "Synced $($_.Name)"
}
