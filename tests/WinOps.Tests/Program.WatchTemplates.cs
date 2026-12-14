// Checks source rewriting and polling baselines, including no replay after Stop.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using System.Collections.Concurrent;
using System.Text;
using WinOps;

internal static partial class Program
{
    private static void WatchTemplateChecks()
    {
        Check("Watch templates supply exact default paths and intervals", () =>
        {
            var folder = WatchTemplates.ReadDefaults(Path.Combine(AppContext.BaseDirectory, "Templates", "WatchFolder.cs"));
            var file = WatchTemplates.ReadDefaults(Path.Combine(AppContext.BaseDirectory, "Templates", "WatchFile.cs"));
            Equal(folder.Path, @"%USERPROFILE%\Documents"); Equal(folder.Interval, TimeSpan.FromSeconds(10));
            Equal(file.Path, @"%USERPROFILE%\Path\Filename.xyz"); Equal(file.Interval, TimeSpan.FromSeconds(5));
        });
        Check("Copied watch source stores selected H/M/S and path; source edits change the runtime watch", () =>
        {
            var root = Fixture("watch-copy"); var watched = Path.Combine(root, "folder with spaces"); Directory.CreateDirectory(watched);
            var template = Path.Combine(root, "Templates", "WatchFolder.cs");
            var binding = Configuration.Parse($"WatchFolder:{watched}=CreatedWatch").Single();
            var path = NewTriggerService.Add(root, binding, "CreatedWatch", template, watchSettings: new(watched, 2, 3, 4))!;
            var source = File.ReadAllText(path, Encoding.UTF8); Contains(source, "new System.TimeSpan(2, 3, 4)");
            using (var compiled = new ActionCompiler().Compile(path, source))
            { Equal(compiled.Metadata.Watch!.Path, watched); Equal(compiled.Metadata.Watch.Interval, new TimeSpan(2, 3, 4)); }
            var replacement = Path.Combine(root, "other folder"); Directory.CreateDirectory(replacement);
            File.WriteAllText(path, WatchTemplates.Apply(source, new(replacement, 0, 0, 2)), Encoding.UTF8);
            using var prepared = PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>());
            Equal(prepared.Bindings.Single(b => b.ActionName == "CreatedWatch").Path, replacement);
            Equal(prepared.Actions["CreatedWatch"].Metadata.Watch!.Interval, TimeSpan.FromSeconds(2));
            Contains(ActionDocumentation.Render(prepared.Actions.Values.Select(a => a.Metadata), prepared.Bindings), "00:00:02");
            Throws(() => WatchTemplates.Apply(source, new(watched, 0, 60, 0)), "0–59");
        });
        Check("Positive watch intervals poll changes, avoid unchanged runs, and discard stopped changes", TestPollingIntervals);
    }

    private static void TestPollingIntervals()
    {
        var root = Path.Combine(Temp, "polling"); var folder = Path.Combine(root, "folder"); var parent = Path.Combine(root, "files");
        Directory.CreateDirectory(folder); Directory.CreateDirectory(parent);
        var file = Path.Combine(parent, "file.txt"); File.WriteAllText(file, "initial", Encoding.UTF8);
        var bindings = Configuration.Parse($"WatchFolder:{folder}=FolderPoll\nWatchFile:{file}=FilePoll");
        var received = new ConcurrentQueue<(string Name, TriggerEvent Event)>();
        var warnings = new ConcurrentQueue<string>(); var gate = new ExecutionGate();
        using var sources = new TriggerSources(bindings, root, (binding, e) => received.Enqueue((binding.ActionName, e)), warnings.Enqueue, () => gate.Epoch,
            new Dictionary<string, TimeSpan> { ["FolderPoll"] = TimeSpan.FromMilliseconds(200), ["FilePoll"] = TimeSpan.FromMilliseconds(200) });
        sources.SetEnabled(true); Thread.Sleep(300); Equal(received.Count, 0);
        var child = Path.Combine(folder, "child.txt"); File.WriteAllText(child, "new", Encoding.UTF8);
        File.WriteAllText(file, "updated file content", Encoding.UTF8);
        WaitUntil(() => received.Any(e => e.Name == "FolderPoll") && received.Any(e => e.Name == "FilePoll"));
        Equal(received.First(e => e.Name == "FolderPoll").Event.ChangedPath, child);
        Equal(received.First(e => e.Name == "FilePoll").Event.ChangedPath, file);
        Thread.Sleep(350); var count = received.Count; Thread.Sleep(350); Equal(received.Count, count);
        gate.SetEnabled(false); sources.SetEnabled(false); while (received.TryDequeue(out _)) { }
        File.WriteAllText(file, "changes while stopped", Encoding.UTF8); Thread.Sleep(300); Equal(received.Count, 0);
        gate.SetEnabled(true); sources.SetEnabled(true); Thread.Sleep(350); Equal(received.Count, 0);
        File.Delete(file); WaitUntil(() => received.Any(e => e.Name == "FilePoll" && e.Event.ChangeType == WatcherChangeTypes.Deleted));
        Equal(warnings.Count, 0);
    }
}
