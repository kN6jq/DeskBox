using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;

namespace DeskBox.Tests;

public sealed class WidgetPanelViewModelTests
{
    private static WidgetPanelViewModel Create(
        WidgetLayout layout,
        IConfigService config,
        TestShellService? shell = null,
        TestFileOperationService? fileOps = null,
        TestRecycleBinService? recycleBin = null,
        TestDialogService? dialogs = null,
        TestWidgetHost? host = null)
    {
        return new WidgetPanelViewModel(
            layout,
            config,
            new WidgetStoreService(config),
            shell ?? new TestShellService(),
            new TestIconService(),
            fileOps ?? new TestFileOperationService(),
            recycleBin ?? new TestRecycleBinService(),
            dialogs ?? new TestDialogService(),
            host ?? new TestWidgetHost());
    }

    [Fact]
    public void MyFilesGroupsByTimeBuckets()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;

        var now = DateTime.Now;
        File.WriteAllText(workspace.PathOf("today.txt"), "a");
        File.WriteAllText(workspace.PathOf("yesterday.txt"), "b");
        File.WriteAllText(workspace.PathOf("week.txt"), "c");
        File.WriteAllText(workspace.PathOf("month.txt"), "d");
        File.WriteAllText(workspace.PathOf("old.txt"), "e");
        File.SetLastWriteTime(workspace.PathOf("today.txt"), now);
        File.SetLastWriteTime(workspace.PathOf("yesterday.txt"), now.AddDays(-1));
        File.SetLastWriteTime(workspace.PathOf("week.txt"), now.AddDays(-3));
        File.SetLastWriteTime(workspace.PathOf("month.txt"), now.AddDays(-15));
        File.SetLastWriteTime(workspace.PathOf("old.txt"), now.AddDays(-45));

        var layout = new WidgetLayout { Kind = WidgetKind.Files, Directory = workspace.Root };
        using var vm = Create(layout, config);

        var buckets = vm.Items.Where(i => i.IsBucketHeader).Select(i => i.BucketText).ToList();

        Assert.Equal(new[] { "今天", "昨天", "近 7 天", "近 30 天", "更早" }, buckets);
        Assert.Equal(10, vm.Items.Count);
        Assert.Equal("5 项", vm.CountText);
        Assert.Equal("today.txt", vm.Items.First(i => !i.IsBucketHeader && i.Name == "today.txt").Name);
    }

    [Fact]
    public void MyFilesSearchFiltersItemsAndKeepsBucketHeader()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        File.WriteAllText(workspace.PathOf("report.docx"), "a");
        File.WriteAllText(workspace.PathOf("photo.png"), "b");

        var layout = new WidgetLayout { Kind = WidgetKind.Files, Directory = workspace.Root };
        using var vm = Create(layout, config);

        var initialCount = vm.Items.Count;
        var initialNames = string.Join(",", vm.Items.Select(i => i.Name));
        vm.SearchText = "report";

        Assert.Contains(vm.Items, i => i.Name == "report.docx");
        Assert.Contains(vm.Items, i => i.IsBucketHeader);
        Assert.DoesNotContain(vm.Items, i => i.Name == "photo.png");
    }

    [Fact]
    public void TypeFilterSeparatesDocumentsFromImages()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        File.WriteAllText(workspace.PathOf("report.docx"), "a");
        File.WriteAllText(workspace.PathOf("photo.png"), "b");
        Directory.CreateDirectory(workspace.PathOf("folder"));

        var layout = new WidgetLayout { Kind = WidgetKind.FolderMap, Directory = workspace.Root };
        using var vm = Create(layout, config);

        vm.SelectedTypeFilter = "文档";

        Assert.Contains(vm.Items, i => i.Name == "report.docx");
        Assert.DoesNotContain(vm.Items, i => i.Name == "photo.png");
        Assert.DoesNotContain(vm.Items, i => i.Name == "folder");

        vm.SelectedTypeFilter = "图片";
        Assert.Contains(vm.Items, i => i.Name == "photo.png");
        Assert.DoesNotContain(vm.Items, i => i.Name == "report.docx");
    }

    [Fact]
    public void ClearFiltersRestoresAllItems()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        File.WriteAllText(workspace.PathOf("report.docx"), "a");
        File.WriteAllText(workspace.PathOf("photo.png"), "b");

        var layout = new WidgetLayout { Kind = WidgetKind.FolderMap, Directory = workspace.Root };
        using var vm = Create(layout, config);
        vm.SearchText = "report";
        vm.SelectedTypeFilter = "图片";

        vm.ClearFiltersCommand.Execute(null);

        Assert.Equal(string.Empty, vm.SearchText);
        Assert.Equal("全部", vm.SelectedTypeFilter);
        Assert.Equal(2, vm.Items.Count(i => !i.IsBucketHeader));
    }

    [Fact]
    public void FolderMapIsReadOnlyAndBlocksDeleteHideAndDrop()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var mapped = workspace.PathOf("mapped");
        var source = workspace.PathOf("source.txt");
        Directory.CreateDirectory(mapped);
        File.WriteAllText(Path.Combine(mapped, "inside.txt"), "a");
        File.WriteAllText(source, "b");

        var recycle = new TestRecycleBinService();
        var fileOps = new TestFileOperationService();
        var dialogs = new TestDialogService();
        var layout = new WidgetLayout { Kind = WidgetKind.FolderMap, Directory = mapped };
        using var vm = Create(layout, config, fileOps: fileOps, recycleBin: recycle, dialogs: dialogs);

        var item = vm.Items.First(i => !i.IsBucketHeader);
        vm.SelectItem(item);
        vm.HideSelected();
        vm.DeleteSelected();
        vm.HandleDrop(new[] { source });

        Assert.True(vm.IsReadOnly);
        Assert.Empty(recycle.DeletedFiles);
        Assert.Empty(fileOps.Moves);
        Assert.Empty(dialogs.Messages);
        Assert.Single(vm.Items);
    }

    [Fact]
    public void MyFoldersListsOnlyTopLevelDirectories()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        Directory.CreateDirectory(workspace.PathOf("文档"));
        Directory.CreateDirectory(workspace.PathOf("文档", "子目录"));
        File.WriteAllText(workspace.PathOf("file.txt"), "a");

        var layout = new WidgetLayout { Kind = WidgetKind.Folders, Directory = workspace.Root };
        using var vm = Create(layout, config);

        Assert.Equal(new[] { "文档" }, vm.Items.Select(i => i.Name).ToArray());
    }

    [Fact]
    public void MissingMapDirectoryShowsUnavailableStateAndCanBeRestored()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var missing = workspace.PathOf("missing");
        var replacement = workspace.PathOf("replacement");
        Directory.CreateDirectory(replacement);
        File.WriteAllText(Path.Combine(replacement, "new.txt"), "a");

        var layout = new WidgetLayout { Kind = WidgetKind.FolderMap, Directory = missing };
        using var vm = Create(layout, config);

        Assert.True(vm.IsMappingUnavailable);
        Assert.Equal("映射目录不存在或不可访问", vm.DirectoryStateText);

        vm.UpdateMappedDirectory(replacement);

        Assert.False(vm.IsMappingUnavailable);
        Assert.Equal("映射目录可用", vm.DirectoryStateText);
        Assert.Contains(vm.Items, i => i.Name == "new.txt");
    }

    [Fact]
    public void ToggleLockPersistsStateAndTooltip()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var layout = new WidgetLayout { Kind = WidgetKind.FolderMap, Directory = workspace.Root };
        using var vm = Create(layout, config);

        vm.ToggleLockCommand.Execute(null);

        Assert.True(vm.IsLocked);
        Assert.Equal("🔒", vm.LockGlyph);
        Assert.Equal("解锁位置与大小", vm.LockToolTip);
        Assert.True(layout.IsLocked);

        vm.ToggleLockCommand.Execute(null);

        Assert.False(vm.IsLocked);
        Assert.Equal("🔓", vm.LockGlyph);
        Assert.Equal("锁定位置与大小", vm.LockToolTip);
        Assert.False(layout.IsLocked);
    }

    [Fact]
    public void ToggleViewModeSwitchesBetweenGridAndListAndPersists()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var layout = new WidgetLayout { Kind = WidgetKind.FolderMap, Directory = workspace.Root };
        using var vm = Create(layout, config);

        Assert.False(vm.IsListView);
        Assert.Equal("☰", vm.ViewToggleGlyph);
        Assert.Equal("切换为列表视图", vm.ViewToggleToolTip);

        vm.ToggleViewModeCommand.Execute(null);

        Assert.True(vm.IsListView);
        Assert.Equal(WidgetViewMode.List, layout.ViewMode);
        Assert.Equal("▦", vm.ViewToggleGlyph);
        Assert.Equal("切换为图标视图", vm.ViewToggleToolTip);

        vm.ToggleViewModeCommand.Execute(null);

        Assert.False(vm.IsListView);
        Assert.Equal(WidgetViewMode.Grid, layout.ViewMode);
    }

    [Fact]
    public void TogglePinExpandsCollapsedWidgetAndPersists()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        var layout = new WidgetLayout { Kind = WidgetKind.Files, Directory = workspace.Root, IsCollapsed = true };
        using var vm = Create(layout, config);

        vm.TogglePinCommand.Execute(null);

        Assert.True(vm.IsPinned);
        Assert.True(layout.IsPinned);
        Assert.False(vm.IsCollapsed);
        Assert.False(layout.IsCollapsed);
        Assert.False(vm.CanCollapse);
        Assert.Equal("已固定展开：鼠标移开也不会收起（点击取消固定）", vm.PinToolTip);
        Assert.Equal("固定展开中（取消固定后可折叠）", vm.CollapseMenuHeader);

        vm.TogglePinCommand.Execute(null);

        Assert.False(vm.IsPinned);
        Assert.False(layout.IsPinned);
        Assert.True(vm.CanCollapse);
        Assert.Equal("固定展开：鼠标移开不自动收起", vm.PinToolTip);
        Assert.Equal("折叠格子", vm.CollapseMenuHeader);
    }

    [Fact]
    public void CollapseIsBlockedWhilePinned()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        var layout = new WidgetLayout { Kind = WidgetKind.Files, Directory = workspace.Root, IsPinned = true };
        using var vm = Create(layout, config);

        vm.ToggleCollapseCommand.Execute(null);

        Assert.True(vm.IsPinned);
        Assert.True(layout.IsPinned);
        Assert.False(vm.IsCollapsed);
        Assert.False(vm.CanCollapse);
    }

    [Fact]
    public void BucketHeaderCannotBeSelected()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        File.WriteAllText(workspace.PathOf("a.txt"), "a");

        var layout = new WidgetLayout { Kind = WidgetKind.Files, Directory = workspace.Root };
        using var vm = Create(layout, config);

        var header = vm.Items.First(i => i.IsBucketHeader);
        vm.SelectItem(header);

        Assert.False(header.IsSelected);
        Assert.Equal(0, vm.SelectedCount);
    }

    [Fact]
    public void CollapsedBucketHidesItemsAndPersists()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        File.WriteAllText(workspace.PathOf("today.txt"), "a");

        var layout = new WidgetLayout { Kind = WidgetKind.Files, Directory = workspace.Root };
        using var vm = Create(layout, config);

        vm.ToggleBucketCollapsed("今天");

        Assert.Contains("今天", layout.CollapsedBuckets);
        Assert.Single(vm.Items);
        Assert.True(vm.Items[0].IsBucketHeader);
        Assert.Equal("▸", vm.Items[0].BucketGlyph);

        vm.ToggleBucketCollapsed("今天");

        Assert.Empty(layout.CollapsedBuckets);
        Assert.Contains(vm.Items, i => !i.IsBucketHeader && i.Name == "today.txt");
        Assert.Equal("▾", vm.Items.First(i => i.IsBucketHeader).BucketGlyph);
    }
}
