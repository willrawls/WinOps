// Provides CLI validation/startup commands and the normal single-instance tray entry point.
// Errors go through the same local log used by interactive execution.
namespace WinOps;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var directory = AppContext.BaseDirectory;
        var showWorkspace = args is ["--show"];
        var log = new LogFile(directory);
        try
        {
            log.VerifyWritable();
            ApplicationConfiguration.Initialize();
            // CLI validation loads contracts/configuration but does not start the desktop-wide startup scan.
            if (args.Length != 0 && !showWorkspace)
            {
                if (args.Length != 1) throw new ArgumentException("Use one of: --validate, --check-hotkeys, --install-startup, --uninstall-startup.");
                switch (args[0])
                {
                    case "--install-startup": StartupShortcut.Install(); return 0;
                    case "--uninstall-startup": StartupShortcut.Uninstall(); return 0;
                    case "--validate":
                    case "--check-hotkeys":
                        using (var prepared = PreparedReload.Prepare(directory, new Dictionary<string, CompiledAction>()))
                        {
                            if (args[0] == "--check-hotkeys")
                            {
                                using var window = new HotkeyWindow(); window.Apply(prepared.Bindings.Where(b => b.Kind == TriggerKind.Hotkey).ToArray());
                                using var sources = new TriggerSources(prepared.Bindings, directory, (_, _) => { }, log.Warning, () => 0,
                                    prepared.Actions.ToDictionary(pair => pair.Key, pair => pair.Value.Metadata.Watch?.Interval ?? TimeSpan.Zero));
                            }
                        }
                        return 0;
                    default: throw new ArgumentException($"Unknown option '{args[0]}'.");
                }
            }
            using var mutex = new Mutex(false, "Local\\WilliamRawls.WinOps");
            bool firstInstance;
            // A restart can launch its replacement just before the old process exits.
            try { firstInstance = mutex.WaitOne(TimeSpan.FromSeconds(2)); }
            catch (AbandonedMutexException) { firstInstance = true; }
            if (!firstInstance)
            {
                log.Warning("Another WinOps instance is already running.");
                MessageBox.Show("WinOps is already running. Use its tray icon to open the configuration or log.", "WinOps");
                return 1;
            }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            // Normal exceptions can be reported here; native corruption/process termination cannot be contained.
            Application.ThreadException += (_, e) =>
            {
                log.Error("Unexpected UI error.", e.Exception);
                MessageBox.Show("WinOps encountered an error. See WinOps.log for details.", "WinOps", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("Fatal runtime error.", e.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, e) => { log.Error("Unobserved background error.", e.Exception); e.SetObserved(); };
            log.Startup("WinOps starting.");
            using var app = new TrayApplication(directory, log);
            if (showWorkspace) app.ShowWorkspace();
            // The message loop services native hotkeys, tray controls, clipboard marshaling and source reloads.
            Application.Run(app);
            mutex.ReleaseMutex();
            return 0;
        }
        catch (Exception ex)
        {
            log.Error("WinOps failed.", ex);
            if (args.Length == 0) MessageBox.Show(ex.Message, "WinOps error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
