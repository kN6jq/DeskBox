namespace DeskBox.Models;


public enum WidgetKind
{
    Category,
    Files,
    Folders,
    FolderMap
}


public enum GridSortMode
{
    Name,
    Modified,
    Size
}

public enum WidgetViewMode
{
    Grid,
    List
}




public sealed class WidgetLayout
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    
    public string Title { get; set; } = "格子";

    
    public WidgetKind Kind { get; set; } = WidgetKind.Category;


    public string Category { get; set; } = string.Empty;

    
    public GridSortMode SortMode { get; set; } = GridSortMode.Name;

    
    public string Directory { get; set; } = string.Empty;

    public double Left { get; set; } = 120;
    public double Top { get; set; } = 120;
    public double Width { get; set; } = 360;
    public double Height { get; set; } = 320;

    
    public bool IsCollapsed { get; set; }

    
    public List<string> HiddenPaths { get; set; } = new();

    public bool IsLocked { get; set; }

    public bool IsPinned { get; set; }

    public WidgetViewMode ViewMode { get; set; } = WidgetViewMode.Grid;

    public List<string> CollapsedBuckets { get; set; } = new();

    public string KindLabel => Kind switch
    {
        WidgetKind.Files => "我的文件",
        WidgetKind.Folders => "我的文件夹",
        WidgetKind.FolderMap => "文件夹映射",
        _ => "分类格子"
    };

    public bool IsReadOnly => Kind == WidgetKind.FolderMap;
}
