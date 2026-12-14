using System.Diagnostics;
using Microsoft.VisualBasic.FileIO;

namespace DeskBox.Services;

/// <summary>删除服务：所有删除一律进回收站，绝不永久删除。</summary>
public interface IRecycleBinService
{
    bool DeleteFile(string path);

    bool DeleteDirectory(string path);
}

public sealed class RecycleBinService : IRecycleBinService
{
    public bool DeleteFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            FileSystem.DeleteFile(
                path,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin,
                UICancelOption.DoNothing);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[RecycleBin] 删除文件失败 {path}: {ex.Message}");
            return false;
        }
    }

    public bool DeleteDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return false;
            FileSystem.DeleteDirectory(
                path,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin,
                UICancelOption.DoNothing);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[RecycleBin] 删除目录失败 {path}: {ex.Message}");
            return false;
        }
    }
}
