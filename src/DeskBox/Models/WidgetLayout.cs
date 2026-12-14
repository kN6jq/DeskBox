namespace DeskBox.Models;

/// <summary>
/// 一个小窗（Widget）的布局与绑定数据，持久化到 %APPDATA%\DeskBox\widgets.json。
/// </summary>
public sealed class WidgetLayout
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>窗名。</summary>
    public string Title { get; set; } = "窗格";

    /// <summary>绑定目录（收件箱）。</summary>
    public string Directory { get; set; } = string.Empty;

    public double Left { get; set; } = 120;
    public double Top { get; set; } = 120;
    public double Width { get; set; } = 300;
    public double Height { get; set; } = 380;

    /// <summary>是否处于折叠状态。</summary>
    public bool IsCollapsed { get; set; }

    /// <summary>钉在面板底部的常用文件夹。</summary>
    public List<string> PinnedFolders { get; set; } = new();

    /// <summary>用户主动「从列表移除」的路径（仅隐藏，文件仍在磁盘）。</summary>
    public List<string> HiddenPaths { get; set; } = new();

    /// <summary>是否附加「系统最近」数据源。</summary>
    public bool UseRecentSource { get; set; }
}
