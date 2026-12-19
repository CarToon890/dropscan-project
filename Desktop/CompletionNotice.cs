namespace DropScan.Desktop;

// Text for the tray balloon shown when a receiver has downloaded everything it asked for.
public static class CompletionNotice
{
    const int MaxNameLength = 80;
    public const string Title = "ผู้รับได้ไฟล์แล้ว";

    // name is null for a ZIP download (the whole selection), otherwise the single file that finished.
    public static string Message(string? name, int fileCount)
    {
        if (string.IsNullOrWhiteSpace(name)) return fileCount > 1 ? $"ไฟล์ทั้งหมด {fileCount} ไฟล์ ถึงแล้ว" : "ไฟล์ถึงแล้ว";
        string shown = name.Length > MaxNameLength ? name[..(MaxNameLength - 1)] + "…" : name;
        return $"{shown} ถึงแล้ว";
    }
}
