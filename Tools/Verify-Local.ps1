# Conservative local verification after NETGEAR blocked the integration-test executable.
# Default mode only reads files and this app's process metadata. It never loads WinOps assemblies,
# executes action source, registers hotkeys/hooks, sends input, scans UI, or launches test/app binaries.
param(
    [string]$ProjectRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$Build,
    [switch]$RequireRunning
)
$ErrorActionPreference = 'Stop'
$ProjectRoot = [IO.Path]::GetFullPath($ProjectRoot)
$results = [Collections.Generic.List[object]]::new()

function Read-SharedText([string]$Path) {
    # Permit the live app to atomically replace its health/log files while they are being inspected.
    $stream = [IO.File]::Open($Path, 'Open', 'Read', ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::UTF8, $true)
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}
function Add-Result([string]$Name, [string]$Outcome, [string]$Details) {
    $results.Add([pscustomobject]@{ Check = $Name; Outcome = $Outcome; Details = $Details })
}
function Invoke-LocalCheck([string]$Name, [scriptblock]$Action) {
    try { $details = & $Action; Add-Result $Name 'PASS' ($details -join ' ') }
    catch { Add-Result $Name 'FAIL' $_.Exception.GetBaseException().Message }
}

Invoke-LocalCheck 'Project XML' {
    foreach ($relative in @('src\WinOps\WinOps.csproj', 'src\WinOps.Core\WinOps.Core.csproj', 'src\WinOps.Extras\WinOps.Extras.csproj', 'tests\WinOps.UnitTests\WinOps.UnitTests.csproj', 'tests\WinOps.Tests\WinOps.Tests.csproj')) {
        # Parse project data without evaluating MSBuild targets or resolving external XML entities.
        $settings = [Xml.XmlReaderSettings]::new(); $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
        $reader = [Xml.XmlReader]::Create((Join-Path $ProjectRoot $relative), $settings)
        try { $document = [Xml.XmlDocument]::new(); $document.XmlResolver = $null; $document.Load($reader) }
        finally { $reader.Dispose() }
    }
    'All five project files parse; no project was executed.'
}
Invoke-LocalCheck 'PowerShell syntax' {
    $scripts = @(Get-ChildItem -LiteralPath $ProjectRoot -File -Filter '*.ps1') +
        @(Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'Tools') -File -Filter '*.ps1') +
        @(Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'tests') -File -Filter '*.ps1')
    foreach ($file in $scripts) {
        $tokens = $null; $parseErrors = $null
        [void][Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$parseErrors)
        if ($parseErrors.Count) { throw ($file.Name + ': ' + (($parseErrors | ForEach-Object Message) -join '; ')) }
    }
    "$($scripts.Count) scripts parsed without executing their contents."
}
Invoke-LocalCheck 'Runtime/package JSON' {
    foreach ($relative in @('src\WinOps\packages.lock.json', 'WinOps.deps.json', 'WinOps.runtimeconfig.json')) {
        [void]((Read-SharedText (Join-Path $ProjectRoot $relative)) | ConvertFrom-Json)
    }
    'Package lock and installed runtime manifests parse.'
}
Invoke-LocalCheck 'Installed runtime hashes' {
    foreach ($name in @('WinOps.exe', 'WinOps.dll', 'WinOps.Core.dll', 'WinOps.Extras.dll', 'WinOps.deps.json', 'WinOps.runtimeconfig.json', 'WinOps.pdb')) {
        $installed = (Get-FileHash -LiteralPath (Join-Path $ProjectRoot $name)).Hash
        $published = (Get-FileHash -LiteralPath (Join-Path $ProjectRoot "publish\$name")).Hash
        if ($installed -ne $published) { throw "Installed file differs from publish output: $name" }
    }
    'All seven installed runtime files match publish output.'
}
Invoke-LocalCheck 'Dialog preferences' {
    $path = Join-Path $ProjectRoot 'WinOps.dialogs.json'
    if (Test-Path -LiteralPath $path) {
        $settings = (Read-SharedText $path) | ConvertFrom-Json
        foreach ($name in @('RecentFiles', 'RecentFolders')) {
            # Check stored-data invariants, not a second implementation of the application's MRU algorithm.
            $values = @($settings.$name | Where-Object { $null -ne $_ })
            if ($values.Count -gt 10) { throw "$name contains more than ten values." }
            $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            foreach ($value in $values) {
                if ($value -isnot [string] -or ![IO.Path]::IsPathFullyQualified($value)) { throw "$name contains an invalid path value." }
                if (!$seen.Add($value)) { throw "$name contains duplicate entries." }
            }
        }
        'Preferences parse; any stored histories meet their size/path/uniqueness limits. Path values were not printed.'
    } else { 'No preferences file yet; the app can create it when a path is accepted.' }
}

if ($Build) {
    Invoke-LocalCheck 'Production build only' {
        # Opt-in because compilation writes bin/obj. This is not the dynamic action compiler or test runner.
        $output = dotnet build (Join-Path $ProjectRoot 'src\WinOps\WinOps.csproj') -c Release --no-restore 2>&1
        if ($LASTEXITCODE -ne 0) { throw ($output -join "`n") }
        'Production project compiled; no app, action or test executable was launched.'
    }
}

$statusPath = Join-Path $ProjectRoot 'WinOps.status.json'
if (Test-Path -LiteralPath $statusPath) {
    Invoke-LocalCheck 'Live process/scan health' {
        $status = (Read-SharedText $statusPath) | ConvertFrom-Json
        $app = Get-Process -Id $status.ProcessId -ErrorAction SilentlyContinue
        if (!$app) {
            if ($RequireRunning) { throw 'Cannot observe the status PID from this context. The app may be stopped or hidden by process/sandbox restrictions; verify from the normal desktop user session.' }
            'Status JSON parses; the status PID is not visible here. App stopped versus restricted visibility is unverified; no process was launched.'
        } else {
            if ($app.Path -ne (Join-Path $ProjectRoot 'WinOps.exe')) { throw 'Status PID belongs to a different executable.' }
            if ($status.LastError) { throw ('Last reload failed: ' + $status.LastError) }
            "PID $($app.Id) running; $($status.BindingCount) bindings; startup scan completed=$($status.StartupScanCompleted); entries=$($status.StartupScanEntryCount). $($status.StartupScanStatus)"
        }
    }
} elseif ($RequireRunning) { Add-Result 'Live process/scan health' 'FAIL' 'No runtime status file exists.' }
else { Add-Result 'Live process/scan health' 'SKIP' 'App has not produced a status file; it was not launched.' }

$logPath = Join-Path $ProjectRoot 'WinOps.log'
if (Test-Path -LiteralPath $logPath) {
    try {
        $lines = (Read-SharedText $logPath) -split "`r?`n"
        $start = -1
        for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match '^\d{4}-\d{2}-\d{2}T\S+\s+\[STARTUP\]') { $start = $i } }
        if ($start -lt 0) { Add-Result 'Latest startup log' 'SKIP' 'No current-format startup marker was found.' }
        else {
            $recent = $lines[$start..($lines.Count - 1)]
            $warnings = @($recent | Where-Object { $_ -match '^\S+\s+\[WARNING\]' }).Count
            $errors = @($recent | Where-Object { $_ -match '^\S+\s+\[ERROR\]' }).Count
            $outcome = if ($warnings -or $errors) { 'WARN' } else { 'PASS' }
            Add-Result 'Latest startup log' $outcome "$warnings warnings, $errors errors since the latest startup. Read WinOps.log for details."
        }
    } catch { Add-Result 'Latest startup log' 'FAIL' $_.Exception.GetBaseException().Message }
} else { Add-Result 'Latest startup log' 'SKIP' 'No log file exists yet.' }

Invoke-LocalCheck 'Git whitespace' {
    $output = git -C $ProjectRoot diff --check 2>&1
    if ($LASTEXITCODE -ne 0) { throw ($output -join "`n") }
    'Working-tree diff has no whitespace errors.'
}
$results | Format-Table -AutoSize -Wrap
if (@($results | Where-Object Outcome -EQ 'FAIL').Count) { throw 'One or more local verification checks failed.' }
