using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using DeskBox.Services;
using DeskBox.ViewModels;

namespace DeskBox.Views;

/// <summary>
/// 自定义小窗窗口：无边框置顶、可拖动、可折叠（带动画）、拖入归档、拖出导出。
/// 关闭按钮 = 隐藏到托盘，不销毁。
/// </summary>
public partial class WidgetPanelWindow : Window
{
    private const double CollapsedHeight = 50;
    private const double CollapsedWidth = 220;
    private const double MinExpandedHeight = 140;

    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNotTopmost = new(-2);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    private readonly WidgetPanelViewModel _viewModel;
    private double _expandedHeight;
    private double _expandedWidth;
    private bool _forceClose;
    private bool _suppressClick;
    private bool _potentialDrag;
    private bool _autoExpanded;
    private bool _menuOpen;
    private Point _dragStart;

    public WidgetPanelWindow(WidgetPanelViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;

        ApplyLayout();

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.HideRequested += OnHideRequested;

        LocationChanged += OnLayoutChanged;
        SizeChanged += OnLayoutChanged;
        MouseEnter += OnMouseEnter;
        MouseLeave += OnMouseLeave;
        Closing += OnClosing;
        Closed += OnClosed;

        // 换显示器/改缩放比例后把窗格收回可见区域
        DpiChanged += (_, _) => ReclampToScreen();
        StateChanged += OnWindowStateChanged;
    }

    /// <summary>
    /// 任务栏「显示桌面」/Win+D 会最小化所有顶层窗口。窗格在任务栏没有入口
    /// （ShowInTaskbar=False），最小化后用户无法找回，所以立即还原为正常状态。
    /// </summary>
    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (_forceClose || WindowState != WindowState.Minimized) return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_forceClose || WindowState != WindowState.Minimized) return;

            WindowState = WindowState.Normal;

            // 还原后按记忆中的展开/折叠尺寸重新套用，避免系统还原成中间尺寸
            ApplyCollapsedState();
        }), DispatcherPriority.Background);
    }

    /// <summary>恢复上次的位置、尺寸与折叠状态。</summary>
    private void ApplyLayout()
    {
        // 展开宽度按用户拖动结果记忆；折叠时所有窗格统一为同一尺寸
        _expandedWidth = Math.Max(MinWidth, _viewModel.LayoutWidth);
        _expandedHeight = Math.Max(MinExpandedHeight, _viewModel.LayoutHeight);

        // 布局可能来自另一台机器/另一块屏幕，先收敛到当前屏幕范围
        var (left, top, right, bottom) = VirtualBounds();
        _expandedWidth = Clamp(_expandedWidth, MinWidth, Math.Max(MinWidth, right - left - 24));
        _expandedHeight = Clamp(_expandedHeight, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - top - 24));

        Width = _viewModel.IsCollapsed ? CollapsedWidth : _expandedWidth;
        Height = _viewModel.IsCollapsed ? CollapsedHeight : _expandedHeight;

        Left = _viewModel.LayoutLeft;
        Top = _viewModel.LayoutTop;

        ClampInScreen();

        ApplyAppearance();
    }

    /// <summary>
    /// 显示设置变化（分辨率、缩放、显示器拔插）后重新适配：
    /// 尺寸不超过当前屏幕，位置回到可见区域内，并写回布局。
    /// </summary>
    public void ReclampToScreen()
    {
        var (left, top, right, bottom) = VirtualBounds();

        _expandedWidth = Clamp(_expandedWidth, MinWidth, Math.Max(MinWidth, right - left - 24));
        _expandedHeight = Clamp(_expandedHeight, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - top - 24));

        Width = _viewModel.IsCollapsed ? CollapsedWidth : _expandedWidth;
        Height = _viewModel.IsCollapsed ? CollapsedHeight : _expandedHeight;

        ClampInScreen();
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
        _viewModel.PersistLayout();
    }

    /// <summary>
    /// 点任务栏「显示桌面」后系统会把普通窗口从桌面视图里隐藏，只有置顶窗口保留。
    /// 前台是桌面时临时置顶让窗格继续可见；离开桌面后取消置顶，避免平时压住其它程序。
    /// </summary>
    public void SetDesktopTopmost(bool topmost)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;

        SetWindowPos(handle, topmost ? HwndTopmost : HwndNotTopmost, 0, 0, 0, 0,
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

        // 退出前确保最新位置/尺寸已落盘（折叠时宽度/高度记展开态的值）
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
    }

    private void OnHideRequested(object? sender, EventArgs e)
    {
        _viewModel.PersistLayout();
        Hide();
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        if (_forceClose || WindowState == WindowState.Minimized) return;

        // 只落盘位置和「用户拖出来的尺寸」；折叠态/动画中间态不参与计算，
        // 否则会把 220 宽的折叠条误记成展开宽度。
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    /// <summary>折叠状态下鼠标移入自动展开。</summary>
    private void OnMouseEnter(object sender, MouseEventArgs e)
    {
        if (!_viewModel.IsCollapsed) return;

        _autoExpanded = true;
        _viewModel.IsCollapsed = false;
    }

    /// <summary>鼠标移出后收回自动展开的窗格（拖拽中、右键菜单打开时不收起）。</summary>
    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (!_autoExpanded) return;
        if (e.LeftButton == MouseButtonState.Pressed) return;
        if (_menuOpen) return;

        _autoExpanded = false;
        if (!_viewModel.IsCollapsed)
        {
            _viewModel.IsCollapsed = true;
        }
    }

    private void Menu_Opened(object? sender, RoutedEventArgs e) => _menuOpen = true;

    /// <summary>菜单关闭后再判断鼠标是否还在窗格上，避免菜单弹出即收起。</summary>
    private void Menu_Closed(object? sender, RoutedEventArgs e) => EndMenuInteraction();

    private void EndMenuInteraction()
    {
        _menuOpen = false;

        if (!_autoExpanded || IsMouseOver) return;

        _autoExpanded = false;
        if (!_viewModel.IsCollapsed)
        {
            _viewModel.IsCollapsed = true;
        }
    }

    private void Item_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: WidgetFileItemViewModel item }) return;

        e.Handled = true;
        _menuOpen = true;

        try
        {
            var owner = new WindowInteropHelper(this).Handle;

            ShellContextMenu.Show(owner, item.FullPath,
                new ShellContextMenu.ExtraItem("复制路径", () => item.CopyPathCommand.Execute(null)),
                new ShellContextMenu.ExtraItem("从列表移除（不删文件）", () => item.HideFromListCommand.Execute(null)));
        }
        finally
        {
            EndMenuInteraction();
        }
    }

    /// <summary>折叠/展开时切换尺寸：折叠统一收窄为窄条，展开恢复用户拖出的宽高。</summary>
    private void ApplyCollapsedState()
    {
        var targetHeight = _viewModel.IsCollapsed
            ? CollapsedHeight
            : Math.Max(MinExpandedHeight, _expandedHeight);

        var targetWidth = _viewModel.IsCollapsed
            ? CollapsedWidth
            : Math.Max(MinWidth, _expandedWidth);

        // 直接切尺寸：动画窗口宽高时 WPF 会停在中间帧（表现为展开后仍是窄条、收起后高度不齐）
        Width = targetWidth;
        Height = targetHeight;

        _viewModel.PersistLayout();
    }

    // ------------------------------------------------------------- 拖动 / 缩放

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _viewModel.ToggleCollapseCommand.Execute(null);
            return;
        }

        if (e.ButtonState != MouseButtonState.Pressed) return;

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 鼠标已释放
        }
    }

    private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_viewModel.IsCollapsed) return;

        var (_, _, right, _) = VirtualBounds();
        _expandedWidth = Clamp(Width + e.HorizontalChange, MinWidth, Math.Max(MinWidth, right - Left));
        Width = _expandedWidth;
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_viewModel.IsCollapsed) return;

        var (_, _, _, bottom) = VirtualBounds();
        _expandedHeight = Clamp(Height + e.VerticalChange, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - Top));
        Height = _expandedHeight;
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_viewModel.IsCollapsed) return;

        var (_, _, right, bottom) = VirtualBounds();
        _expandedWidth = Clamp(Width + e.HorizontalChange, MinWidth, Math.Max(MinWidth, right - Left));
        _expandedHeight = Clamp(Height + e.VerticalChange, MinExpandedHeight, Math.Max(MinExpandedHeight, bottom - Top));
        Width = _expandedWidth;
        Height = _expandedHeight;
        _viewModel.UpdateLayout(Left, Top, _expandedWidth, _expandedHeight);
    }

    // ------------------------------------------------------------- 拖入 / 拖出

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.None;
        }
        else
        {
            e.Effects = _viewModel.DragInIsMove ? DragDropEffects.Move : DragDropEffects.Copy;
        }

        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            _viewModel.HandleDrop(paths);
        }

        e.Handled = true;
    }

    private void Item_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        _potentialDrag = true;
        _suppressClick = false;
    }

    private void Item_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_potentialDrag || e.LeftButton != MouseButtonState.Pressed) return;
        if (sender is not FrameworkElement { DataContext: WidgetFileItemViewModel item }) return;

        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _dragStart.X) < 5 && Math.Abs(position.Y - _dragStart.Y) < 5) return;

        _potentialDrag = false;
        _suppressClick = true;

        try
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { item.FullPath });
            DragDrop.DoDragDrop(this, data,
                DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        catch (Exception)
        {
            // 拖拽被系统取消，忽略
        }
    }

    private void Item_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_suppressClick)
        {
            _suppressClick = false;
            return;
        }

        if (sender is FrameworkElement { DataContext: WidgetFileItemViewModel item })
        {
            item.OpenCommand.Execute(null);
        }
    }

    // ------------------------------------------------------------- 关闭 = 隐藏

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
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.HideRequested -= OnHideRequested;
        LocationChanged -= OnLayoutChanged;
        SizeChanged -= OnLayoutChanged;
        MouseEnter -= OnMouseEnter;
        MouseLeave -= OnMouseLeave;
        Closing -= OnClosing;
        Closed -= OnClosed;

        _viewModel.Dispose();
    }
}
