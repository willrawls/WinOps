# Create missing sample data directories/files without replacing existing user notes or reports.
param([string]$DataDirectory = (Join-Path $env:USERPROFILE 'Documents\WinOps'))
$ErrorActionPreference = 'Stop'
foreach ($folder in @($DataDirectory, (Join-Path $DataDirectory 'Inbox'), (Join-Path $DataDirectory 'Reports'))) {
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
}
$notes = Join-Path $DataDirectory 'Notes.txt'
if (-not (Test-Path -LiteralPath $notes)) {
    $stream = [IO.File]::Open($notes, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine('WinOps sample watched file. Edit and save this file to refresh its fingerprint in Reports. Existing notes are never overwritten by setup.') }
    finally { $writer.Dispose() }
}
Write-Host "Sample inbox, reports folder, and watched notes file ready under $DataDirectory"
