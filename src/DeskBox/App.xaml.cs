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




public partial class App : Application
{
    private const string MutexName = @"Local\DeskBox.SingleInstance";
    private const string ActivateEventName = @"Local\DeskBox.Activate";
    private const string OrganizeEventName = @"Local\DeskBox.Command.Organize";
    private const string RestoreEventName = @"Local\DeskBox.Command.Restore";

    private enum StartupAction
    {
        Show,
        Organize,
        Restore
    }

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private EventWaitHandle? _organizeEvent;
    private EventWaitHandle? _restoreEvent;
    private Thread? _listenerThread;
    private volatile bool _listening;
    private TaskbarIcon? _trayIcon;
    private bool _isExiting;

    private IConfigService? _config;
    private IThemeService? _theme;
    private WidgetWindowManager? _widgetManager;
    private MainViewModel? _mainViewModel;
    private DesktopAutoOrganizeService? _autoOrganize;

    public bool IsExiting => _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        HookGlobalExceptionHandlers();

        var action = ParseStartupAction(e.Args);

        if (!TryAcquireSingleInstance(action))
        {
            Shutdown();
            return;
        }

        
        var config = new ConfigService();
        var recycleBin = new RecycleBinService();
        var fileOps = new FileOperationService(recycleBin);
        var locations = new DesktopLocations();
        var manifests = new ManifestService(config);
        var organizer = new DesktopOrganizerService(config, locations, fileOps, manifests);
        var shell = new ShellService();
        var icons = new ShellIconService();
        var autostart = new AutostartService();
        var theme = new ThemeService();
        var store = new WidgetStoreService(config);
        var dialogs = new DialogService();

        _config = config;
        _theme = theme;

        config.SettingsChanged += OnSettingsChanged;
        theme.Apply(config.Settings.Theme);

        Logger.Info("App", $"DeskBox 启动，版本 {typeof(App).Assembly.GetName().Version}，动作 {action}");

        
        new DesktopContextMenuService().Apply(config.Settings.DesktopContextMenu);

        store.Load();

        
        var cleaned = store.CleanupEmptyDirectories();
        if (cleaned > 0)
        {
            Logger.Info("Widget", $"已清理 {cleaned} 个不再使用的空目录");
        }

        var widgetManager = new WidgetWindowManager(
            config, store, shell, icons, fileOps, recycleBin, dialogs);
        _widgetManager = widgetManager;

        var mainViewModel = new MainViewModel(
            organizer, manifests, config, shell, store, widgetManager, dialogs, autostart, ExitApplication);
        _mainViewModel = mainViewModel;

        
        _autoOrganize = new DesktopAutoOrganizeService(config, locations, fileOps, category =>
        {
            Dispatcher.BeginInvoke(new Action(() => _mainViewModel?.HandleAutoOrganized(category)));
        });
        _autoOrganize.Apply(config.Settings.AutoOrganizeNewFiles);

        var mainWindow = new MainWindow { DataContext = mainViewModel };
        MainWindow = mainWindow;

        CreateTrayIcon(mainViewModel);

        widgetManager.OpenSavedWidgets();

        
        switch (action)
        {
            case StartupAction.Organize:
                Dispatcher.BeginInvoke(new Action(() => mainViewModel.OrganizeCommand.Execute(null)));
                break;
            case StartupAction.Restore:
                Dispatcher.BeginInvoke(new Action(() => mainViewModel.RestoreLastCommand.Execute(null)));
                break;
        }
    }

    private static StartupAction ParseStartupAction(string[] args)
    {
        foreach (var arg in args)
        {
            if (arg.Equals("--organize", StringComparison.OrdinalIgnoreCase)) return StartupAction.Organize;
            if (arg.Equals("--restore", StringComparison.OrdinalIgnoreCase)) return StartupAction.Restore;
        }

        return StartupAction.Show;
    }

    

    private DateTime _lastUiError = DateTime.MinValue;

    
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
            
        }
    }

    

    private bool TryAcquireSingleInstance(StartupAction action)
    {
        try
        {
            _mutex = new Mutex(true, MutexName, out var createdNew);

            if (!createdNew)
            {
                
                try
                {
                    var eventName = action switch
                    {
                        StartupAction.Organize => OrganizeEventName,
                        StartupAction.Restore => RestoreEventName,
                        _ => ActivateEventName
                    };

                    if (EventWaitHandle.TryOpenExisting(eventName, out var existing))
                    {
                        existing.Set();
                        existing.Dispose();
                    }
                }
                catch (Exception)
                {
                }

                return false;
            }

            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _organizeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, OrganizeEventName);
            _restoreEvent = new EventWaitHandle(false, EventResetMode.AutoReset, RestoreEventName);

            _listening = true;
            _listenerThread = new Thread(ListenForActivation)
            {
                IsBackground = true,
                Name = "DeskBox.ActivateListener"
            };
            _listenerThread.Start();
            return true;
        }
        catch (Exception)
        {
            
            return true;
        }
    }

    private void ListenForActivation()
    {
        var handles = new WaitHandle?[] { _activateEvent, _organizeEvent, _restoreEvent };

        while (_listening && _activateEvent is not null)
        {
            try
            {
                var signaled = WaitHandle.WaitAny(handles!, 1000);
                if (!_listening) break;

                switch (signaled)
                {
                    case 0:
                        Dispatcher.BeginInvoke(new Action(ShowMainWindow));
                        break;
                    case 1:
                        Dispatcher.BeginInvoke(new Action(() => _mainViewModel?.OrganizeCommand.Execute(null)));
                        break;
                    case 2:
                        Dispatcher.BeginInvoke(new Action(() => _mainViewModel?.RestoreLastCommand.Execute(null)));
                        break;
                }
            }
            catch (Exception)
            {
                break;
            }
        }
    }

    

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
        _autoOrganize?.Apply(_config.Settings.AutoOrganizeNewFiles);
    }

    public void ExitApplication()
    {
        if (_isExiting) return;
        _isExiting = true;

        _trayIcon?.Dispose();
        _trayIcon = null;

        _autoOrganize?.Dispose();
        _autoOrganize = null;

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
        _organizeEvent?.Dispose();
        _restoreEvent?.Dispose();
        _activateEvent = null;
        _organizeEvent = null;
        _restoreEvent = null;

        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            
        }
        finally
        {
            _mutex?.Dispose();
            _mutex = null;
        }

        base.OnExit(e);
    }
}
