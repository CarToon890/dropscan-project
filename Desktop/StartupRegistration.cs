using Microsoft.Win32;

namespace DropScan.Desktop;

// Optional "start with Windows" entry in the current user's Run key (no administrator rights). Off by default; it starts hidden in the tray.
public static class StartupRegistration
{
    public const string DefaultKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "DropScan";

    public static string CommandFor(string exePath) => $"\"{exePath}\" --background";

    public static void Enable(string exePath, string key = DefaultKey)
    {
        ShellIntegration.ValidateExecutable(exePath);
        using var run = Registry.CurrentUser.CreateSubKey(key, true);
        run.SetValue(ValueName, CommandFor(exePath), RegistryValueKind.String);
    }

    // Removes only DropScan's own value; other startup programs are untouched.
    public static void Disable(string key = DefaultKey)
    {
        using var run = Registry.CurrentUser.OpenSubKey(key, true);
        run?.DeleteValue(ValueName, false);
    }

    public static bool IsEnabled(string exePath, string key = DefaultKey) => string.Equals(ValueOf(key), CommandFor(exePath), StringComparison.OrdinalIgnoreCase);

    public static bool IsRegistered(string key = DefaultKey) => ValueOf(key) != null;

    static string? ValueOf(string key)
    {
        using var run = Registry.CurrentUser.OpenSubKey(key);
        return run?.GetValue(ValueName) as string;
    }
}
