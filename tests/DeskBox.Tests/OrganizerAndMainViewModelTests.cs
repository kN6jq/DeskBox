using DeskBox.Models;
using DeskBox.Services;
using DeskBox.ViewModels;

namespace DeskBox.Tests;

public sealed class OrganizerAndMainViewModelTests
{
    [Fact]
    public void OrganizerBuildsPlanForFilesAndFolders()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var fileOps = new TestFileOperationService();
        var manifests = new ManifestService(config);
        var organizer = new DesktopOrganizerService(config, new DesktopLocations(), fileOps, manifests);
        var targets = new OrganizeTargets { RootDirectory = workspace.Root };

        var plan = organizer.BuildPlan(new[]
        {
            new DesktopEntry
            {
                FullPath = workspace.PathOf("a.txt"),
                Name = "a.txt",
                Kind = OrganizeKind.File,
                Category = FileCategory.Document
            },
            new DesktopEntry
            {
                FullPath = workspace.PathOf("folder"),
                Name = "folder",
                Kind = OrganizeKind.Folder,
                Category = FileCategory.Other
            }
        }, targets);

        Assert.Equal(2, plan.Items.Count);
        Assert.Equal(workspace.PathOf("文档", "a.txt"), plan.Items[0].Target);
        Assert.Equal(workspace.PathOf("文件夹", "folder"), plan.Items[1].Target);
    }

    [Fact]
    public void OrganizerSkipsImmutableEntries()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        var organizer = new DesktopOrganizerService(
            config, new DesktopLocations(), new TestFileOperationService(), new ManifestService(config));

        var plan = organizer.BuildPlan(new[]
        {
            new DesktopEntry
            {
                FullPath = workspace.PathOf("a.txt"),
                Name = "a.txt",
                Kind = OrganizeKind.File,
                Category = FileCategory.Document,
                SkipReason = "白名单"
            }
        }, new OrganizeTargets { RootDirectory = workspace.Root });

        Assert.Empty(plan.Items);
        Assert.Single(plan.Skipped);
    }

    [Fact]
    public void SettingsViewModelSavesNormalizedSettings()
    {
        var config = new TestConfigService();
        var vm = new SettingsViewModel(config, new FakeAutostartService(), new FakeContextMenuService());
        vm.OrganizeRootDirectory = "  C:\\Temp\\DeskBox  ";
        vm.NeverMoveNames = "a.txt, *.lnk\nb.txt";
        vm.MoveOnDrop = false;
        vm.PanelOpacity = 0.5;
        vm.IsDarkTheme = true;

        vm.SaveCommand.Execute(null);

        Assert.Equal("C:\\Temp\\DeskBox", config.Settings.OrganizeRootDirectory);
        Assert.Equal(new[] { "a.txt", "*.lnk", "b.txt" }, config.Settings.NeverMoveNames);
        Assert.Equal(DragInBehavior.Copy, config.Settings.DragInBehavior);
        Assert.Equal(0.5, config.Settings.PanelOpacity);
        Assert.Equal(ThemeMode.Dark, config.Settings.Theme);
        Assert.True(vm.Saved);
    }

    [Fact]
    public void SettingsViewModelSavesWidgetDefaults()
    {
        var config = new TestConfigService();
        var vm = new SettingsViewModel(config, new FakeAutostartService(), new FakeContextMenuService());
        vm.IsListView = true;
        vm.DefaultPinWidgets = true;
        vm.DefaultLockWidgets = true;
        vm.HoverExpandCollapsed = false;
        vm.ApplyViewToAllWidgets = true;

        vm.SaveCommand.Execute(null);

        Assert.Equal(WidgetViewMode.List, config.Settings.DefaultWidgetView);
        Assert.True(config.Settings.DefaultPinWidgets);
        Assert.True(config.Settings.DefaultLockWidgets);
        Assert.False(config.Settings.HoverExpandCollapsed);
        Assert.Equal(WidgetViewMode.List, vm.DefaultWidgetView);
        Assert.True(vm.ApplyViewToAllWidgets);
    }

    [Fact]
    public void NewWidgetUsesConfiguredDefaults()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        config.Settings.DefaultWidgetView = WidgetViewMode.List;
        config.Settings.DefaultPinWidgets = true;
        config.Settings.DefaultLockWidgets = true;
        var store = new WidgetStoreService(config, workspace.Root);

        var layout = store.Create("测试", workspace.Root);

        Assert.Equal(WidgetViewMode.List, layout.ViewMode);
        Assert.True(layout.IsPinned);
        Assert.True(layout.IsLocked);
    }

    [Fact]
    public void MainViewModelCreatesOrReusesStandardGridsOnAutoOrganize()
    {
        using var workspace = new TempWorkspace();
        var config = new TestConfigService();
        config.Settings.OrganizeRootDirectory = workspace.Root;
        var store = new WidgetStoreService(config, workspace.Root);
        var host = new TestWidgetHost();
        var vm = CreateMainViewModel(config, store, host);

        vm.HandleAutoOrganized("文档");
        var firstCount = store.Widgets.Count;
        vm.HandleAutoOrganized("文档");

        Assert.Equal(firstCount, store.Widgets.Count);
        Assert.Contains(store.Widgets, w => w.Kind == WidgetKind.Files);
        Assert.Contains(store.Widgets, w => w.Kind == WidgetKind.Folders);
        Assert.Contains(store.Widgets, w => w.Kind == WidgetKind.Category && w.Category == "文档");
        Assert.True(host.RefreshCount >= 2);
    }

    private static MainViewModel CreateMainViewModel(
        TestConfigService config, IWidgetStoreService store, TestWidgetHost host)
    {
        return new MainViewModel(
            new FakeOrganizer(),
            new ManifestService(config),
            config,
            new TestShellService(),
            store,
            host,
            new TestDialogService(),
            new FakeAutostartService(),
            () => { });
    }

    private sealed class FakeOrganizer : IDesktopOrganizerService
    {
        public IReadOnlyList<DesktopEntry> Scan(OrganizeTargets? targets = null) => Array.Empty<DesktopEntry>();

        public OrganizePlan BuildPlan(IReadOnlyList<DesktopEntry> entries, OrganizeTargets targets) =>
            new() { Targets = targets };

        public OrganizeResult Execute(OrganizePlan plan) => new() { Manifest = new ManifestRecord() };

        public OrganizeResult RetryFailed(ManifestRecord manifest) => new() { Manifest = manifest };

        public RestoreResult Restore(ManifestRecord manifest) => new();

        public RestoreResult RestoreLeftovers(string paneDirectory) => new();
    }

    private sealed class FakeAutostartService : IAutostartService
    {
        public bool IsEnabled => false;

        public void SetEnabled(bool enabled)
        {
        }
    }

    private sealed class FakeContextMenuService : IDesktopContextMenuService
    {
        public void Apply(bool enabled)
        {
        }
    }

    [Fact]
    public void CustomRulesTakePriorityOverDefaultCategory()
    {
        var rules = new List<AutoOrganizeRule>
        {
            new() { Pattern = "*.log", Category = "日志" },
            new() { Pattern = "report-*", Category = "报告" }
        };

        Assert.Equal("日志", DesktopClassifier.MatchCustomCategory(rules, "app.log"));
        Assert.Equal("报告", DesktopClassifier.MatchCustomCategory(rules, "report-2026.docx"));
        Assert.Null(DesktopClassifier.MatchCustomCategory(rules, "photo.png"));
    }
}
