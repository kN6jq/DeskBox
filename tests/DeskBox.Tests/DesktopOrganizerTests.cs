using System.IO;
using DeskBox.Models;
using DeskBox.Services;
using Xunit;

namespace DeskBox.Tests;

public sealed class DesktopOrganizerTests
{
    private static (DesktopOrganizerService Organizer, FakeConfigService Config, string Desktop,
        string FolderPane, string FilePane, OrganizeTargets Targets)
        CreateEnvironment(TempDirectory temp, AppSettings? settings = null, bool panesInsideDesktop = false)
    {
        var desktop = temp.CreateDirectory("Desktop");
        var appData = temp.CreateDirectory("appdata");

        var folderPane = panesInsideDesktop
            ? Path.Combine(desktop, "桌面文件夹")
            : temp.CreateDirectory("panes\\桌面文件夹");
        Directory.CreateDirectory(folderPane);

        var filePane = panesInsideDesktop
            ? Path.Combine(desktop, "桌面文件")
            : temp.CreateDirectory("panes\\桌面文件");
        Directory.CreateDirectory(filePane);

        settings ??= new AppSettings();
        settings.IncludeCommonDesktop = false;

        var config = new FakeConfigService(settings, appData);
        var locations = new FakeDesktopLocations(new DesktopLocation(desktop, false));
        var fileOps = new FileOperationService(new FakeRecycleBin());
        var manifests = new ManifestService(config);
        var organizer = new DesktopOrganizerService(config, locations, fileOps, manifests);

        var targets = new OrganizeTargets
        {
            FolderDirectory = folderPane,
            FileDirectory = filePane,
            GroupFilesByType = settings.GroupFilesByType
        };

        return (organizer, config, desktop, folderPane, filePane, targets);
    }

    [Fact]
    public void Scan_快捷方式保留其余可移动()
    {
        using var temp = new TempDirectory();
        var (organizer, _, desktop, _, _, targets) = CreateEnvironment(temp);

        File.WriteAllText(Path.Combine(desktop, "a.txt"), "hello");
        File.WriteAllText(Path.Combine(desktop, "b.png"), "png");
        File.WriteAllText(Path.Combine(desktop, "快捷方式.lnk"), "lnk");
        Directory.CreateDirectory(Path.Combine(desktop, "我的文件夹"));

        var entries = organizer.Scan(targets);

        Assert.Equal(4, entries.Count);

        var shortcut = entries.Single(e => e.Name == "快捷方式.lnk");
        Assert.False(shortcut.IsMovable);
        Assert.Contains("快捷方式", shortcut.SkipReason);

        var folder = entries.Single(e => e.Name == "我的文件夹");
        Assert.Equal(OrganizeKind.Folder, folder.Kind);
        Assert.True(folder.IsMovable);
    }

    [Fact]
    public void Scan_跳过目标窗格目录自身()
    {
        using var temp = new TempDirectory();
        var (organizer, _, desktop, _, _, targets) = CreateEnvironment(temp, panesInsideDesktop: true);

        // CreateEnvironment 已在桌面内创建了两个窗格目录
        var entries = organizer.Scan(targets);

        var paneEntries = entries.Where(e => e.Name is "桌面文件夹" or "桌面文件").ToList();
        Assert.Equal(2, paneEntries.Count);
        Assert.All(paneEntries, e =>
        {
            Assert.False(e.IsMovable);
            Assert.Equal("目标窗格目录", e.SkipReason);
        });
    }

    [Fact]
    public void BuildPlan_文件进文件窗格_文件夹进文件夹窗格()
    {
        using var temp = new TempDirectory();
        var (organizer, _, desktop, folderPane, filePane, targets) = CreateEnvironment(temp);

        File.WriteAllText(Path.Combine(desktop, "报告.docx"), "doc");
        File.WriteAllText(Path.Combine(desktop, "照片.png"), "img");
        Directory.CreateDirectory(Path.Combine(desktop, "项目文件夹"));

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);

        Assert.Equal(3, plan.Items.Count);
        Assert.Equal(Path.Combine(filePane, "报告.docx"),
            plan.Items.Single(i => i.Name == "报告.docx").Target);
        Assert.Equal(Path.Combine(filePane, "照片.png"),
            plan.Items.Single(i => i.Name == "照片.png").Target);
        Assert.Equal(Path.Combine(folderPane, "项目文件夹"),
            plan.Items.Single(i => i.Name == "项目文件夹").Target);
        Assert.Equal(folderPane, plan.Targets.FolderDirectory);
        Assert.Equal(filePane, plan.Targets.FileDirectory);
    }

    [Fact]
    public void BuildPlan_关闭分组时文件直接放文件窗格根()
    {
        using var temp = new TempDirectory();
        var settings = new AppSettings { GroupFilesByType = false };
        var (organizer, _, desktop, _, filePane, targets) = CreateEnvironment(temp, settings);

        File.WriteAllText(Path.Combine(desktop, "报告.docx"), "doc");

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);

        Assert.Equal(Path.Combine(filePane, "报告.docx"), plan.Items.Single().Target);
    }

    [Fact]
    public void BuildPlan_开启分组时按类型建子文件夹()
    {
        using var temp = new TempDirectory();
        var settings = new AppSettings { GroupFilesByType = true };
        var (organizer, _, desktop, _, filePane, targets) = CreateEnvironment(temp, settings);

        File.WriteAllText(Path.Combine(desktop, "报告.docx"), "doc");
        File.WriteAllText(Path.Combine(desktop, "照片.png"), "img");

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);

        Assert.Equal(Path.Combine(filePane, "文档", "报告.docx"),
            plan.Items.Single(i => i.Name == "报告.docx").Target);
        Assert.Equal(Path.Combine(filePane, "图片", "照片.png"),
            plan.Items.Single(i => i.Name == "照片.png").Target);
    }

    [Fact]
    public void Execute_移入窗格并生成清单_还原后回到原位()
    {
        using var temp = new TempDirectory();
        var (organizer, _, desktop, folderPane, filePane, targets) = CreateEnvironment(temp);

        File.WriteAllText(Path.Combine(desktop, "a.txt"), "hello");
        File.WriteAllText(Path.Combine(desktop, "b.png"), "png");
        File.WriteAllText(Path.Combine(desktop, "快捷方式.lnk"), "lnk");
        Directory.CreateDirectory(Path.Combine(desktop, "我的文件夹"));

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);
        var result = organizer.Execute(plan);

        Assert.Equal(3, result.Succeeded);
        Assert.Equal(0, result.Failed);

        // 桌面条目已被移动（不是复制）
        Assert.False(File.Exists(Path.Combine(desktop, "a.txt")));
        Assert.False(File.Exists(Path.Combine(desktop, "b.png")));
        Assert.False(Directory.Exists(Path.Combine(desktop, "我的文件夹")));
        Assert.True(File.Exists(Path.Combine(filePane, "a.txt")));
        Assert.True(File.Exists(Path.Combine(filePane, "b.png")));
        Assert.True(Directory.Exists(Path.Combine(folderPane, "我的文件夹")));

        // 快捷方式留在桌面
        Assert.True(File.Exists(Path.Combine(desktop, "快捷方式.lnk")));

        // 清单记录目标窗格与移动明细
        Assert.Equal(folderPane, result.Manifest.FolderTarget);
        Assert.Equal(filePane, result.Manifest.FileTarget);
        Assert.NotNull(result.ManifestPath);
        Assert.True(File.Exists(result.ManifestPath!));

        var restore = organizer.Restore(result.Manifest);

        Assert.Equal(3, restore.Restored);
        Assert.Equal(0, restore.Skipped);
        Assert.True(File.Exists(Path.Combine(desktop, "a.txt")));
        Assert.True(File.Exists(Path.Combine(desktop, "b.png")));
        Assert.True(Directory.Exists(Path.Combine(desktop, "我的文件夹")));
    }

    [Fact]
    public void BuildPlan_同名冲突自动追加序号()
    {
        using var temp = new TempDirectory();
        var userDesktop = temp.CreateDirectory("Desktop");
        var commonDesktop = temp.CreateDirectory("PublicDesktop");
        var filePane = temp.CreateDirectory("panes\\文件窗格");

        var settings = new AppSettings { IncludeCommonDesktop = true };
        var config = new FakeConfigService(settings, temp.CreateDirectory("appdata"));
        var locations = new FakeDesktopLocations(
            new DesktopLocation(userDesktop, false),
            new DesktopLocation(commonDesktop, true));
        var organizer = new DesktopOrganizerService(
            config, locations, new FileOperationService(new FakeRecycleBin()), new ManifestService(config));

        var targets = new OrganizeTargets
        {
            FolderDirectory = temp.CreateDirectory("panes\\文件夹窗格"),
            FileDirectory = filePane
        };

        File.WriteAllText(Path.Combine(userDesktop, "同名.txt"), "u");
        File.WriteAllText(Path.Combine(commonDesktop, "同名.txt"), "c");

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);
        var targetsList = plan.Items.Select(i => i.Target).ToList();

        Assert.Equal(2, targetsList.Count);
        Assert.NotEqual(targetsList[0], targetsList[1]);
        Assert.Contains(targetsList, t => Path.GetFileName(t) == "同名 (1).txt");
    }

    [Fact]
    public void Execute_被占用文件记为跳过且保留原位()
    {
        using var temp = new TempDirectory();
        var (organizer, _, desktop, _, _, targets) = CreateEnvironment(temp);

        var locked = Path.Combine(desktop, "locked.txt");
        File.WriteAllText(locked, "x");
        File.WriteAllText(Path.Combine(desktop, "free.txt"), "y");

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);

        using (var stream = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = organizer.Execute(plan);

            Assert.Equal(1, result.Succeeded);
            Assert.Equal(1, result.Skipped);
            Assert.Equal(0, result.Failed);
            Assert.True(File.Exists(locked));

            var skipped = result.Manifest.Entries.Single(e => e.Status == "已跳过");
            Assert.Contains("占用", skipped.Note);
        }
    }

    [Fact]
    public void Restore_目标缺失时逐条跳过()
    {
        using var temp = new TempDirectory();
        var (organizer, _, desktop, _, _, targets) = CreateEnvironment(temp);

        var source = Path.Combine(desktop, "gone.txt");
        File.WriteAllText(source, "x");

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);
        var result = organizer.Execute(plan);

        // 模拟用户手动删除了窗格里的文件
        var movedTarget = result.Manifest.Entries.Single().Target;
        File.Delete(movedTarget);

        var restore = organizer.Restore(result.Manifest);

        Assert.Equal(0, restore.Restored);
        Assert.Equal(1, restore.Skipped);
        Assert.Contains("不存在", restore.Entries.Single().Note);
        Assert.False(File.Exists(source));
    }

    [Fact]
    public void Restore_原位置已有同名文件时不覆盖()
    {
        using var temp = new TempDirectory();
        var (organizer, _, desktop, _, _, targets) = CreateEnvironment(temp);

        var source = Path.Combine(desktop, "note.txt");
        File.WriteAllText(source, "original");

        var plan = organizer.BuildPlan(organizer.Scan(targets), targets);
        var result = organizer.Execute(plan);

        // 用户在原位置新建了同名文件
        File.WriteAllText(source, "user-new");

        var restore = organizer.Restore(result.Manifest);

        Assert.Equal(1, restore.Restored);
        Assert.Equal("user-new", File.ReadAllText(source));
        Assert.True(File.Exists(Path.Combine(desktop, "note (1).txt")));
        Assert.Contains("同名", restore.Entries.Single().Note);
    }
}
