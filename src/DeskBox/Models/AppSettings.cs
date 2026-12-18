namespace DeskBox.Models;


public enum ThemeMode
{
    Light,
    Dark,
    System
}


public enum DragInBehavior
{
    Copy,
    Move
}


public sealed class AutoOrganizeRule
{
    public string Pattern { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;
}




public sealed class AppSettings
{
    
    public bool RunAtStartup { get; set; }

    
    public string OrganizeRootDirectory { get; set; } = string.Empty;

    
    public bool DesktopContextMenu { get; set; } = true;

    
    public bool AutoOrganizeNewFiles { get; set; }

    
    public bool IncludeCommonDesktop { get; set; } = true;

    
    public bool SkipHiddenAndSystem { get; set; } = true;

    
    public DragInBehavior DragInBehavior { get; set; } = DragInBehavior.Move;

    
    public ThemeMode Theme { get; set; } = ThemeMode.System;

    
    public double PanelOpacity { get; set; } = 0.94d;

    
    public List<string> NeverMoveNames { get; set; } = new();

    public List<AutoOrganizeRule> AutoOrganizeRules { get; set; } = new();

    public WidgetViewMode DefaultWidgetView { get; set; } = WidgetViewMode.Grid;

    public bool DefaultPinWidgets { get; set; }

    public bool DefaultLockWidgets { get; set; }

    public bool HoverExpandCollapsed { get; set; } = true;
}
