# Publish only the production project, then copy its runtime output beside the source. Existing config/actions remain authoritative; stop the tray instance before replacing loaded binaries.
param([string]$Destination = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
if (Get-Process WinOps -ErrorAction SilentlyContinue) {
    throw 'Exit WinOps using its tray menu before publishing.'
}
# Compile only src/WinOps: this workflow never builds or invokes WinOps.Tests.exe.
$output = Join-Path $PSScriptRoot 'publish'
dotnet publish (Join-Path $PSScriptRoot 'src\WinOps\WinOps.csproj') -c Release -r win-x64 --self-contained false -o $output
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
Get-ChildItem -LiteralPath $output -Force | Copy-Item -Destination $Destination -Recurse -Force
# Preserve user-edited configuration and actions on later deployments.
if (-not (Test-Path -LiteralPath (Join-Path $Destination 'WinOps.config'))) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WinOps.config') -Destination $Destination
}
if (-not (Test-Path -LiteralPath (Join-Path $Destination 'Actions'))) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Actions') -Destination $Destination -Recurse
}
foreach ($name in @('Templates', 'docs', 'README.md', 'Actions.md')) {
    $source = Join-Path $PSScriptRoot $name
    $target = Join-Path $Destination $name
    if ([IO.Path]::GetFullPath($source) -ne [IO.Path]::GetFullPath($target)) {
        Copy-Item -LiteralPath $source -Destination $Destination -Recurse -Force
    }
}
Write-Host "Published WinOps to $Destination"
& (Join-Path $PSScriptRoot 'Initialize-Samples.ps1')
