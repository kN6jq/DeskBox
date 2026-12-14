using System.IO;
using System.Windows.Media;
using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;
using Xunit;

namespace DeskBox.Tests;

public sealed class WidgetPanelViewModelTests
{
    private sealed class NullShell : IShellService
    {
        public void OpenPath(string path) { }
        public void OpenFolder(string directory) { }
        public void RevealInExplorer(string path) { }
        public void CopyToClipboard(string text) { }
        public void ArrangeDesktopIcons() { }
    }

    private sealed class NullIcons : IShellIconService
    {
        public ImageSource? GetSmallIcon(string path, bool isDirectory) => null;
    }

    private sealed class NullRecent : IRecentFilesService
    {
        public IReadOnlyList<string> GetRecentTargets(int maxItems = 40) => Array.Empty<string>();
    }

    private sealed class StubDialogs : IDialogService
    {
        public bool? ShowOrganizePreview(OrganizePreviewViewModel viewModel) => true;
        public void ShowResult(ResultViewModel viewModel) { }
        public bool? ShowSettings(SettingsViewModel viewModel) => true;
        public bool? ShowNewWidget(NewWidgetViewModel viewModel) => true;
        public bool Confirm(string title, string message) => true;
        public void ShowMessage(string title, string message) { }
        public string? PromptText(string title, string label, string initialValue) => initialValue;
        public string? PickManifestFile(string historyDirectory) => null;
    }

    private static (WidgetPanelViewModel Vm, WidgetStoreService Store, AppSettings Settings, string Inbox)
        CreatePanel(TempDirectory temp, DragInBehavior behavior)
    {
        var settings = new AppSettings { DragInBehavior = behavior };
        var config = new FakeConfigService(settings, temp.CreateDirectory("appdata"));
        var store = new WidgetStoreService(config);
        var inbox = store.Create("测试面板", temp.CreateDirectory("inbox"));
        var fileOps = new FileOperationService(new FakeRecycleBin());

        var vm = new WidgetPanelViewModel(
            inbox, config, store, new NullShell(), new NullIcons(), fileOps,
            new FakeRecycleBin(), new NullRecent(), new StubDialogs());

        return (vm, store, settings, inbox.Directory);
    }

    [Fact]
    public void HandleDrop_复制模式保留源文件并归档到绑定目录()
    {
        using var temp = new TempDirectory();
        var (vm, _, _, inbox) = CreatePanel(temp, DragInBehavior.Copy);
        var source = temp.CreateFile("outside\\拖入.txt", "data");

        try
        {
            vm.HandleDrop(new[] { source });

            Assert.True(File.Exists(source));
            Assert.True(File.Exists(Path.Combine(inbox, "拖入.txt")));
            Assert.True(vm.HasItems);
        }
        finally
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void HandleDrop_移动模式把源文件移入绑定目录()
    {
        using var temp = new TempDirectory();
        var (vm, _, _, inbox) = CreatePanel(temp, DragInBehavior.Move);
        var source = temp.CreateFile("outside\\移动.txt", "data");

        try
        {
            vm.HandleDrop(new[] { source });

            Assert.False(File.Exists(source));
            Assert.True(File.Exists(Path.Combine(inbox, "移动.txt")));
        }
        finally
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void HandleDrop_同名不覆盖()
    {
        using var temp = new TempDirectory();
        var (vm, _, _, inbox) = CreatePanel(temp, DragInBehavior.Copy);
        File.WriteAllText(Path.Combine(inbox, "同名.txt"), "inbox");
        var source = temp.CreateFile("outside\\同名.txt", "outside");

        try
        {
            vm.HandleDrop(new[] { source });

            Assert.Equal("inbox", File.ReadAllText(Path.Combine(inbox, "同名.txt")));
            Assert.True(File.Exists(Path.Combine(inbox, "同名 (1).txt")));
        }
        finally
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void HidePath_仅隐藏不删文件且持久化()
    {
        using var temp = new TempDirectory();
        var (vm, store, _, inbox) = CreatePanel(temp, DragInBehavior.Copy);
        var file = Path.Combine(inbox, "隐藏我.txt");
        File.WriteAllText(file, "keep");

        try
        {
            vm.LoadItems();
            Assert.True(vm.HasItems);

            vm.HidePath(file);

            Assert.True(File.Exists(file));
            Assert.False(vm.HasItems);
            Assert.Contains(file, store.Widgets.Single().HiddenPaths);
        }
        finally
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void LoadItems_按修改时间分桶()
    {
        using var temp = new TempDirectory();
        var (vm, _, _, inbox) = CreatePanel(temp, DragInBehavior.Copy);

        var today = Path.Combine(inbox, "今天.txt");
        var old = Path.Combine(inbox, "更早.txt");
        File.WriteAllText(today, "today");
        File.WriteAllText(old, "old");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-30));

        try
        {
            vm.LoadItems();

            var headers = vm.Groups.Select(g => g.Header).ToList();
            Assert.Contains("今天", headers);
            Assert.Contains("更早", headers);
            Assert.Equal("今天.txt", vm.Groups.First(g => g.Header == "今天").Items.Single().Name);
        }
        finally
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void LoadItems_快捷方式不显示lnk扩展名()
    {
        using var temp = new TempDirectory();
        var (vm, _, _, inbox) = CreatePanel(temp, DragInBehavior.Copy);
        File.WriteAllText(Path.Combine(inbox, "雷电多开器.lnk"), "shortcut");
        File.WriteAllText(Path.Combine(inbox, "网站.url"), "shortcut");
        File.WriteAllText(Path.Combine(inbox, "脚本.bat"), "echo");

        try
        {
            vm.LoadItems();

            var names = vm.Groups.SelectMany(g => g.Items).Select(i => i.Name).ToList();
            Assert.Contains("雷电多开器", names);
            Assert.Contains("网站", names);
            Assert.Contains("脚本.bat", names);
        }
        finally
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void ToDisplayName_目录名与普通扩展名保持不变()
    {
        using var temp = new TempDirectory();
        var folder = temp.CreateDirectory("文件夹.lnk");
        var file = temp.CreateFile("普通.txt");

        Assert.Equal("文件夹.lnk", FileEntry.ToDisplayName(new DirectoryInfo(folder)));
        Assert.Equal("普通.txt", FileEntry.ToDisplayName(new FileInfo(file)));
    }
}
