using System.IO;

namespace DeskBox.Services;

/// <summary>
/// 轻量文件日志：写入 %APPDATA%\DeskBox\logs\deskbox-yyyyMMdd.log。
/// 仅用于故障排查，失败时静默忽略，绝不影响主流程。
/// </summary>
public static class Logger
{
    private static readonly object Gate = new();
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskBox", "logs");

    private static DateTime _lastCleanup = DateTime.MinValue;

    /// <summary>日志目录（用于在错误提示里告知用户去哪里找）。</summary>
    public static string Folder => LogDirectory;

    public static void Info(string scope, string message) => Write("INFO", scope, message);

    public static void Error(string scope, Exception exception) => Write("ERROR", scope, exception.ToString());

    public static void Error(string scope, string message) => Write("ERROR", scope, message);

    private static void Write(string level, string scope, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);

                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {scope}: {message}\r\n";
                File.AppendAllText(Path.Combine(LogDirectory, $"deskbox-{DateTime.Now:yyyyMMdd}.log"), line);

                CleanupExpiredLogs();
            }
        }
        catch
        {
            // 日志失败不影响功能
        }
    }

    /// <summary>每天最多清理一次，只保留最近 14 天。</summary>
    private static void CleanupExpiredLogs()
    {
        if ((DateTime.Now - _lastCleanup).TotalHours < 24) return;
        _lastCleanup = DateTime.Now;

        try
        {
            var deadline = DateTime.Now.AddDays(-14);
            foreach (var file in Directory.EnumerateFiles(LogDirectory, "deskbox-*.log"))
            {
                if (File.GetLastWriteTime(file) < deadline)
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // 忽略清理失败
        }
    }
}
