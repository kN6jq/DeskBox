using DeskBox.Models;

namespace DeskBox.Services;





public interface IDesktopAutoOrganizeService : IDisposable
{
    void Apply(bool enabled);
}

public sealed class DesktopAutoOrganizeService : IDesktopAutoOrganizeService
{
    private readonly IConfigService _config;
    private readonly IDesktopLocations _locations;
    private readonly IFileOperationService _fileOps;
    private readonly Action<string> _onMoved;
    private readonly List<FileSystemWatcher> _watchers = new();
    private bool _disposed;

    public DesktopAutoOrganizeService(
        IConfigService config,
        IDesktopLocations locations,
        IFileOperationService fileOps,
        Action<string> onMoved)
    {
        _config = config;
        _locations = locations;
        _fileOps = fileOps;
        _onMoved = onMoved;
    }

    public void Apply(bool enabled)
    {
        if (_disposed) return;

        if (enabled) Start();
        else Stop();
    }

    private void Start()
    {
        if (_watchers.Count > 0) return;

        var desktop = GetUserDesktop();
        if (desktop is null || !Directory.Exists(desktop)) return;

        try
        {
            
            DesktopGridLayout.EnsureRoot(DesktopGridLayout.GetRoot(_config.Settings));

            var watcher = new FileSystemWatcher(desktop)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
            };

            watcher.Created += OnCreatedOrRenamed;
            watcher.Renamed += OnCreatedOrRenamed;
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
        catch (Exception ex)
        {
            Logger.Error("AutoOrganize", ex);
        }
    }

    private void Stop()
    {
        foreach (var watcher in _watchers)
        {
            try
            {
                watcher.EnableRaisingEvents = false;
                watcher.Created -= OnCreatedOrRenamed;
                watcher.Renamed -= OnCreatedOrRenamed;
                watcher.Dispose();
            }
            catch (Exception)
            {
            }
        }

        _watchers.Clear();
    }

    private void OnCreatedOrRenamed(object sender, FileSystemEventArgs e)
    {
        var path = e.FullPath;
        if (string.IsNullOrWhiteSpace(path)) return;

        _ = HandleNewEntryAsync(path);
    }

    private async Task HandleNewEntryAsync(string path)
    {
        try
        {
            
            await Task.Delay(800).ConfigureAwait(false);

            if (!TryOrganize(path, out var category))
            {
                
                await Task.Delay(1500).ConfigureAwait(false);
                if (!TryOrganize(path, out category)) return;
            }

            _onMoved?.Invoke(category);
        }
        catch (Exception)
        {
        }
    }

    public bool TryOrganize(string fullPath, out string category)
    {
        category = string.Empty;
        if (string.IsNullOrWhiteSpace(fullPath)) return false;

        var desktop = GetUserDesktop();
        if (desktop is null) return false;

        var normalizedPath = Normalize(fullPath);
        var parent = Path.GetDirectoryName(normalizedPath);
        if (parent is null || !string.Equals(parent, Normalize(desktop), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var settings = _config.Settings;
        var root = DesktopGridLayout.GetRoot(settings);

        
        if (IsSameOrUnder(normalizedPath, root)) return false;

        var isDirectory = Directory.Exists(normalizedPath);
        FileSystemInfo info;
        if (isDirectory) info = new DirectoryInfo(normalizedPath);
        else if (File.Exists(normalizedPath)) info = new FileInfo(normalizedPath);
        else return false;

        var name = info.Name;
        if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) return false;
        if (DesktopClassifier.IsShortcut(name)) return false;

        try
        {
            var attributes = info.Attributes;
            if (attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            if (settings.SkipHiddenAndSystem &&
                (attributes.HasFlag(FileAttributes.Hidden) || attributes.HasFlag(FileAttributes.System)))
            {
                return false;
            }
        }
        catch (Exception)
        {
            return false;
        }

        if (DesktopClassifier.MatchesWhitelist(name, settings.NeverMoveNames)) return false;

        var categoryName = isDirectory
            ? DesktopClassifier.FolderCategoryName
            : DesktopClassifier.MatchCustomCategory(settings.AutoOrganizeRules, name)
              ?? DesktopClassifier.CategoryFolderName(DesktopClassifier.CategoryOf(name));

        var targetDirectory = DesktopGridLayout.GetCategoryDirectory(root, categoryName);
        var target = Path.Combine(targetDirectory, name);

        DesktopGridLayout.EnsureRoot(root);
        var outcome = _fileOps.Move(normalizedPath, target, isDirectory);
        if (!outcome.Success) return false;

        category = categoryName;
        return true;
    }

    private string? GetUserDesktop()
    {
        foreach (var location in _locations.GetDesktopDirectories())
        {
            if (!location.IsCommon && !string.IsNullOrWhiteSpace(location.Path))
            {
                return location.Path;
            }
        }

        return null;
    }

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

    private static bool IsSameOrUnder(string path, string root)
    {
        var p = Normalize(path);
        var r = Normalize(root);
        return p.Equals(r, StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
