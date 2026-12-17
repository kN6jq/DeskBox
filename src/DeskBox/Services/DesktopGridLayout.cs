using DeskBox.Models;

namespace DeskBox.Services;





public static class DesktopGridLayout
{
    public const string RootFolderName = "DeskBox";

    
    public static readonly IReadOnlyList<string> CategoryOrder = new[]
    {
        "文档", "图片", "视频", "音频", "压缩包", "程序", "文件夹", "其他"
    };

    
    public static string GetDefaultRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), RootFolderName);

    
    public static string GetRoot(AppSettings settings)
    {
        var configured = settings.OrganizeRootDirectory;
        if (string.IsNullOrWhiteSpace(configured)) return GetDefaultRoot();

        try
        {
            return Path.GetFullPath(configured.Trim());
        }
        catch
        {
            return configured.Trim();
        }
    }

    public static bool IsDefaultRoot(string root) =>
        string.Equals(Normalize(root), Normalize(GetDefaultRoot()), StringComparison.OrdinalIgnoreCase);

    
    public static void EnsureRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root)) return;

        try
        {
            Directory.CreateDirectory(root);

            if (IsDefaultRoot(root))
            {
                var attributes = File.GetAttributes(root);
                var hideMask = FileAttributes.Hidden | FileAttributes.System;
                if ((attributes & hideMask) != hideMask)
                {
                    File.SetAttributes(root, attributes | hideMask);
                }
            }
        }
        catch (Exception)
        {
        }
    }

    public static string GetCategoryDirectory(string root, string categoryName) =>
        Path.Combine(root, categoryName);

    
    public static string CategoryNameOf(DesktopEntry entry) =>
        entry.Kind == OrganizeKind.Folder
            ? DesktopClassifier.FolderCategoryName
            : DesktopClassifier.CategoryFolderName(entry.Category);

    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }
}
