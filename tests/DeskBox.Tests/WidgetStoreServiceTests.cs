using System.IO;
using DeskBox.Models;
using DeskBox.Services;
using Xunit;

namespace DeskBox.Tests;

public sealed class WidgetStoreServiceTests
{
    [Fact]
    public void Create_创建绑定目录并持久化布局()
    {
        using var temp = new TempDirectory();
        var config = new FakeConfigService(new AppSettings(), temp.CreateDirectory("appdata"));
        var store = new WidgetStoreService(config);

        var inbox = Path.Combine(temp.Root, "inbox");
        var layout = store.Create("工作台", inbox);

        Assert.Equal("工作台", layout.Title);
        Assert.True(Directory.Exists(inbox));
        Assert.Single(store.Widgets);
        Assert.NotNull(config.SavedWidgets);
        Assert.Contains(layout, config.SavedWidgets!);

        store.Remove(layout);

        Assert.Empty(store.Widgets);
        Assert.Empty(config.SavedWidgets!);
    }

    [Fact]
    public void Create_默认目录位于默认根目录下且逐窗递增()
    {
        using var temp = new TempDirectory();
        var config = new FakeConfigService(new AppSettings(), temp.CreateDirectory("appdata"));
        var root = temp.CreateDirectory("panels");
        var store = new WidgetStoreService(config, root);

        var first = store.Create();
        var second = store.Create();

        Assert.NotEqual(first.Directory, second.Directory);
        Assert.StartsWith(root, first.Directory);
        Assert.True(Directory.Exists(first.Directory));
        Assert.True(Directory.Exists(second.Directory));
    }

    [Fact]
    public void CleanupEmptyDirectories_只清理无引用且为空的目录()
    {
        using var temp = new TempDirectory();
        var config = new FakeConfigService(new AppSettings(), temp.CreateDirectory("appdata"));
        var root = temp.CreateDirectory("panels");
        var store = new WidgetStoreService(config, root);

        var layout = store.Create();
        var usedDirectory = layout.Directory;

        var empty = temp.CreateDirectory("panels\\empty");
        var keep = temp.CreateDirectory("panels\\keep");
        File.WriteAllText(Path.Combine(keep, "a.txt"), "x");

        Assert.Equal(1, store.CleanupEmptyDirectories());

        Assert.True(Directory.Exists(usedDirectory));
        Assert.False(Directory.Exists(empty));
        Assert.True(Directory.Exists(keep));
    }

    [Fact]
    public void Layout_保存折叠状态与钉住文件夹()
    {
        using var temp = new TempDirectory();
        var config = new FakeConfigService(new AppSettings(), temp.CreateDirectory("appdata"));
        var store = new WidgetStoreService(config);

        var layout = store.Create("面板", temp.CreateDirectory("inbox"));
        layout.IsCollapsed = true;
        layout.PinnedFolders.Add(temp.CreateDirectory("pinned"));
        layout.HiddenPaths.Add(Path.Combine(layout.Directory, "hidden.txt"));
        store.Save();

        var saved = Assert.Single(config.SavedWidgets!);
        Assert.True(saved.IsCollapsed);
        Assert.Single(saved.PinnedFolders);
        Assert.Single(saved.HiddenPaths);
    }
}
