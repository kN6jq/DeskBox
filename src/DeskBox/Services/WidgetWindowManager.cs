using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using DeskBox.Models;
using DeskBox.ViewModels;
using DeskBox.Views;
using Microsoft.Win32;

namespace DeskBox.Services;

/// <summary>小窗展示宿主：隔离 ViewModel 与具体 WPF 窗口（便于测试）。</summary>
public interface IWidgetHost
{
    void Show(WidgetLayout layout);

    void ShowAll();

    void HideAll();

    void Remove(WidgetLayout layout, bool deleteDirectory);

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
    private readonly DispatcherTimer _reclampTimer;
    private readonly DispatcherTimer _desktopLayerTimer;

    private bool _disposed;

    /// <summary>当前前台是否为桌面（点任务栏「显示桌面」后为真）。</summary>
    private bool _desktopActive;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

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

        // 显示设置变化会连续触发多次，延迟合并成一次重新适配
        _reclampTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(600)
        };

        _reclampTimer.Tick += (_, _) =>
        {
            _reclampTimer.Stop();
            ReclampAll();
        };

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        // 点任务栏「显示桌面」后系统会隐藏普通窗口，窗格需要跟着桌面保持可见
        _desktopLayerTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };

        _desktopLayerTimer.Tick += (_, _) => SyncDesktopLayer();
        _desktopLayerTimer.Start();
    }

    /// <summary>
    /// 前台是桌面（WorkerW/Progman）时把窗格临时置顶：系统「显示桌面」只会保留置顶窗口；
    /// 切回普通程序后取消置顶，保持平时不压住其它窗口的行为。
    /// </summary>
    private void SyncDesktopLayer()
    {
        if (_disposed || _windows.Count == 0) return;

        var active = IsDesktopForeground();
        if (active == _desktopActive) return;

        _desktopActive = active;

        foreach (var window in _windows.Values.ToList())
        {
            try
            {
                window.SetDesktopTopmost(active);
            }
            catch (Exception ex)
            {
                Logger.Error("Widget", ex);
            }
        }
    }

    private static bool IsDesktopForeground()
    {
        var handle = GetForegroundWindow();
        if (handle == IntPtr.Zero) return false;

        var buffer = new StringBuilder(64);
        if (GetClassName(handle, buffer, buffer.Capacity) == 0) return false;

        var className = buffer.ToString();
        return className is "WorkerW" or "Progman";
    }

    /// <summary>分辨率/缩放/显示器拔插后，把所有窗格收回当前可见区域。</summary>
    public void ReclampAll()
    {
        foreach (var window in _windows.Values.ToList())
        {
            try
            {
                window.ReclampToScreen();
            }
            catch (Exception ex)
            {
                Logger.Error("Widget", ex);
            }
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        dispatcher?.BeginInvoke(new Action(() => _reclampTimer.Start()));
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

        // 当前正停留在桌面视图时，新开的窗格也要保持可见
        if (_desktopActive) window.SetDesktopTopmost(true);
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

    public void Remove(WidgetLayout layout, bool deleteDirectory)
    {
        if (_windows.TryGetValue(layout.Id, out var window))
        {
            _windows.Remove(layout.Id);
            window.ForceClose();
        }

        _store.Remove(layout);

        if (deleteDirectory) DeleteDirectory(layout);
    }

    /// <summary>删除窗格时按用户选择把绑定目录移入回收站（不永久删除）。</summary>
    private void DeleteDirectory(WidgetLayout layout)
    {
        var directory = layout.Directory;
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;

        try
        {
            _recycleBin.DeleteDirectory(directory);
        }
        catch (Exception ex)
        {
            Logger.Error("Widget", ex);
            _dialogs.ShowMessage("删除目录失败",
                $"无法把目录移入回收站：\n{directory}\n\n{ex.Message}");
        }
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

        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _reclampTimer.Stop();
        _desktopLayerTimer.Stop();

        foreach (var window in _windows.Values.ToList())
        {
            window.ForceClose();
        }

        _windows.Clear();
    }
}
