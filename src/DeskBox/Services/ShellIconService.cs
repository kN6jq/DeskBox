using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskBox.Services;

/// <summary>通过系统 Shell 获取文件/文件夹小图标。</summary>
public interface IShellIconService
{
    ImageSource? GetSmallIcon(string path, bool isDirectory);
}

public sealed class ShellIconService : IShellIconService
{
    private const uint ShgfiIcon = 0x00000100;
    private const uint ShgfiSmallIcon = 0x00000001;
    private const uint ShgfiUseFileAttributes = 0x00000010;
    private const uint FileAttributeDirectory = 0x00000010;
    private const uint FileAttributeNormal = 0x00000080;

    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath, uint dwFileAttributes, ref ShFileInfo psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public ImageSource? GetSmallIcon(string path, bool isDirectory)
    {
        var exists = isDirectory ? Directory.Exists(path) : File.Exists(path);
        var key = isDirectory ? "<dir>" : GetCacheKey(path, exists);

        if (_cache.TryGetValue(key, out var cached)) return cached;

        ImageSource? image = null;
        var info = new ShFileInfo();

        // 不存在时用扩展名 + USEFILEATTRIBUTES 取通用图标，避免一次 I/O
        var name = exists
            ? path
            : isDirectory ? "folder" : "file" + Path.GetExtension(path);

        var flags = ShgfiIcon | ShgfiSmallIcon | (exists ? 0u : ShgfiUseFileAttributes);
        var attributes = isDirectory ? FileAttributeDirectory : FileAttributeNormal;

        try
        {
            var result = SHGetFileInfo(name, attributes, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), flags);
            if (result != IntPtr.Zero && info.hIcon != IntPtr.Zero)
            {
                image = Imaging.CreateBitmapSourceFromHIcon(
                    info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ShellIcon] 获取图标失败 {path}: {ex.Message}");
        }
        finally
        {
            if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon);
        }

        _cache[key] = image;
        return image;
    }

    /// <summary>
    /// 已存在的文件按完整路径缓存：快捷方式（.lnk）、可执行文件等的图标随具体文件变化，
    /// 只按扩展名缓存会让图标张冠李戴。文件不存在时退回扩展名通用图标。
    /// </summary>
    private static string GetCacheKey(string path, bool exists)
    {
        if (exists) return path.ToLowerInvariant();

        var ext = Path.GetExtension(path);
        return string.IsNullOrEmpty(ext) ? "<file>" : ext.ToLowerInvariant();
    }
}
