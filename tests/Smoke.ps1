# Exercise an isolated published copy using GUID-named temporary data. This script starts WinOps and is intentionally separate from a production-only publish.
param([string]$ProjectRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
if (Get-Process WinOps -ErrorAction SilentlyContinue) { throw 'Exit WinOps before running the isolated smoke test.' }
$temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$testDirectory = Join-Path $temporaryRoot ('WinOps.Smoke.' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
$process = $null
function Read-SharedText([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    $reader = [IO.StreamReader]::new($stream)
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}
function Status { $text = Read-SharedText (Join-Path $testDirectory 'WinOps.status.json'); if ($text) { return $text | ConvertFrom-Json }; return $null }
# Poll boundedly; failure output includes the isolated app log rather than relying on fixed sleeps.
function Wait-Until([scriptblock]$Condition, [string]$Message) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt 15) {
        if ($process.HasExited) { throw "WinOps exited unexpectedly: $($process.ExitCode)" }
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 100
    }
    throw "Timed out: $Message. Log: $(Read-SharedText $logPath)"
}
function Action-Source([string]$Version, [bool]$Throws = $false) {
    if ($Throws) { return 'using WinOps; public sealed class MoveToOtherMonitor : IWinOpsAction { public string Description => "Smoke action"; public void Execute(ActionContext c) { throw new System.Exception("smoke intentional exception"); } }' }
    return @"
using System;
using System.IO;
using WinOps;
public sealed class MoveToOtherMonitor : IWinOpsAction {
    public string Description => "Smoke action $Version";
    public void Execute(ActionContext c) {
        c.Log("informational trace must not enter the log");
        var name = c.FolderPath != null ? "folder.marker" : c.FilePath != null ? "file.marker" : "smoke.marker";
        var value = c.FolderPath != null ? c.FolderPath + "|" + c.ChangedPath : c.FilePath != null ? c.FilePath + "|" + c.ChangedPath : "$Version";
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, name), value);
    }
}
"@
}
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class WinOpsSmokeNative {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, IntPtr className, IntPtr title);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
'@
try {
    Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'publish') | Copy-Item -Destination $testDirectory -Recurse
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'WinOps.config') -Destination $testDirectory
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'Actions') -Destination $testDirectory -Recurse
    $sourcePath = Join-Path $testDirectory 'Actions\MoveToOtherMonitor.cs'
    $configPath = Join-Path $testDirectory 'WinOps.config'
    [IO.File]::WriteAllText($configPath, 'Ctrl+Shift+Alt+Equals=MoveToOtherMonitor')
    $logPath = Join-Path $testDirectory 'WinOps.log'
    $marker = Join-Path $testDirectory 'smoke.marker'
    [IO.File]::WriteAllText($sourcePath, (Action-Source 'v1'))
    $process = Start-Process -FilePath (Join-Path $testDirectory 'WinOps.exe') -PassThru -WindowStyle Hidden
    Wait-Until { (Status).ReloadCount -gt 0 } 'initial load'
    $window = [IntPtr]::Zero
    do {
        $window = [WinOpsSmokeNative]::FindWindowEx([IntPtr](-3), $window, [IntPtr]::Zero, [IntPtr]::Zero)
        [uint32]$ownerId = 0
        [void][WinOpsSmokeNative]::GetWindowThreadProcessId($window, [ref]$ownerId)
        $caption = [Text.StringBuilder]::new(256)
        [void][WinOpsSmokeNative]::GetWindowText($window, $caption, 256)
        if ($ownerId -eq $process.Id -and $caption.ToString() -eq 'WinOps.Hotkeys') { break }
    } while ($window -ne [IntPtr]::Zero)
    if ($window -eq [IntPtr]::Zero) { throw 'Could not locate the smoke-test hotkey window.' }
    [void][WinOpsSmokeNative]::PostMessage($window, 0x312, [IntPtr]1, [IntPtr]::Zero)
    Wait-Until { (Read-SharedText $marker) -eq 'v1' } 'initial action'
    if (([IO.File]::ReadAllLines($logPath)).Count -ne 1) { throw 'A successful action or reload produced a routine log entry.' }
    Write-Host 'PASS initial action dispatch; startup is the only routine log entry'

    [IO.File]::WriteAllText($sourcePath, 'invalid C# source')
    Wait-Until { $null -ne (Status).LastError } 'compiler error'
    Remove-Item -LiteralPath $marker
    [void][WinOpsSmokeNative]::PostMessage($window, 0x312, [IntPtr]1, [IntPtr]::Zero)
    Wait-Until { (Read-SharedText $marker) -eq 'v1' } 'last working action'
    Write-Host 'PASS broken save retains the executable previous version'

    $count = (Status).ReloadCount
    $replacement = Join-Path $testDirectory 'Actions\replacement.tmp'
    [IO.File]::WriteAllText($replacement, (Action-Source 'v2'))
    Move-Item -LiteralPath $replacement -Destination $sourcePath -Force
    Wait-Until { (Status).ReloadCount -gt $count -and $null -eq (Status).LastError } 'fixed action reload'
    [void][WinOpsSmokeNative]::PostMessage($window, 0x312, [IntPtr]1, [IntPtr]::Zero)
    Wait-Until { (Read-SharedText $marker) -eq 'v2' } 'new action version'
    if (-not (Read-SharedText (Join-Path $testDirectory 'Actions.md')).Contains('Smoke action v2')) { throw 'Reloaded Description did not reach the documentation.' }
    Write-Host 'PASS editor replacement save loads the new action'

    $folder = Join-Path $testDirectory 'FolderTarget'; $fileParent = Join-Path $testDirectory 'FileTarget'
    New-Item -ItemType Directory -Path $folder,$fileParent | Out-Null
    $targetFile = Join-Path $fileParent 'watched.txt'; [IO.File]::WriteAllText($targetFile, 'initial')
    $count = (Status).ReloadCount
    [IO.File]::WriteAllText($configPath, "Ctrl+Alt+Shift+F10=MoveToOtherMonitor`nWatchFolder:$folder=MoveToOtherMonitor`nWatchFile:$targetFile=MoveToOtherMonitor`n")
    Wait-Until { (Status).ReloadCount -gt $count -and (Status).BindingCount -eq 3 } 'new hotkey and watches'
    $documentation = Read-SharedText (Join-Path $testDirectory 'Actions.md')
    if (-not $documentation.Contains('Ctrl+Alt+Shift+F10') -or -not $documentation.Contains($targetFile)) { throw 'Actions.md did not update all triggers.' }
    $child = Join-Path $folder 'child.txt'; [IO.File]::WriteAllText($child, 'folder change')
    Wait-Until { (Read-SharedText (Join-Path $testDirectory 'folder.marker')) -eq "$folder|$child" } 'folder context'
    [IO.File]::WriteAllText($targetFile, 'file change')
    Wait-Until { (Read-SharedText (Join-Path $testDirectory 'file.marker')) -eq "$targetFile|$targetFile" } 'file context'
    Write-Host 'PASS live bindings/documentation and absolute folder/file action arguments'

    $count = (Status).ReloadCount
    [IO.File]::WriteAllText($sourcePath, (Action-Source 'unused' $true))
    Wait-Until { (Status).ReloadCount -gt $count } 'throwing action reload'
    [void][WinOpsSmokeNative]::PostMessage($window, 0x312, [IntPtr]2, [IntPtr]::Zero)
    Wait-Until { (Read-SharedText $logPath).Contains('smoke intentional exception') } 'action error'
    $count = (Status).ReloadCount
    [IO.File]::WriteAllText($sourcePath, (Action-Source 'recovered'))
    Wait-Until { (Status).ReloadCount -gt $count } 'recovered reload'
    [void][WinOpsSmokeNative]::PostMessage($window, 0x312, [IntPtr]2, [IntPtr]::Zero)
    Wait-Until { (Read-SharedText $marker) -eq 'recovered' } 'recovered action'
    if ((Read-SharedText $logPath).Contains('informational trace')) { throw 'Informational trace reached WinOps.log.' }
    Write-Host 'PASS action exception recovery without informational logging'

    $pollDirectory = Join-Path $testDirectory 'PollingTarget'; New-Item -ItemType Directory -Path $pollDirectory | Out-Null
    $pollTarget = Join-Path $pollDirectory 'source.txt'; [IO.File]::WriteAllText($pollTarget, 'initial')
    $pollSource = @"
using System;
using System.IO;
using System.Text;
using WinOps;
public sealed class PollingProof : IWatchAction {
    public string Description => "Published polling verification";
    public ActionInputKind Input => ActionInputKind.File;
    public string WatchPath => @"$pollTarget";
    public TimeSpan WatchInterval => new TimeSpan(0, 0, 1);
    public void Execute(ActionContext c) {
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "poll.marker"), c.FilePath + "|" + File.ReadAllText(c.FilePath, Encoding.UTF8), Encoding.UTF8);
    }
}
"@
    $count = (Status).ReloadCount
    [IO.File]::WriteAllText((Join-Path $testDirectory 'Actions\PollingProof.cs'), $pollSource)
    # Its source path overrides this legacy/config path; the real watch must target pollTarget.
    [IO.File]::AppendAllText($configPath, "WatchFile:$targetFile=PollingProof`n")
    Wait-Until { (Status).ReloadCount -gt $count -and (Status).BindingCount -eq 4 } 'source-configured polling watch'
    [IO.File]::WriteAllText($pollTarget, 'changed content')
    $pollMarker = Join-Path $testDirectory 'poll.marker'
    Wait-Until { (Read-SharedText $pollMarker) -eq "$pollTarget|changed content" } 'poll interval action with source path'
    $written = (Get-Item -LiteralPath $pollMarker).LastWriteTimeUtc
    Start-Sleep -Milliseconds 1250
    if ((Get-Item -LiteralPath $pollMarker).LastWriteTimeUtc -ne $written) { throw 'Polling reran an unchanged file.' }
    Write-Host 'PASS source-configured watch path and interval drive actual polling without unchanged reruns'

    [void][WinOpsSmokeNative]::PostMessage($window, 0x10, [IntPtr]::Zero, [IntPtr]::Zero)
    if (-not $process.WaitForExit(5000)) { throw 'WinOps did not shut down gracefully.' }
    if (-not (Read-SharedText $logPath).Contains('[SHUTDOWN]')) { throw 'Shutdown was not logged.' }
    Write-Host 'PASS graceful shutdown is logged'
}
finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force; $process.WaitForExit() }
    $resolved = [IO.Path]::GetFullPath($testDirectory)
    if (-not $resolved.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase) -or -not ([IO.Path]::GetFileName($resolved)).StartsWith('WinOps.Smoke.')) { throw 'Refusing to delete an unexpected temporary path.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
