using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;

namespace DeskBox.ViewModels;




public sealed partial class MainViewModel : ObservableObject
{
    private readonly IDesktopOrganizerService _organizer;
    private readonly IManifestService _manifests;
    private readonly IConfigService _config;
    private readonly IShellService _shell;
    private readonly IWidgetStoreService _store;
    private readonly IWidgetHost _widgetManager;
    private readonly IDialogService _dialogs;
    private readonly IAutostartService _autostart;
    private readonly Action _exitApplication;

    public MainViewModel(
        IDesktopOrganizerService organizer,
        IManifestService manifests,
        IConfigService config,
        IShellService shell,
        IWidgetStoreService store,
        IWidgetHost widgetManager,
        IDialogService dialogs,
        IAutostartService autostart,
        Action exitApplication)
    {
        _organizer = organizer;
        _manifests = manifests;
        _config = config;
        _shell = shell;
        _store = store;
        _widgetManager = widgetManager;
        _dialogs = dialogs;
        _autostart = autostart;
        _exitApplication = exitApplication;

        _store.Widgets.CollectionChanged += OnWidgetsChanged;
    }

    public ObservableCollection<WidgetLayout> Widgets => _store.Widgets;

    public bool HasWidgets => Widgets.Count > 0;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private bool _isBusy;

    private void OnWidgetsChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(HasWidgets));

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task OrganizeAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        StatusText = "正在扫描桌面…";

        try
        {
            var root = DesktopGridLayout.GetRoot(_config.Settings);
            DesktopGridLayout.EnsureRoot(root);

            var targets = new OrganizeTargets { RootDirectory = root };

            var entries = await Task.Run(() => _organizer.Scan(targets));
            var plan = await Task.Run(() => _organizer.BuildPlan(entries, targets));

            if (plan.Items.Count == 0)
            {
                StatusText = "没有可整理的项目";
                _dialogs.ShowMessage("整理桌面", plan.Skipped.Count > 0
                    ? $"没有可整理的项目。\n保留在桌面：{plan.Skipped.Count} 项。"
                    : "没有可整理的项目。");
                return;
            }

            var preview = new OrganizePreviewViewModel(plan);
            if (_dialogs.ShowOrganizePreview(preview) != true)
            {
                StatusText = "已取消整理";
                return;
            }

            StatusText = "正在移动文件…";
            var result = await Task.Run(() => _organizer.Execute(plan));

            
            var grids = EnsureCategoryGrids(root, result);
            _store.Save();
            foreach (var grid in grids)
            {
                _widgetManager.Show(grid);
            }

            OnPropertyChanged(nameof(Widgets));
            StatusText = $"整理完成：成功 {result.Succeeded}，跳过 {result.Skipped}，失败 {result.Failed}";
            ArrangeDesktopIcons();
            await ShowOrganizeResultWithRetryAsync(root, result);
        }
        catch (Exception ex)
        {
            StatusText = "整理失败";
            _dialogs.ShowMessage("整理失败", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    
    private async Task ShowOrganizeResultWithRetryAsync(string root, OrganizeResult result)
    {
        var viewModel = ResultViewModel.FromOrganize(result);
        _dialogs.ShowResult(viewModel);

        while (viewModel.RetryRequested && viewModel.RetryableCount > 0)
        {
            StatusText = "正在重试失败项…";
            var retryResult = await Task.Run(() => _organizer.RetryFailed(result.Manifest));

            var grids = EnsureCategoryGrids(root, retryResult);
            _store.Save();
            foreach (var grid in grids)
            {
                _widgetManager.Show(grid);
            }

            OnPropertyChanged(nameof(Widgets));
            StatusText = $"重试完成：成功 {retryResult.Succeeded}，跳过 {retryResult.Skipped}，失败 {retryResult.Failed}";
            ArrangeDesktopIcons();

            result = retryResult;
            viewModel = ResultViewModel.FromOrganize(result);
            _dialogs.ShowResult(viewModel);
        }
    }

    
    private List<WidgetLayout> EnsureCategoryGrids(string root, OrganizeResult result)
    {
        var grids = new List<WidgetLayout>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var categories = result.Manifest.Entries
            .Where(e => e.Status == "已移动" && !string.IsNullOrWhiteSpace(e.Target))
            .Select(e => Path.GetDirectoryName(e.Target) ?? string.Empty)
            .Where(d => !string.IsNullOrWhiteSpace(d) && IsUnder(d, root))
            .Select(d => Path.GetFileName(d.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(CategoryOrderIndex)
            .ToList();

        foreach (var category in categories)
        {
            if (!seen.Add(category)) continue;
            grids.Add(GetOrCreateCategoryGrid(root, category, out _));
        }

        if (grids.Count > 0)
        {
            DesktopGridLayout.EnsureRoot(root);
        }

        return grids;
    }

    
    private WidgetLayout GetOrCreateCategoryGrid(string root, string category, out bool created)
    {
        var directory = DesktopGridLayout.GetCategoryDirectory(root, category);

        
        var layout = _store.Widgets.FirstOrDefault(w =>
            string.Equals(NormalizePath(w.Directory), NormalizePath(directory), StringComparison.OrdinalIgnoreCase));

        created = layout is null;

        if (layout is null)
        {
            layout = _store.Create(category, directory, category);

            var slot = _store.Widgets.Count - 1;
            layout.Left = 80 + (slot % 3) * 390;
            layout.Top = 80 + (slot / 3) * 350;
        }
        else
        {
            _store.EnsureDirectory(layout);
        }

        return layout;
    }

    
    public void HandleAutoOrganized(string category)
    {
        if (string.IsNullOrWhiteSpace(category)) return;

        var root = DesktopGridLayout.GetRoot(_config.Settings);
        var grid = GetOrCreateCategoryGrid(root, category, out var created);
        _store.Save();

        if (created)
        {
            _widgetManager.Show(grid);
        }

        OnPropertyChanged(nameof(Widgets));
        StatusText = created
            ? $"已自动归类并创建「{category}」格子"
            : $"已自动归类到「{category}」格子";
    }

    private static int CategoryOrderIndex(string category)
    {
        for (var i = 0; i < DesktopGridLayout.CategoryOrder.Count; i++)
        {
            if (string.Equals(DesktopGridLayout.CategoryOrder[i], category, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return DesktopGridLayout.CategoryOrder.Count;
    }

    private static string NormalizePath(string path)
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

    private static bool IsUnder(string path, string root)
    {
        try
        {
            var p = NormalizePath(path);
            var r = NormalizePath(root);
            return p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                   p.Equals(r, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    [RelayCommand]
    private void RestoreLast()
    {
        var latest = _manifests.LoadLatest();
        if (latest is null)
        {
            _dialogs.ShowMessage("还原整理", "还没有整理记录可还原。");
            return;
        }

        var pending = BuildPendingRestore(latest);
        RestoreRecord(pending);
    }

    
    
    
    
    private ManifestRecord BuildPendingRestore(ManifestRecord latest)
    {
        var combined = new ManifestRecord
        {
            Timestamp = latest.Timestamp,
            RootDirectory = latest.RootDirectory,
            FolderTarget = latest.FolderTarget,
            FileTarget = latest.FileTarget
        };

        var records = _manifests.ListHistory()
            .Select(h => _manifests.Load(h.FilePath))
            .Where(r => r is not null && HasSameTargets(r, latest))
            .Reverse()
            .ToList();

        foreach (var record in records)
        {
            foreach (var entry in record!.Entries)
            {
                if (entry.Status != "已移动") continue;
                if (!TargetExists(entry)) continue;
                if (combined.Entries.Any(e =>
                        string.Equals(e.Target, entry.Target, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                combined.Entries.Add(entry);
            }
        }

        return combined;
    }

    private static bool HasSameTargets(ManifestRecord a, ManifestRecord b)
    {
        
        if (!string.IsNullOrWhiteSpace(a.RootDirectory) || !string.IsNullOrWhiteSpace(b.RootDirectory))
        {
            return string.Equals(a.RootDirectory, b.RootDirectory, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(a.FolderTarget, b.FolderTarget, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(a.FileTarget, b.FileTarget, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TargetExists(ManifestEntry entry) =>
        entry.Kind == OrganizeKind.Folder ? Directory.Exists(entry.Target) : File.Exists(entry.Target);

    [RelayCommand]
    private void RestoreFromFile()
    {
        var path = _dialogs.PickManifestFile(_config.HistoryDirectory);
        if (string.IsNullOrWhiteSpace(path)) return;

        var record = _manifests.Load(path);
        if (record is null)
        {
            _dialogs.ShowMessage("还原整理", "无法读取该操作清单。");
            return;
        }

        RestoreRecord(record);
    }

    private void RestoreRecord(ManifestRecord record)
    {
        if (record.Entries.Count > 0 &&
            !_dialogs.Confirm("还原整理",
                $"将 {record.Entries.Count} 项从格子移回桌面原位？\n" +
                "同名不覆盖，已被删除或移动的项目会跳过。"))
        {
            return;
        }

        var result = record.Entries.Count > 0 ? _organizer.Restore(record) : new RestoreResult();

        
        var leftoverCount = CountPaneLeftovers(record);
        if (leftoverCount > 0 && _dialogs.Confirm("清理格子",
                $"格子中还有 {leftoverCount} 项没有对应的整理记录，是否一并移回桌面？"))
        {
            foreach (var directory in GetPaneDirectories(record))
            {
                MergeRestore(result, _organizer.RestoreLeftovers(directory));
            }
        }

        if (result.Restored + result.Skipped + result.Failed == 0)
        {
            StatusText = "没有可还原的项目";
            if (leftoverCount == 0)
            {
                _dialogs.ShowMessage("还原整理", "格子中没有可还原的项目。");
            }

            return;
        }

        StatusText = $"还原完成：成功 {result.Restored}，跳过 {result.Skipped}，失败 {result.Failed}";
        ArrangeDesktopIcons();
        _dialogs.ShowResult(ResultViewModel.FromRestore(result, record));
    }

    
    private void ArrangeDesktopIcons()
    {
        _shell.ArrangeDesktopIcons();
        _ = ArrangeDesktopIconsLaterAsync();
    }

    private async Task ArrangeDesktopIconsLaterAsync()
    {
        try
        {
            await Task.Delay(900).ConfigureAwait(false);
            _shell.ArrangeDesktopIcons();
        }
        catch (Exception)
        {
        }
    }

    private static void MergeRestore(RestoreResult target, RestoreResult extra)
    {
        target.Restored += extra.Restored;
        target.Skipped += extra.Skipped;
        target.Failed += extra.Failed;
        target.Entries.AddRange(extra.Entries);
    }

    private static IEnumerable<string> GetPaneDirectories(ManifestRecord record)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(record.RootDirectory) && Directory.Exists(record.RootDirectory))
        {
            foreach (var directory in Directory.GetDirectories(record.RootDirectory))
            {
                if (seen.Add(directory)) yield return directory;
            }
        }

        if (!string.IsNullOrWhiteSpace(record.FolderTarget) && seen.Add(record.FolderTarget))
        {
            yield return record.FolderTarget;
        }

        if (!string.IsNullOrWhiteSpace(record.FileTarget) && seen.Add(record.FileTarget))
        {
            yield return record.FileTarget;
        }

        foreach (var entry in record.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Target)) continue;

            var directory = Path.GetDirectoryName(entry.Target);
            if (!string.IsNullOrWhiteSpace(directory) && seen.Add(directory) && Directory.Exists(directory))
            {
                yield return directory;
            }
        }
    }

    private static int CountPaneLeftovers(ManifestRecord record)
    {
        var total = 0;

        foreach (var directory in GetPaneDirectories(record))
        {
            if (!Directory.Exists(directory)) continue;

            try
            {
                total += Directory.EnumerateFileSystemEntries(directory)
                    .Count(p => !Path.GetFileName(p)
                        .Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception)
            {
            }
        }

        return total;
    }

    [RelayCommand]
    private void OpenHistory() => _shell.OpenFolder(_config.HistoryDirectory);

    [RelayCommand]
    private void OpenSettings()
    {
        var settingsVm = new SettingsViewModel(_config, _autostart);
        if (_dialogs.ShowSettings(settingsVm) == true)
        {
            StatusText = "设置已保存";
        }
    }

    [RelayCommand]
    private void NewWidget()
    {
        var root = DesktopGridLayout.GetRoot(_config.Settings);
        var suggestedDirectory = Path.Combine(root, $"自定义{_store.Widgets.Count + 1}");

        var vm = new NewWidgetViewModel($"自定义 {_store.Widgets.Count + 1}", suggestedDirectory);
        if (_dialogs.ShowNewWidget(vm) != true) return;

        var layout = _store.Create(vm.Title,
            string.IsNullOrWhiteSpace(vm.Directory) ? null : vm.Directory);

        
        var defaultRoot = DesktopGridLayout.GetDefaultRoot();
        if (IsUnder(layout.Directory, defaultRoot))
        {
            DesktopGridLayout.EnsureRoot(defaultRoot);
        }

        _widgetManager.Show(layout);
        OnPropertyChanged(nameof(Widgets));

        StatusText = $"已创建「{layout.Title}」，绑定目录：{layout.Directory}";
    }

    [RelayCommand]
    private void ShowWidget(WidgetLayout? layout)
    {
        if (layout is null) return;
        _widgetManager.Show(layout);
        StatusText = $"已显示「{layout.Title}」";
    }

    [RelayCommand]
    private void RenameWidget(WidgetLayout? layout)
    {
        if (layout is null) return;

        var name = _dialogs.PromptText("重命名格子", "格子名称", layout.Title);
        if (string.IsNullOrWhiteSpace(name)) return;

        layout.Title = name.Trim();
        _store.Save();
        _widgetManager.RefreshTitle(layout);
        OnPropertyChanged(nameof(Widgets));
        StatusText = "已重命名格子";
    }

    [RelayCommand]
    private void RemoveWidget(WidgetLayout? layout)
    {
        if (layout is null) return;

        if (!_dialogs.Confirm("删除格子",
                $"删除格子「{layout.Title}」？\n格子会从程序里移除。"))
        {
            return;
        }

        var deleteDirectory = false;

        if (Directory.Exists(layout.Directory))
        {
            var count = CountEntries(layout.Directory);
            var detail = count > 0
                ? $"目录中还有 {count} 项，会一起移入回收站（可从回收站还原）。"
                : "目录是空的。";

            deleteDirectory = _dialogs.Confirm("删除目录",
                $"是否同时把格子目录移入回收站？\n\n{layout.Directory}\n\n{detail}\n\n" +
                "选择「否」只删除格子，目录与文件保留。");
        }

        _widgetManager.Remove(layout, deleteDirectory);

        OnPropertyChanged(nameof(Widgets));
        StatusText = deleteDirectory
            ? $"已删除「{layout.Title}」，目录已移入回收站"
            : $"已删除「{layout.Title}」";
    }

    private static int CountEntries(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).Count();
        }
        catch (Exception)
        {
            return 0;
        }
    }

    [RelayCommand]
    private void ShowAllWidgets() => _widgetManager.ShowAll();

    [RelayCommand]
    private void HideAllWidgets() => _widgetManager.HideAll();

    [RelayCommand]
    private void Exit() => _exitApplication();
}
