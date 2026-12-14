using System.IO;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;
using Xunit;

namespace DeskBox.Tests;

/// <summary>整理命令端到端：桌面文件/文件夹移入对应窗格（移动而非复制）。</summary>
public sealed class MainViewModelOrganizeTests
{
    private sealed class Context
    {
        public required MainViewModel Vm { get; init; }
        public required WidgetStoreService Store { get; init; }
        public required FakeConfigService Config { get; init; }
        public required FakeDialogService Dialogs { get; init; }
        public required FakeWidgetHost Host { get; init; }
        public required FakeShellService Shell { get; init; }
        public required string Desktop { get; init; }
        public required string FolderPaneDirectory { get; init; }
        public required string FilePaneDirectory { get; init; }
    }

    private static Context CreateContext(TempDirectory temp, bool preconfigurePanes = true)
    {
        var desktop = temp.CreateDirectory("Desktop");
        var folderPaneDirectory = temp.CreateDirectory("panes\\桌面文件夹");
        var filePaneDirectory = temp.CreateDirectory("panes\\桌面文件");

        var settings = new AppSettings { IncludeCommonDesktop = false };
        var config = new FakeConfigService(settings, temp.CreateDirectory("appdata"));
        var store = new WidgetStoreService(config);

        if (preconfigurePanes)
        {
            var folderPane = store.Create("桌面文件夹", folderPaneDirectory);
            var filePane = store.Create("桌面文件", filePaneDirectory);
            config.Settings.FolderPaneId = folderPane.Id;
            config.Settings.FilePaneId = filePane.Id;
        }

        var recycleBin = new FakeRecycleBin();
        var fileOps = new FileOperationService(recycleBin);
        var manifests = new ManifestService(config);
        var locations = new FakeDesktopLocations(new DesktopLocation(desktop, false));
        var organizer = new DesktopOrganizerService(config, locations, fileOps, manifests);

        var shell = new FakeShellService();
        var icons = new FakeIconService();
        var dialogs = new FakeDialogService();
        var host = new FakeWidgetHost();

        var vm = new MainViewModel(
            organizer, manifests, config, shell, store, host,
            dialogs, new FakeAutostartService(), () => { });

        return new Context
        {
            Vm = vm,
            Store = store,
            Config = config,
            Dialogs = dialogs,
            Host = host,
            Shell = shell,
            Desktop = desktop,
            FolderPaneDirectory = folderPaneDirectory,
            FilePaneDirectory = filePaneDirectory
        };
    }

    [Fact]
    public async Task Organize_文件与文件夹分别移入窗格_桌面不再保留()
    {
        using var temp = new TempDirectory();
        var context = CreateContext(temp);

        var file = Path.Combine(context.Desktop, "报告.txt");
        var folder = Path.Combine(context.Desktop, "项目");
        var shortcut = Path.Combine(context.Desktop, "快捷方式.lnk");
        File.WriteAllText(file, "doc");
        Directory.CreateDirectory(folder);
        File.WriteAllText(shortcut, "lnk");

        await context.Vm.OrganizeCommand.ExecuteAsync(null);

        Assert.False(File.Exists(file));
        Assert.True(File.Exists(Path.Combine(context.FilePaneDirectory, "报告.txt")));
        Assert.False(Directory.Exists(folder));
        Assert.True(Directory.Exists(Path.Combine(context.FolderPaneDirectory, "项目")));
        Assert.True(File.Exists(shortcut));
        Assert.Contains("整理完成", context.Vm.StatusText);
        Assert.NotNull(context.Dialogs.LastResult);
        Assert.NotNull(context.Config.SavedWidgets);
    }

    [Fact]
    public async Task Organize_未配置窗格时自动创建两个窗格()
    {
        using var temp = new TempDirectory();
        var context = CreateContext(temp, preconfigurePanes: false);

        // 不弹确认也要自动创建（默认行为）
        context.Dialogs.ConfirmResult = false;

        File.WriteAllText(Path.Combine(context.Desktop, "文件.txt"), "f");
        Directory.CreateDirectory(Path.Combine(context.Desktop, "文件夹"));

        await context.Vm.OrganizeCommand.ExecuteAsync(null);

        Assert.Equal(2, context.Store.Widgets.Count);
        Assert.Contains(context.Store.Widgets, w => w.Title == "桌面文件");
        Assert.Contains(context.Store.Widgets, w => w.Title == "桌面文件夹");
        Assert.Equal(2, context.Host.Shown.Count);
        Assert.False(File.Exists(Path.Combine(context.Desktop, "文件.txt")));
        Assert.False(Directory.Exists(Path.Combine(context.Desktop, "文件夹")));
        Assert.NotNull(context.Dialogs.LastResult);
    }

    [Fact]
    public void 选择窗格会持久化Id()
    {
        using var temp = new TempDirectory();
        var context = CreateContext(temp);
        var extra = context.Store.Create("另一个窗格", temp.CreateDirectory("panes\\另一个"));

        context.Vm.SelectedFilePane = extra;

        Assert.Equal(extra.Id, context.Config.Settings.FilePaneId);
    }

    [Fact]
    public async Task Restore_清理无清单记录的窗格残留项()
    {
        using var temp = new TempDirectory();
        var context = CreateContext(temp);

        File.WriteAllText(Path.Combine(context.Desktop, "a.txt"), "x");
        await context.Vm.OrganizeCommand.ExecuteAsync(null);
        context.Vm.RestoreLastCommand.Execute(null);
        Assert.Empty(Directory.GetFileSystemEntries(context.FilePaneDirectory));

        // 模拟旧版本残留或手动拖入窗格的文件
        File.WriteAllText(Path.Combine(context.FilePaneDirectory, "残留.txt"), "x");
        context.Vm.RestoreLastCommand.Execute(null);

        Assert.Empty(Directory.GetFileSystemEntries(context.FilePaneDirectory));
        Assert.True(File.Exists(Path.Combine(context.Desktop, "残留.txt")));
    }

    [Fact]
    public async Task Restore_多次整理后一次还原清空窗格()
    {
        using var temp = new TempDirectory();
        var context = CreateContext(temp);

        // 第一次整理
        File.WriteAllText(Path.Combine(context.Desktop, "笔记.txt"), "v1");
        Directory.CreateDirectory(Path.Combine(context.Desktop, "资料"));
        await context.Vm.OrganizeCommand.ExecuteAsync(null);

        // 再次整理同名内容 → 窗格内变成 笔记 (1).txt / 资料 (1)
        File.WriteAllText(Path.Combine(context.Desktop, "笔记.txt"), "v2");
        Directory.CreateDirectory(Path.Combine(context.Desktop, "资料"));
        await context.Vm.OrganizeCommand.ExecuteAsync(null);

        Assert.Equal(2, Directory.GetFiles(context.FilePaneDirectory).Length);
        Assert.Equal(2, Directory.GetDirectories(context.FolderPaneDirectory).Length);

        context.Vm.RestoreLastCommand.Execute(null);

        Assert.Empty(Directory.GetFileSystemEntries(context.FilePaneDirectory));
        Assert.Empty(Directory.GetFileSystemEntries(context.FolderPaneDirectory));
        Assert.Contains("还原完成", context.Vm.StatusText);
        Assert.True(context.Shell.ArrangeDesktopCalls > 0);
    }
}
