namespace DeskBox.Models;

/// <summary>时间分桶。</summary>
public enum FileBucket
{
    Today,
    ThisWeek,
    Earlier
}

/// <summary>小窗列表中的一条文件/文件夹记录（纯数据）。</summary>
public sealed record FileEntry(string FullPath, string Name, bool IsDirectory, long Size, DateTime Modified)
{
    public string SizeText => IsDirectory ? "文件夹" : DesktopEntry.FormatSize(Size);

    public string ModifiedText => Modified.ToString("MM-dd HH:mm");
}
