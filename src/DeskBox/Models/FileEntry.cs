namespace DeskBox.Models;


public sealed record FileEntry(string FullPath, string Name, bool IsDirectory, long Size, DateTime Modified)
{
    public string SizeText => IsDirectory ? "文件夹" : DesktopEntry.FormatSize(Size);

    public string ModifiedText => Modified.ToString("MM-dd HH:mm");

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
