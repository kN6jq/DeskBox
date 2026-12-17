namespace DeskBox.Models;


public sealed class ManifestEntry
{
    public string Source { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public OrganizeKind Kind { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool UsedCopyFallback { get; set; }
    public string? Note { get; set; }
}


public sealed class ManifestRecord
{
    public DateTime Timestamp { get; set; } = DateTime.Now;

    
    public string RootDirectory { get; set; } = string.Empty;

    
    public string FolderTarget { get; set; } = string.Empty;

    
    public string FileTarget { get; set; } = string.Empty;

    public int Succeeded { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<ManifestEntry> Entries { get; set; } = new();
}


public sealed class OrganizeResult
{
    public required ManifestRecord Manifest { get; init; }
    public string? ManifestPath { get; init; }
    public int Succeeded => Manifest.Succeeded;
    public int Skipped => Manifest.Skipped;
    public int Failed => Manifest.Failed;
}


public sealed class RestoreEntry
{
    public string Source { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string? Note { get; init; }
}


public sealed class RestoreResult
{
    public int Restored { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<RestoreEntry> Entries { get; } = new();
}


public sealed class ManifestSummary
{
    public string FilePath { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; }
}
