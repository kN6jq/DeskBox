namespace DeskBox.Models;

/// <summary>操作清单中的一条记录，Source/Target 均为绝对路径。</summary>
public sealed class ManifestEntry
{
    public string Source { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public OrganizeKind Kind { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool UsedCopyFallback { get; set; }
    public string? Note { get; set; }
}

/// <summary>一次整理生成的 manifest-&lt;时间戳&gt;.json 内容。</summary>
public sealed class ManifestRecord
{
    public DateTime Timestamp { get; set; } = DateTime.Now;

    /// <summary>本次使用的文件夹窗格目录。</summary>
    public string FolderTarget { get; set; } = string.Empty;

    /// <summary>本次使用的文件窗格目录。</summary>
    public string FileTarget { get; set; } = string.Empty;

    public int Succeeded { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<ManifestEntry> Entries { get; set; } = new();
}

/// <summary>整理执行结果。</summary>
public sealed class OrganizeResult
{
    public required ManifestRecord Manifest { get; init; }
    public string? ManifestPath { get; init; }
    public int Succeeded => Manifest.Succeeded;
    public int Skipped => Manifest.Skipped;
    public int Failed => Manifest.Failed;
}

/// <summary>还原结果中的一条明细。</summary>
public sealed class RestoreEntry
{
    public string Source { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string? Note { get; init; }
}

/// <summary>一键还原结果。</summary>
public sealed class RestoreResult
{
    public int Restored { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<RestoreEntry> Entries { get; } = new();
}

/// <summary>历史清单摘要（用于列表展示）。</summary>
public sealed class ManifestSummary
{
    public string FilePath { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; }
    public int Total { get; init; }
}
