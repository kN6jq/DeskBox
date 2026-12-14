using DeskBox.Models;
using DeskBox.ViewModels;
using DeskBox.Views;

namespace DeskBox.Services;

/// <summary>小窗展示宿主：隔离 ViewModel 与具体 WPF 窗口（便于测试）。</summary>
public interface IWidgetHost
{
    void Show(WidgetLayout layout);

    void ShowAll();

    void HideAll();

    void Remove(WidgetLayout layout);

    void RefreshTitle(WidgetLayout layout);
}

/// <summary>
/// 小窗窗口的生命周期管理：打开/隐藏/删除/主题刷新，保证窗口与 VM 正确释放。
/// </summary>
public sealed class WidgetWindowManager : IWidgetHost, IDisposable
{
    private readonly Dictionary<string, WidgetPanelWindow> _windows = new(StringComparer.OrdinalIgnoreCase);

    private readonly IConfigService _config;
    private readonly IWidgetStoreService _store;
    private readonly IShellService _shell;
    private readonly IShellIconService _icons;
    private readonly IFileOperationService _fileOps;
    private readonly IRecycleBinService _recycleBin;
    private readonly IRecentFilesService _recentFiles;
    private readonly IDialogService _dialogs;

    private bool _disposed;

    public WidgetWindowManager(
        IConfigService config,
        IWidgetStoreService store,
        IShellService shell,
        IShellIconService icons,
        IFileOperationService fileOps,
        IRecycleBinService recycleBin,
        IRecentFilesService recentFiles,
        IDialogService dialogs)
    {
        _config = config;
        _store = store;
        _shell = shell;
        _icons = icons;
        _fileOps = fileOps;
        _recycleBin = recycleBin;
        _recentFiles = recentFiles;
        _dialogs = dialogs;
    }

    public void OpenSavedWidgets()
    {
        foreach (var layout in _store.Widgets.ToList())
        {
            Show(layout);
        }
    }

    public void Show(WidgetLayout layout)
    {
        if (_disposed) return;

        if (_windows.TryGetValue(layout.Id, out var existing))
        {
            if (existing.WindowState == System.Windows.WindowState.Minimized)
            {
                existing.WindowState = System.Windows.WindowState.Normal;
            }

            existing.Show();
            existing.Activate();
            return;
        }

        var viewModel = new WidgetPanelViewModel(
            layout, _config, _store, _shell, _icons, _fileOps, _recycleBin, _recentFiles, _dialogs);

        var window = new WidgetPanelWindow(viewModel);
        window.Closed += (_, _) => _windows.Remove(layout.Id);

        _windows[layout.Id] = window;
        window.Show();
    }

    public void Hide(WidgetLayout layout)
    {
        if (_windows.TryGetValue(layout.Id, out var window))
        {
            window.Hide();
        }
    }

    public void ShowAll()
    {
        foreach (var layout in _store.Widgets.ToList())
        {
            Show(layout);
        }
    }

    public void HideAll()
    {
        foreach (var window in _windows.Values)
        {
            window.Hide();
        }
    }

    public void Remove(WidgetLayout layout)
    {
        if (_windows.TryGetValue(layout.Id, out var window))
        {
            _windows.Remove(layout.Id);
            window.ForceClose();
        }

        _store.Remove(layout);
    }

    public void RefreshTitle(WidgetLayout layout)
    {
        if (_windows.TryGetValue(layout.Id, out var window))
        {
            window.RefreshTitle();
        }
    }

    /// <summary>设置变更后刷新所有已打开小窗的透明度等外观。</summary>
    public void ApplyAppearance()
    {
        foreach (var window in _windows.Values)
        {
            window.ApplyAppearance();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        foreach (var window in _windows.Values.ToList())
        {
            window.ForceClose();
        }

        _windows.Clear();
    }
}
