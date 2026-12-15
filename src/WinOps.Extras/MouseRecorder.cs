// Records only during an explicit call. One in-process message-pump thread, no helper executable,
// no keyboard hook, no swallowed clicks, and deterministic hook cleanup before the task completes.
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinOps.Extras;

public sealed record MouseRecordingOptions
{
    public TimeSpan MaximumDuration { get; init; } = TimeSpan.FromSeconds(60);
    public int MaximumClicks { get; init; } = MouseSequence.MaximumClicks;
    public bool IncludeXButtons { get; init; }
    // Synthetic input is excluded unless deliberately enabled (for example on an isolated CI desktop).
    public bool IncludeInjectedClicks { get; init; }
}

public static class MouseRecorder
{
    public static Task<MouseSequence> RecordAsync(MouseRecordingOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new();
        if (options.MaximumDuration <= TimeSpan.Zero || options.MaximumDuration > TimeSpan.FromHours(1)) throw new ArgumentOutOfRangeException(nameof(options));
        if (options.MaximumClicks < 1 || options.MaximumClicks > MouseSequence.MaximumClicks) throw new ArgumentOutOfRangeException(nameof(options));
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<MouseSequence>(cancellationToken);
        var completion = new TaskCompletionSource<MouseSequence>(TaskCreationOptions.RunContinuationsAsynchronously);
        var settings = options;
        var thread = new Thread(() =>
        {
            try
            {
                MouseSequence result;
                using (var session = new RecordingSession(settings, cancellationToken))
                {
                    Application.Run(session);
                    if (session.Failure != null) throw session.Failure;
                    result = session.Sequence;
                } // Unhook before exposing completion to callers.
                if (cancellationToken.IsCancellationRequested) completion.TrySetCanceled(cancellationToken);
                else completion.TrySetResult(result);
            }
            catch (Exception ex) { completion.TrySetException(ex); }
        }) { IsBackground = true, Name = "WinOps explicit mouse recording" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private sealed class RecordingSession : ApplicationContext
    {
        private readonly MouseSequenceBuilder _builder = new();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly System.Windows.Forms.Timer _timer;
        private readonly HookProc _callback;
        private nint _hook;
        public Exception? Failure { get; private set; }
        public MouseSequence Sequence => _builder.Build();
        public RecordingSession(MouseRecordingOptions options, CancellationToken cancellationToken)
        {
            _callback = (code, message, data) =>
            {
                // Marshal/capture only. Never do file I/O, show UI or execute action code in this callback.
                try
                {
                    if (code >= 0 && !cancellationToken.IsCancellationRequested && _clock.Elapsed < options.MaximumDuration && _builder.Count < options.MaximumClicks)
                    {
                        var injected = (Marshal.ReadInt32(data, 12) & 1) != 0;
                        if (!injected || options.IncludeInjectedClicks)
                        {
                            ClickButton? button = message.ToInt32() switch
                            {
                                0x201 => ClickButton.Left, 0x204 => ClickButton.Right, 0x207 => ClickButton.Middle,
                                0x20B when options.IncludeXButtons => ((Marshal.ReadInt32(data, 8) >> 16) & 0xFFFF) == 1 ? ClickButton.XButton1 : ClickButton.XButton2,
                                _ => null
                            };
                            if (button != null) _builder.Add(button.Value, new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4)), _clock.ElapsedMilliseconds);
                        }
                    }
                }
                catch (Exception ex) { Failure = ex; ExitThread(); }
                return CallNextHookEx(_hook, code, message, data);
            };
            _timer = new System.Windows.Forms.Timer { Interval = 25 };
            try
            {
                _hook = SetWindowsHookEx(14, _callback, GetModuleHandle(null), 0);
                if (_hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot begin mouse recording.");
                _timer.Tick += (_, _) =>
                {
                    if (cancellationToken.IsCancellationRequested || Native.EscapeDown || _clock.Elapsed >= options.MaximumDuration || _builder.Count >= options.MaximumClicks) ExitThread();
                };
                _timer.Start();
            }
            catch
            {
                // A constructor failure does not reach Dispose: release anything installed so far here.
                _timer.Dispose();
                if (_hook != 0) { UnhookWindowsHookEx(_hook); _hook = 0; }
                throw;
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Stop(); _timer.Dispose(); }
            if (_hook != 0) { UnhookWindowsHookEx(_hook); _hook = 0; }
            base.Dispose(disposing);
        }
    }
    private delegate nint HookProc(int code, nint message, nint data);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookEx(int kind, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}
