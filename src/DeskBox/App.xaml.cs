using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;
using DeskBox.Views;
using Hardcodet.Wpf.TaskbarNotification;

namespace DeskBox;

/// <summary>
/// 应用入口：单实例、托盘、服务装配、主题切换。
/// </summary>
public partial class App : Application
{
    private const string MutexName = @"Local\DeskBox.SingleInstance";
    private const string ActivateEventName = @"Local\DeskBox.Activate";

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private Thread? _listenerThread;
    private volatile bool _listening;
    private TaskbarIcon? _trayIcon;
    private bool _isExiting;

    private IConfigService? _config;
    private IThemeService? _theme;
    private WidgetWindowManager? _widgetManager;

    public bool IsExiting => _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        HookGlobalExceptionHandlers();

        if (!TryAcquireSingleInstance())
        {
            Shutdown();
            return;
        }

        // ---------- 服务装配（构造注入，无容器依赖） ----------
        var config = new ConfigService();
        var recycleBin = new RecycleBinService();
        var fileOps = new FileOperationService(recycleBin);
        var locations = new DesktopLocations();
        var manifests = new ManifestService(config);
        var organizer = new DesktopOrganizerService(config, locations, fileOps, manifests);
        var shell = new ShellService();
        var icons = new ShellIconService();
        var recentFiles = new RecentFilesService();
        var autostart = new AutostartService();
        var theme = new ThemeService();
        var store = new WidgetStoreService(config);
        var dialogs = new DialogService();

        _config = config;
        _theme = theme;

        config.SettingsChanged += OnSettingsChanged;
        theme.Apply(config.Settings.Theme);

        Logger.Info("App", $"DeskBox 启动，版本 {typeof(App).Assembly.GetName().Version}");

        store.Load();

        // 删掉的窗格会保留目录；启动时把没人用且为空的空壳目录收掉
        var cleaned = store.CleanupEmptyDirectories();
        if (cleaned > 0)
        {
            Logger.Info("Widget", $"已清理 {cleaned} 个不再使用的空目录");
        }

        var widgetManager = new WidgetWindowManager(
            config, store, shell, icons, fileOps, recycleBin, recentFiles, dialogs);
        _widgetManager = widgetManager;

        var mainViewModel = new MainViewModel(
            organizer, manifests, config, shell, store, widgetManager, dialogs, autostart, ExitApplication);

        var mainWindow = new MainWindow { DataContext = mainViewModel };
        MainWindow = mainWindow;

        CreateTrayIcon(mainViewModel);

        widgetManager.OpenSavedWidgets();

        // 启动时不弹主界面：只留托盘图标与已保存的窗格，主界面从托盘按需打开
    }

    // ---------------------------------------------------------------- 异常兜底

    private DateTime _lastUiError = DateTime.MinValue;

    /// <summary>全局异常兜底：任何未处理异常都写日志，UI 线程异常弹提示而不是静默退出。</summary>
    private void HookGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                Logger.Error("AppDomain", exception);
            }
            else
            {
                Logger.Error("AppDomain", args.ExceptionObject?.ToString() ?? "未知异常");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Logger.Error("Task", args.Exception);
            args.SetObserved();
        };
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Logger.Error("UI", e.Exception);
        e.Handled = true;

        // 5 秒内连续报错说明状态可能已损坏：提示后退出，避免无限弹窗
        var repeated = (DateTime.Now - _lastUiError).TotalSeconds < 5;
        _lastUiError = DateTime.Now;

        try
        {
            if (repeated)
            {
                MessageBox.Show(
                    $"DeskBox 连续发生错误，即将退出。\n日志目录：{Logger.Folder}",
                    "DeskBox", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            MessageBox.Show(
                $"DeskBox 发生错误，程序会继续运行。\n日志目录：{Logger.Folder}\n\n{e.Exception.Message}",
                "DeskBox", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch
        {
            // 提示失败时仅保留日志
        }
    }

    // ---------------------------------------------------------------- 单实例

    private bool TryAcquireSingleInstance()
    {
        try
        {
            _mutex = new Mutex(true, MutexName, out var createdNew);

            if (!createdNew)
            {
                // 已有实例：唤醒它并退出
                try
                {
                    if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var existing))
                    {
                        existing.Set();
                        existing.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[App] 唤醒已有实例失败: {ex.Message}");
                }

                return false;
            }

            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _listening = true;
            _listenerThread = new Thread(ListenForActivation)
            {
                IsBackground = true,
                Name = "DeskBox.ActivateListener"
            };
            _listenerThread.Start();
            return true;
        }
        catch (Exception ex)
        {
            // 单实例机制失败不应阻止应用启动
            Debug.WriteLine($"[App] 单实例初始化失败: {ex.Message}");
            return true;
        }
    }

    private void ListenForActivation()
    {
        while (_listening && _activateEvent is not null)
        {
            try
            {
                if (!_activateEvent.WaitOne(1000)) continue;
                if (!_listening) break;

                Dispatcher.BeginInvoke(new Action(ShowMainWindow));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[App] 激活监听失败: {ex.Message}");
                break;
            }
        }
    }

    // ---------------------------------------------------------------- 托盘

    private void CreateTrayIcon(MainViewModel mainViewModel)
    {
        var menu = new ContextMenu();

        void Add(string header, ICommand? command, bool enabled = true)
        {
            menu.Items.Add(new MenuItem { Header = header, Command = command, IsEnabled = enabled });
        }

        Add("打开管理窗口", new RelayCommand(ShowMainWindow));
        menu.Items.Add(new Separator());
        Add("整理桌面…", mainViewModel.OrganizeCommand);
        Add("还原整理", mainViewModel.RestoreLastCommand);
        Add("打开整理历史", mainViewModel.OpenHistoryCommand);
        menu.Items.Add(new Separator());
        Add("设置…", mainViewModel.OpenSettingsCommand);
        Add("退出 DeskBox", mainViewModel.ExitCommand);

        _trayIcon = new TaskbarIcon
        {
            IconSource = CreateTrayIconSource(),
            ToolTipText = "DeskBox 桌面整理",
            ContextMenu = menu
        };

        _trayIcon.TrayMouseDoubleClick += (_, _) => ShowMainWindow();
    }

    /// <summary>运行时绘制托盘图标（避免额外资源依赖）。</summary>
    private static ImageSource CreateTrayIconSource()
    {
        var visual = new DrawingVisual();

        using (var context = visual.RenderOpen())
        {
            var background = new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0xFF));
            background.Freeze();
            context.DrawRoundedRectangle(background, null, new Rect(0, 0, 32, 32), 8, 8);

            var white = Brushes.White;
            context.DrawRectangle(white, null, new Rect(8, 9, 16, 3));
            context.DrawRectangle(white, null, new Rect(8, 15, 11, 3));
            context.DrawRectangle(white, null, new Rect(8, 21, 16, 3));
        }

        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    // ---------------------------------------------------------------- 窗口/设置

    public void ShowMainWindow()
    {
        if (MainWindow is null) return;

        MainWindow.Show();
        if (MainWindow.WindowState == WindowState.Minimized)
        {
            MainWindow.WindowState = WindowState.Normal;
        }

        MainWindow.Activate();
        MainWindow.Topmost = true;
        MainWindow.Topmost = false;
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        if (_config is null) return;

        _theme?.Apply(_config.Settings.Theme);
        _widgetManager?.ApplyAppearance();
    }

    public void ExitApplication()
    {
        if (_isExiting) return;
        _isExiting = true;

        _trayIcon?.Dispose();
        _trayIcon = null;

        _widgetManager?.Dispose();
        _widgetManager = null;

        if (_config is not null) _config.SettingsChanged -= OnSettingsChanged;

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listening = false;
        _activateEvent?.Set();
        _activateEvent?.Dispose();
        _activateEvent = null;

        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // 非当前线程持有，忽略
        }
        finally
        {
            _mutex?.Dispose();
            _mutex = null;
        }

        base.OnExit(e);
    }
}
