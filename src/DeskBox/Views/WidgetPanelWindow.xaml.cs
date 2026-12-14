using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using DeskBox.ViewModels;

namespace DeskBox.Views;

/// <summary>
/// 自定义小窗窗口：无边框置顶、可拖动、可折叠（带动画）、拖入归档、拖出导出。
/// 关闭按钮 = 隐藏到托盘，不销毁。
/// </summary>
public partial class WidgetPanelWindow : Window
{
    private const double CollapsedHeight = 50;
    private const double MinExpandedHeight = 140;

    private readonly WidgetPanelViewModel _viewModel;
    private double _expandedHeight;
    private bool _forceClose;
    private bool _animating;
    private bool _suppressClick;
    private bool _potentialDrag;
    private bool _autoExpanded;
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
    }

    /// <summary>恢复上次的位置、尺寸与折叠状态。</summary>
    private void ApplyLayout()
    {
        Width = Math.Max(MinWidth, _viewModel.LayoutWidth);
        _expandedHeight = Math.Max(MinExpandedHeight, _viewModel.LayoutHeight);
        Height = _viewModel.IsCollapsed ? CollapsedHeight : _expandedHeight;

        var left = SystemParameters.VirtualScreenLeft;
        var top = SystemParameters.VirtualScreenTop;
        var right = left + SystemParameters.VirtualScreenWidth;
        var bottom = top + SystemParameters.VirtualScreenHeight;

        Left = Clamp(_viewModel.LayoutLeft, left, right - Width);
        Top = Clamp(_viewModel.LayoutTop, top, bottom - Height);

        ApplyAppearance();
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

        // 退出前确保最新位置/尺寸已落盘
        _viewModel.UpdateLayout(Left, Top, Width, _viewModel.IsCollapsed ? _expandedHeight : Height);
        _viewModel.PersistLayout();

        Close();
    }

    private static double Clamp(double value, double min, double max) =>
        max <= min ? min : Math.Max(min, Math.Min(value, max));

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WidgetPanelViewModel.IsCollapsed))
        {
            AnimateCollapse();
        }
    }

    private void OnHideRequested(object? sender, EventArgs e)
    {
        _viewModel.PersistLayout();
        Hide();
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        if (_animating || _forceClose || WindowState == WindowState.Minimized) return;

        var width = Width;
        var height = _viewModel.IsCollapsed ? _expandedHeight : Height;

        if (!_viewModel.IsCollapsed)
        {
            _expandedHeight = Height;
        }

        _viewModel.UpdateLayout(Left, Top, width, height);
    }

    /// <summary>折叠状态下鼠标移入自动展开。</summary>
    private void OnMouseEnter(object sender, MouseEventArgs e)
    {
        if (!_viewModel.IsCollapsed) return;

        _autoExpanded = true;
        _viewModel.IsCollapsed = false;
    }

    /// <summary>鼠标移出后收回自动展开的窗格（拖拽中不收起）。</summary>
    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (!_autoExpanded) return;
        if (e.LeftButton == MouseButtonState.Pressed) return;

        _autoExpanded = false;
        if (!_viewModel.IsCollapsed)
        {
            _viewModel.IsCollapsed = true;
        }
    }

    /// <summary>折叠/展开的高度动画。</summary>
    private void AnimateCollapse()
    {
        var target = _viewModel.IsCollapsed
            ? CollapsedHeight
            : Math.Max(MinExpandedHeight, _expandedHeight);

        var from = ActualHeight > 0 ? ActualHeight : Height;

        if (Math.Abs(from - target) < 0.5)
        {
            Height = target;
            return;
        }

        _animating = true;

        // 先写基础值，动画用 FillBehavior.Stop，结束后自然停在目标高度
        Height = target;

        var animation = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(150))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };

        animation.Completed += (_, _) =>
        {
            _animating = false;
            _viewModel.PersistLayout();
        };

        BeginAnimation(HeightProperty, animation);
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

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_viewModel.IsCollapsed) return;

        Width = Math.Max(MinWidth, Width + e.HorizontalChange);
        Height = Math.Max(MinExpandedHeight, Height + e.VerticalChange);
        _expandedHeight = Height;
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
