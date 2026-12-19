using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DropScan.Desktop;

// Small code-only dialog so the integration switches do not touch the share workflow panels.
public sealed class SettingsDialog : Window
{
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0x66, 0x70, 0x85)) };

    public SettingsDialog(Window owner)
    {
        Owner = owner;
        Icon = owner.Icon;
        Title = "ตั้งค่า DropScan";
        FontFamily = owner.FontFamily;
        Background = Brushes.White;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MinWidth = 440;

        string? exe = ShellIntegration.CurrentExecutable();
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = "การเชื่อมต่อกับ Windows", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });

        var contextMenu = new CheckBox { Content = $"แสดง “{ShellIntegration.MenuText}” ในเมนูคลิกขวาของ Explorer", IsEnabled = exe != null, IsChecked = exe != null && ShellIntegration.IsEnabled(exe) };
        contextMenu.Click += (_, _) => Apply(contextMenu, exe, enable => { if (enable) ShellIntegration.Enable(exe!); else ShellIntegration.Disable(); }, "เพิ่มเมนูคลิกขวาแล้ว (Windows 11 อยู่ใต้ “แสดงตัวเลือกเพิ่มเติม”)", "ถอดเมนูคลิกขวาแล้ว");
        panel.Children.Add(contextMenu);
        panel.Children.Add(new TextBlock { Text = "ลงทะเบียนเฉพาะผู้ใช้นี้ ไม่ต้องใช้สิทธิ์ผู้ดูแล เมนูเพียงเพิ่มไฟล์เข้ารายการเลือก ไม่เริ่มแชร์เอง", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(22, 4, 0, 0), Foreground = status.Foreground, FontSize = 12 });

        var startup = new CheckBox { Content = "เปิด DropScan พร้อม Windows (เริ่มที่ถาด Tray)", IsEnabled = exe != null, IsChecked = exe != null && StartupRegistration.IsEnabled(exe), Margin = new Thickness(0, 16, 0, 0) };
        startup.Click += (_, _) => Apply(startup, exe, enable => { if (enable) StartupRegistration.Enable(exe!); else StartupRegistration.Disable(); }, "DropScan จะเปิดที่ถาด Tray เมื่อเข้าสู่ Windows (ปิดได้ที่ การตั้งค่า Windows > แอป > การเริ่มต้นระบบ ด้วย)", "ปิดการเปิดพร้อม Windows แล้ว");
        panel.Children.Add(startup);
        panel.Children.Add(new TextBlock { Text = "ปิดไว้เป็นค่าเริ่มต้น เปิดแล้วจะไม่แชร์อะไรจนกว่าคุณจะเลือกไฟล์และกดเริ่มแชร์", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(22, 4, 0, 0), Foreground = status.Foreground, FontSize = 12 });

        if (exe == null) status.Text = "เปิดสวิตช์ไม่ได้เพราะโปรแกรมไม่ได้เริ่มจาก DropScan.exe";
        else if (!ShellIntegration.IsEnabled(exe) && ShellIntegration.IsRegistered()) status.Text = "พบเมนูที่ชี้ไปยังตำแหน่งอื่น เปิดสวิตช์เพื่อใช้ตำแหน่งปัจจุบัน หรือปิดสวิตช์เพื่อถอดออก";
        panel.Children.Add(status);

        var close = new Button { Content = "ปิด", IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), MinWidth = 88 };
        close.Click += (_, _) => Close();
        panel.Children.Add(close);
        Content = panel;
    }

    void Apply(CheckBox box, string? exe, Action<bool> change, string enabledMessage, string disabledMessage)
    {
        bool enable = box.IsChecked == true;
        try
        {
            change(enable);
            status.Text = enable ? enabledMessage : disabledMessage;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
        {
            box.IsChecked = !enable;
            status.Text = "ตั้งค่าไม่สำเร็จ: " + ex.Message;
        }
    }
}
