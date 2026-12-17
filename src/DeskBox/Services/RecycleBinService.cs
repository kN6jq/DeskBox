using Microsoft.VisualBasic.FileIO;

namespace DeskBox.Services;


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
        catch (Exception)
        {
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
        catch (Exception)
        {
            return false;
        }
    }
}
