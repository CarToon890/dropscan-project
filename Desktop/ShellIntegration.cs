using System.IO;
using Microsoft.Win32;

namespace DropScan.Desktop;

// Explorer "Send with DropScan" entry for files and folders. Registered under HKCU only, so no administrator rights are needed
// and nothing outside the current user's classes is touched. On Windows 11 it appears under "Show more options".
public static class ShellIntegration
{
    public const string MenuText = "Send with DropScan";
    public const string DefaultRoot = @"Software\Classes";
    const string Verb = "DropScan";
    static readonly string[] Targets = { @"*\shell", @"Directory\shell" };

    public static string CommandFor(string exePath) => $"\"{exePath}\" \"%1\"";

    // Returns the running DropScan.exe, or null when started another way (for example `dotnet DropScan.dll`), where registering would point at the wrong program.
    public static string? CurrentExecutable()
    {
        var path = Environment.ProcessPath;
        return path != null && string.Equals(Path.GetFileName(path), "DropScan.exe", StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    public static void Enable(string exePath, string root = DefaultRoot)
    {
        ValidateExecutable(exePath);
        try
        {
            foreach (var target in Targets)
            {
                using var verb = Registry.CurrentUser.CreateSubKey($@"{root}\{target}\{Verb}", true);
                verb.SetValue("", MenuText);
                verb.SetValue("Icon", $"\"{exePath}\",0");
                using var command = verb.CreateSubKey("command", true);
                command.SetValue("", CommandFor(exePath));
            }
        }
        catch
        {
            Disable(root); // never leave half of the entries behind
            throw;
        }
    }

    // Removes only the DropScan verb; other programs' entries under the same shell keys are left alone.
    public static void Disable(string root = DefaultRoot)
    {
        foreach (var target in Targets)
        {
            using var shell = Registry.CurrentUser.OpenSubKey($@"{root}\{target}", true);
            shell?.DeleteSubKeyTree(Verb, false);
        }
    }

    public static bool IsEnabled(string exePath, string root = DefaultRoot) => Targets.All(t => CommandOf(t, root) is { } c && string.Equals(c, CommandFor(exePath), StringComparison.OrdinalIgnoreCase));

    public static bool IsRegistered(string root = DefaultRoot) => Targets.Any(t => CommandOf(t, root) != null);

    static string? CommandOf(string target, string root)
    {
        using var command = Registry.CurrentUser.OpenSubKey($@"{root}\{target}\{Verb}\command");
        return command?.GetValue("") as string;
    }

    internal static void ValidateExecutable(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || exePath.Contains('"') || !Path.IsPathFullyQualified(exePath)
            || !string.Equals(Path.GetExtension(exePath), ".exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(exePath), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Registration needs the full path of DropScan.exe.", nameof(exePath));
    }
}
