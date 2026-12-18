using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;
using Microsoft.Win32;

namespace DeskBox.Views;





public partial class WidgetPanelWindow : Window
{
    private const double CollapsedHeight = 50;
    private const double MinExpandedHeight = 140;

    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNotTopmost = new(-2);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExAppWindow = 0x00040000;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private readonly WidgetPanelViewModel _viewModel;
    private double _expandedHeight;
    private double _expandedWidth;
    private bool _forceClose;
    private bool _potentialDrag;
    private bool _autoExpanded;
    private bool _menuOpen;
    private Point _dragStart;
    private DispatcherTimer? _restoreTimer;
    private int _restoreAttempts;

    public event Action<WidgetPanelWindow>? HandleCreated;

    public void DetachHandleCreated() => HandleCreated = null;

    public WidgetPanelWindow(WidgetPanelViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;

        ApplyLayout();

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.HideRequested += OnHideRequested;
        _viewModel.FolderMapRequested += OnFolderMapRequested;
        _viewModel.FolderMapDirectoryRequested += OnFolderMapDirectoryRequested;

        LocationChanged += OnLayoutChanged;
        SizeChanged += OnLayoutChanged;
        MouseEnter += OnMouseEnter;
        MouseLeave += OnMouseLeave;
        DragLeave += OnDragLeave;
        Closing += OnClosing;
        Closed += OnClosed;

        
        DpiChanged += (_, _) => ReclampToScreen();
        StateChanged += OnWindowStateChanged;
    }

    
    
    
    
    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (_forceClose || WindowState != WindowState.Minimized) return;

        
        Dispatcher.BeginInvoke(new Action(TryRestoreFromMinimize), DispatcherPriority.Background);

        
        
        _restoreAttempts = 0;
        _restoreTimer ??= CreateRestoreTimer();
        _restoreTimer.Stop();
        _restoreTimer.Start();
    }

    private DispatcherTimer CreateRestoreTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };

        timer.Tick += (_, _) =>
        {
            _restoreAttempts++;
            if (_forceClose || WindowState != WindowState.Minimized || _restoreAttempts >= 6)
            {
                timer.Stop();
                return;
            }

            TryRestoreFromMinimize();
        };

        return timer;
    }

    private void TryRestoreFromMinimize()
    {
        if (_forceClose || WindowState != WindowState.Minimized) return;

        WindowState = WindowState.Normal;

        
        ApplyCollapsedState();
    }

    
    private void ApplyLayout()
    {
        
        _expandedWidth = Math.Max(MinWidth, _viewModel.LayoutWidth);
        _expandedHeight = Math.Max(MinExpandedHeight, _viewModel.LayoutHeight);

        
        var (left, top, right, bottom) = VirtualBounds();
        _expandedWidth = Clamp(_expandedWidth, MinWidth, Math.Max(MinWidth, right - left - 24));
        _expandedHeight = Clamp(_expandedHeight, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - top - 24));

        Width = _expandedWidth;
        Height = _viewModel.IsCollapsed ? CollapsedHeight : _expandedHeight;

        Left = _viewModel.LayoutLeft;
        Top = _viewModel.LayoutTop;

        ClampInScreen();

        ApplyAppearance();
    }

    
    
    
    
    public void ReclampToScreen()
    {
        var (left, top, right, bottom) = VirtualBounds();

        _expandedWidth = Clamp(_expandedWidth, MinWidth, Math.Max(MinWidth, right - left - 24));
        _expandedHeight = Clamp(_expandedHeight, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - top - 24));

        Width = _expandedWidth;
        Height = _viewModel.IsCollapsed ? CollapsedHeight : _expandedHeight;

        ClampInScreen();
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
        _viewModel.PersistLayout();
    }

    
    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyToolWindowStyle();
        HandleCreated?.Invoke(this);
    }

    
    
    
    
    private void ApplyToolWindowStyle()
    {
        var handle = Handle;
        if (handle == IntPtr.Zero) return;

        var exStyle = GetWindowLong(handle, GwlExStyle);
        var updated = (exStyle | WsExToolWindow) & ~WsExAppWindow;
        if (updated != exStyle)
        {
            SetWindowLong(handle, GwlExStyle, updated);
        }
    }

    
    
    
    public void PlaceOnDesktopTop()
    {
        if (_forceClose) return;

        
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
            ApplyCollapsedState();
        }

        var handle = Handle;
        if (handle == IntPtr.Zero) return;

        SetWindowPos(handle, HwndTopmost, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    
    
    
    
    
    public void PlaceBehindWindow(IntPtr frontWindow)
    {
        var handle = Handle;
        if (handle == IntPtr.Zero) return;

        
        SetWindowPos(handle, HwndNotTopmost, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoActivate);

        
        SetWindowPos(handle, frontWindow, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    private void ClampInScreen()
    {
        var (left, top, right, bottom) = VirtualBounds();
        Left = Clamp(Left, left, right - Width);
        Top = Clamp(Top, top, bottom - Height);
    }

    private static (double Left, double Top, double Right, double Bottom) VirtualBounds()
    {
        var left = SystemParameters.VirtualScreenLeft;
        var top = SystemParameters.VirtualScreenTop;
        return (left, top, left + SystemParameters.VirtualScreenWidth, top + SystemParameters.VirtualScreenHeight);
    }

    public void ApplyAppearance()
    {
        Opacity = _viewModel.PanelOpacity;
        _viewModel.RefreshAppearance();
    }

    public void RefreshTitle() => _viewModel.RefreshTitle();

    public void ForceClose()
    {
        _forceClose = true;

        
        _viewModel.UpdateLayout(Left, Top, _expandedWidth,
            _viewModel.IsCollapsed ? _expandedHeight : Height);
        _viewModel.PersistLayout();

        Close();
    }

    private static double Clamp(double value, double min, double max) =>
        max <= min ? min : Math.Max(min, Math.Min(value, max));

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WidgetPanelViewModel.IsCollapsed))
        {
            ApplyCollapsedState();
        }
        else if (e.PropertyName == nameof(WidgetPanelViewModel.IsLocked))
        {
            var brush = (Brush)FindResource("AppAccentBrush");
            RootBorder.BorderBrush = _viewModel.IsLocked ? brush : (Brush)FindResource("AppBorderBrush");
        }
        else if (e.PropertyName == nameof(WidgetPanelViewModel.IsPinned) && _viewModel.IsPinned)
        {
            _autoExpanded = false;
        }
    }

    public bool IsLocked => _viewModel.IsLocked;

    public void RefreshContent()
    {
        _viewModel.LoadItems();
        _viewModel.RefreshAppearance();
    }

    private void OnHideRequested(object? sender, EventArgs e)
    {
        _viewModel.PersistLayout();
        Hide();
    }

    private void OnFolderMapRequested(object? sender, string path)
    {
        var vm = new NewWidgetViewModel(
            Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            path)
        {
            Kind = WidgetKind.FolderMap
        };

        if (new DialogService().ShowNewWidget(vm) == true)
        {
            _viewModel.MapFolder(path);
        }
    }

    private void OnFolderMapDirectoryRequested(object? sender, EventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "重新选择映射目录",
            Multiselect = false
        };

        if (dialog.ShowDialog() == true)
        {
            _viewModel.UpdateMappedDirectory(dialog.FolderName);
        }
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        if (_forceClose || WindowState == WindowState.Minimized) return;

        
        
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    
    private void OnMouseEnter(object sender, MouseEventArgs e)
    {
        if (!_viewModel.IsCollapsed || _viewModel.IsPinned || !_viewModel.AutoExpandOnHover) return;

        _autoExpanded = true;
        _viewModel.SetCollapsed(false, persist: false);
    }

    
    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (!_autoExpanded || _viewModel.IsPinned) return;
        if (e.LeftButton == MouseButtonState.Pressed) return;
        if (_menuOpen) return;

        _autoExpanded = false;
        if (!_viewModel.IsCollapsed)
        {
            _viewModel.SetCollapsed(true, persist: false);
        }
    }

    private void Menu_Opened(object? sender, RoutedEventArgs e) => _menuOpen = true;

    
    private void Menu_Closed(object? sender, RoutedEventArgs e) => EndMenuInteraction();

    private void EndMenuInteraction()
    {
        _menuOpen = false;

        if (!_autoExpanded || _viewModel.IsPinned || IsMouseOver) return;

        _autoExpanded = false;
        if (!_viewModel.IsCollapsed)
        {
            _viewModel.SetCollapsed(true, persist: false);
        }
    }

    private void Item_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: WidgetFileItemViewModel item }) return;
        if (item.IsBucketHeader)
        {
            e.Handled = true;
            return;
        }

        e.Handled = true;

        if (!item.IsSelected)
        {
            _viewModel.SelectItem(item);
        }

        if (_viewModel.SelectedCount > 1)
        {
            ShowBatchContextMenu();
            return;
        }

        if (_viewModel.IsReadOnly)
        {
            ShowReadOnlyItemMenu(item);
            return;
        }

        _menuOpen = true;

        try
        {
            var owner = new WindowInteropHelper(this).Handle;

            var extras = new List<ShellContextMenu.ExtraItem>
            {
                new("复制路径", () => item.CopyPathCommand.Execute(null))
            };

            if (_viewModel.IsMyFolders && item.IsDirectory)
            {
                extras.Add(new("映射为格子", () => _viewModel.RequestFolderMap(item.FullPath)));
            }

            if (!_viewModel.IsMyFiles && !_viewModel.IsMyFolders)
            {
                extras.Add(new("从列表移除（不删文件）", () => item.HideFromListCommand.Execute(null)));
            }

            ShellContextMenu.Show(owner, item.FullPath, extras.ToArray());
        }
        finally
        {
            EndMenuInteraction();
        }
    }

    private void ShowReadOnlyItemMenu(WidgetFileItemViewModel item)
    {
        MenuItem Item(string header, Action action)
        {
            var menuItem = new MenuItem { Header = header };
            menuItem.Click += (_, _) => action();
            return menuItem;
        }

        var menu = new ContextMenu();
        menu.Items.Add(Item("打开", () => item.OpenCommand.Execute(null)));
        menu.Items.Add(Item("复制路径", () => item.CopyPathCommand.Execute(null)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("打开映射目录", () => _viewModel.OpenDirectoryCommand.Execute(null)));
        menu.Items.Add(Item("刷新", () => _viewModel.RefreshCommand.Execute(null)));
        menu.PlacementTarget = this;
        menu.IsOpen = true;
    }

    private void ShowBatchContextMenu()
    {
        var count = _viewModel.SelectedCount;

        MenuItem Item(string header, Action action)
        {
            var menuItem = new MenuItem { Header = header };
            menuItem.Click += (_, _) => action();
            return menuItem;
        }

        var menu = new ContextMenu();
        menu.Items.Add(Item($"打开选中的 {count} 项", () => _viewModel.OpenSelected()));
        menu.Items.Add(Item("复制路径", () => _viewModel.CopySelectedPaths()));

        if (!_viewModel.IsReadOnly && !_viewModel.IsMyFiles && !_viewModel.IsMyFolders)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("从格子移除（不删文件）", () => _viewModel.HideSelected()));
            menu.Items.Add(Item("删除到回收站", () => _viewModel.DeleteSelected()));
        }

        menu.PlacementTarget = this;
        menu.IsOpen = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.A)
        {
            _viewModel.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (_viewModel.SearchText.Length > 0 || _viewModel.SelectedTypeFilter != "全部")
            {
                _viewModel.ClearFiltersCommand.Execute(null);
            }
            else
            {
                _viewModel.ClearSelection();
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && _viewModel.HasSelection && !_viewModel.IsReadOnly)
        {
            _viewModel.DeleteSelected();
            e.Handled = true;
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        
        if ((e.OriginalSource as FrameworkElement)?.DataContext is WidgetFileItemViewModel) return;

        if (_viewModel.HasSelection)
        {
            _viewModel.ClearSelection();
        }
    }

    

    private bool _rubberBanding;
    private Point _rubberStart;
    private bool _rubberAdditive;

    private void Content_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is WidgetFileItemViewModel item)
        {
            if (item.IsBucketHeader)
            {
                _potentialDrag = false;
                return;
            }

            return;
        }
        if (FindAncestor<ScrollBar>(e.OriginalSource as DependencyObject) is not null) return;

        _rubberBanding = true;
        _rubberAdditive = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        _rubberStart = e.GetPosition(ContentRoot);

        SelectionRect.Visibility = Visibility.Collapsed;
        ContentRoot.CaptureMouse();
        e.Handled = true;
    }

    private void Content_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_rubberBanding) return;

        var current = e.GetPosition(ContentRoot);
        var rect = new Rect(_rubberStart, current);

        if (rect.Width < 3 && rect.Height < 3) return;

        Canvas.SetLeft(SelectionRect, rect.Left);
        Canvas.SetTop(SelectionRect, rect.Top);
        SelectionRect.Width = rect.Width;
        SelectionRect.Height = rect.Height;
        SelectionRect.Visibility = Visibility.Visible;
    }

    private void Content_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_rubberBanding) return;
        _rubberBanding = false;
        ContentRoot.ReleaseMouseCapture();

        var wasVisible = SelectionRect.Visibility == Visibility.Visible;
        SelectionRect.Visibility = Visibility.Collapsed;

        if (!wasVisible)
        {
            
            if (!_rubberAdditive) _viewModel.ClearSelection();
            return;
        }

        var end = e.GetPosition(ContentRoot);
        var band = new Rect(_rubberStart, end);

        var hits = new List<WidgetFileItemViewModel>();
        var host = _viewModel.IsListView ? ListItemsHost : ItemsHost;
        foreach (var item in _viewModel.Items)
        {
            if (host.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement container) continue;
            if (!container.IsVisible) continue;

            try
            {
                var origin = container.TransformToAncestor(ContentRoot).Transform(new Point(0, 0));
                var bounds = new Rect(origin, new Size(container.ActualWidth, container.ActualHeight));
                if (band.IntersectsWith(bounds)) hits.Add(item);
            }
            catch (InvalidOperationException)
            {
                
            }
        }

        _viewModel.ApplyRubberBandSelection(hits, _rubberAdditive);
        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject? source) where T : DependencyObject
    {
        while (source is not null)
        {
            if (source is T match) return match;
            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    
    private void ApplyCollapsedState()
    {
        var targetHeight = _viewModel.IsCollapsed
            ? CollapsedHeight
            : Math.Max(MinExpandedHeight, _expandedHeight);

        var targetWidth = Math.Max(MinWidth, _expandedWidth);

        
        Width = targetWidth;
        Height = targetHeight;

        _viewModel.PersistLayout();
    }

    

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _viewModel.ToggleCollapseCommand.Execute(null);
            return;
        }

        if (_viewModel.IsLocked) return;

        if (e.ButtonState != MouseButtonState.Pressed) return;

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            
            return;
        }

        
        SnapAndAvoidOverlap();
    }

    
    private void SnapAndAvoidOverlap()
    {
        var (left, top, right, bottom) = VirtualBounds();
        var bounds = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));

        var others = new List<Rect>();
        foreach (Window window in Application.Current.Windows)
        {
            if (ReferenceEquals(window, this) || window is not WidgetPanelWindow other || !other.IsVisible) continue;

            others.Add(new Rect(other.Left, other.Top,
                other.ActualWidth > 0 ? other.ActualWidth : other.Width,
                other.ActualHeight > 0 ? other.ActualHeight : other.Height));
        }

        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : Height;

        var (snappedLeft, snappedTop) = GridSnapRules.SnapAndAvoid(Left, Top, width, height, bounds, others);

        if (Math.Abs(snappedLeft - Left) > 0.1 || Math.Abs(snappedTop - Top) > 0.1)
        {
            Left = snappedLeft;
            Top = snappedTop;
            _viewModel.PersistLayout();
        }
    }

    private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_viewModel.IsCollapsed || _viewModel.IsLocked) return;

        var (_, _, right, _) = VirtualBounds();
        _expandedWidth = Clamp(Width + e.HorizontalChange, MinWidth, Math.Max(MinWidth, right - Left));
        Width = _expandedWidth;
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_viewModel.IsCollapsed || _viewModel.IsLocked) return;

        var (_, _, _, bottom) = VirtualBounds();
        _expandedHeight = Clamp(Height + e.VerticalChange, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - Top));
        Height = _expandedHeight;
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_viewModel.IsCollapsed || _viewModel.IsLocked) return;

        var (_, _, right, bottom) = VirtualBounds();
        _expandedWidth = Clamp(Width + e.HorizontalChange, MinWidth, Math.Max(MinWidth, right - Left));
        _expandedHeight = Clamp(Height + e.VerticalChange, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - Top));
        Width = _expandedWidth;
        Height = _expandedHeight;
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    

    private void OnDragLeave(object sender, DragEventArgs e)
    {
        RootBorder.ClearValue(Border.BorderBrushProperty);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || _viewModel.IsReadOnly)
        {
            e.Effects = DragDropEffects.None;
        }
        else
        {
            e.Effects = _viewModel.DragInIsMove ? DragDropEffects.Move : DragDropEffects.Copy;
            RootBorder.BorderBrush = (Brush)FindResource("AppAccentBrush");
        }

        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        RootBorder.ClearValue(Border.BorderBrushProperty);
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            _viewModel.HandleDrop(paths);
        }

        e.Handled = true;
    }

    private void Item_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WidgetFileItemViewModel item } && item.IsBucketHeader)
        {
            _potentialDrag = false;
            return;
        }

        _dragStart = e.GetPosition(this);
        _potentialDrag = true;
    }

    private void Item_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_potentialDrag || e.LeftButton != MouseButtonState.Pressed) return;
        if (sender is not FrameworkElement { DataContext: WidgetFileItemViewModel item }) return;
        if (item.IsBucketHeader) return;

        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _dragStart.X) < 5 && Math.Abs(position.Y - _dragStart.Y) < 5) return;

        _potentialDrag = false;

        try
        {
            
            var paths = _viewModel.GetSelectedItems().Select(i => i.FullPath).ToList();
            if (!paths.Contains(item.FullPath, StringComparer.OrdinalIgnoreCase))
            {
                paths = new List<string> { item.FullPath };
            }

            var data = new DataObject(DataFormats.FileDrop, paths.ToArray());
            DragDrop.DoDragDrop(this, data,
                DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        catch (Exception)
        {
            
        }
    }

    
    private void Bucket_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _potentialDrag = false;
    }

    private void Bucket_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: WidgetFileItemViewModel item } || !item.IsBucketHeader) return;

        _viewModel.ToggleBucketCollapsed(item.BucketText);
        e.Handled = true;
    }

    private void Item_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: WidgetFileItemViewModel item }) return;
        if (item.IsBucketHeader)
        {
            e.Handled = true;
            return;
        }

        if (e.ClickCount == 2)
        {
            item.OpenCommand.Execute(null);
            e.Handled = true;
            return;
        }

        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        _viewModel.HandleItemClick(item, ctrl, shift);
    }

    

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_forceClose)
        {
            e.Cancel = true;
            _viewModel.PersistLayout();
            Hide();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _restoreTimer?.Stop();
        _restoreTimer = null;

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.HideRequested -= OnHideRequested;
        _viewModel.FolderMapRequested -= OnFolderMapRequested;
        _viewModel.FolderMapDirectoryRequested -= OnFolderMapDirectoryRequested;
        LocationChanged -= OnLayoutChanged;
        SizeChanged -= OnLayoutChanged;
        MouseEnter -= OnMouseEnter;
        MouseLeave -= OnMouseLeave;
        DragLeave -= OnDragLeave;
        Closing -= OnClosing;
        Closed -= OnClosed;

        _viewModel.Dispose();
    }
}
