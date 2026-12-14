using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DeskBox.Models;

namespace DeskBox.Services;

/// <summary>
/// 配置读写服务：settings.json / widgets.json 的加载与原子保存。
/// </summary>
public interface IConfigService
{
    AppSettings Settings { get; }

    /// <summary>%APPDATA%\DeskBox</summary>
    string AppDataDirectory { get; }

    /// <summary>%APPDATA%\DeskBox\history</summary>
    string HistoryDirectory { get; }

    /// <summary>设置保存后触发（用于应用主题/透明度等）。</summary>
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
        catch (Exception ex)
        {
            Debug.WriteLine($"[ConfigService] 创建配置目录失败: {ex.Message}");
        }

        LoadSettings();

        // 首次运行落盘一份默认设置，便于用户直接查看/编辑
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

        // 兼容旧配置中缺失的集合
        loaded.NeverMoveNames ??= new List<string>();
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
        catch (Exception ex)
        {
            Debug.WriteLine($"[ConfigService] 读取 {path} 失败: {ex.Message}");
            return null;
        }
    }

    private static void WriteJson<T>(string path, T value)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // 原子写：先写临时文件再替换，避免写入中断造成配置损坏
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, JsonOptions));
            File.Move(tmp, path, true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ConfigService] 写入 {path} 失败: {ex.Message}");
        }
    }
}
