using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using DeskBox.Models;

namespace DeskBox.Services;

/// <summary>时间分桶规则（今天 / 本周 / 更早），阈值可配置。</summary>
public static class TimeBucketCalculator
{
    public static FileBucket BucketOf(DateTime modified, DateTime now, double todayHours, double weekDays)
    {
        if (todayHours <= 0) todayHours = 24;
        if (weekDays <= 0) weekDays = 7;

        var age = now - modified;
        if (age < TimeSpan.Zero) age = TimeSpan.Zero;

        if (age <= TimeSpan.FromHours(todayHours)) return FileBucket.Today;
        if (age <= TimeSpan.FromDays(weekDays)) return FileBucket.ThisWeek;
        return FileBucket.Earlier;
    }

    public static string DisplayName(FileBucket bucket) => bucket switch
    {
        FileBucket.Today => "今天",
        FileBucket.ThisWeek => "本周",
        _ => "更早"
    };
}

/// <summary>可选的「系统最近」数据源（读取 Recent 目录中的 .lnk 目标）。</summary>
public interface IRecentFilesService
{
    IReadOnlyList<string> GetRecentTargets(int maxItems = 40);
}

public sealed class RecentFilesService : IRecentFilesService
{
    public IReadOnlyList<string> GetRecentTargets(int maxItems = 40)
    {
        var result = new List<string>();

        try
        {
            var recentDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Recent");

            if (!Directory.Exists(recentDir)) return result;

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return result;

            object? shell = null;

            try
            {
                shell = Activator.CreateInstance(shellType);
                if (shell is null) return result;

                foreach (var file in Directory.EnumerateFiles(recentDir, "*.lnk")
                             .OrderByDescending(File.GetLastWriteTime)
                             .Take(maxItems))
                {
                    try
                    {
                        var shortcut = shellType.InvokeMember(
                            "CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });

                        if (shortcut is null) continue;

                        var target = shortcut.GetType()
                            .InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;

                        if (!string.IsNullOrWhiteSpace(target) && File.Exists(target) && !result.Contains(target))
                        {
                            result.Add(target);
                        }

                        if (Marshal.IsComObject(shortcut)) Marshal.ReleaseComObject(shortcut);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[Recent] 解析 {file} 失败: {ex.Message}");
                    }
                }
            }
            finally
            {
                if (shell is not null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Recent] 读取最近文件失败: {ex.Message}");
        }

        return result;
    }
}
