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

    /// <summary>列表显示名：快捷方式按资源管理器习惯省略 .lnk / .url 扩展名。</summary>
    public static string ToDisplayName(FileSystemInfo info)
    {
        if (info is FileInfo &&
            (info.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
             info.Extension.Equals(".url", StringComparison.OrdinalIgnoreCase)))
        {
            return Path.GetFileNameWithoutExtension(info.Name);
        }

        return info.Name;
    }
}
