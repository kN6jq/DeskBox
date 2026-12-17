using System.Collections.ObjectModel;
using DeskBox.Models;

namespace DeskBox.Services;


public interface IWidgetStoreService
{
    ObservableCollection<WidgetLayout> Widgets { get; }

    void Load();

    
    WidgetLayout Create(string? title = null, string? directory = null, string? category = null);

    void Remove(WidgetLayout layout);

    void Save();

    
    void EnsureDirectory(WidgetLayout layout);

    
    int CleanupEmptyDirectories();
}

public sealed class WidgetStoreService : IWidgetStoreService
{
    private readonly IConfigService _config;
    private readonly string _defaultRoot;

    
    public WidgetStoreService(IConfigService config, string? defaultRoot = null)
    {
        _config = config;
        _defaultRoot = string.IsNullOrWhiteSpace(defaultRoot) ? DesktopGridLayout.GetDefaultRoot() : defaultRoot!;
    }

    public ObservableCollection<WidgetLayout> Widgets { get; } = new();

    public void Load()
    {
        Widgets.Clear();

        foreach (var layout in _config.LoadWidgets())
        {
            if (layout is null || string.IsNullOrWhiteSpace(layout.Id)) continue;
            if (string.IsNullOrWhiteSpace(layout.Title)) layout.Title = "格子";
            if (layout.Width < 200) layout.Width = 360;
            if (layout.Height < 120) layout.Height = 320;
            EnsureDirectory(layout);
            Widgets.Add(layout);
        }
    }

    public WidgetLayout Create(string? title = null, string? directory = null, string? category = null)
    {
        var index = Widgets.Count + 1;
        var layout = new WidgetLayout
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = string.IsNullOrWhiteSpace(title) ? $"格子 {index}" : title!.Trim(),
            Category = category?.Trim() ?? string.Empty,
            Directory = string.IsNullOrWhiteSpace(directory) ? GetDefaultPanelDirectory(index) : directory!.Trim(),
            Left = 120 + (index - 1) * 36,
            Top = 120 + (index - 1) * 36,
            Width = 360,
            Height = 320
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
        catch (Exception)
        {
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
        catch (Exception)
        {
        }
    }

    
    
    
    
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
            catch (Exception)
            {
            }
        }

        return removed;
    }

    private string GetDefaultPanelDirectory(int index) =>
        Path.Combine(_defaultRoot, $"格子{index}");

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
