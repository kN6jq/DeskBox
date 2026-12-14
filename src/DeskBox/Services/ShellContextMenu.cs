using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeskBox.Services;

/// <summary>
/// 弹出资源管理器原生的文件/文件夹右键菜单（与桌面右键一致），
/// 并可在菜单底部追加应用自己的菜单项。
/// </summary>
internal static class ShellContextMenu
{
    /// <summary>追加到原生菜单底部的自定义项。</summary>
    public sealed record ExtraItem(string Text, Action Invoke);

    private const uint CmfNormal = 0x0000;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;
    private const uint MfString = 0x0000;
    private const uint MfSeparator = 0x0800;
    private const uint ExtraIdBase = 0x8000;
    private const int SwShownormal = 1;
    private const uint WmNull = 0x0000;

    [StructLayout(LayoutKind.Sequential)]
    private struct CMInvokeCommandInfoEx
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public IntPtr lpParameters;
        public IntPtr lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr lpTitle;
        public IntPtr lpVerbW;
        public IntPtr lpParametersW;
        public IntPtr lpDirectoryW;
        public IntPtr lpTitleW;
        public int ptInvokeX;
        public int ptInvokeY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    private interface IShellFolder
    {
        void ParseDisplayName(IntPtr hwnd, IntPtr pbc,
            [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName,
            out uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);

        void EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);

        void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        void BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);

        void CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);

        void GetAttributesOf(uint cidl, IntPtr apidl, ref uint rgfInOut);

        [PreserveSig]
        int GetUIObjectOf(IntPtr hwndOwner, uint cidl, IntPtr apidl,
            ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);

        void GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);

        void SetNameOf(IntPtr hwnd, IntPtr pidl,
            [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    private interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr hMenu, uint indexMenu, int idCmdFirst, int idCmdLast, uint uFlags);

        void InvokeCommand(ref CMInvokeCommandInfoEx pici);

        void GetCommandString(IntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string pszName, IntPtr pbc,
        out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(IntPtr pidl, ref Guid riid,
        out IntPtr ppv, out IntPtr ppidlLast);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, IntPtr uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y,
        IntPtr hwnd, IntPtr lptpm);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>在鼠标位置弹出原生右键菜单并执行所选命令；失败时静默忽略。</summary>
    public static void Show(IntPtr owner, string path, params ExtraItem[] extras)
    {
        var pidl = IntPtr.Zero;
        var menu = IntPtr.Zero;
        object? folderObject = null;
        object? menuObject = null;

        try
        {
            if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _) != 0 || pidl == IntPtr.Zero) return;

            var iidFolder = typeof(IShellFolder).GUID;
            if (SHBindToParent(pidl, ref iidFolder, out var folderPtr, out var childPidl) != 0 ||
                folderPtr == IntPtr.Zero)
            {
                return;
            }

            folderObject = Marshal.GetObjectForIUnknown(folderPtr);
            var folder = (IShellFolder)folderObject;

            // GetUIObjectOf 需要「PIDL 数组」，单项也要单独封送
            var pidlArray = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                Marshal.WriteIntPtr(pidlArray, childPidl);

                var iidMenu = typeof(IContextMenu).GUID;
                if (folder.GetUIObjectOf(owner, 1, pidlArray, ref iidMenu, IntPtr.Zero, out var menuPtr) != 0 ||
                    menuPtr == IntPtr.Zero)
                {
                    return;
                }

                menuObject = Marshal.GetObjectForIUnknown(menuPtr);
            }
            finally
            {
                Marshal.FreeHGlobal(pidlArray);
            }

            var contextMenu = (IContextMenu)menuObject;
            menu = CreatePopupMenu();
            if (menu == IntPtr.Zero) return;

            var added = contextMenu.QueryContextMenu(menu, 0, 1, 0x7FFF, CmfNormal);
            if (added < 0) return;

            if (extras.Length > 0)
            {
                AppendMenu(menu, MfSeparator, IntPtr.Zero, null);
                for (var i = 0; i < extras.Length; i++)
                {
                    AppendMenu(menu, MfString, (IntPtr)(ExtraIdBase + (uint)i), extras[i].Text);
                }
            }

            GetCursorPos(out var cursor);
            SetForegroundWindow(owner);

            var command = TrackPopupMenuEx(menu, TpmReturnCmd | TpmRightButton,
                cursor.X, cursor.Y, owner, IntPtr.Zero);

            // 让菜单正确收起，避免焦点残留
            PostMessage(owner, WmNull, IntPtr.Zero, IntPtr.Zero);

            if (command <= 0) return;

            if (command >= ExtraIdBase)
            {
                var index = (int)(command - ExtraIdBase);
                if (index < extras.Length) extras[index].Invoke();
                return;
            }

            var info = new CMInvokeCommandInfoEx
            {
                cbSize = Marshal.SizeOf<CMInvokeCommandInfoEx>(),
                hwnd = owner,
                lpVerb = (IntPtr)(command - 1),
                nShow = SwShownormal,
                ptInvokeX = cursor.X,
                ptInvokeY = cursor.Y
            };

            contextMenu.InvokeCommand(ref info);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ShellContextMenu] 弹出右键菜单失败 {path}: {ex.Message}");
        }
        finally
        {
            if (menu != IntPtr.Zero) DestroyMenu(menu);
            if (menuObject is not null) Marshal.ReleaseComObject(menuObject);
            if (folderObject is not null) Marshal.ReleaseComObject(folderObject);
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
        }
    }
}
