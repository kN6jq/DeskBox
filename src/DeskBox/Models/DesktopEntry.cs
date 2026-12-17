namespace DeskBox.Models;


public enum OrganizeKind
{
    File,
    Folder
}


public enum FileCategory
{
    Document,
    Image,
    Video,
    Audio,
    Archive,
    Program,
    Other
}




public sealed class DesktopEntry
{
    public string FullPath { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public OrganizeKind Kind { get; init; }
    public FileCategory Category { get; init; } = FileCategory.Other;
    public long Size { get; init; }
    public DateTime Modified { get; init; }

    
    public string? SkipReason { get; set; }

    public bool IsMovable => string.IsNullOrEmpty(SkipReason);

    
    public static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "-";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.#} {units[unit]}";
    }
}


public sealed class OrganizeItem
{
    public string Source { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public OrganizeKind Kind { get; init; }
    public long Size { get; init; }

    public string Name => Path.GetFileName(Source);

    public string KindText => Kind == OrganizeKind.Folder ? "文件夹" : "文件";

    public string SizeText => DesktopEntry.FormatSize(Size);
}


public sealed class OrganizeTargets
{
    public string RootDirectory { get; init; } = string.Empty;
}


public sealed class OrganizePlan
{
    public OrganizeTargets Targets { get; init; } = new();
    public IReadOnlyList<OrganizeItem> Items { get; init; } = Array.Empty<OrganizeItem>();
    public IReadOnlyList<DesktopEntry> Skipped { get; init; } = Array.Empty<DesktopEntry>();

    public long TotalSize => Items.Sum(i => i.Size);
}
