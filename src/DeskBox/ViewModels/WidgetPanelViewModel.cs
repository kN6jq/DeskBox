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

    private FileSystemWatcher? _watcher;
    private DispatcherTimer? _refreshTimer;
    private DispatcherTimer? _saveTimer;
    private WidgetFileItemViewModel? _selectionAnchor;
    private bool _suppressPersist;
    private bool _disposed;

    
    public event EventHandler? HideRequested;

    public WidgetPanelViewModel(
        WidgetLayout layout,
        IConfigService config,
        IWidgetStoreService store,
        IShellService shell,
        IShellIconService icons,
        IFileOperationService fileOps,
        IRecycleBinService recycleBin,
        IDialogService dialogs)
    {
        _layout = layout;
        _config = config;
        _store = store;
        _shell = shell;
        _icons = icons;
        _fileOps = fileOps;
        _recycleBin = recycleBin;
        _dialogs = dialogs;

        _isCollapsed = layout.IsCollapsed;

        LoadItems();
        StartWatcher();
    }

    public string Title => _layout.Title;

    public string DirectoryPath => _layout.Directory;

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
    }

    public string CollapseToolTip => IsCollapsed ? "展开" : "折叠";

    public string CountText => $"{Items.Count} 项";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CollapseGlyph))]
    [NotifyPropertyChangedFor(nameof(CollapseToolTip))]
    private bool _isCollapsed;

    public string CollapseGlyph => IsCollapsed ? "▸" : "▾";

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private bool _hasItems;

    public ObservableCollection<WidgetFileItemViewModel> Items { get; } = new();

    partial void OnIsCollapsedChanged(bool value)
    {
        _layout.IsCollapsed = value;
        if (!_suppressPersist) ScheduleSave();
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
            catch (Exception)
            {
            }
        }

        var sorted = SortEntries(entries);

        Items.Clear();
        foreach (var entry in sorted)
        {
            Items.Add(new WidgetFileItemViewModel(entry, this, _shell, _icons));
        }

        HasItems = Items.Count > 0;
        _selectionAnchor = null;
        OnPropertyChanged(nameof(CountText));
        NotifySelectionChanged();
    }

    private IEnumerable<FileEntry> SortEntries(IEnumerable<FileEntry> entries)
    {
        var ordered = entries.OrderByDescending(e => e.IsDirectory);

        return _layout.SortMode switch
        {
            GridSortMode.Modified => ordered.ThenByDescending(e => e.Modified).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            GridSortMode.Size => ordered.ThenByDescending(e => e.Size).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => ordered.ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
        };
    }

    
    public int SelectedCount => Items.Count(i => i.IsSelected);

    public bool HasSelection => Items.Any(i => i.IsSelected);

    
    public void SelectItem(WidgetFileItemViewModel? item)
    {
        foreach (var existing in Items)
        {
            existing.IsSelected = ReferenceEquals(existing, item);
        }

        _selectionAnchor = item;
        NotifySelectionChanged();
    }

    
    public void HandleItemClick(WidgetFileItemViewModel item, bool ctrl, bool shift)
    {
        if (shift && _selectionAnchor is not null)
        {
            var start = Items.IndexOf(_selectionAnchor);
            var end = Items.IndexOf(item);
            if (start >= 0 && end >= 0)
            {
                if (start > end) (start, end) = (end, start);
                for (var i = 0; i < Items.Count; i++)
                {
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
        var selected = new HashSet<WidgetFileItemViewModel>(hits);

        foreach (var item in Items)
        {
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
            item.IsSelected = true;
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
        Items.Where(i => i.IsSelected).ToList();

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
        if (paths.Count == 0) return;

        _store.EnsureDirectory(_layout);

        if (!Directory.Exists(DirectoryPath))
        {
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
            catch (Exception)
            {
                failed++;
            }
        }

        LoadItems();
    }

    
    public void HidePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        if (!_layout.HiddenPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            _layout.HiddenPaths.Add(path);
            _store.Save();
        }

        LoadItems();
    }

    [RelayCommand]
    private void ToggleCollapse() => IsCollapsed = !IsCollapsed;

    [RelayCommand]
    private void Hide() => HideRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Refresh()
    {
        LoadItems();
    }

    [RelayCommand]
    private void OpenDirectory() => _shell.OpenFolder(DirectoryPath);

    [RelayCommand]
    private void SortByName() => SetSortMode(GridSortMode.Name);

    [RelayCommand]
    private void SortByModified() => SetSortMode(GridSortMode.Modified);

    [RelayCommand]
    private void SortBySize() => SetSortMode(GridSortMode.Size);

    private void SetSortMode(GridSortMode mode)
    {
        _layout.SortMode = mode;
        _store.Save();
        LoadItems();
    }

    private void StartWatcher()
    {
        try
        {
            if (!Directory.Exists(DirectoryPath)) return;

            _watcher = new FileSystemWatcher(DirectoryPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size
            };

            _watcher.Created += OnFileSystemChanged;
            _watcher.Deleted += OnFileSystemChanged;
            _watcher.Changed += OnFileSystemChanged;
            _watcher.Renamed += OnFileSystemChanged;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception)
        {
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
            catch (Exception)
            {
            }

            _watcher = null;
        }

        _refreshTimer?.Stop();
        _saveTimer?.Stop();
        _refreshTimer = null;
        _saveTimer = null;
    }
}
