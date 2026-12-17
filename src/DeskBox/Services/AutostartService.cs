using System.Reflection;
using Microsoft.Win32;

namespace DeskBox.Services;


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
            catch (Exception)
            {
                return false;
            }
        }
    }

    public void SetEnabled(bool enabled)
    {
        try
        {
            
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
        catch (Exception)
        {
        }
    }

    
    private static string GetLaunchCommand()
    {
        var processPath = Environment.ProcessPath ?? string.Empty;

        if (!string.IsNullOrEmpty(processPath) &&
            !string.Equals(Path.GetFileName(processPath), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return processPath;
        }

        
        var assemblyLocation = Path.Combine(AppContext.BaseDirectory, "DeskBox.dll");
        return File.Exists(assemblyLocation)
            ? $"{processPath}\" \"{assemblyLocation}"
            : processPath;
    }
}
