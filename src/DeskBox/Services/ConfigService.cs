using System.Text.Json;
using System.Text.Json.Serialization;
using DeskBox.Models;

namespace DeskBox.Services;




public interface IConfigService
{
    AppSettings Settings { get; }

    
    string AppDataDirectory { get; }

    
    string HistoryDirectory { get; }

    
    event EventHandler? SettingsChanged;

    void SaveSettings();

    IReadOnlyList<WidgetLayout> LoadWidgets();

    void SaveWidgets(IEnumerable<WidgetLayout> widgets);
}

public sealed class ConfigService : IConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private AppSettings _settings = new();

    public ConfigService()
    {
        AppDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskBox");
        HistoryDirectory = Path.Combine(AppDataDirectory, "history");

        try
        {
            Directory.CreateDirectory(AppDataDirectory);
            Directory.CreateDirectory(HistoryDirectory);
        }
        catch (Exception)
        {
        }

        LoadSettings();

        
        if (!File.Exists(SettingsPath))
        {
            WriteJson(SettingsPath, _settings);
        }
    }

    public AppSettings Settings => _settings;

    public string AppDataDirectory { get; }

    public string HistoryDirectory { get; }

    public event EventHandler? SettingsChanged;

    private string SettingsPath => Path.Combine(AppDataDirectory, "settings.json");

    private string WidgetsPath => Path.Combine(AppDataDirectory, "widgets.json");

    public void SaveSettings()
    {
        WriteJson(SettingsPath, _settings);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<WidgetLayout> LoadWidgets()
    {
        var list = ReadJson<List<WidgetLayout>>(WidgetsPath);
        return list ?? new List<WidgetLayout>();
    }

    public void SaveWidgets(IEnumerable<WidgetLayout> widgets)
    {
        WriteJson(WidgetsPath, widgets.ToList());
    }

    private void LoadSettings()
    {
        var loaded = ReadJson<AppSettings>(SettingsPath);
        if (loaded is null) return;

        
        loaded.NeverMoveNames ??= new List<string>();
        loaded.AutoOrganizeRules ??= new List<AutoOrganizeRule>();
        _settings = loaded;
    }

    private static T? ReadJson<T>(string path) where T : class
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void WriteJson<T>(string path, T value)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, JsonOptions));
            File.Move(tmp, path, true);
        }
        catch (Exception)
        {
        }
    }
}
