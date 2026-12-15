using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;

namespace DeskBox.ViewModels;

/// <summary>
/// 管理主窗 ViewModel：整理桌面、还原、历史、小窗管理与设置入口。
/// </summary>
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

        _selectedFolderPane = FindPane(config.Settings.FolderPaneId);
        _selectedFilePane = FindPane(config.Settings.FilePaneId);

        _store.Widgets.CollectionChanged += OnWidgetsChanged;
    }

    public ObservableCollection<WidgetLayout> Widgets => _store.Widgets;

    public bool HasWidgets => Widgets.Count > 0;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>桌面文件夹移入的目标窗格（内部状态，不提供界面选择）。</summary>
    [ObservableProperty]
    private WidgetLayout? _selectedFolderPane;

    /// <summary>桌面文件移入的目标窗格（内部状态，不提供界面选择）。</summary>
    [ObservableProperty]
    private WidgetLayout? _selectedFilePane;

    partial void OnSelectedFolderPaneChanged(WidgetLayout? value)
    {
        _config.Settings.FolderPaneId = value?.Id ?? string.Empty;
        _config.SaveSettings();
    }

    partial void OnSelectedFilePaneChanged(WidgetLayout? value)
    {
        _config.Settings.FilePaneId = value?.Id ?? string.Empty;
        _config.SaveSettings();
    }

    private WidgetLayout? FindPane(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return Widgets.FirstOrDefault(w =>
            string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private void OnWidgetsChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(HasWidgets));

        // 窗格被删除后清空选择（会同步清掉持久化的 Id）
        if (SelectedFolderPane is not null && !Widgets.Contains(SelectedFolderPane))
        {
            SelectedFolderPane = null;
        }

        if (SelectedFilePane is not null && !Widgets.Contains(SelectedFilePane))
        {
            SelectedFilePane = null;
        }
    }

    /// <summary>确保两个目标窗格存在；缺失时自动创建（已存在同名窗格则直接选用）。</summary>
    private bool EnsureTargetPanes()
    {
        if (SelectedFolderPane is not null && SelectedFilePane is not null) return true;

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var created = new List<string>();

        if (SelectedFolderPane is null)
        {
            var existing = Widgets.FirstOrDefault(w =>
                string.Equals(w.Title, "桌面文件夹", StringComparison.OrdinalIgnoreCase));

            SelectedFolderPane = existing ?? _store.Create("桌面文件夹", Path.Combine(documents, "DeskBox", "桌面文件夹"));
            if (existing is null) created.Add("桌面文件夹");
            _widgetManager.Show(SelectedFolderPane);
        }

        if (SelectedFilePane is null)
        {
            var existing = Widgets.FirstOrDefault(w =>
                string.Equals(w.Title, "桌面文件", StringComparison.OrdinalIgnoreCase));

            SelectedFilePane = existing ?? _store.Create("桌面文件", Path.Combine(documents, "DeskBox", "桌面文件"));
            if (existing is null) created.Add("桌面文件");
            _widgetManager.Show(SelectedFilePane);
        }

        OnPropertyChanged(nameof(Widgets));

        if (created.Count > 0)
        {
            StatusText = $"已自动创建窗格：{string.Join("、", created)}";
        }

        return true;
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task OrganizeAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        StatusText = "正在扫描桌面…";

        try
        {
            if (!EnsureTargetPanes())
            {
                IsBusy = false;
                return;
            }

            var folderPane = SelectedFolderPane!;
            var filePane = SelectedFilePane!;

            _store.EnsureDirectory(folderPane);
            _store.EnsureDirectory(filePane);

            var targets = new OrganizeTargets
            {
                FolderDirectory = folderPane.Directory,
                FileDirectory = filePane.Directory,
                GroupFilesByType = _config.Settings.GroupFilesByType
            };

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

            StatusText = $"整理完成：成功 {result.Succeeded}，跳过 {result.Skipped}，失败 {result.Failed}";
            ArrangeDesktopIcons();
            _dialogs.ShowResult(ResultViewModel.FromOrganize(result));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Main] 整理失败: {ex}");
            StatusText = "整理失败";
            _dialogs.ShowMessage("整理失败", ex.Message);
        }
        finally
        {
            IsBusy = false;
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

    /// <summary>
    /// 合并所有目标窗格一致的整理清单，把仍留在窗格中的项目一起还原，
    /// 避免多次整理后只还原最后一批、旧批次继续留在窗格。
    /// </summary>
    private ManifestRecord BuildPendingRestore(ManifestRecord latest)
    {
        var combined = new ManifestRecord
        {
            Timestamp = latest.Timestamp,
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

    private static bool HasSameTargets(ManifestRecord a, ManifestRecord b) =>
        string.Equals(a.FolderTarget, b.FolderTarget, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.FileTarget, b.FileTarget, StringComparison.OrdinalIgnoreCase);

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
                $"将 {record.Entries.Count} 项从窗格移回桌面原位？\n" +
                "同名不覆盖，已被删除或移动的项目会跳过。"))
        {
            return;
        }

        var result = record.Entries.Count > 0 ? _organizer.Restore(record) : new RestoreResult();

        // 清单之外残留在窗格里的项目（历史清单缺失或手动拖入），询问后一并移回桌面
        var leftoverCount = CountPaneLeftovers(record);
        if (leftoverCount > 0 && _dialogs.Confirm("清理窗格",
                $"窗格中还有 {leftoverCount} 项没有对应的整理记录，是否一并移回桌面？"))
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
                _dialogs.ShowMessage("还原整理", "窗格中没有可还原的项目。");
            }

            return;
        }

        StatusText = $"还原完成：成功 {result.Restored}，跳过 {result.Skipped}，失败 {result.Failed}";
        ArrangeDesktopIcons();
        _dialogs.ShowResult(ResultViewModel.FromRestore(result, record));
    }

    /// <summary>整理/还原后重排桌面图标；资源管理器移除图标有延迟，稍后再补一次。</summary>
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
        catch (Exception ex)
        {
            Debug.WriteLine($"[Main] 延迟重排桌面图标失败: {ex.Message}");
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

        if (!string.IsNullOrWhiteSpace(record.FolderTarget) && seen.Add(record.FolderTarget))
        {
            yield return record.FolderTarget;
        }

        if (!string.IsNullOrWhiteSpace(record.FileTarget) && seen.Add(record.FileTarget))
        {
            yield return record.FileTarget;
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
            catch (Exception ex)
            {
                Debug.WriteLine($"[Main] 统计窗格剩余项失败 {directory}: {ex.Message}");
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
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var suggestedDirectory = Path.Combine(documents, "DeskBox", $"窗格{_store.Widgets.Count + 1}");

        var vm = new NewWidgetViewModel($"窗格 {_store.Widgets.Count + 1}", suggestedDirectory);
        if (_dialogs.ShowNewWidget(vm) != true) return;

        var layout = _store.Create(vm.Title,
            string.IsNullOrWhiteSpace(vm.Directory) ? null : vm.Directory);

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

        var name = _dialogs.PromptText("重命名窗格", "窗格名称", layout.Title);
        if (string.IsNullOrWhiteSpace(name)) return;

        layout.Title = name.Trim();
        _store.Save();
        _widgetManager.RefreshTitle(layout);
        OnPropertyChanged(nameof(Widgets));
        StatusText = "已重命名窗格";
    }

    [RelayCommand]
    private void RemoveWidget(WidgetLayout? layout)
    {
        if (layout is null) return;

        if (!_dialogs.Confirm("删除窗格",
                $"删除窗格「{layout.Title}」？\n窗格会从程序里移除。"))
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
                $"是否同时把窗格目录移入回收站？\n\n{layout.Directory}\n\n{detail}\n\n" +
                "选择「否」只删除窗格，目录与文件保留。");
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
