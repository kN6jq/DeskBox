using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace DeskBox.Services;

/// <summary>开机自启：HKCU\Software\Microsoft\Windows\CurrentVersion\Run。</summary>
public interface IAutostartService
{
    bool IsEnabled { get; }

    void SetEnabled(bool enabled);
}

public sealed class AutostartService : IAutostartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DeskBox";

    public bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
                var value = key?.GetValue(ValueName) as string;
                return !string.IsNullOrWhiteSpace(value);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Autostart] 读取失败: {ex.Message}");
                return false;
            }
        }
    }

    public void SetEnabled(bool enabled)
    {
        try
        {
            // 全新系统/精简镜像上 Run 键可能还不存在，直接创建而不是静默失败
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, true);
            if (key is null) return;

            if (enabled)
            {
                key.SetValue(ValueName, $"\"{GetLaunchCommand()}\"");
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Autostart] 写入失败: {ex.Message}");
        }
    }

    /// <summary>返回可直接执行的启动命令行（兼容框架依赖运行与单文件发布）。</summary>
    private static string GetLaunchCommand()
    {
        var processPath = Environment.ProcessPath ?? string.Empty;

        if (!string.IsNullOrEmpty(processPath) &&
            !string.Equals(Path.GetFileName(processPath), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return processPath;
        }

        // 框架依赖运行（dotnet DeskBox.dll）时，ProcessPath 是 dotnet.exe
        var assemblyLocation = Path.Combine(AppContext.BaseDirectory, "DeskBox.dll");
        return File.Exists(assemblyLocation)
            ? $"{processPath}\" \"{assemblyLocation}"
            : processPath;
    }
}
