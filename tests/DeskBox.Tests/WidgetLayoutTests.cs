using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;

namespace DeskBox.Tests;

public sealed class WidgetLayoutTests
{
    [Fact]
    public void OldWidgetWithoutKindDefaultsToCategory()
    {
        var layout = new WidgetLayout();

        Assert.Equal(WidgetKind.Category, layout.Kind);
        Assert.Equal("分类格子", layout.KindLabel);
        Assert.False(layout.IsReadOnly);
    }

    [Theory]
    [InlineData(WidgetKind.Files, "我的文件")]
    [InlineData(WidgetKind.Folders, "我的文件夹")]
    [InlineData(WidgetKind.FolderMap, "文件夹映射")]
    public void KindLabelsMatchWidgetKinds(WidgetKind kind, string expected)
    {
        var layout = new WidgetLayout { Kind = kind };

        Assert.Equal(expected, layout.KindLabel);
    }

    [Fact]
    public void FolderMapIsReadOnly()
    {
        var layout = new WidgetLayout { Kind = WidgetKind.FolderMap };

        Assert.True(layout.IsReadOnly);
    }

    [Fact]
    public void WidgetStoreCreatesStandardWidgetsWithExpectedDefaults()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        var store = new WidgetStoreService(config, workspace.Root);

        var files = store.Create(null, null, null, WidgetKind.Files);
        var folders = store.Create(null, null, null, WidgetKind.Folders);
        var map = store.Create(null, workspace.PathOf("mapped"), null, WidgetKind.FolderMap);

        Assert.Equal("我的文件", files.Title);
        Assert.Equal(workspace.Root, files.Directory);
        Assert.Equal("我的文件夹", folders.Title);
        Assert.Equal(workspace.Root, folders.Directory);
        Assert.Equal("文件夹映射", map.Title);
        Assert.Equal(workspace.PathOf("mapped"), map.Directory);
        Assert.True(map.IsReadOnly);
    }

    [Fact]
    public void WidgetStoreDoesNotCreateMappedDirectory()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var store = new WidgetStoreService(config, workspace.Root);
        var missing = workspace.PathOf("missing-map");

        store.Create("映射", missing, null, WidgetKind.FolderMap);

        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public void CleanupKeepsDirectoriesUsedByWidgetsAndSkipsReadOnlyMaps()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var store = new WidgetStoreService(config, workspace.Root);

        var used = workspace.PathOf("文档");
        var unused = workspace.PathOf("空目录");
        var map = workspace.PathOf("映射");
        Directory.CreateDirectory(used);
        Directory.CreateDirectory(unused);
        Directory.CreateDirectory(map);
        File.WriteAllText(workspace.PathOf("映射", "a.txt"), "a");

        store.Create("文档", used, "文档");
        store.Create("映射", map, null, WidgetKind.FolderMap);

        var removed = store.CleanupEmptyDirectories();

        Assert.Equal(1, removed);
        Assert.True(Directory.Exists(used));
        Assert.False(Directory.Exists(unused));
        Assert.True(Directory.Exists(map));
    }
}
