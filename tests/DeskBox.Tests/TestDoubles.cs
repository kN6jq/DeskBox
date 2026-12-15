using System.IO;
using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;

namespace DeskBox.Tests;

/// <summary>测试用配置服务：不写磁盘。</summary>
internal sealed class FakeConfigService : IConfigService
{
    public FakeConfigService(AppSettings settings, string appDataDirectory)
    {
        Settings = settings;
        AppDataDirectory = appDataDirectory;
        HistoryDirectory = Path.Combine(appDataDirectory, "history");
        Directory.CreateDirectory(HistoryDirectory);
    }

    public AppSettings Settings { get; }

    public string AppDataDirectory { get; }

    public string HistoryDirectory { get; }

    public event EventHandler? SettingsChanged;

    /// <summary>最近一次保存的小窗列表（用于断言持久化调用）。</summary>
    public List<WidgetLayout>? SavedWidgets { get; private set; }

    public void SaveSettings() => SettingsChanged?.Invoke(this, EventArgs.Empty);

    public IReadOnlyList<WidgetLayout> LoadWidgets() => Array.Empty<WidgetLayout>();

    public void SaveWidgets(IEnumerable<WidgetLayout> widgets) => SavedWidgets = widgets.ToList();
}

/// <summary>测试用桌面位置提供者。</summary>
internal sealed class FakeDesktopLocations : IDesktopLocations
{
    private readonly List<DesktopLocation> _locations;

    public FakeDesktopLocations(params DesktopLocation[] locations) => _locations = locations.ToList();

    public IReadOnlyList<DesktopLocation> GetDesktopDirectories() => _locations;
}

/// <summary>测试用回收站（仅用于不存在跨盘回退的场景）。</summary>
internal sealed class FakeRecycleBin : IRecycleBinService
{
    public List<string> DeletedPaths { get; } = new();

    public bool DeleteFile(string path)
    {
        DeletedPaths.Add(path);
        return true;
    }

    public bool DeleteDirectory(string path)
    {
        DeletedPaths.Add(path);
        return true;
    }
}

internal sealed class FakeShellService : IShellService
{
    public int ArrangeDesktopCalls { get; private set; }

    public void OpenPath(string path) { }
    public void OpenFolder(string directory) { }
    public void RevealInExplorer(string path) { }
    public void CopyToClipboard(string text) { }
    public void ArrangeDesktopIcons() => ArrangeDesktopCalls++;
}

internal sealed class FakeIconService : IShellIconService
{
    public System.Windows.Media.ImageSource? GetSmallIcon(string path, bool isDirectory) => null;
}

internal sealed class FakeRecentFilesService : IRecentFilesService
{
    public IReadOnlyList<string> GetRecentTargets(int maxItems = 40) => Array.Empty<string>();
}

internal sealed class FakeAutostartService : IAutostartService
{
    public bool IsEnabled { get; private set; }

    public void SetEnabled(bool enabled) => IsEnabled = enabled;
}

internal sealed class FakeWidgetHost : IWidgetHost
{
    public List<WidgetLayout> Shown { get; } = new();

    public List<WidgetLayout> Removed { get; } = new();

    /// <summary>每次删除窗格时用户选择的「是否同时删除目录」。</summary>
    public List<bool> RemoveDirectoryFlags { get; } = new();

    public void Show(WidgetLayout layout) => Shown.Add(layout);

    public void ShowAll() { }

    public void HideAll() { }

    public void Remove(WidgetLayout layout, bool deleteDirectory)
    {
        Removed.Add(layout);
        RemoveDirectoryFlags.Add(deleteDirectory);
    }

    public void RefreshTitle(WidgetLayout layout) { }
}

internal sealed class FakeDialogService : IDialogService
{
    public bool PreviewResult { get; set; } = true;

    public bool ConfirmResult { get; set; } = true;

    public ResultViewModel? LastResult { get; private set; }

    public List<string> Messages { get; } = new();

    public bool? ShowOrganizePreview(OrganizePreviewViewModel viewModel) => PreviewResult;

    public void ShowResult(ResultViewModel viewModel) => LastResult = viewModel;

    public bool? ShowSettings(SettingsViewModel viewModel) => true;

    public bool? ShowNewWidget(NewWidgetViewModel viewModel) => true;

    public bool Confirm(string title, string message) => ConfirmResult;

    public void ShowMessage(string title, string message) => Messages.Add($"{title}:{message}");

    public string? PromptText(string title, string label, string initialValue) => initialValue;

    public string? PickManifestFile(string historyDirectory) => null;
}
