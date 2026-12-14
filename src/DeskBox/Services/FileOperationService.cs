using System.Diagnostics;

namespace DeskBox.Services;

/// <summary>移动/复制的结果；IsRecoverable 表示可恢复错误（被占用/权限不足，可稍后重试）。</summary>
public sealed record MoveOutcome(
    bool Success,
    string FinalTarget,
    bool UsedCopyFallback,
    string? Error,
    bool IsRecoverable = false);

/// <summary>
/// 文件系统操作：同名冲突自动追加 (1)(2)...，跨盘移动失败回退为「复制 + 源进回收站」。
/// </summary>
public interface IFileOperationService
{
    bool Exists(string path);

    /// <summary>返回一个不冲突的路径（已存在则追加 (n)）。</summary>
    string ResolveUniquePath(string desiredPath, bool isDirectory);

    /// <summary>移动单个文件/文件夹到指定目标路径（冲突时自动改名，绝不覆盖）。</summary>
    MoveOutcome Move(string source, string target, bool isDirectory);

    /// <summary>复制单个文件/文件夹到目标目录（冲突时自动改名）。</summary>
    MoveOutcome CopyInto(string source, string targetDirectory, bool isDirectory);
}

public sealed class FileOperationService : IFileOperationService
{
    /// <summary>ERROR_NOT_SAME_DEVICE</summary>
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

        // 极端情况：附加时间戳兜底
        return Path.Combine(directory, $"{baseName} ({DateTime.Now:yyyyMMddHHmmssfff}){extension}");
    }

    public MoveOutcome Move(string source, string target, bool isDirectory)
    {
        if (!Exists(source))
            return new MoveOutcome(false, target, false, "源不存在");

        // 跨盘符：直接「复制 + 源进回收站」，避免依赖 File.Move 的内部实现（可能会永久删除源）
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
            // 跨盘符：复制到目标，再把源送进回收站
            return CopyThenRecycle(source, target, isDirectory);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[FileOperation] 移动失败 {source} -> {target}: {ex.Message}");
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
            Debug.WriteLine($"[FileOperation] 复制失败 {source}: {ex.Message}");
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
            Debug.WriteLine($"[FileOperation] 跨盘回退失败 {source}: {ex.Message}");
            return new MoveOutcome(false, target, true, Describe(ex), IsRecoverableError(ex));
        }
    }

    /// <summary>IOException / UnauthorizedAccess 属于可恢复错误（占用、权限），其余按不可恢复处理。</summary>
    private static bool IsRecoverableError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException;

    /// <summary>判断源与目标是否在同一盘符/卷（保证跨盘一律走回收站回退）。</summary>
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
            // 路径穿越防护：相对路径必须在 source 之下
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
