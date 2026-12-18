using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using DeskBox.Models;
using DeskBox.ViewModels;
using DeskBox.Views;
using Microsoft.Win32;

namespace DeskBox.Services;


public enum DesktopLayerTarget
{
    
    DesktopBand,

    
    DesktopTopmost,

    
    Widget
}


public static class DesktopLayerRules
{
    public static DesktopLayerTarget Classify(
        string? foregroundClassName, bool isOwnWidgetWindow, bool hasVisibleAppWindows)
    {
        if (isOwnWidgetWindow) return DesktopLayerTarget.Widget;

        if (foregroundClassName is "WorkerW" or "Progman")
        {
            
            
            return hasVisibleAppWindows ? DesktopLayerTarget.DesktopBand : DesktopLayerTarget.DesktopTopmost;
        }

        return DesktopLayerTarget.DesktopBand;
    }
}


public interface IWidgetHost
{
    void Show(WidgetLayout layout);

    void ShowAll();

    void HideAll();

    void Remove(WidgetLayout layout, bool deleteDirectory);

    void RefreshTitle(WidgetLayout layout);

    void RefreshAll();
}




public sealed class WidgetWindowManager : IWidgetHost, IDisposable
{
    private readonly Dictionary<string, WidgetPanelWindow> _windows = new(StringComparer.OrdinalIgnoreCase);

    private readonly IConfigService _config;
    private readonly IWidgetStoreService _store;
    private readonly IShellService _shell;
    private readonly IShellIconService _icons;
    private readonly IFileOperationService _fileOps;
    private readonly IRecycleBinService _recycleBin;
    private readonly IDialogService _dialogs;
    private readonly DispatcherTimer _reclampTimer;
    private readonly DispatcherTimer _desktopLayerTimer;

    private bool _disposed;

    
    private DesktopLayerTarget? _lastLayer;

    
    private IntPtr _lastForeground;

    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int DwmwaCloaked = 14;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    
    private static readonly HashSet<string> ShellWindowClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow", "ApplicationManager_DesktopShellWindow",
        "ForegroundStaging", "MultitaskingViewFrame", "TaskListThumbnailWnd",
        "tooltips_class32", "#32768", "DV2ControlHost", "SysShadow"
    };

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    public WidgetWindowManager(
        IConfigService config,
        IWidgetStoreService store,
        IShellService shell,
        IShellIconService icons,
        IFileOperationService fileOps,
        IRecycleBinService recycleBin,
        IDialogService dialogs)
    {
        _config = config;
        _store = store;
        _shell = shell;
        _icons = icons;
        _fileOps = fileOps;
        _recycleBin = recycleBin;
        _dialogs = dialogs;

        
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

        
        
        _desktopLayerTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };

        _desktopLayerTimer.Tick += (_, _) => SyncDesktopLayer();
        _desktopLayerTimer.Start();
    }

    
    
    
    
    
    
    
    private void SyncDesktopLayer()
    {
        if (_disposed || _windows.Count == 0) return;

        var foreground = GetForegroundWindow();
        if (foreground == _lastForeground) return;
        _lastForeground = foreground;

        var layer = ClassifyForeground(foreground);
        _lastLayer = layer;

        if (layer == DesktopLayerTarget.Widget) return;

        if (layer == DesktopLayerTarget.DesktopTopmost)
        {
            foreach (var window in _windows.Values.ToList())
            {
                try
                {
                    window.PlaceOnDesktopTop();
                }
                catch (Exception ex)
                {
                    Logger.Error("Widget", ex);
                }
            }

            return;
        }

        
        var anchor = FindLowestApplicationWindow();

        foreach (var window in _windows.Values.ToList())
        {
            try
            {
                window.PlaceBehindWindow(anchor);
            }
            catch (Exception ex)
            {
                Logger.Error("Widget", ex);
            }
        }
    }

    private DesktopLayerTarget ClassifyForeground(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return DesktopLayerTarget.DesktopBand;

        foreach (var window in _windows.Values)
        {
            if (window.Handle == handle) return DesktopLayerTarget.Widget;
        }

        var className = GetWindowClassName(handle);
        var isDesktop = className is "WorkerW" or "Progman";
        var hasVisibleApps = isDesktop && FindLowestApplicationWindow() != IntPtr.Zero;

        return DesktopLayerRules.Classify(className, isOwnWidgetWindow: false, hasVisibleApps);
    }

    
    
    
    
    private IntPtr FindLowestApplicationWindow()
    {
        var lowest = IntPtr.Zero;

        
        EnumWindows((hwnd, _) =>
        {
            if (IsApplicationWindow(hwnd)) lowest = hwnd;
            return true;
        }, IntPtr.Zero);

        return lowest;
    }

    private bool IsApplicationWindow(IntPtr hwnd)
    {
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
        if (IsCloaked(hwnd)) return false;
        if (IsOwnWindow(hwnd)) return false;
        if (GetWindowTextLength(hwnd) == 0) return false;

        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        if ((exStyle & WsExToolWindow) != 0) return false;

        var className = GetWindowClassName(hwnd);
        return className is not null && !ShellWindowClasses.Contains(className);
    }

    private bool IsOwnWindow(IntPtr hwnd)
    {
        foreach (var window in _windows.Values)
        {
            if (window.Handle == hwnd) return true;
        }

        return false;
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        try
        {
            return DwmGetWindowAttribute(hwnd, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
        }
        catch
        {
            return false;
        }
    }

    private static string? GetWindowClassName(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return null;

        var buffer = new StringBuilder(64);
        return GetClassName(handle, buffer, buffer.Capacity) == 0 ? null : buffer.ToString();
    }

    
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
        var layouts = _store.Widgets.ToList();
        foreach (var layout in layouts)
        {
            
            ShowCore(layout, activate: false);
        }

        if (layouts.Count == 0) return;

        
        var anchor = FindLowestApplicationWindow();
        foreach (var layout in layouts)
        {
            if (_windows.TryGetValue(layout.Id, out var window))
            {
                window.PlaceBehindWindow(anchor);
            }
        }
    }

    public void Show(WidgetLayout layout) => ShowCore(layout, activate: true);

    private void ShowCore(WidgetLayout layout, bool activate)
    {
        if (_disposed) return;

        if (_windows.TryGetValue(layout.Id, out var existing))
        {
            if (existing.WindowState == System.Windows.WindowState.Minimized)
            {
                existing.WindowState = System.Windows.WindowState.Normal;
            }

            existing.Show();
            if (activate) existing.Activate();
            return;
        }

        var viewModel = new WidgetPanelViewModel(
            layout, _config, _store, _shell, _icons, _fileOps, _recycleBin, _dialogs, this);

        var window = new WidgetPanelWindow(viewModel) { ShowActivated = activate };
        window.Closed += (_, _) => _windows.Remove(layout.Id);

        _windows[layout.Id] = window;
        window.HandleCreated += window => OnWidgetHandleCreated(layout.Id, window);
        window.Show();

        if (window.Handle != IntPtr.Zero) PlaceNewWidget(layout.Id, window);

        
        
        if (_lastLayer == DesktopLayerTarget.DesktopTopmost)
        {
            window.PlaceOnDesktopTop();
        }
        else
        {
            window.PlaceBehindWindow(FindLowestApplicationWindow());
        }
    }

    private void OnWidgetHandleCreated(string layoutId, WidgetPanelWindow window)
    {
        if (!_windows.TryGetValue(layoutId, out var registered) || !ReferenceEquals(registered, window)) return;

        window.DetachHandleCreated();
        PlaceNewWidget(layoutId, window);
    }

    private void PlaceNewWidget(string layoutId, WidgetPanelWindow window)
    {
        if (!_windows.TryGetValue(layoutId, out var registered) || !ReferenceEquals(registered, window)) return;

        if (_lastLayer == DesktopLayerTarget.DesktopTopmost)
        {
            window.PlaceOnDesktopTop();
        }
        else
        {
            window.PlaceBehindWindow(FindLowestApplicationWindow());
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

    public void RefreshAll()
    {
        foreach (var window in _windows.Values.ToList())
        {
            try
            {
                window.RefreshContent();
            }
            catch (Exception ex)
            {
                Logger.Error("Widget", ex);
            }
        }
    }

    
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
