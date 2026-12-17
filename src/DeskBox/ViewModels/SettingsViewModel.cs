using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;
using Microsoft.Win32;

namespace DeskBox.ViewModels;


public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IConfigService _config;
    private readonly IAutostartService _autostart;
    private readonly IDesktopContextMenuService _contextMenu;

    public SettingsViewModel(IConfigService config, IAutostartService autostart,
        IDesktopContextMenuService? contextMenu = null)
    {
        _config = config;
        _autostart = autostart;
        _contextMenu = contextMenu ?? new DesktopContextMenuService();

        var settings = config.Settings;

        _runAtStartup = autostart.IsEnabled;
        _desktopContextMenu = settings.DesktopContextMenu;
        _autoOrganizeNewFiles = settings.AutoOrganizeNewFiles;
        _organizeRootDirectory = settings.OrganizeRootDirectory;
        _includeCommonDesktop = settings.IncludeCommonDesktop;
        _skipHiddenAndSystem = settings.SkipHiddenAndSystem;
        _moveOnDrop = settings.DragInBehavior == DragInBehavior.Move;
        _panelOpacity = Math.Clamp(settings.PanelOpacity, 0.5, 1.0);
        _neverMoveNames = string.Join(Environment.NewLine, settings.NeverMoveNames);

        _isLightTheme = settings.Theme == ThemeMode.Light;
        _isDarkTheme = settings.Theme == ThemeMode.Dark;
        _isSystemTheme = settings.Theme == ThemeMode.System;
    }

    
    public event EventHandler? RequestClose;

    public bool Saved { get; private set; }

    
    public string DefaultRootHint => $"留空使用默认目录：{DesktopGridLayout.GetDefaultRoot()}";

    [ObservableProperty]
    private bool _runAtStartup;

    [ObservableProperty]
    private bool _desktopContextMenu;

    [ObservableProperty]
    private bool _autoOrganizeNewFiles;

    [ObservableProperty]
    private string _organizeRootDirectory;

    [ObservableProperty]
    private bool _includeCommonDesktop;

    [ObservableProperty]
    private bool _skipHiddenAndSystem;

    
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
    private void BrowseOrganizeRoot()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择桌面收纳根目录",
            Multiselect = false
        };

        if (dialog.ShowDialog() == true)
        {
            OrganizeRootDirectory = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void Save()
    {
        var settings = _config.Settings;

        settings.OrganizeRootDirectory = (OrganizeRootDirectory ?? string.Empty).Trim();
        settings.DesktopContextMenu = DesktopContextMenu;
        settings.AutoOrganizeNewFiles = AutoOrganizeNewFiles;
        settings.IncludeCommonDesktop = IncludeCommonDesktop;
        settings.SkipHiddenAndSystem = SkipHiddenAndSystem;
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
        _contextMenu.Apply(DesktopContextMenu);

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
