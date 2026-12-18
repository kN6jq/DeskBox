using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;

namespace DeskBox.ViewModels;




public sealed partial class WidgetPanelViewModel : ObservableObject, IDisposable
{
    private readonly WidgetLayout _layout;
    private readonly IConfigService _config;
    private readonly IWidgetStoreService _store;
    private readonly IShellService _shell;
    private readonly IShellIconService _icons;
    private readonly IFileOperationService _fileOps;
    private readonly IRecycleBinService _recycleBin;
    private readonly IDialogService _dialogs;
    private readonly IWidgetHost _widgetManager;

    private FileSystemWatcher? _watcher;
    private DispatcherTimer? _refreshTimer;
    private DispatcherTimer? _saveTimer;
    private DispatcherTimer? _watcherRecoveryTimer;
    private WidgetFileItemViewModel? _selectionAnchor;
    private bool _suppressPersist;
    private bool _disposed;
    private List<FileEntry> _allEntries = new();

    
    public event EventHandler? HideRequested;

    public event EventHandler<string>? FolderMapRequested;

    public event EventHandler? FolderMapDirectoryRequested;

    public WidgetPanelViewModel(
        WidgetLayout layout,
        IConfigService config,
        IWidgetStoreService store,
        IShellService shell,
        IShellIconService icons,
        IFileOperationService fileOps,
        IRecycleBinService recycleBin,
        IDialogService dialogs,
        IWidgetHost widgetManager)
    {
        _layout = layout;
        _config = config;
        _store = store;
        _shell = shell;
        _icons = icons;
        _fileOps = fileOps;
        _recycleBin = recycleBin;
        _dialogs = dialogs;
        _widgetManager = widgetManager;

        _isCollapsed = layout.IsCollapsed;
        if (layout.IsPinned && _isCollapsed)
        {
            _isCollapsed = false;
            layout.IsCollapsed = false;
        }

        LoadItems();
        StartWatcher();
    }

    public string Title => _layout.Title;

    public string DirectoryPath => _layout.Directory;

    public string DirectoryStateText => _layout.Kind != WidgetKind.FolderMap
        ? string.Empty
        : string.IsNullOrWhiteSpace(DirectoryPath)
            ? "未设置映射目录"
            : Directory.Exists(DirectoryPath)
                ? "映射目录可用"
                : "映射目录不存在或不可访问";

    public bool IsMappingUnavailable => _layout.Kind == WidgetKind.FolderMap &&
                                        (string.IsNullOrWhiteSpace(DirectoryPath) || !Directory.Exists(DirectoryPath));

    public WidgetKind Kind => _layout.Kind;

    public bool IsReadOnly => _layout.IsReadOnly;

    public bool IsMyFiles => _layout.Kind == WidgetKind.Files;

    public bool IsMyFolders => _layout.Kind == WidgetKind.Folders;

    public bool ShowSortMenu => _layout.Kind != WidgetKind.Files;

    public bool IsLocked => _layout.IsLocked;

    public string LockGlyph => IsLocked ? "🔒" : "🔓";

    public string LockToolTip => IsLocked ? "解锁位置与大小" : "锁定位置与大小";

    public string LockMenuHeader => IsLocked ? "解锁位置与大小" : "锁定位置与大小";

    public bool IsPinned => _layout.IsPinned;

    public bool CanCollapse => !IsPinned;

    public string PinToolTip => IsPinned
        ? "已固定展开：鼠标移开也不会收起（点击取消固定）"
        : "固定展开：鼠标移开不自动收起";

    public string PinMenuHeader => IsPinned ? "取消固定展开" : "固定展开（不自动收起）";

    public bool IsListView => _layout.ViewMode == WidgetViewMode.List;

    public string ViewToggleGlyph => IsListView ? "▦" : "☰";

    public string ViewToggleToolTip => IsListView ? "切换为图标视图" : "切换为列表视图";

    public string ViewMenuHeader => IsListView ? "切换为图标视图" : "切换为列表视图";

    public bool AutoExpandOnHover => _config.Settings.HoverExpandCollapsed;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                LoadItems();
            }
        }
    }

    private string _searchText = string.Empty;

    public string[] TypeFilterOptions { get; } = { "全部", "文件夹", "文件", "文档", "图片", "视频", "音频", "压缩包", "程序", "其他" };

    private string _selectedTypeFilter = "全部";

    public string SelectedTypeFilter
    {
        get => _selectedTypeFilter;
        set
        {
            if (SetProperty(ref _selectedTypeFilter, value ?? "全部"))
            {
                LoadItems();
            }
        }
    }

    public string EmptyText => _layout.Kind switch
    {
        WidgetKind.Files => SearchText.Length > 0 || SelectedTypeFilter != "全部" ? "没有匹配的文件" : "没有文件",
        WidgetKind.Folders => SearchText.Length > 0 || SelectedTypeFilter != "全部" ? "没有匹配的文件夹" : "没有文件夹",
        WidgetKind.FolderMap => string.IsNullOrWhiteSpace(DirectoryPath) || !Directory.Exists(DirectoryPath)
            ? "映射目录不存在或不可访问"
            : SearchText.Length > 0 || SelectedTypeFilter != "全部" ? "没有匹配项" : "映射目录为空",
        _ => SearchText.Length > 0 || SelectedTypeFilter != "全部" ? "没有匹配项" : "格子为空"
    };

    public string KindBadge => _layout.Kind switch
    {
        WidgetKind.Files => "我的文件",
        WidgetKind.Folders => "我的文件夹",
        WidgetKind.FolderMap => "映射",
        _ => string.Empty
    };

    public bool ShowKindBadge => _layout.Kind != WidgetKind.Category;

    public double LayoutLeft => _layout.Left;

    public double LayoutTop => _layout.Top;

    public double LayoutWidth => _layout.Width;

    public double LayoutHeight => _layout.Height;

    
    public double PanelOpacity => Math.Clamp(_config.Settings.PanelOpacity, 0.5, 1.0);

    
    public bool DragInIsMove => _config.Settings.DragInBehavior == DragInBehavior.Move;

    public void RefreshTitle() => OnPropertyChanged(nameof(Title));

    public void RefreshAppearance()
    {
        OnPropertyChanged(nameof(PanelOpacity));
        OnPropertyChanged(nameof(DragInIsMove));
        OnPropertyChanged(nameof(AutoExpandOnHover));
        OnPropertyChanged(nameof(IsListView));
        OnPropertyChanged(nameof(ViewToggleGlyph));
        OnPropertyChanged(nameof(ViewToggleToolTip));
        OnPropertyChanged(nameof(ViewMenuHeader));
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(CanCollapse));
        OnPropertyChanged(nameof(PinToolTip));
        OnPropertyChanged(nameof(PinMenuHeader));
        OnPropertyChanged(nameof(CollapseMenuHeader));
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(LockGlyph));
        OnPropertyChanged(nameof(LockToolTip));
        OnPropertyChanged(nameof(LockMenuHeader));
    }

    public string CollapseMenuHeader => IsPinned
        ? "固定展开中（取消固定后可折叠）"
        : IsCollapsed ? "展开格子" : "折叠格子";

    public string CountText => IsMyFiles || IsMyFolders
        ? $"{Items.Count(i => !i.IsBucketHeader)} 项"
        : $"{Items.Count} 项";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CollapseMenuHeader))]
    private bool _isCollapsed;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private bool _hasItems;

    public ObservableCollection<WidgetFileItemViewModel> Items { get; } = new();

    partial void OnIsCollapsedChanged(bool value)
    {
        OnPropertyChanged(nameof(CollapseMenuHeader));
        if (_suppressPersist) return;
        _layout.IsCollapsed = value;
        ScheduleSave();
    }

    
    
    
    
    public void SetCollapsed(bool collapsed, bool persist)
    {
        _suppressPersist = !persist;
        try
        {
            if (IsCollapsed != collapsed) IsCollapsed = collapsed;
        }
        finally
        {
            _suppressPersist = false;
        }

        if (persist)
        {
            _layout.IsCollapsed = collapsed;
            PersistLayout();
        }
    }

    
    public void LoadItems()
    {
        if (_disposed) return;

        var entries = new List<FileEntry>();

        switch (_layout.Kind)
        {
            case WidgetKind.Files:
                entries = LoadMyFiles();
                break;
            case WidgetKind.Folders:
                entries = LoadMyFolders();
                break;
            case WidgetKind.FolderMap:
                entries = LoadDirectory(DirectoryPath, includeDirectories: true);
                break;
            default:
                entries = LoadDirectory(DirectoryPath, includeDirectories: true);
                break;
        }

        _allEntries = entries;
        var visible = ApplyFilters(entries);
        var sorted = SortEntries(visible).ToList();
        var isFiltered = SearchText.Trim().Length > 0 || SelectedTypeFilter != "全部";
        if (isFiltered && visible.Count > 0 && sorted.Count < visible.Count)
        {
            sorted = visible.ToList();
        }

        if (IsMyFiles && !isFiltered && _layout.CollapsedBuckets.Count > 0)
        {
            sorted = CollapseBuckets(sorted);
        }

        var selectedPaths = Items
            .Where(i => i.IsSelected && !i.IsBucketHeader)
            .Select(i => i.FullPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var existing = Items
            .Where(i => !i.IsBucketHeader)
            .ToDictionary(i => i.FullPath, StringComparer.OrdinalIgnoreCase);

        var existingHeaders = Items
            .Where(i => i.IsBucketHeader)
            .GroupBy(i => i.BucketText, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        Items.Clear();
        foreach (var entry in sorted)
        {
            if (entry.Bucket.Length > 0)
            {
                if (string.IsNullOrEmpty(entry.FullPath) && existingHeaders.TryGetValue(entry.Bucket, out var header))
                {
                    header.NotifyBucketStateChanged();
                    Items.Add(header);
                }
                else
                {
                    Items.Add(new WidgetFileItemViewModel(entry, this, _shell, _icons));
                }
                continue;
            }

            if (existing.TryGetValue(entry.FullPath, out var item))
            {
                item.IsSelected = selectedPaths.Contains(entry.FullPath);
                Items.Add(item);
            }
            else
            {
                var created = new WidgetFileItemViewModel(entry, this, _shell, _icons);
                created.IsSelected = selectedPaths.Contains(entry.FullPath);
                Items.Add(created);
            }
        }

        HasItems = Items.Any(i => !i.IsBucketHeader);
        _selectionAnchor = null;
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(DirectoryStateText));
        OnPropertyChanged(nameof(IsMappingUnavailable));
        NotifySelectionChanged();
    }

    private List<FileEntry> CollapseBuckets(List<FileEntry> sorted)
    {
        var collapsed = _layout.CollapsedBuckets;
        var result = new List<FileEntry>(sorted.Count);
        var skipping = false;

        foreach (var entry in sorted)
        {
            if (entry.Bucket.Length > 0)
            {
                if (!string.IsNullOrEmpty(entry.FullPath)) continue;
                result.Add(entry);
                skipping = collapsed.Contains(entry.Bucket, StringComparer.OrdinalIgnoreCase);
                continue;
            }

            if (!skipping) result.Add(entry);
        }

        return result;
    }

    public void ToggleBucketCollapsed(string bucket)
    {
        if (string.IsNullOrWhiteSpace(bucket) || _layout.Kind != WidgetKind.Files) return;

        if (!_layout.CollapsedBuckets.RemoveAll(b => string.Equals(b, bucket, StringComparison.OrdinalIgnoreCase)).Equals(0))
        {
            _store.Save();
            LoadItems();
            return;
        }

        _layout.CollapsedBuckets.Add(bucket);
        _store.Save();
        LoadItems();
    }

    public bool IsBucketCollapsed(string bucket) =>
        _layout.CollapsedBuckets.Contains(bucket, StringComparer.OrdinalIgnoreCase);

    private List<FileEntry> ApplyFilters(List<FileEntry> entries)
    {
        var query = SearchText.Trim();
        var filter = SelectedTypeFilter;

        if (query.Length == 0 && filter == "全部") return entries;

        var result = new List<FileEntry>(entries.Count + 1);
        var hasQuery = query.Length > 0;

        foreach (var entry in entries)
        {
            if (filter != "全部" && !MatchesTypeFilter(entry, filter)) continue;
            if (hasQuery &&
                entry.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                entry.FullPath.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0)
            {
                continue;
            }

            result.Add(entry);
        }

        if (result.Count == 0) return result;

        var label = filter != "全部"
            ? filter
            : $"搜索：{query}";
        result.Insert(0, new FileEntry(string.Empty, label, false, 0, DateTime.MinValue, label));
        return result;
    }

    private static bool MatchesTypeFilter(FileEntry entry, string filter)
    {
        if (filter == "文件夹") return entry.IsDirectory;
        if (filter == "文件") return !entry.IsDirectory;
        if (entry.IsDirectory) return false;

        var category = DesktopClassifier.CategoryOf(entry.Name);
        return DesktopClassifier.CategoryFolderName(category) == filter;
    }

    private List<FileEntry> LoadMyFiles()
    {
        var root = DesktopGridLayout.GetRoot(_config.Settings);
        var entries = LoadDirectory(root, includeDirectories: false, recursive: false);

        var now = DateTime.Now;
        var today = now.Date;
        var grouped = entries
            .OrderByDescending(e => e.Modified)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(e => e with { Bucket = BucketOf(e.Modified, today) })
            .GroupBy(e => e.Bucket);

        var result = new List<FileEntry>();
        foreach (var bucket in TimeBucketOrder)
        {
            var group = grouped.FirstOrDefault(g => g.Key == bucket);
            if (group is null) continue;

            result.Add(new FileEntry(string.Empty, bucket, false, 0, DateTime.MinValue, bucket));
            result.AddRange(group);
        }

        return result;
    }

    private static readonly string[] TimeBucketOrder =
    {
        "今天", "昨天", "近 7 天", "近 30 天", "更早"
    };

    private static string BucketOf(DateTime modified, DateTime today)
    {
        var day = modified.Date;
        if (day >= today) return "今天";
        if (day == today.AddDays(-1)) return "昨天";
        if (day >= today.AddDays(-6)) return "近 7 天";
        if (day >= today.AddDays(-29)) return "近 30 天";
        return "更早";
    }

    private List<FileEntry> LoadMyFolders()
    {
        var root = DesktopGridLayout.GetRoot(_config.Settings);
        if (!Directory.Exists(root)) return new List<FileEntry>();

        try
        {
            return new DirectoryInfo(root)
                .EnumerateDirectories()
                .Select(d => new FileEntry(d.FullName, d.Name, true, 0, d.LastWriteTime))
                .ToList();
        }
        catch (Exception)
        {
            return new List<FileEntry>();
        }
    }

    private List<FileEntry> LoadDirectory(string path, bool includeDirectories, bool recursive = false)
    {
        var entries = new List<FileEntry>();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return entries;

        try
        {
            var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos("*", option))
            {
                var isDirectory = info is DirectoryInfo;
                if (isDirectory && !includeDirectories) continue;
                if (_layout.HiddenPaths.Contains(info.FullName, StringComparer.OrdinalIgnoreCase)) continue;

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
        catch (Exception)
        {
        }

        return entries;
    }

    private IEnumerable<FileEntry> SortEntries(IEnumerable<FileEntry> entries)
    {
        var source = entries.ToList();
        if (IsMyFiles)
        {
            var hasFilterHeader = source.Any(e =>
                e.Bucket.Length > 0 &&
                !TimeBucketOrder.Contains(e.Bucket));

            if (hasFilterHeader)
            {
                var header = source.First(e => e.Bucket.Length > 0);
                return new[] { header }.Concat(
                    source
                        .Where(e => e.Bucket.Length == 0)
                        .OrderByDescending(e => e.IsDirectory)
                        .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase));
            }

            return source
                .OrderBy(e => BucketIndex(e.Bucket))
                .ThenByDescending(e => e.Modified)
                .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase);
        }

        var ordered = source.OrderByDescending(e => e.IsDirectory);

        return _layout.SortMode switch
        {
            GridSortMode.Modified => ordered.ThenByDescending(e => e.Modified).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            GridSortMode.Size => ordered.ThenByDescending(e => e.Size).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => ordered.ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
        };
    }

    private static int BucketIndex(string bucket)
    {
        var index = Array.IndexOf(TimeBucketOrder, bucket);
        return index < 0 ? int.MaxValue : index;
    }

    
    public int SelectedCount => Items.Count(i => i.IsSelected && !i.IsBucketHeader);

    public bool HasSelection => Items.Any(i => i.IsSelected && !i.IsBucketHeader);

    
    public void SelectItem(WidgetFileItemViewModel? item)
    {
        if (item is not null && item.IsBucketHeader) item = null;

        foreach (var existing in Items)
        {
            existing.IsSelected = ReferenceEquals(existing, item);
        }

        _selectionAnchor = item;
        NotifySelectionChanged();
    }

    
    public void HandleItemClick(WidgetFileItemViewModel item, bool ctrl, bool shift)
    {
        if (item.IsBucketHeader) return;

        if (shift && _selectionAnchor is not null)
        {
            var start = Items.IndexOf(_selectionAnchor);
            var end = Items.IndexOf(item);
            if (start >= 0 && end >= 0)
            {
                if (start > end) (start, end) = (end, start);
                for (var i = 0; i < Items.Count; i++)
                {
                    if (Items[i].IsBucketHeader)
                    {
                        Items[i].IsSelected = false;
                        continue;
                    }

                    Items[i].IsSelected = i >= start && i <= end;
                }

                NotifySelectionChanged();
                return;
            }
        }

        if (ctrl)
        {
            item.IsSelected = !item.IsSelected;
            _selectionAnchor = item;
            NotifySelectionChanged();
            return;
        }

        SelectItem(item);
    }

    
    public void ApplyRubberBandSelection(IEnumerable<WidgetFileItemViewModel> hits, bool additive)
    {
        var selected = new HashSet<WidgetFileItemViewModel>(hits.Where(i => !i.IsBucketHeader));

        foreach (var item in Items)
        {
            if (item.IsBucketHeader)
            {
                item.IsSelected = false;
                continue;
            }

            if (additive)
            {
                if (selected.Contains(item)) item.IsSelected = true;
            }
            else
            {
                item.IsSelected = selected.Contains(item);
            }
        }

        _selectionAnchor = null;
        NotifySelectionChanged();
    }

    public void SelectAll()
    {
        foreach (var item in Items)
        {
            item.IsSelected = !item.IsBucketHeader;
        }

        NotifySelectionChanged();
    }

    public void ClearSelection()
    {
        foreach (var item in Items)
        {
            item.IsSelected = false;
        }

        _selectionAnchor = null;
        NotifySelectionChanged();
    }

    public IReadOnlyList<WidgetFileItemViewModel> GetSelectedItems() =>
        Items.Where(i => i.IsSelected && !i.IsBucketHeader).ToList();

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
    }

    
    public void CopySelectedPaths()
    {
        var selected = GetSelectedItems();
        if (selected.Count == 0) return;

        _shell.CopyToClipboard(string.Join(Environment.NewLine, selected.Select(i => i.FullPath)));
    }

    
    public void OpenSelected()
    {
        foreach (var item in GetSelectedItems())
        {
            if (item.IsDirectory) _shell.OpenFolder(item.FullPath);
            else _shell.OpenPath(item.FullPath);
        }
    }

    
    public void HideSelected()
    {
        if (IsReadOnly || IsMyFiles || IsMyFolders) return;

        var selected = GetSelectedItems();
        if (selected.Count == 0) return;

        foreach (var item in selected)
        {
            if (!_layout.HiddenPaths.Contains(item.FullPath, StringComparer.OrdinalIgnoreCase))
            {
                _layout.HiddenPaths.Add(item.FullPath);
            }
        }

        _store.Save();
        LoadItems();
    }

    
    public void DeleteSelected()
    {
        if (IsReadOnly || IsMyFiles || IsMyFolders) return;

        var selected = GetSelectedItems();
        if (selected.Count == 0) return;

        if (!_dialogs.Confirm("删除到回收站", $"确定把选中的 {selected.Count} 项删除到回收站吗？")) return;

        var succeeded = 0;
        var failed = 0;

        foreach (var item in selected)
        {
            var ok = item.IsDirectory
                ? _recycleBin.DeleteDirectory(item.FullPath)
                : _recycleBin.DeleteFile(item.FullPath);

            if (ok) succeeded++;
            else failed++;
        }

        LoadItems();
    }

    
    public void UpdateLayout(double left, double top, double width, double height)
    {
        _layout.Left = left;
        _layout.Top = top;
        _layout.Width = width;
        _layout.Height = height;
        ScheduleSave();
    }

    
    public void PersistLayout() => _store.Save();

    
    public void HandleDrop(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || IsReadOnly) return;

        if (IsMyFiles || IsMyFolders)
        {
            HandleDropToRoot(paths);
            return;
        }

        _store.EnsureDirectory(_layout);

        if (!Directory.Exists(DirectoryPath))
        {
            return;
        }

        DropInto(DirectoryPath, paths);
        LoadItems();
    }

    private void HandleDropToRoot(IReadOnlyList<string> paths)
    {
        var root = DesktopGridLayout.GetRoot(_config.Settings);
        if (!Directory.Exists(root))
        {
            try
            {
                Directory.CreateDirectory(root);
            }
            catch (Exception)
            {
                return;
            }
        }

        var filtered = new List<string>();
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            var isDirectory = Directory.Exists(path);
            if (!isDirectory && !File.Exists(path)) continue;
            if (IsMyFiles && isDirectory) continue;
            if (IsMyFolders && !isDirectory) continue;
            filtered.Add(path);
        }

        if (filtered.Count == 0) return;

        DropInto(root, filtered);
        LoadItems();
    }

    private void DropInto(string destination, IReadOnlyList<string> paths)
    {
        var behavior = _config.Settings.DragInBehavior;

        foreach (var path in paths)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) continue;

                var isDirectory = Directory.Exists(path);
                if (!isDirectory && !File.Exists(path)) continue;

                if (IsSameOrUnder(path, destination)) continue;
                if (isDirectory && IsSameOrUnder(destination, path)) continue;

                var parent = Path.GetDirectoryName(path);
                if (string.Equals(
                        parent?.TrimEnd(Path.DirectorySeparatorChar),
                        destination.TrimEnd(Path.DirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var targetName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

                var outcome = behavior == DragInBehavior.Move
                    ? _fileOps.Move(path, Path.Combine(destination, targetName), isDirectory)
                    : _fileOps.CopyInto(path, destination, isDirectory);
            }
            catch (Exception)
            {
            }
        }
    }

    
    public void HidePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || IsReadOnly || IsMyFiles || IsMyFolders) return;

        if (!_layout.HiddenPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            _layout.HiddenPaths.Add(path);
            _store.Save();
        }

        LoadItems();
    }

    public void MapFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!Directory.Exists(path)) return;

        var existing = _store.Widgets.FirstOrDefault(w =>
            w.Kind == WidgetKind.FolderMap &&
            string.Equals(NormalizePath(w.Directory), NormalizePath(path), StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            _widgetManager.Show(existing);
            return;
        }

        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(name)) name = "文件夹映射";

        var layout = _store.Create(name, path, null, WidgetKind.FolderMap);
        layout.Title = name;
        _store.Save();
        _widgetManager.Show(layout);
        _widgetManager.RefreshAll();
    }

    public void RequestFolderMap(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        FolderMapRequested?.Invoke(this, path);
    }

    public void RequestFolderMapDirectory()
    {
        if (_layout.Kind != WidgetKind.FolderMap) return;
        FolderMapDirectoryRequested?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateMappedDirectory(string path)
    {
        if (_layout.Kind != WidgetKind.FolderMap) return;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

        _layout.Directory = NormalizePath(path);
        _store.Save();
        StartWatcher();
        LoadItems();
        OnPropertyChanged(nameof(DirectoryPath));
        OnPropertyChanged(nameof(DirectoryStateText));
        OnPropertyChanged(nameof(IsMappingUnavailable));
        OnPropertyChanged(nameof(EmptyText));
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    [RelayCommand]
    private void RechooseMapping()
    {
        RequestFolderMapDirectory();
    }

    [RelayCommand]
    private void ToggleCollapse()
    {
        if (IsPinned) return;

        IsCollapsed = !IsCollapsed;
    }

    [RelayCommand]
    private void ToggleLock()
    {
        _layout.IsLocked = !_layout.IsLocked;
        _store.Save();
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(LockGlyph));
        OnPropertyChanged(nameof(LockToolTip));
        OnPropertyChanged(nameof(LockMenuHeader));
    }

    [RelayCommand]
    private void TogglePin()
    {
        _layout.IsPinned = !_layout.IsPinned;
        if (_layout.IsPinned)
        {
            if (IsCollapsed) IsCollapsed = false;
            _layout.IsCollapsed = false;
        }

        _store.Save();
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(CanCollapse));
        OnPropertyChanged(nameof(PinToolTip));
        OnPropertyChanged(nameof(PinMenuHeader));
        OnPropertyChanged(nameof(CollapseMenuHeader));
    }

    [RelayCommand]
    private void ToggleViewMode()
    {
        _layout.ViewMode = _layout.ViewMode == WidgetViewMode.List
            ? WidgetViewMode.Grid
            : WidgetViewMode.List;
        _store.Save();
        OnPropertyChanged(nameof(IsListView));
        OnPropertyChanged(nameof(ViewToggleGlyph));
        OnPropertyChanged(nameof(ViewToggleToolTip));
        OnPropertyChanged(nameof(ViewMenuHeader));
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _searchText = string.Empty;
        _selectedTypeFilter = "全部";
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(SelectedTypeFilter));
        LoadItems();
    }

    [RelayCommand]
    private void Hide() => HideRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Refresh()
    {
        StartWatcher();
        LoadItems();
    }

    [RelayCommand]
    private void OpenDirectory()
    {
        if (IsMyFiles || IsMyFolders)
        {
            _shell.OpenFolder(DesktopGridLayout.GetRoot(_config.Settings));
            return;
        }

        if (!string.IsNullOrWhiteSpace(DirectoryPath) && Directory.Exists(DirectoryPath))
        {
            _shell.OpenFolder(DirectoryPath);
        }
    }

    [RelayCommand]
    private void SortByName() => SetSortMode(GridSortMode.Name);

    [RelayCommand]
    private void SortByModified() => SetSortMode(GridSortMode.Modified);

    [RelayCommand]
    private void SortBySize() => SetSortMode(GridSortMode.Size);

    private void SetSortMode(GridSortMode mode)
    {
        if (IsMyFiles) return;
        _layout.SortMode = mode;
        _store.Save();
        LoadItems();
    }

    private void StartWatcher()
    {
        StopWatcher();

        try
        {
            var path = IsMyFiles || IsMyFolders
                ? DesktopGridLayout.GetRoot(_config.Settings)
                : DirectoryPath;

            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                ScheduleWatcherRecovery();
                return;
            }

            _watcher = new FileSystemWatcher(path)
            {
                IncludeSubdirectories = IsMyFiles || IsMyFolders ? false : true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size
            };

            _watcher.Created += OnFileSystemChanged;
            _watcher.Deleted += OnFileSystemChanged;
            _watcher.Changed += OnFileSystemChanged;
            _watcher.Renamed += OnFileSystemChanged;
            _watcher.Error += OnWatcherError;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception)
        {
            ScheduleWatcherRecovery();
        }
    }

    private void StopWatcher()
    {
        if (_watcher is null) return;

        try
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Created -= OnFileSystemChanged;
            _watcher.Deleted -= OnFileSystemChanged;
            _watcher.Changed -= OnFileSystemChanged;
            _watcher.Renamed -= OnFileSystemChanged;
            _watcher.Error -= OnWatcherError;
            _watcher.Dispose();
        }
        catch (Exception)
        {
        }

        _watcher = null;
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        RequestRefresh();
        ScheduleWatcherRecovery();
    }

    private void ScheduleWatcherRecovery()
    {
        if (_disposed) return;

        _watcherRecoveryTimer ??= CreateTimer(TimeSpan.FromSeconds(5), () =>
        {
            _watcherRecoveryTimer!.Stop();
            if (_disposed) return;

            var path = IsMyFiles || IsMyFolders
                ? DesktopGridLayout.GetRoot(_config.Settings)
                : DirectoryPath;

            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                _watcherRecoveryTimer.Start();
                return;
            }

            StartWatcher();
            LoadItems();
        });

        _watcherRecoveryTimer.Stop();
        _watcherRecoveryTimer.Start();
    }

    private void OnFileSystemChanged(object sender, FileSystemEventArgs e)
    {
        if (_layout.Kind == WidgetKind.Files)
        {
            if (Directory.Exists(e.FullPath)) return;
            if (e.ChangeType == WatcherChangeTypes.Deleted) return;
            if (!File.Exists(e.FullPath)) return;
        }
        else if (_layout.Kind == WidgetKind.Folders)
        {
            if (File.Exists(e.FullPath)) return;
            if (e.ChangeType == WatcherChangeTypes.Deleted) return;
            if (!Directory.Exists(e.FullPath)) return;
        }

        RequestRefresh();
    }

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

        StopWatcher();

        _refreshTimer?.Stop();
        _saveTimer?.Stop();
        _watcherRecoveryTimer?.Stop();
        _refreshTimer = null;
        _saveTimer = null;
        _watcherRecoveryTimer = null;
    }
}
