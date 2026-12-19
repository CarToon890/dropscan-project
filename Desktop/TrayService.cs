using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace DropScan.Desktop;

public sealed class TrayService : IDisposable
{
    readonly Forms.NotifyIcon icon;
    readonly Forms.ContextMenuStrip menu;
    readonly Drawing.Icon? ownedIcon;
    public TrayService(Action restore, Action exit)
    {
        menu = new Forms.ContextMenuStrip();
        menu.Items.Add("เปิด DropScan", null, (_, _) => restore());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("หยุดแชร์และออก", null, (_, _) => exit());
        ownedIcon = LoadAppIcon();
        icon = new Forms.NotifyIcon { Icon = ownedIcon ?? Drawing.SystemIcons.Application, Text = "DropScan — พร้อมใช้งาน", ContextMenuStrip = menu, Visible = true };
        icon.DoubleClick += (_, _) => restore();
    }
    // Picks the tray-sized image from the embedded multi-size .ico; falls back to the generic icon if it cannot be read.
    static Drawing.Icon? LoadAppIcon()
    {
        try
        {
            var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/DropScan.ico"));
            if (info == null) return null;
            using var stream = info.Stream;
            return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }
        catch (Exception ex) when (ex is System.IO.IOException or ArgumentException or InvalidOperationException) { return null; }
    }
    public void Notify(string title, string message) => icon.ShowBalloonTip(4000, title, message, Forms.ToolTipIcon.Info);
    public void SetStatus(string status) => icon.Text = ("DropScan — " + status) is var text && text.Length > 63 ? text[..63] : text;
    public void Dispose() { icon.Visible = false; icon.Dispose(); ownedIcon?.Dispose(); menu.Dispose(); }
}
