namespace DeskBox.Models;

/// <summary>整理对象的类型。</summary>
public enum OrganizeKind
{
    File,
    Folder
}

/// <summary>文件二级分组类型。</summary>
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

/// <summary>
/// 桌面扫描得到的一个条目（包含跳过原因）。
/// </summary>
public sealed class DesktopEntry
{
    public string FullPath { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public OrganizeKind Kind { get; init; }
    public FileCategory Category { get; init; } = FileCategory.Other;
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public bool FromCommonDesktop { get; init; }
    public bool IsShortcut { get; init; }

    /// <summary>非空表示该条目不会被移动，值为跳过原因。</summary>
    public string? SkipReason { get; set; }

    public bool IsMovable => string.IsNullOrEmpty(SkipReason);

    public string SizeText => FormatSize(Size);

    /// <summary>人类可读的字节数。</summary>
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

/// <summary>一条「源 → 目标」的移动计划。</summary>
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

/// <summary>整理目标：文件夹窗格与文件窗格各自绑定的目录。</summary>
public sealed class OrganizeTargets
{
    public string FolderDirectory { get; init; } = string.Empty;
    public string FileDirectory { get; init; } = string.Empty;
    public bool GroupFilesByType { get; init; }
}

/// <summary>Dry-Run 结果：将要执行的移动清单 + 被跳过清单。</summary>
public sealed class OrganizePlan
{
    public OrganizeTargets Targets { get; init; } = new();
    public IReadOnlyList<OrganizeItem> Items { get; init; } = Array.Empty<OrganizeItem>();
    public IReadOnlyList<DesktopEntry> Skipped { get; init; } = Array.Empty<DesktopEntry>();

    public long TotalSize => Items.Sum(i => i.Size);
}
