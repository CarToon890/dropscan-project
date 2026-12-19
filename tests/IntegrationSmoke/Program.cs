using System.Collections.ObjectModel;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using DropScan;
using DropScan.Desktop;

// Checks the Windows integration pieces: command-line paths, single-instance forwarding and the window's intake of forwarded paths.
internal static class Program
{
    static int checks;
    static void Check(bool ok, string description) { if (!ok) throw new Exception(description); checks++; }

    static void Pump(Func<bool> done, int milliseconds = 8000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (!done() && DateTime.UtcNow < until)
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => Thread.Sleep(20)));
    }

    static void Await(Task task)
    {
        Pump(() => task.IsCompleted);
        Check(task.IsCompleted, "Operation completed in time");
        task.GetAwaiter().GetResult();
    }

    static void TestArgs(string root)
    {
        string fileA = Path.Combine(root, "a b.txt");
        var args = StartupArgs.Parse(new[] { "--background", fileA, "  ", fileA.ToUpperInvariant(), "rel.txt", "--", "--literal" }, root);
        Check(args.Paths.Count == 3, "Flags ignored, blanks skipped, duplicates removed (case-insensitive)");
        Check(args.Paths[0] == fileA, "Absolute path with spaces is kept as one argument");
        Check(args.Paths[1] == Path.Combine(root, "rel.txt"), "Relative paths resolve against the base directory");
        Check(args.Paths[2] == Path.Combine(root, "--literal"), "Arguments after -- are always paths");
        Check(StartupArgs.Parse(Array.Empty<string>(), root).Paths.Count == 0, "No arguments gives no paths");
        Check(StartupArgs.Parse(new[] { "bad|name?.txt" }, root).Paths.Count <= 1, "Invalid path characters do not throw");
        Check(StartupArgs.Parse(new[] { "--remove-integration" }, root) is { RemoveIntegration: true, Paths.Count: 0 }, "--remove-integration is recognised and is not a path");
        Check(!StartupArgs.Parse(new[] { fileA }, root).RemoveIntegration, "Cleanup flag is off by default");
        Check(StartupArgs.Parse(new[] { "--background" }, root) is { Background: true, Paths.Count: 0 }, "--background is recognised and is not a path");
        Check(!StartupArgs.Parse(new[] { fileA }, root).Background, "Background mode is off by default");
        var many = StartupArgs.Parse(Enumerable.Range(0, StartupArgs.MaxPaths + 50).Select(i => "f" + i), root);
        Check(many.Paths.Count == StartupArgs.MaxPaths, "Path count is capped");
    }

    static void TestSingleInstance()
    {
        string name = "DropScanTest-" + Guid.NewGuid().ToString("N");
        var received = new List<IReadOnlyList<string>>();
        var gate = new object();
        using (var first = new SingleInstance(name))
        {
            Check(first.IsPrimary, "First launch becomes the primary instance");
            first.Received += paths => { lock (gate) received.Add(paths); };
            first.StartListening();
            using (var second = new SingleInstance(name))
            {
                Check(!second.IsPrimary, "Second launch is not primary");
                Check(Task.Run(() => SingleInstance.SendAsync(second.PipeName, new[] { @"C:\one.txt", @"C:\two folder\x.txt" }, TimeSpan.FromSeconds(5))).Result, "Paths are delivered");
                Check(Task.Run(() => SingleInstance.SendAsync(second.PipeName, Array.Empty<string>(), TimeSpan.FromSeconds(5))).Result, "Empty launch is delivered as an activation request");
            }
            SpinWait.SpinUntil(() => { lock (gate) return received.Count >= 2; }, 5000);
            lock (gate)
            {
                Check(received.Count == 2, "Primary received both messages");
                Check(received[0].SequenceEqual(new[] { @"C:\one.txt", @"C:\two folder\x.txt" }), "Paths arrive intact and in order");
                Check(received[1].Count == 0, "Empty message carries no paths");
            }

            // A message without the expected header must be ignored, and the listener must keep working.
            using (var rogue = new NamedPipeClientStream(".", first.PipeName + "", PipeDirection.Out, PipeOptions.CurrentUserOnly))
            {
                rogue.Connect(3000);
                var bytes = Encoding.UTF8.GetBytes("not-a-dropscan-message\nC:\\evil.txt\n");
                rogue.Write(bytes, 0, bytes.Length);
            }
            Check(Task.Run(() => SingleInstance.SendAsync(first.PipeName, new[] { @"C:\after.txt" }, TimeSpan.FromSeconds(5))).Result, "Listener still accepts messages after a bad one");
            SpinWait.SpinUntil(() => { lock (gate) return received.Count >= 3; }, 5000);
            lock (gate)
            {
                Check(received.Count == 3 && received[2].SequenceEqual(new[] { @"C:\after.txt" }), "Message with a wrong header is dropped");
            }
        }
        using var replacement = new SingleInstance(name);
        Check(replacement.IsPrimary, "A new launch becomes primary after the old instance exits");
        Check(!Task.Run(() => SingleInstance.SendAsync(name + "-nobody-listening", new[] { "x" }, TimeSpan.FromMilliseconds(400))).Result, "Sending with no listener fails within the timeout instead of hanging");
    }

    static void TestShellIntegration()
    {
        string testRoot = @"Software\DropScanTest\" + Guid.NewGuid().ToString("N");
        string root = testRoot + @"\Classes";
        const string exe = @"C:\Program Files\DropScan Test\DropScan.exe";
        try
        {
            // Another program's verb under the same shell keys must survive our install and removal.
            using (var other = Registry.CurrentUser.CreateSubKey(root + @"\*\shell\OtherApp\command")) other.SetValue("", "other.exe");
            Check(!ShellIntegration.IsRegistered(root) && !ShellIntegration.IsEnabled(exe, root), "Nothing is registered at the start");
            ShellIntegration.Enable(exe, root);
            Check(ShellIntegration.IsEnabled(exe, root) && ShellIntegration.IsRegistered(root), "Enable registers both targets");
            foreach (var target in new[] { @"*\shell", @"Directory\shell" })
            {
                using var verb = Registry.CurrentUser.OpenSubKey($@"{root}\{target}\DropScan");
                using var command = Registry.CurrentUser.OpenSubKey($@"{root}\{target}\DropScan\command");
                Check(verb?.GetValue("") as string == "Send with DropScan", "Menu text for " + target);
                Check(command?.GetValue("") as string == "\"" + exe + "\" \"%1\"", "Command quotes the program and the selected path for " + target);
                Check((verb?.GetValue("Icon") as string)?.Contains("DropScan.exe") == true, "Icon points at the program for " + target);
            }
            Check(!ShellIntegration.IsEnabled(@"C:\Elsewhere\DropScan.exe", root) && ShellIntegration.IsRegistered(root), "A different install path is reported as not enabled but still registered");
            ShellIntegration.Enable(exe, root);
            using (var shell = Registry.CurrentUser.OpenSubKey(root + @"\*\shell"))
                Check(shell!.GetSubKeyNames().Count(n => n == "DropScan") == 1, "Enabling twice keeps a single entry");
            ShellIntegration.Enable(@"C:\Moved\DropScan.exe", root);
            Check(ShellIntegration.IsEnabled(@"C:\Moved\DropScan.exe", root) && !ShellIntegration.IsEnabled(exe, root), "Enabling again updates the program path");
            ShellIntegration.Disable(root);
            Check(!ShellIntegration.IsRegistered(root), "Disable removes every DropScan entry");
            using (var shell = Registry.CurrentUser.OpenSubKey(root + @"\*\shell"))
                Check(shell != null && shell.GetSubKeyNames().SequenceEqual(new[] { "OtherApp" }), "Disable leaves other programs' entries alone");
            ShellIntegration.Disable(root);
            Check(true, "Disable is safe to repeat");
            foreach (var bad in new[] { "", "DropScan.exe", @"C:\x\DropScan.txt", @"C:\Program Files\dotnet\dotnet.exe", "C:\\a\\\"b\\DropScan.exe" })
            {
                bool rejected = false;
                try { ShellIntegration.Enable(bad, root); } catch (ArgumentException) { rejected = true; }
                Check(rejected && !ShellIntegration.IsRegistered(root), "Rejected program path writes nothing: " + bad);
            }
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(testRoot, false); }
        try { Registry.CurrentUser.DeleteSubKey(@"Software\DropScanTest", false); } catch (InvalidOperationException) { }
        Check(Registry.CurrentUser.OpenSubKey(testRoot) is null, "Test registry keys cleaned up");
    }

    static void TestStartupRegistration()
    {
        string testRoot = @"Software\DropScanTest\" + Guid.NewGuid().ToString("N");
        string key = testRoot + @"\Run";
        const string exe = @"C:\Program Files\DropScan Test\DropScan.exe";
        try
        {
            using (var run = Registry.CurrentUser.CreateSubKey(key)) run.SetValue("OtherStartup", "other.exe --x");
            Check(!StartupRegistration.IsRegistered(key) && !StartupRegistration.IsEnabled(exe, key), "Start with Windows is off until enabled");
            StartupRegistration.Enable(exe, key);
            Check(StartupRegistration.IsEnabled(exe, key), "Enable writes the Run value");
            using (var run = Registry.CurrentUser.OpenSubKey(key))
                Check(run!.GetValue("DropScan") as string == "\"" + exe + "\" --background", "Run value starts the program hidden in the tray");
            Check(!StartupRegistration.IsEnabled(@"C:\Elsewhere\DropScan.exe", key) && StartupRegistration.IsRegistered(key), "A different install path is reported as not enabled but still registered");
            StartupRegistration.Enable(@"C:\Moved\DropScan.exe", key);
            Check(StartupRegistration.IsEnabled(@"C:\Moved\DropScan.exe", key), "Enabling again updates the program path");
            StartupRegistration.Disable(key);
            Check(!StartupRegistration.IsRegistered(key), "Disable removes the DropScan value");
            using (var run = Registry.CurrentUser.OpenSubKey(key))
                Check(run!.GetValue("OtherStartup") as string == "other.exe --x", "Other startup programs are left alone");
            StartupRegistration.Disable(key);
            StartupRegistration.Disable(testRoot + @"\Missing");
            Check(true, "Disable is safe to repeat and when the key does not exist");
            bool rejected = false;
            try { StartupRegistration.Enable("DropScan.exe", key); } catch (ArgumentException) { rejected = true; }
            Check(rejected && !StartupRegistration.IsRegistered(key), "Rejected program path writes nothing");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(testRoot, false); }
        try { Registry.CurrentUser.DeleteSubKey(@"Software\DropScanTest", false); } catch (InvalidOperationException) { }
        Check(Registry.CurrentUser.OpenSubKey(testRoot) is null, "Test registry keys cleaned up");
    }

    static void TestWindowIntake(string root)
    {
        string fileA = Path.Combine(root, "a.txt"), fileB = Path.Combine(root, "b.txt"), folder = Path.Combine(root, "folder");
        Directory.CreateDirectory(folder);
        File.WriteAllText(fileA, "A"); File.WriteAllText(fileB, "BB"); File.WriteAllText(Path.Combine(folder, "c.txt"), "CCC");
        var notices = new List<string>();
        var window = new MainWindow(new HistoryStore(Path.Combine(root, "history.json")), false) { ShowNotice = notices.Add };
        var filesField = typeof(MainWindow).GetField("files", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var files = (ObservableCollection<SelectedFile>)filesField.GetValue(window)!;
        window.Show();

        // Two Explorer launches for one multi-selection arrive back to back and must land in one selection.
        var first = window.ReceivePathsAsync(new[] { fileA });
        var second = window.ReceivePathsAsync(new[] { fileB, Path.Combine(root, "missing.txt") });
        Await(first); Await(second);
        Pump(() => files.Count >= 2);
        Check(files.Count == 2 && files.Any(f => f.Path == fileA) && files.Any(f => f.Path == fileB), "Forwarded files join the selection and missing paths are ignored");

        Await(window.ReceivePathsAsync(new[] { fileA, folder }));
        Check(files.Count(f => f.Path == fileA) == 1, "Re-sending a selected file does not duplicate it");
        Check(files.Any(f => f.Path.EndsWith("c.txt")), "A forwarded folder is scanned");

        Await(window.ReceivePathsAsync(Array.Empty<string>()));
        Check(window.IsVisible, "An empty launch brings the window forward without changing the selection");

        // A running share must not be changed behind the sender's back.
        var stateField = typeof(MainWindow).GetField("activeShare", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var session = new DropScan.Sharing.ShareSession(files.ToArray(), TimeSpan.FromHours(1), null, false);
        var record = new ShareRecord { Session = session, FileCount = files.Count, TotalBytes = 1, Expiry = "1 ชั่วโมง" };
        stateField.SetValue(window, record);
        int before = files.Count;
        File.WriteAllText(Path.Combine(root, "late.txt"), "late");
        Await(window.ReceivePathsAsync(new[] { Path.Combine(root, "late.txt") }));
        Check(files.Count == before && notices.Count == 1, "While sharing, new paths are refused with a notice");
        record.Stop();
        Await(window.ReceivePathsAsync(new[] { Path.Combine(root, "late.txt") }));
        Check(files.Count == 1 && files[0].Name == "late.txt", "After the share ends, forwarded paths start a fresh selection");
        session.Dispose();
    }

    [STAThread]
    static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "DropScanIntegration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/DropScan;component/Theme.xaml", UriKind.Relative));
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            TestArgs(root);
            Check(CompletionNotice.Message("รายงาน.pdf", 3) == "รายงาน.pdf ถึงแล้ว", "Completion notice names the file");
            Check(CompletionNotice.Message(null, 3) == "ไฟล์ทั้งหมด 3 ไฟล์ ถึงแล้ว" && CompletionNotice.Message(null, 1) == "ไฟล์ถึงแล้ว", "ZIP completion notice counts files");
            Check(CompletionNotice.Message(new string('a', 300), 1).Length < 100, "Very long names are shortened");
            TestSingleInstance();
            TestShellIntegration();
            TestStartupRegistration();
            TestWindowIntake(root);
            Console.WriteLine($"IntegrationSmoke passed: {checks} checks");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("IntegrationSmoke failed: " + ex);
            return 1;
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
