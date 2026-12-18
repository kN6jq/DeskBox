namespace DeskBox.Models;


public sealed record FileEntry(
    string FullPath,
    string Name,
    bool IsDirectory,
    long Size,
    DateTime Modified,
    string Bucket = "")
{
    public string SizeText => IsDirectory ? "文件夹" : DesktopEntry.FormatSize(Size);

    public string ModifiedText => Modified.ToString("MM-dd HH:mm");

    public string Extension => IsDirectory || Bucket.Length > 0
        ? string.Empty
        : Path.GetExtension(FullPath);

    public string KindText => IsDirectory
        ? "文件夹"
        : string.IsNullOrEmpty(Extension) ? "文件" : Extension.TrimStart('.').ToUpperInvariant();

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
