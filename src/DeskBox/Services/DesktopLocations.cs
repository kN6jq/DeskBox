using System.IO.Enumeration;
using DeskBox.Models;

namespace DeskBox.Services;

/// <summary>一个桌面位置（当前用户 / 公共）。</summary>
public sealed record DesktopLocation(string Path, bool IsCommon);

/// <summary>提供桌面真实路径（兼容 OneDrive 重定向）。</summary>
public interface IDesktopLocations
{
    IReadOnlyList<DesktopLocation> GetDesktopDirectories();
}

public sealed class DesktopLocations : IDesktopLocations
{
    public IReadOnlyList<DesktopLocation> GetDesktopDirectories()
    {
        var list = new List<DesktopLocation>();

        var user = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!string.IsNullOrWhiteSpace(user)) list.Add(new DesktopLocation(user, false));

        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        if (!string.IsNullOrWhiteSpace(common)) list.Add(new DesktopLocation(common, true));

        return list;
    }
}

/// <summary>
/// 桌面条目分类规则：快捷方式判定、文件类型分组、白名单匹配。
/// </summary>
public static class DesktopClassifier
{
    private static readonly HashSet<string> ShortcutExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".lnk", ".url", ".pif", ".appref-ms"
    };

    private static readonly Dictionary<string, FileCategory> CategoryMap = BuildMap();

    private static Dictionary<string, FileCategory> BuildMap()
    {
        var map = new Dictionary<string, FileCategory>(StringComparer.OrdinalIgnoreCase);

        void Add(FileCategory category, params string[] extensions)
        {
            foreach (var ext in extensions) map[ext] = category;
        }

        Add(FileCategory.Document, ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
            ".pdf", ".txt", ".md", ".rtf", ".csv", ".odt", ".ods", ".odp", ".epub",
            ".json", ".xml", ".log", ".one", ".vsdx");
        Add(FileCategory.Image, ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg",
            ".ico", ".tif", ".tiff", ".heic", ".psd", ".raw");
        Add(FileCategory.Video, ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v");
        Add(FileCategory.Audio, ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma");
        Add(FileCategory.Archive, ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".iso");
        Add(FileCategory.Program, ".exe", ".msi", ".bat", ".cmd", ".ps1", ".appx", ".msix", ".jar");

        return map;
    }

    /// <summary>是否为快捷方式/启动图标（这些永不移动）。</summary>
    public static bool IsShortcut(string fileName) =>
        ShortcutExtensions.Contains(Path.GetExtension(fileName));

    /// <summary>按扩展名映射二级分组，未识别归「其他」。</summary>
    public static FileCategory CategoryOf(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return !string.IsNullOrEmpty(ext) && CategoryMap.TryGetValue(ext, out var category)
            ? category
            : FileCategory.Other;
    }

    /// <summary>二级分组对应的中文目录名。</summary>
    public static string CategoryFolderName(FileCategory category) => category switch
    {
        FileCategory.Document => "文档",
        FileCategory.Image => "图片",
        FileCategory.Video => "视频",
        FileCategory.Audio => "音频",
        FileCategory.Archive => "压缩包",
        FileCategory.Program => "程序",
        _ => "其他"
    };

    /// <summary>名称白名单匹配，支持 * 与 ? 通配符。</summary>
    public static bool MatchesWhitelist(string fileName, IEnumerable<string>? patterns)
    {
        if (patterns is null) return false;

        foreach (var raw in patterns)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var pattern = raw.Trim();

            if (pattern.Equals(fileName, StringComparison.OrdinalIgnoreCase)) return true;

            if ((pattern.Contains('*') || pattern.Contains('?')) &&
                FileSystemName.MatchesSimpleExpression(pattern, fileName, ignoreCase: true))
            {
                return true;
            }
        }

        return false;
    }
}
