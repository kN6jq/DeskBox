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
}

public sealed class WidgetStoreService : IWidgetStoreService
{
    private readonly IConfigService _config;

    public WidgetStoreService(IConfigService config) => _config = config;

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

    private static string GetDefaultPanelDirectory(int index)
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(documents, "DeskBox", $"窗格{index}");
    }
}
