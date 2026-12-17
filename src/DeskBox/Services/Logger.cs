using System.IO;

namespace DeskBox.Services;





public static class Logger
{
    private static readonly object Gate = new();
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskBox", "logs");

    private static DateTime _lastCleanup = DateTime.MinValue;

    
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
            
        }
    }

    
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
            
        }
    }
}
