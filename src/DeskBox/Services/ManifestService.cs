using System.Text.Json;
using System.Text.Json.Serialization;
using DeskBox.Models;

namespace DeskBox.Services;


public interface IManifestService
{
    
    string Save(ManifestRecord record);

    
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
                    Timestamp = record?.Timestamp ?? File.GetLastWriteTime(file)
                });
            }
        }
        catch (Exception)
        {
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
        catch (Exception)
        {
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
        catch (Exception)
        {
            return null;
        }
    }
}
