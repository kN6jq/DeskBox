using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskBox.Services;


public interface IShellIconService
{
    ImageSource? GetIcon(string path, bool isDirectory);
}

public sealed class ShellIconService : IShellIconService
{
    private const uint ShgfiIcon = 0x00000100;
    private const uint ShgfiLargeIcon = 0x00000000;
    private const uint ShgfiUseFileAttributes = 0x00000010;
    private const uint FileAttributeDirectory = 0x00000010;
    private const uint FileAttributeNormal = 0x00000080;

    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource?> _pathCache = new(StringComparer.OrdinalIgnoreCase);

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

    public ImageSource? GetIcon(string path, bool isDirectory)
    {
        var exists = isDirectory ? Directory.Exists(path) : File.Exists(path);
        var key = isDirectory ? "<dir>" : GetCacheKey(path, exists);
        var pathKey = $"{key}|{path}";

        if (_pathCache.TryGetValue(pathKey, out var pathCached)) return pathCached;
        if (_cache.TryGetValue(key, out var cached))
        {
            _pathCache[pathKey] = cached;
            return cached;
        }

        ImageSource? image = null;
        var info = new ShFileInfo();

        var name = exists
            ? path
            : isDirectory ? "folder" : "file" + Path.GetExtension(path);

        var flags = ShgfiIcon | ShgfiLargeIcon | (exists ? 0u : ShgfiUseFileAttributes);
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
        catch (Exception)
        {
        }
        finally
        {
            if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon);
        }

        _cache[key] = image;
        _pathCache[pathKey] = image;
        return image;
    }

    
    
    
    
    private static string GetCacheKey(string path, bool exists)
    {
        if (exists) return path.ToLowerInvariant();

        var ext = Path.GetExtension(path);
        return string.IsNullOrEmpty(ext) ? "<file>" : ext.ToLowerInvariant();
    }
}
