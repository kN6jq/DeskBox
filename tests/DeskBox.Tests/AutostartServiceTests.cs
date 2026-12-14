using DeskBox.Services;
using Microsoft.Win32;
using Xunit;

namespace DeskBox.Tests;

/// <summary>开机自启：真实读写 HKCU Run（测试结束恢复原状）。</summary>
public sealed class AutostartServiceTests
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DeskBox";

    [Fact]
    public void SetEnabled_写入与删除Run值()
    {
        var service = new AutostartService();
        var original = service.IsEnabled;

        try
        {
            service.SetEnabled(true);
            Assert.True(service.IsEnabled);

            using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                var value = key?.GetValue(ValueName) as string;
                Assert.False(string.IsNullOrWhiteSpace(value));
            }

            service.SetEnabled(false);
            Assert.False(service.IsEnabled);
        }
        finally
        {
            service.SetEnabled(original);
        }
    }
}
