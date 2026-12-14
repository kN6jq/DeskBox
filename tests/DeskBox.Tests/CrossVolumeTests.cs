using System.IO;
using DeskBox.Services;
using Xunit;
using Xunit.Abstractions;

namespace DeskBox.Tests;

/// <summary>
/// 跨盘符移动回退验证：需要系统存在第二个可用盘符（C 盘以外），否则自动跳过。
/// </summary>
public sealed class CrossVolumeTests
{
    private readonly ITestOutputHelper _output;

    public CrossVolumeTests(ITestOutputHelper output) => _output = output;

    private string? GetOtherDrive()
    {
        var currentRoot = Path.GetPathRoot(Path.GetTempPath())!;

        var drive = new[] { "D:\\", "E:\\", "F:\\" }
            .FirstOrDefault(d => Directory.Exists(d) &&
                                 new DriveInfo(d).IsReady &&
                                 !new DriveInfo(d).RootDirectory.FullName
                                     .Equals(currentRoot, StringComparison.OrdinalIgnoreCase));

        if (drive is null) _output.WriteLine("没有第二个可用盘符，跳过跨盘验证");
        return drive;
    }

    [Fact]
    public void Move_文件跨盘回退为复制加回收()
    {
        var otherDrive = GetOtherDrive();
        if (otherDrive is null) return;

        var sourceDir = Path.Combine(otherDrive, "DeskBoxCrossVolumeTest", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDir);
        var source = Path.Combine(sourceDir, "cross.txt");
        File.WriteAllText(source, "cross-volume");

        var targetDir = Path.Combine(Path.GetTempPath(), "DeskBoxCrossVolumeTest", Guid.NewGuid().ToString("N"));
        var target = Path.Combine(targetDir, "cross.txt");

        try
        {
            var service = new FileOperationService(new RecycleBinService());
            var outcome = service.Move(source, target, isDirectory: false);

            _output.WriteLine($"success={outcome.Success} fallback={outcome.UsedCopyFallback} note={outcome.Error}");

            Assert.True(outcome.Success);
            Assert.True(outcome.UsedCopyFallback);
            Assert.True(File.Exists(outcome.FinalTarget));
            Assert.False(File.Exists(source));
        }
        finally
        {
            Cleanup(sourceDir, targetDir);
        }
    }

    [Fact]
    public void Move_目录跨盘回退为复制加回收()
    {
        var otherDrive = GetOtherDrive();
        if (otherDrive is null) return;

        var sourceDir = Path.Combine(otherDrive, "DeskBoxCrossVolumeTest", Guid.NewGuid().ToString("N"), "folder");
        Directory.CreateDirectory(sourceDir);
        File.WriteAllText(Path.Combine(sourceDir, "inner.txt"), "inner");

        var targetDir = Path.Combine(Path.GetTempPath(), "DeskBoxCrossVolumeTest", Guid.NewGuid().ToString("N"));
        var target = Path.Combine(targetDir, "folder");

        try
        {
            var service = new FileOperationService(new RecycleBinService());
            var outcome = service.Move(sourceDir, target, isDirectory: true);

            _output.WriteLine($"success={outcome.Success} fallback={outcome.UsedCopyFallback} note={outcome.Error}");

            Assert.True(outcome.Success);
            Assert.True(outcome.UsedCopyFallback);
            Assert.True(File.Exists(Path.Combine(outcome.FinalTarget, "inner.txt")));
            Assert.False(Directory.Exists(sourceDir));
        }
        finally
        {
            Cleanup(sourceDir, targetDir);
        }
    }

    private static void Cleanup(string sourceDir, string targetDir)
    {
        try
        {
            if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
            if (Directory.Exists(sourceDir)) Directory.Delete(sourceDir, true);
        }
        catch
        {
            // 清理失败忽略
        }
    }
}
