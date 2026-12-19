using System.IO;

namespace DropScan.Desktop;

// Command-line arguments are only file or folder paths to add to the selection. Nothing is shared automatically.
public sealed record StartupArgs(IReadOnlyList<string> Paths, bool RemoveIntegration = false, bool Background = false)
{
    public const int MaxPaths = 1000;

    public static StartupArgs Parse(IEnumerable<string> args, string? baseDirectory = null)
    {
        baseDirectory ??= Environment.CurrentDirectory;
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool onlyPaths = false, removeIntegration = false, background = false;
        foreach (var arg in args)
        {
            if (!onlyPaths && arg == "--") { onlyPaths = true; continue; }
            if (!onlyPaths && arg.StartsWith("--", StringComparison.Ordinal)) { if (arg == "--remove-integration") removeIntegration = true; else if (arg == "--background") background = true; continue; }
            if (string.IsNullOrWhiteSpace(arg) || paths.Count >= MaxPaths) continue;
            string full;
            try { full = Path.GetFullPath(arg.Trim(), baseDirectory); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
            if (seen.Add(full)) paths.Add(full);
        }
        return new StartupArgs(paths, removeIntegration, background);
    }
}
