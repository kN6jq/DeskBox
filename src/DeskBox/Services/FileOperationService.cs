
namespace DeskBox.Services;


public sealed record MoveOutcome(
    bool Success,
    string FinalTarget,
    bool UsedCopyFallback,
    string? Error,
    bool IsRecoverable = false);




public interface IFileOperationService
{
    bool Exists(string path);

    
    string ResolveUniquePath(string desiredPath, bool isDirectory);

    
    MoveOutcome Move(string source, string target, bool isDirectory);

    
    MoveOutcome CopyInto(string source, string targetDirectory, bool isDirectory);
}

public sealed class FileOperationService : IFileOperationService
{
    
    private const int ErrorNotSameDevice = 17;

    private readonly IRecycleBinService _recycleBin;

    public FileOperationService(IRecycleBinService recycleBin) => _recycleBin = recycleBin;

    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public string ResolveUniquePath(string desiredPath, bool isDirectory)
    {
        if (!Exists(desiredPath)) return desiredPath;

        var directory = Path.GetDirectoryName(desiredPath) ?? string.Empty;
        var extension = isDirectory ? string.Empty : Path.GetExtension(desiredPath);
        var baseName = isDirectory
            ? Path.GetFileName(desiredPath)
            : Path.GetFileNameWithoutExtension(desiredPath);

        if (string.IsNullOrEmpty(baseName)) baseName = "未命名";

        for (var i = 1; i < 10000; i++)
        {
            var candidate = Path.Combine(directory, $"{baseName} ({i}){extension}");
            if (!Exists(candidate)) return candidate;
        }

        
        return Path.Combine(directory, $"{baseName} ({DateTime.Now:yyyyMMddHHmmssfff}){extension}");
    }

    public MoveOutcome Move(string source, string target, bool isDirectory)
    {
        if (!Exists(source))
            return new MoveOutcome(false, target, false, "源不存在");

        
        if (!IsSameVolume(source, target))
        {
            return CopyThenRecycle(source, target, isDirectory);
        }

        try
        {
            EnsureParent(target);
            var finalTarget = ResolveUniquePath(target, isDirectory);

            if (isDirectory) Directory.Move(source, finalTarget);
            else File.Move(source, finalTarget);

            return new MoveOutcome(true, finalTarget, false, null);
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) == ErrorNotSameDevice)
        {
            
            return CopyThenRecycle(source, target, isDirectory);
        }
        catch (Exception ex)
        {
            return new MoveOutcome(false, target, false, Describe(ex), IsRecoverableError(ex));
        }
    }

    public MoveOutcome CopyInto(string source, string targetDirectory, bool isDirectory)
    {
        if (!Exists(source))
            return new MoveOutcome(false, targetDirectory, false, "源不存在");

        try
        {
            Directory.CreateDirectory(targetDirectory);
            var name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(name)) name = Path.GetFileName(source);

            var finalTarget = ResolveUniquePath(Path.Combine(targetDirectory, name), isDirectory);

            if (isDirectory) CopyDirectory(source, finalTarget);
            else File.Copy(source, finalTarget, false);

            return new MoveOutcome(true, finalTarget, false, null);
        }
        catch (Exception ex)
        {
            return new MoveOutcome(false, targetDirectory, false, Describe(ex), IsRecoverableError(ex));
        }
    }

    private MoveOutcome CopyThenRecycle(string source, string target, bool isDirectory)
    {
        try
        {
            EnsureParent(target);
            var finalTarget = ResolveUniquePath(target, isDirectory);

            if (isDirectory) CopyDirectory(source, finalTarget);
            else File.Copy(source, finalTarget, false);

            var recycled = isDirectory
                ? _recycleBin.DeleteDirectory(source)
                : _recycleBin.DeleteFile(source);

            return new MoveOutcome(true, finalTarget, true,
                recycled ? "跨盘移动：已复制到目标并将源移入回收站" : "跨盘移动：已复制到目标，但源未能移入回收站");
        }
        catch (Exception ex)
        {
            return new MoveOutcome(false, target, true, Describe(ex), IsRecoverableError(ex));
        }
    }

    
    private static bool IsRecoverableError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException;

    
    private static bool IsSameVolume(string source, string target)
    {
        try
        {
            var sourceRoot = Path.GetPathRoot(Path.GetFullPath(source)) ?? string.Empty;
            var targetRoot = Path.GetPathRoot(Path.GetFullPath(target)) ?? string.Empty;
            return sourceRoot.Equals(targetRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }

    private static void EnsureParent(string target)
    {
        var parent = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            
            var relative = Path.GetRelativePath(source, file);
            if (relative.StartsWith("..", StringComparison.Ordinal)) continue;

            var destination = Path.Combine(target, relative);
            var destinationDir = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(destinationDir)) Directory.CreateDirectory(destinationDir);
            File.Copy(file, destination, false);
        }

        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, dir);
            if (relative.StartsWith("..", StringComparison.Ordinal)) continue;
            Directory.CreateDirectory(Path.Combine(target, relative));
        }
    }

    private static string Describe(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "没有访问权限",
        IOException io when (io.HResult & 0xFFFF) == 32 => "文件正被其他程序占用",
        IOException io when (io.HResult & 0xFFFF) == 5 => "访问被拒绝",
        _ => ex.Message
    };
}
