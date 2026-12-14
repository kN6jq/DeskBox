using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;
using Microsoft.Win32;

namespace DeskBox.ViewModels;

/// <summary>设置窗口 ViewModel（保存后才写入 settings.json）。</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IConfigService _config;
    private readonly IAutostartService _autostart;

    public SettingsViewModel(IConfigService config, IAutostartService autostart)
    {
        _config = config;
        _autostart = autostart;

        var settings = config.Settings;

        _runAtStartup = autostart.IsEnabled;
        _groupFilesByType = settings.GroupFilesByType;
        _includeCommonDesktop = settings.IncludeCommonDesktop;
        _skipHiddenAndSystem = settings.SkipHiddenAndSystem;
        _bucketTodayHours = settings.BucketTodayHours;
        _bucketWeekDays = settings.BucketWeekDays;
        _moveOnDrop = settings.DragInBehavior == DragInBehavior.Move;
        _panelOpacity = Math.Clamp(settings.PanelOpacity, 0.5, 1.0);
        _neverMoveNames = string.Join(Environment.NewLine, settings.NeverMoveNames);

        _isLightTheme = settings.Theme == ThemeMode.Light;
        _isDarkTheme = settings.Theme == ThemeMode.Dark;
        _isSystemTheme = settings.Theme == ThemeMode.System;
    }

    /// <summary>请求关闭窗口。</summary>
    public event EventHandler? RequestClose;

    public bool Saved { get; private set; }

    [ObservableProperty]
    private bool _runAtStartup;

    [ObservableProperty]
    private bool _groupFilesByType;

    [ObservableProperty]
    private bool _includeCommonDesktop;

    [ObservableProperty]
    private bool _skipHiddenAndSystem;

    [ObservableProperty]
    private double _bucketTodayHours;

    [ObservableProperty]
    private double _bucketWeekDays;

    /// <summary>true = 拖入时移动，false = 复制。</summary>
    [ObservableProperty]
    private bool _moveOnDrop;

    [ObservableProperty]
    private double _panelOpacity;

    [ObservableProperty]
    private string _neverMoveNames;

    [ObservableProperty]
    private bool _isLightTheme;

    [ObservableProperty]
    private bool _isDarkTheme;

    [ObservableProperty]
    private bool _isSystemTheme;

    [RelayCommand]
    private void Save()
    {
        var settings = _config.Settings;

        settings.GroupFilesByType = GroupFilesByType;
        settings.IncludeCommonDesktop = IncludeCommonDesktop;
        settings.SkipHiddenAndSystem = SkipHiddenAndSystem;
        settings.BucketTodayHours = BucketTodayHours <= 0 ? 24 : BucketTodayHours;
        settings.BucketWeekDays = BucketWeekDays <= 0 ? 7 : BucketWeekDays;
        settings.DragInBehavior = MoveOnDrop ? DragInBehavior.Move : DragInBehavior.Copy;
        settings.PanelOpacity = Math.Clamp(PanelOpacity, 0.5, 1.0);
        settings.Theme = IsDarkTheme ? ThemeMode.Dark
            : IsLightTheme ? ThemeMode.Light
            : ThemeMode.System;
        settings.RunAtStartup = RunAtStartup;
        settings.NeverMoveNames = (NeverMoveNames ?? string.Empty)
            .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _config.SaveSettings();
        _autostart.SetEnabled(RunAtStartup);

        Saved = true;
        RequestClose?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Saved = false;
        RequestClose?.Invoke(this, EventArgs.Empty);
    }
}
