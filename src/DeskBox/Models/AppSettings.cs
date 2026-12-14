namespace DeskBox.Models;

/// <summary>主题模式。</summary>
public enum ThemeMode
{
    Light,
    Dark,
    System
}

/// <summary>拖入小窗时的默认行为。</summary>
public enum DragInBehavior
{
    Copy,
    Move
}

/// <summary>
/// 全局设置，持久化到 %APPDATA%\DeskBox\settings.json。
/// </summary>
public sealed class AppSettings
{
    /// <summary>是否写入 HKCU Run 键实现开机自启。</summary>
    public bool RunAtStartup { get; set; }

    /// <summary>整理时接收桌面文件的窗格 Id（空表示未指定）。</summary>
    public string FilePaneId { get; set; } = string.Empty;

    /// <summary>整理时接收桌面文件夹的窗格 Id（空表示未指定）。</summary>
    public string FolderPaneId { get; set; } = string.Empty;

    /// <summary>文件在文件窗格内是否再按类型分组（会生成子文件夹）。</summary>
    public bool GroupFilesByType { get; set; }

    /// <summary>是否同时扫描公共桌面 C:\Users\Public\Desktop。</summary>
    public bool IncludeCommonDesktop { get; set; } = true;

    /// <summary>是否跳过隐藏/系统属性条目。</summary>
    public bool SkipHiddenAndSystem { get; set; } = true;

    /// <summary>「今天」分桶阈值（小时）。</summary>
    public double BucketTodayHours { get; set; } = 24d;

    /// <summary>「本周」分桶阈值（天）。</summary>
    public double BucketWeekDays { get; set; } = 7d;

    /// <summary>拖入小窗时复制还是移动（默认移动：桌面/来源处不再保留）。</summary>
    public DragInBehavior DragInBehavior { get; set; } = DragInBehavior.Move;

    /// <summary>主题。</summary>
    public ThemeMode Theme { get; set; } = ThemeMode.System;

    /// <summary>小窗整体不透明度（0.5 - 1.0）。</summary>
    public double PanelOpacity { get; set; } = 0.94d;

    /// <summary>永不移动的名称白名单，支持 * ? 通配符。</summary>
    public List<string> NeverMoveNames { get; set; } = new();
}
