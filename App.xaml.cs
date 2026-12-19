using System.Windows;
using DropScan.Desktop;

namespace DropScan;

public partial class App : Application
{
    SingleInstance? instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DropScan.Desktop.Motion.Register();
        var args = StartupArgs.Parse(e.Args);
        if (args.RemoveIntegration)
        {
            // `DropScan.exe --remove-integration` cleans Explorer entries before the program is deleted or moved.
            try { ShellIntegration.Disable(); StartupRegistration.Disable(); MessageBox.Show("ถอดเมนูคลิกขวาและการเปิดพร้อม Windows ของ DropScan แล้ว", "DropScan", MessageBoxButton.OK, MessageBoxImage.Information); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { MessageBox.Show("ถอดรายการไม่สำเร็จ: " + ex.Message, "DropScan", MessageBoxButton.OK, MessageBoxImage.Warning); }
            Shutdown(0);
            return;
        }
        instance = new SingleInstance();
        if (!instance.IsPrimary)
        {
            // Task.Run keeps the pipe I/O off the not-yet-running UI dispatcher.
            bool delivered = Task.Run(() => SingleInstance.SendAsync(instance.PipeName, args.Paths, TimeSpan.FromSeconds(5))).GetAwaiter().GetResult();
            if (!delivered) MessageBox.Show("DropScan เปิดอยู่แล้ว แต่ส่งไฟล์ไปยังหน้าต่างที่เปิดอยู่ไม่สำเร็จ ลองปิดแล้วเปิด DropScan ใหม่", "DropScan", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(delivered ? 0 : 1);
            return;
        }
        var window = new MainWindow();
        MainWindow = window;
        // Started by Windows at sign-in: stay in the tray until the user opens DropScan. Explicit paths always show the window.
        bool hidden = args.Background && args.Paths.Count == 0;
        if (hidden) { window.StartInTray = true; window.WindowState = WindowState.Minimized; window.ShowActivated = false; }
        instance.Received += paths => Dispatcher.BeginInvoke(new Action(() => _ = window.ReceivePathsAsync(paths)));
        instance.StartListening();
        window.Show();
        if (args.Paths.Count > 0) _ = window.ReceivePathsAsync(args.Paths);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}
