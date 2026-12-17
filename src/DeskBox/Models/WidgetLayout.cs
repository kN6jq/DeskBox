namespace DeskBox.Models;


public enum GridSortMode
{
    Name,
    Modified,
    Size
}




public sealed class WidgetLayout
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    
    public string Title { get; set; } = "格子";

    
    public string Category { get; set; } = string.Empty;

    
    public GridSortMode SortMode { get; set; } = GridSortMode.Name;

    
    public string Directory { get; set; } = string.Empty;

    public double Left { get; set; } = 120;
    public double Top { get; set; } = 120;
    public double Width { get; set; } = 360;
    public double Height { get; set; } = 320;

    
    public bool IsCollapsed { get; set; }

    
    public List<string> HiddenPaths { get; set; } = new();
}
