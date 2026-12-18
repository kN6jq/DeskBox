using System.Windows.Media;
using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;

namespace DeskBox.Tests;

public sealed class TestConfigService : IConfigService
{
    public AppSettings Settings { get; } = new()
    {
        OrganizeRootDirectory = Path.Combine(Path.GetTempPath(), "DeskBox.Tests", Guid.NewGuid().ToString("N"))
    };

    public string AppDataDirectory { get; } = Path.Combine(Path.GetTempPath(), "DeskBox.Tests");

    public string HistoryDirectory => Path.Combine(AppDataDirectory, "history");

    public List<WidgetLayout> Widgets { get; } = new();

    public event EventHandler? SettingsChanged;

    public void SaveSettings() => SettingsChanged?.Invoke(this, EventArgs.Empty);

    public IReadOnlyList<WidgetLayout> LoadWidgets() => Widgets;

    public void SaveWidgets(IEnumerable<WidgetLayout> widgets)
    {
        Widgets.Clear();
        Widgets.AddRange(widgets);
    }
}

public sealed class TestShellService : IShellService
{
    public List<string> OpenedPaths { get; } = new();
    public List<string> OpenedFolders { get; } = new();
    public string? ClipboardText { get; private set; }
    public int ArrangeCount { get; private set; }

    public void OpenPath(string path) => OpenedPaths.Add(path);

    public void OpenFolder(string directory) => OpenedFolders.Add(directory);

    public void CopyToClipboard(string text) => ClipboardText = text;

    public void ArrangeDesktopIcons() => ArrangeCount++;
}

public sealed class TestIconService : IShellIconService
{
    public int Calls { get; private set; }

    public ImageSource? GetIcon(string path, bool isDirectory)
    {
        Calls++;
        return null;
    }
}

public sealed class TestFileOperationService : IFileOperationService
{
    public List<(string Source, string Target, bool IsDirectory)> Moves { get; } = new();

    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public string ResolveUniquePath(string desiredPath, bool isDirectory) => desiredPath;

    public MoveOutcome Move(string source, string target, bool isDirectory)
    {
        Moves.Add((source, target, isDirectory));
        return new MoveOutcome(true, target, false, null);
    }

    public MoveOutcome CopyInto(string source, string targetDirectory, bool isDirectory)
    {
        Moves.Add((source, targetDirectory, isDirectory));
        return new MoveOutcome(true, Path.Combine(targetDirectory, Path.GetFileName(source)), false, null);
    }
}

public sealed class TestRecycleBinService : IRecycleBinService
{
    public List<string> DeletedFiles { get; } = new();
    public List<string> DeletedDirectories { get; } = new();

    public bool DeleteFile(string path)
    {
        DeletedFiles.Add(path);
        return true;
    }

    public bool DeleteDirectory(string path)
    {
        DeletedDirectories.Add(path);
        return true;
    }
}

public sealed class TestDialogService : IDialogService
{
    public bool ConfirmResult { get; set; } = true;
    public List<string> Messages { get; } = new();

    public bool? ShowOrganizePreview(OrganizePreviewViewModel viewModel) => true;

    public void ShowResult(ResultViewModel viewModel)
    {
    }

    public bool? ShowSettings(SettingsViewModel viewModel) => true;

    public bool? ShowNewWidget(NewWidgetViewModel viewModel) => true;

    public bool Confirm(string title, string message) => ConfirmResult;

    public void ShowMessage(string title, string message) => Messages.Add($"{title}:{message}");

    public string? PromptText(string title, string label, string initialValue) => initialValue;

    public string? PickManifestFile(string historyDirectory) => null;
}

public sealed class TestWidgetHost : IWidgetHost
{
    public List<WidgetLayout> Shown { get; } = new();
    public List<WidgetLayout> Removed { get; } = new();
    public int RefreshCount { get; private set; }

    public void Show(WidgetLayout layout) => Shown.Add(layout);

    public void ShowAll()
    {
    }

    public void HideAll()
    {
    }

    public void Remove(WidgetLayout layout, bool deleteDirectory) => Removed.Add(layout);

    public void RefreshTitle(WidgetLayout layout)
    {
    }

    public void RefreshAll() => RefreshCount++;
}

public sealed class TempWorkspace : IDisposable
{
    public TempWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "DeskBox.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string PathOf(params string[] parts) => Path.Combine(new[] { Root }.Concat(parts).ToArray());

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        }
        catch
        {
        }
    }
}
