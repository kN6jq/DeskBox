using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;
using Microsoft.Win32;

namespace DeskBox.ViewModels;

/// <summary>
/// 单个自定义小窗的 ViewModel：绑定目录、时间分桶列表、钉住文件夹、拖入处理与布局持久化。
/// </summary>
public sealed partial class WidgetPanelViewModel : ObservableObject, IDisposable
{
    private readonly WidgetLayout _layout;
    private readonly IConfigService _config;
    private readonly IWidgetStoreService _store;
    private readonly IShellService _shell;
    private readonly IShellIconService _icons;
    private readonly IFileOperationService _fileOps;
    private readonly IRecycleBinService _recycleBin;
    private readonly IRecentFilesService _recentFiles;
    private readonly IDialogService _dialogs;

    private FileSystemWatcher? _watcher;
    private DispatcherTimer? _refreshTimer;
    private DispatcherTimer? _saveTimer;
    private bool _disposed;

    /// <summary>请求隐藏窗口（关闭按钮 = 隐藏到托盘，不销毁）。</summary>
    public event EventHandler? HideRequested;

    public WidgetPanelViewModel(
        WidgetLayout layout,
        IConfigService config,
        IWidgetStoreService store,
        IShellService shell,
        IShellIconService icons,
        IFileOperationService fileOps,
        IRecycleBinService recycleBin,
        IRecentFilesService recentFiles,
        IDialogService dialogs)
    {
        _layout = layout;
        _config = config;
        _store = store;
        _shell = shell;
        _icons = icons;
        _fileOps = fileOps;
        _recycleBin = recycleBin;
        _recentFiles = recentFiles;
        _dialogs = dialogs;

        _isCollapsed = layout.IsCollapsed;
        UseRecentSource = layout.UseRecentSource;

        RebuildPinnedFolders();
        LoadItems();
        StartWatcher();
    }

    public string Title => _layout.Title;

    public string DirectoryPath => _layout.Directory;

    public double LayoutLeft => _layout.Left;

    public double LayoutTop => _layout.Top;

    public double LayoutWidth => _layout.Width;

    public double LayoutHeight => _layout.Height;

    /// <summary>面板不透明度（来自设置）。</summary>
    public double PanelOpacity => Math.Clamp(_config.Settings.PanelOpacity, 0.5, 1.0);

    /// <summary>拖入行为是否为「移动」（用于拖拽光标反馈）。</summary>
    public bool DragInIsMove => _config.Settings.DragInBehavior == DragInBehavior.Move;

    public void RefreshTitle() => OnPropertyChanged(nameof(Title));

    public void RefreshAppearance()
    {
        OnPropertyChanged(nameof(PanelOpacity));
        OnPropertyChanged(nameof(DragInIsMove));
    }

    public string CollapseToolTip => IsCollapsed ? "展开" : "折叠";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CollapseGlyph))]
    [NotifyPropertyChangedFor(nameof(CollapseToolTip))]
    private bool _isCollapsed;

    public string CollapseGlyph => IsCollapsed ? "▸" : "▾";

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private bool _hasItems;

    [ObservableProperty]
    private bool _useRecentSource;

    public ObservableCollection<BucketGroupViewModel> Groups { get; } = new();

    public ObservableCollection<PinnedFolderViewModel> PinnedFolders { get; } = new();

    partial void OnUseRecentSourceChanged(bool value)
    {
        _layout.UseRecentSource = value;
        _store.Save();
        LoadItems();
    }

    partial void OnIsCollapsedChanged(bool value)
    {
        _layout.IsCollapsed = value;
        ScheduleSave();
    }

    /// <summary>扫描绑定目录（可附加系统最近），按修改时间分桶。</summary>
    public void LoadItems()
    {
        if (_disposed) return;

        var settings = _config.Settings;
        var now = DateTime.Now;
        var entries = new List<FileEntry>();

        if (Directory.Exists(DirectoryPath))
        {
            try
            {
                foreach (var info in new DirectoryInfo(DirectoryPath).EnumerateFileSystemInfos())
                {
                    if (_layout.HiddenPaths.Contains(info.FullName, StringComparer.OrdinalIgnoreCase)) continue;

                    var isDirectory = info is DirectoryInfo;
                    long size = 0;

                    if (!isDirectory && info is FileInfo fileInfo)
                    {
                        try
                        {
                            size = fileInfo.Length;
                        }
                        catch
                        {
                            size = 0;
                        }
                    }

                    entries.Add(new FileEntry(info.FullName, FileEntry.ToDisplayName(info), isDirectory, size, info.LastWriteTime));
                }
            }
            catch (Exception ex)
            {
                StatusText = $"读取目录失败：{ex.Message}";
            }
        }

        if (UseRecentSource)
        {
            foreach (var path in _recentFiles.GetRecentTargets())
            {
                if (_layout.HiddenPaths.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
                if (entries.Any(e => e.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;

                try
                {
                    var info = new FileInfo(path);
                    if (!info.Exists) continue;
                    entries.Add(new FileEntry(info.FullName, FileEntry.ToDisplayName(info), false, info.Length, info.LastWriteTime));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Widget] 读取最近文件 {path} 失败: {ex.Message}");
                }
            }
        }

        var ordered = entries.OrderByDescending(e => e.Modified).ToList();

        Groups.Clear();

        foreach (var bucket in new[] { FileBucket.Today, FileBucket.ThisWeek, FileBucket.Earlier })
        {
            var bucketEntries = ordered
                .Where(e => TimeBucketCalculator.BucketOf(
                    e.Modified, now, settings.BucketTodayHours, settings.BucketWeekDays) == bucket)
                .ToList();

            if (bucketEntries.Count == 0) continue;

            var group = new BucketGroupViewModel(TimeBucketCalculator.DisplayName(bucket));

            foreach (var entry in bucketEntries)
            {
                group.Items.Add(new WidgetFileItemViewModel(entry, this, _shell, _icons));
            }

            Groups.Add(group);
        }

        HasItems = Groups.Count > 0;
    }

    private void RebuildPinnedFolders()
    {
        PinnedFolders.Clear();

        foreach (var path in _layout.PinnedFolders)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                PinnedFolders.Add(new PinnedFolderViewModel(path, this));
            }
        }
    }

    /// <summary>由窗口在移动/缩放后调用，更新布局并延迟落盘。</summary>
    public void UpdateLayout(double left, double top, double width, double height)
    {
        _layout.Left = left;
        _layout.Top = top;
        _layout.Width = width;
        _layout.Height = height;
        ScheduleSave();
    }

    /// <summary>立即保存布局。</summary>
    public void PersistLayout() => _store.Save();

    /// <summary>处理拖入的文件/文件夹（复制或移动，取决于设置）。</summary>
    public void HandleDrop(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;

        _store.EnsureDirectory(_layout);

        if (!Directory.Exists(DirectoryPath))
        {
            StatusText = "绑定目录不可用";
            return;
        }

        var behavior = _config.Settings.DragInBehavior;
        var succeeded = 0;
        var failed = 0;

        foreach (var path in paths)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) continue;

                var isDirectory = Directory.Exists(path);
                if (!isDirectory && !File.Exists(path)) continue;

                // 已在目标目录内 / 拖入的目录包含目标目录，均跳过，避免自我嵌套
                if (IsSameOrUnder(path, DirectoryPath)) continue;
                if (isDirectory && IsSameOrUnder(DirectoryPath, path)) continue;

                var parent = Path.GetDirectoryName(path);
                if (string.Equals(
                        parent?.TrimEnd(Path.DirectorySeparatorChar),
                        DirectoryPath.TrimEnd(Path.DirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var targetName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

                var outcome = behavior == DragInBehavior.Move
                    ? _fileOps.Move(path, Path.Combine(DirectoryPath, targetName), isDirectory)
                    : _fileOps.CopyInto(path, DirectoryPath, isDirectory);

                if (outcome.Success) succeeded++;
                else failed++;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Widget] 拖入失败 {path}: {ex.Message}");
                failed++;
            }
        }

        StatusText = failed == 0
            ? $"已放入 {succeeded} 项"
            : $"放入 {succeeded} 项，失败 {failed} 项";

        LoadItems();
    }

    /// <summary>从列表隐藏（仅隐藏，文件不动）。</summary>
    public void HidePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        if (!_layout.HiddenPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            _layout.HiddenPaths.Add(path);
            _store.Save();
        }

        LoadItems();
        StatusText = "已从列表移除（文件仍保留在磁盘）";
    }

    /// <summary>删除到回收站（绝不永久删除）。</summary>
    public void DeleteEntry(string path, bool isDirectory)
    {
        var name = Path.GetFileName(path);
        if (!_dialogs.Confirm("删除到回收站", $"确定把「{name}」删除到回收站吗？")) return;

        var ok = isDirectory ? _recycleBin.DeleteDirectory(path) : _recycleBin.DeleteFile(path);

        StatusText = ok ? "已删除到回收站" : "删除失败（可能被占用）";
        LoadItems();
    }

    public void OpenPinned(string path)
    {
        if (Directory.Exists(path)) _shell.OpenFolder(path);
        else _dialogs.ShowMessage("打开文件夹", $"目录不存在：\n{path}");
    }

    public void Unpin(string path)
    {
        _layout.PinnedFolders.RemoveAll(p =>
            string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        _store.Save();
        RebuildPinnedFolders();
    }

    [RelayCommand]
    private void ToggleCollapse() => IsCollapsed = !IsCollapsed;

    [RelayCommand]
    private void Hide() => HideRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Refresh()
    {
        StatusText = string.Empty;
        LoadItems();
    }

    [RelayCommand]
    private void OpenDirectory() => _shell.OpenFolder(DirectoryPath);

    [RelayCommand]
    private void AddPinnedFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择要钉住的文件夹",
            Multiselect = false
        };

        if (dialog.ShowDialog() != true) return;

        var path = dialog.FolderName;
        if (string.IsNullOrWhiteSpace(path)) return;

        if (!_layout.PinnedFolders.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            _layout.PinnedFolders.Add(path);
            _store.Save();
            RebuildPinnedFolders();
        }
    }

    private void StartWatcher()
    {
        try
        {
            if (!Directory.Exists(DirectoryPath)) return;

            _watcher = new FileSystemWatcher(DirectoryPath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size
            };

            _watcher.Created += OnFileSystemChanged;
            _watcher.Deleted += OnFileSystemChanged;
            _watcher.Changed += OnFileSystemChanged;
            _watcher.Renamed += OnFileSystemChanged;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Widget] 监听目录失败 {DirectoryPath}: {ex.Message}");
        }
    }

    private void OnFileSystemChanged(object sender, FileSystemEventArgs e) => RequestRefresh();

    private void RequestRefresh()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || _disposed) return;

        dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed) return;

            _refreshTimer ??= CreateTimer(TimeSpan.FromMilliseconds(400), () =>
            {
                _refreshTimer!.Stop();
                LoadItems();
            });

            _refreshTimer.Stop();
            _refreshTimer.Start();
        }));
    }

    private void ScheduleSave()
    {
        if (_disposed) return;

        _saveTimer ??= CreateTimer(TimeSpan.FromMilliseconds(600), () =>
        {
            _saveTimer!.Stop();
            _store.Save();
        });

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private DispatcherTimer CreateTimer(TimeSpan interval, Action action)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = interval
        };
        timer.Tick += (_, _) => action();
        return timer;
    }

    private static bool IsSameOrUnder(string path, string root)
    {
        try
        {
            var p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return p.Equals(r, StringComparison.OrdinalIgnoreCase) ||
                   p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_watcher is not null)
        {
            try
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Created -= OnFileSystemChanged;
                _watcher.Deleted -= OnFileSystemChanged;
                _watcher.Changed -= OnFileSystemChanged;
                _watcher.Renamed -= OnFileSystemChanged;
                _watcher.Dispose();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Widget] 释放监听器失败: {ex.Message}");
            }

            _watcher = null;
        }

        _refreshTimer?.Stop();
        _saveTimer?.Stop();
        _refreshTimer = null;
        _saveTimer = null;
    }
}
