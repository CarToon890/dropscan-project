using System.Windows;
using DropScan.Desktop;

namespace DropScan;

public partial class App : Application
{
    SingleInstance? instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = StartupArgs.Parse(e.Args);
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
