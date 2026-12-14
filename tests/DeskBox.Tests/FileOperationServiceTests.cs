using System.IO;
using DeskBox.Services;
using Xunit;

namespace DeskBox.Tests;

public sealed class FileOperationServiceTests
{
    private static FileOperationService CreateService() => new(new FakeRecycleBin());

    [Fact]
    public void ResolveUniquePath_文件同名追加序号()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a.txt");
        temp.CreateFile("a (1).txt");

        var service = CreateService();
        var unique = service.ResolveUniquePath(Path.Combine(temp.Root, "a.txt"), isDirectory: false);

        Assert.Equal(Path.Combine(temp.Root, "a (2).txt"), unique);
    }

    [Fact]
    public void ResolveUniquePath_目录同名追加序号且保留点名()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Root, "my.folder"));

        var service = CreateService();
        var unique = service.ResolveUniquePath(Path.Combine(temp.Root, "my.folder"), isDirectory: true);

        Assert.Equal(Path.Combine(temp.Root, "my.folder (1)"), unique);
    }

    [Fact]
    public void Move_同名不覆盖而是改名()
    {
        using var temp = new TempDirectory();
        var source = temp.CreateFile("src\\note.txt", "new");
        var target = temp.CreateFile("dst\\note.txt", "old");

        var service = CreateService();
        var outcome = service.Move(source, target, isDirectory: false);

        Assert.True(outcome.Success);
        Assert.Equal(Path.Combine(temp.Root, "dst", "note (1).txt"), outcome.FinalTarget);
        Assert.Equal("old", File.ReadAllText(target));
        Assert.Equal("new", File.ReadAllText(outcome.FinalTarget));
        Assert.False(File.Exists(source));
    }

    [Fact]
    public void Move_目录整体移动()
    {
        using var temp = new TempDirectory();
        var sourceDir = temp.CreateDirectory("folder");
        File.WriteAllText(Path.Combine(sourceDir, "inner.txt"), "x");
        var targetDir = Path.Combine(temp.Root, "dst", "folder");

        var service = CreateService();
        var outcome = service.Move(sourceDir, targetDir, isDirectory: true);

        Assert.True(outcome.Success);
        Assert.True(File.Exists(Path.Combine(outcome.FinalTarget, "inner.txt")));
        Assert.False(Directory.Exists(sourceDir));
    }

    [Fact]
    public void CopyInto_复制到目录并保留原文件()
    {
        using var temp = new TempDirectory();
        var source = temp.CreateFile("src\\a.txt", "abc");
        var targetDir = temp.CreateDirectory("inbox");

        var service = CreateService();
        var outcome = service.CopyInto(source, targetDir, isDirectory: false);

        Assert.True(outcome.Success);
        Assert.True(File.Exists(source));
        Assert.True(File.Exists(Path.Combine(targetDir, "a.txt")));
    }

    [Fact]
    public void Move_被占用文件返回可恢复错误()
    {
        using var temp = new TempDirectory();
        var source = temp.CreateFile("locked.txt", "x");
        var target = Path.Combine(temp.Root, "dst", "locked.txt");

        var service = CreateService();

        using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None);
        var outcome = service.Move(source, target, isDirectory: false);

        Assert.False(outcome.Success);
        Assert.True(outcome.IsRecoverable);
        Assert.True(File.Exists(source));
    }
}
