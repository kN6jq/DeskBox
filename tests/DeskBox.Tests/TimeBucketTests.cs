using DeskBox.Models;
using DeskBox.Services;
using Xunit;

namespace DeskBox.Tests;

public sealed class TimeBucketTests
{
    [Fact]
    public void BucketOf_今天本周更早()
    {
        var now = new DateTime(2026, 1, 10, 12, 0, 0);

        Assert.Equal(FileBucket.Today,
            TimeBucketCalculator.BucketOf(now.AddHours(-2), now, 24, 7));
        Assert.Equal(FileBucket.ThisWeek,
            TimeBucketCalculator.BucketOf(now.AddDays(-3), now, 24, 7));
        Assert.Equal(FileBucket.Earlier,
            TimeBucketCalculator.BucketOf(now.AddDays(-30), now, 24, 7));
    }

    [Fact]
    public void BucketOf_未来时间算今天()
    {
        var now = new DateTime(2026, 1, 10, 12, 0, 0);
        Assert.Equal(FileBucket.Today,
            TimeBucketCalculator.BucketOf(now.AddHours(3), now, 24, 7));
    }

    [Fact]
    public void BucketOf_阈值可配置()
    {
        var now = new DateTime(2026, 1, 10, 12, 0, 0);
        Assert.Equal(FileBucket.ThisWeek,
            TimeBucketCalculator.BucketOf(now.AddHours(-5), now, 2, 7));
        Assert.Equal(FileBucket.Earlier,
            TimeBucketCalculator.BucketOf(now.AddHours(-5), now, 2, 0.1));
    }
}
