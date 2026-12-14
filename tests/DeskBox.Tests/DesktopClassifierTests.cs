using DeskBox.Models;
using DeskBox.Services;
using Xunit;

namespace DeskBox.Tests;

public sealed class DesktopClassifierTests
{
    [Theory]
    [InlineData("微信.lnk", true)]
    [InlineData("某个网站.url", true)]
    [InlineData("文档.docx", false)]
    [InlineData("无扩展名", false)]
    public void IsShortcut_识别快捷方式(string name, bool expected)
    {
        Assert.Equal(expected, DesktopClassifier.IsShortcut(name));
    }

    [Theory]
    [InlineData("报告.docx", FileCategory.Document)]
    [InlineData("照片.JPG", FileCategory.Image)]
    [InlineData("视频.mp4", FileCategory.Video)]
    [InlineData("音乐.flac", FileCategory.Audio)]
    [InlineData("压缩.zip", FileCategory.Archive)]
    [InlineData("安装包.msi", FileCategory.Program)]
    [InlineData("未知.xyz", FileCategory.Other)]
    public void CategoryOf_按扩展名分组(string name, FileCategory expected)
    {
        Assert.Equal(expected, DesktopClassifier.CategoryOf(name));
    }

    [Fact]
    public void CategoryFolderName_中文目录名正确()
    {
        Assert.Equal("文档", DesktopClassifier.CategoryFolderName(FileCategory.Document));
        Assert.Equal("其他", DesktopClassifier.CategoryFolderName(FileCategory.Other));
    }

    [Fact]
    public void MatchesWhitelist_支持精确与通配符()
    {
        var patterns = new[] { "重要.txt", "*.psd" };

        Assert.True(DesktopClassifier.MatchesWhitelist("重要.txt", patterns));
        Assert.True(DesktopClassifier.MatchesWhitelist("设计稿.psd", patterns));
        Assert.False(DesktopClassifier.MatchesWhitelist("普通.txt", patterns));
        Assert.False(DesktopClassifier.MatchesWhitelist("重要.txt", Array.Empty<string>()));
    }
}
