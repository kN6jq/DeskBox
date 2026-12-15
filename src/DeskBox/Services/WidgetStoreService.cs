using System.Collections.ObjectModel;
using System.Diagnostics;
using DeskBox.Models;

namespace DeskBox.Services;

/// <summary>小窗数据仓储：创建/删除/持久化每个面板的布局。</summary>
public interface IWidgetStoreService
{
    ObservableCollection<WidgetLayout> Widgets { get; }

    void Load();

    WidgetLayout Create(string? title = null, string? directory = null);

    void Remove(WidgetLayout layout);

    void Save();

    /// <summary>确保绑定目录存在（不存在则创建）。</summary>
    void EnsureDirectory(WidgetLayout layout);

    /// <summary>清理默认根目录下未被任何窗格使用且为空的残留目录，返回清理数量。</summary>
    int CleanupEmptyDirectories();
}

public sealed class WidgetStoreService : IWidgetStoreService
{
    private readonly IConfigService _config;
    private readonly string _defaultRoot;

    /// <param name="defaultRoot">默认窗格目录的父目录（测试注入临时目录，生产用「我的文档\DeskBox」）。</param>
    public WidgetStoreService(IConfigService config, string? defaultRoot = null)
    {
        _config = config;
        _defaultRoot = string.IsNullOrWhiteSpace(defaultRoot) ? GetDefaultPanelRoot() : defaultRoot!;
    }

    public ObservableCollection<WidgetLayout> Widgets { get; } = new();

    public void Load()
    {
        Widgets.Clear();

        foreach (var layout in _config.LoadWidgets())
        {
            if (layout is null || string.IsNullOrWhiteSpace(layout.Id)) continue;
            if (string.IsNullOrWhiteSpace(layout.Title)) layout.Title = "窗格";
            if (layout.Width < 200) layout.Width = 300;
            if (layout.Height < 120) layout.Height = 380;
            EnsureDirectory(layout);
            Widgets.Add(layout);
        }
    }

    public WidgetLayout Create(string? title = null, string? directory = null)
    {
        var index = Widgets.Count + 1;
        var layout = new WidgetLayout
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = string.IsNullOrWhiteSpace(title) ? $"窗格 {index}" : title!.Trim(),
            Directory = string.IsNullOrWhiteSpace(directory) ? GetDefaultPanelDirectory(index) : directory!.Trim(),
            Left = 120 + (index - 1) * 36,
            Top = 120 + (index - 1) * 36,
            Width = 300,
            Height = 380
        };

        EnsureDirectory(layout);
        Widgets.Add(layout);
        Save();
        return layout;
    }

    public void Remove(WidgetLayout layout)
    {
        if (Widgets.Remove(layout)) Save();
    }

    public void Save()
    {
        try
        {
            _config.SaveWidgets(Widgets);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WidgetStore] 保存失败: {ex.Message}");
        }
    }

    public void EnsureDirectory(WidgetLayout layout)
    {
        if (string.IsNullOrWhiteSpace(layout.Directory))
        {
            layout.Directory = GetDefaultPanelDirectory(Widgets.Count + 1);
        }

        try
        {
            Directory.CreateDirectory(layout.Directory);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WidgetStore] 创建目录失败 {layout.Directory}: {ex.Message}");
        }
    }

    /// <summary>
    /// 删除窗格时目录会被保留（避免误删文件）；这里在启动时把默认根目录下
    /// 已没有任何窗格使用、且内容为空的残留目录清理掉。有内容的目录一律不动。
    /// </summary>
    public int CleanupEmptyDirectories()
    {
        var root = _defaultRoot;
        if (!Directory.Exists(root)) return 0;

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layout in Widgets)
        {
            if (!string.IsNullOrWhiteSpace(layout.Directory))
            {
                used.Add(Normalize(layout.Directory));
            }
        }

        var removed = 0;

        foreach (var directory in Directory.GetDirectories(root))
        {
            if (used.Contains(Normalize(directory))) continue;

            try
            {
                if (Directory.EnumerateFileSystemEntries(directory).Any()) continue;
                Directory.Delete(directory);
                removed++;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WidgetStore] 清理空目录失败 {directory}: {ex.Message}");
            }
        }

        return removed;
    }

    private static string GetDefaultPanelRoot()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(documents, "DeskBox");
    }

    private string GetDefaultPanelDirectory(int index) =>
        Path.Combine(_defaultRoot, $"窗格{index}");

    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return path;
        }
    }
}
