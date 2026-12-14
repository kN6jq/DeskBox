using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DeskBox.Models;

namespace DeskBox.Services;

/// <summary>操作清单（manifest）的持久化与读取。</summary>
public interface IManifestService
{
    /// <summary>写入 %APPDATA%\DeskBox\history\manifest-&lt;时间戳&gt;.json，返回完整路径。</summary>
    string Save(ManifestRecord record);

    /// <summary>按时间倒序列出历史清单。</summary>
    IReadOnlyList<ManifestSummary> ListHistory();

    ManifestRecord? LoadLatest();

    ManifestRecord? Load(string filePath);
}

public sealed class ManifestService : IManifestService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IConfigService _config;

    public ManifestService(IConfigService config) => _config = config;

    public string Save(ManifestRecord record)
    {
        var dir = _config.HistoryDirectory;
        Directory.CreateDirectory(dir);

        var baseName = $"manifest-{record.Timestamp:yyyyMMdd-HHmmss-fff}";
        var path = Path.Combine(dir, baseName + ".json");
        var index = 1;
        while (File.Exists(path))
        {
            path = Path.Combine(dir, $"{baseName}-{index++}.json");
        }

        File.WriteAllText(path, JsonSerializer.Serialize(record, JsonOptions));
        return path;
    }

    public IReadOnlyList<ManifestSummary> ListHistory()
    {
        var dir = _config.HistoryDirectory;
        if (!Directory.Exists(dir)) return Array.Empty<ManifestSummary>();

        var result = new List<ManifestSummary>();

        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "manifest-*.json").OrderByDescending(f => f))
            {
                var record = Load(file);
                result.Add(new ManifestSummary
                {
                    FilePath = file,
                    Timestamp = record?.Timestamp ?? File.GetLastWriteTime(file),
                    Total = record?.Entries.Count ?? 0
                });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Manifest] 列举历史失败: {ex.Message}");
        }

        return result;
    }

    public ManifestRecord? LoadLatest()
    {
        var dir = _config.HistoryDirectory;
        if (!Directory.Exists(dir)) return null;

        try
        {
            var latest = Directory.EnumerateFiles(dir, "manifest-*.json")
                .OrderByDescending(f => f)
                .FirstOrDefault();

            return latest is null ? null : Load(latest);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Manifest] 读取最新清单失败: {ex.Message}");
            return null;
        }
    }

    public ManifestRecord? Load(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return null;
            var json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<ManifestRecord>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Manifest] 解析 {filePath} 失败: {ex.Message}");
            return null;
        }
    }
}
