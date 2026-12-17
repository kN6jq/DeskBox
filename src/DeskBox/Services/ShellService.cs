using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace DeskBox.Services;


public interface IShellService
{
    void OpenPath(string path);

    void OpenFolder(string directory);

    void CopyToClipboard(string text);

    
    void ArrangeDesktopIcons();
}

public sealed class ShellService : IShellService
{
    private const int LvmGetItemCount = 0x1004;
    private const int LvmSetItemPosition = 0x100F;
    private const int LvmGetItemPosition = 0x1010;
    private const int LvmGetItemSpacing = 0x1033;

    private const int GwlStyle = -16;
    private const long LvsAutoArrange = 0x0100;

    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;

    private delegate bool EnumChildProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter,
        string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hwndParent, EnumChildProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, IntPtr size,
        uint allocationType, uint protect);

    [DllImport("kernel32.dll")]
    private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, IntPtr size, uint freeType);

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer,
        IntPtr size, out IntPtr bytesRead);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd, int index);

    private static long GetWindowStyle(IntPtr hWnd) =>
        IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, GwlStyle).ToInt64()
            : GetWindowLong32(hWnd, GwlStyle);

    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private readonly struct PixelPoint
    {
        public PixelPoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public int X { get; }

        public int Y { get; }
    }

    public void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception)
        {
        }
    }

    public void OpenFolder(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
        }
        catch (Exception)
        {
        }
    }

    public void CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception)
        {
        }
    }

    
    
    
    
    public void ArrangeDesktopIcons()
    {
        try
        {
            var listView = FindDesktopListView();
            if (listView == IntPtr.Zero)
            {
                Logger.Info("Shell", "未找到桌面图标视图，跳过重排");
                return;
            }

            
            if ((GetWindowStyle(listView) & LvsAutoArrange) != 0)
            {
                Logger.Info("Shell", "桌面已开启自动排列图标，跳过重排");
                return;
            }

            var count = (int)SendMessage(listView, LvmGetItemCount, IntPtr.Zero, IntPtr.Zero);
            if (count <= 0) return;

            var spacing = (long)SendMessage(listView, LvmGetItemSpacing, IntPtr.Zero, IntPtr.Zero);
            var spacingX = (int)(spacing & 0xFFFF);
            var spacingY = (int)((spacing >> 16) & 0xFFFF);
            if (spacingX <= 0 || spacingY <= 0) return;

            
            var originX = spacingX;
            var originY = spacingY;
            if (TryGetItemPosition(listView, 0, out var first))
            {
                originX = (first.X % spacingX + spacingX) % spacingX;
                originY = (first.Y % spacingY + spacingY) % spacingY;
            }

            GetClientRect(listView, out var client);
            var rows = Math.Max(1, (client.Bottom - originY) / spacingY);

            for (var i = 0; i < count; i++)
            {
                var x = originX + i / rows * spacingX;
                var y = originY + i % rows * spacingY;
                SendMessage(listView, LvmSetItemPosition, (IntPtr)i, (IntPtr)PackPosition(x, y));
            }

            VerifyArrangement(listView, count, rows, spacingX, spacingY, originY);
        }
        catch (Exception ex)
        {
            Logger.Error("Shell", ex);
        }
    }

    
    private static void VerifyArrangement(IntPtr listView, int count, int rows,
        int spacingX, int spacingY, int originY)
    {
        if (count < 2 || rows < 2) return;
        if (!TryGetItemPosition(listView, 1, out var second)) return;

        var expectedY = originY + spacingY;
        if (Math.Abs(second.Y - expectedY) > 2)
        {
            Logger.Info("Shell",
                $"桌面图标重排未完全生效：期望 y={expectedY}，实际 ({second.X},{second.Y})");
        }
    }

    private static bool TryGetItemPosition(IntPtr listView, int index, out PixelPoint position)
    {
        position = default;

        GetWindowThreadProcessId(listView, out var processId);
        if (processId == 0) return false;

        var process = OpenProcess(ProcessVmOperation | ProcessVmRead | ProcessVmWrite, false, processId);
        if (process == IntPtr.Zero) return false;

        var remote = VirtualAllocEx(process, IntPtr.Zero, (IntPtr)8,
            MemCommit | MemReserve, PageReadWrite);

        if (remote == IntPtr.Zero)
        {
            CloseHandle(process);
            return false;
        }

        try
        {
            
            SendMessage(listView, LvmGetItemPosition, (IntPtr)index, remote);

            var buffer = new byte[8];
            if (!ReadProcessMemory(process, remote, buffer, (IntPtr)buffer.Length, out _))
            {
                return false;
            }

            position = new PixelPoint(
                BitConverter.ToInt32(buffer, 0),
                BitConverter.ToInt32(buffer, 4));
            return true;
        }
        finally
        {
            VirtualFreeEx(process, remote, IntPtr.Zero, MemRelease);
            CloseHandle(process);
        }
    }

    private static int PackPosition(int x, int y) => ((y & 0xFFFF) << 16) | (x & 0xFFFF);

    
    private static IntPtr FindDesktopListView()
    {
        var defView = FindDesktopDefView();
        if (defView == IntPtr.Zero) return IntPtr.Zero;

        var result = IntPtr.Zero;

        EnumChildWindows(defView, (hWnd, _) =>
        {
            var className = new StringBuilder(128);
            GetClassName(hWnd, className, className.Capacity);

            if (!className.ToString().Equals("SysListView32", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            result = hWnd;
            return false;
        }, IntPtr.Zero);

        return result;
    }

    
    private static IntPtr FindDesktopDefView()
    {
        var progman = FindWindow("Progman", null);
        var defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (defView != IntPtr.Zero) return defView;

        var worker = IntPtr.Zero;
        while (true)
        {
            worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
            if (worker == IntPtr.Zero) return IntPtr.Zero;

            defView = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView != IntPtr.Zero) return defView;
        }
    }
}
