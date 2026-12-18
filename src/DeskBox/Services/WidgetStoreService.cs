using System.Collections.ObjectModel;
using DeskBox.Models;

namespace DeskBox.Services;


public interface IWidgetStoreService
{
    ObservableCollection<WidgetLayout> Widgets { get; }

    void Load();

    
    WidgetLayout Create(string? title = null, string? directory = null, string? category = null,
        WidgetKind kind = WidgetKind.Category);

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
            if (layout.Kind == WidgetKind.FolderMap)
            {
                layout.Title = string.IsNullOrWhiteSpace(layout.Title) ? "文件夹映射" : layout.Title;
                layout.Directory = layout.Directory?.Trim() ?? string.Empty;
            }
            else if (string.IsNullOrWhiteSpace(layout.Directory))
            {
                layout.Directory = layout.Kind is WidgetKind.Files or WidgetKind.Folders
                    ? DesktopGridLayout.GetRoot(_config.Settings)
                    : GetDefaultPanelDirectory(Widgets.Count + 1);
            }
            if (layout.Width < 200) layout.Width = 360;
            if (layout.Height < 120) layout.Height = 320;
            EnsureDirectory(layout);
            Widgets.Add(layout);
        }
    }

    public WidgetLayout Create(string? title = null, string? directory = null, string? category = null,
        WidgetKind kind = WidgetKind.Category)
    {
        var index = Widgets.Count + 1;
        var defaultTitle = kind switch
        {
            WidgetKind.Files => "我的文件",
            WidgetKind.Folders => "我的文件夹",
            WidgetKind.FolderMap => "文件夹映射",
            _ => $"格子 {index}"
        };

        var layout = new WidgetLayout
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = string.IsNullOrWhiteSpace(title) ? defaultTitle : title!.Trim(),
            Kind = kind,
            Category = category?.Trim() ?? string.Empty,
            Directory = string.IsNullOrWhiteSpace(directory)
                ? kind is WidgetKind.Files or WidgetKind.Folders
                    ? DesktopGridLayout.GetRoot(_config.Settings)
                    : GetDefaultPanelDirectory(index)
                : directory!.Trim(),
            Left = 120 + (index - 1) * 36,
            Top = 120 + (index - 1) * 36,
            Width = 360,
            Height = 320,
            ViewMode = _config.Settings.DefaultWidgetView,
            IsPinned = _config.Settings.DefaultPinWidgets,
            IsLocked = _config.Settings.DefaultLockWidgets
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
        if (layout.IsReadOnly) return;

        if (string.IsNullOrWhiteSpace(layout.Directory))
        {
            layout.Directory = layout.Kind is WidgetKind.Files or WidgetKind.Folders
                ? DesktopGridLayout.GetRoot(_config.Settings)
                : GetDefaultPanelDirectory(Widgets.Count + 1);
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
            if (layout.IsReadOnly || string.IsNullOrWhiteSpace(layout.Directory)) continue;

            if (IsUnder(layout.Directory, root))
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

    private static bool IsUnder(string path, string root)
    {
        try
        {
            var p = Normalize(path);
            var r = Normalize(root);
            return p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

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
