using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace WizFileUltra
{
    public static class ShellContextMenuHelper
    {
        [DllImport("shell32.dll")]
        private static extern void ILFree(IntPtr pidl);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetDesktopFolder(out IShellFolder ppshf);

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern int TrackPopupMenuEx(IntPtr hmenu, uint fuFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214e4-0000-0000-c000-000000000046")]
        public interface IContextMenu
        {
            [PreserveSig]
            int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

            [PreserveSig]
            int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

            [PreserveSig]
            int GetCommandString(UIntPtr idcmd, uint uflags, IntPtr reserved, [MarshalAs(UnmanagedType.LPArray)] byte[] commandstring, uint cch);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214f4-0000-0000-c000-000000000046")]
        public interface IContextMenu2 : IContextMenu
        {
            [PreserveSig]
            new int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

            [PreserveSig]
            new int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

            [PreserveSig]
            new int GetCommandString(UIntPtr idcmd, uint uflags, IntPtr reserved, [MarshalAs(UnmanagedType.LPArray)] byte[] commandstring, uint cch);

            [PreserveSig]
            int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719")]
        public interface IContextMenu3 : IContextMenu2
        {
            [PreserveSig]
            new int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

            [PreserveSig]
            new int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

            [PreserveSig]
            new int GetCommandString(UIntPtr idcmd, uint uflags, IntPtr reserved, [MarshalAs(UnmanagedType.LPArray)] byte[] commandstring, uint cch);

            [PreserveSig]
            new int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);

            [PreserveSig]
            int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct CMINVOKECOMMANDINFOEX
        {
            public int cbSize;
            public int fMask;
            public IntPtr hwnd;
            public IntPtr lpVerb;
            [MarshalAs(UnmanagedType.LPStr)]
            public string lpParameters;
            [MarshalAs(UnmanagedType.LPStr)]
            public string lpDirectory;
            public int nShow;
            public int dwHotKey;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.LPStr)]
            public string lpTitle;
            public IntPtr lpVerbW;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpParametersW;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpDirectoryW;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpTitleW;
            public POINT ptInvoke;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214E6-0000-0000-C000-000000000046")]
        public interface IShellFolder
        {
            [PreserveSig]
            int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, out uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
            [PreserveSig]
            int EnumObjects(IntPtr hwnd, int grfFlags, out IntPtr ppenumIDList);
            [PreserveSig]
            int BindToObject(IntPtr pidl, IntPtr pbc, [In] ref Guid riid, out IntPtr ppv);
            [PreserveSig]
            int BindToStorage(IntPtr pidl, IntPtr pbc, [In] ref Guid riid, out IntPtr ppv);
            [PreserveSig]
            int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
            [PreserveSig]
            int CreateViewObject(IntPtr hwndOwner, [In] ref Guid riid, out IntPtr ppv);
            [PreserveSig]
            int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl, ref uint rgfInOut);
            [PreserveSig]
            int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] apidl, [In] ref Guid riid, ref uint rgfReserved, out IntPtr ppv);
            [PreserveSig]
            int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr lpName);
            [PreserveSig]
            int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
        }

        private const uint CMF_NORMAL = 0x00000000;
        private const uint CMF_EXPLORE = 0x00000004;
        private const uint TPM_RETURNCMD = 0x0100;
        private const uint TPM_RIGHTBUTTON = 0x0002;
        private const int SW_SHOWNORMAL = 1;
        private const int CMIC_MASK_UNICODE = 0x00004000;

        private const int WM_DRAWITEM = 0x002B;
        private const int WM_MEASUREITEM = 0x002C;
        private const int WM_INITMENUPOPUP = 0x0116;
        private const int WM_MENUCHAR = 0x0120;

        public static bool ShowShellContextMenu(string filePath, int screenX, int screenY, IntPtr hwndOwner)
        {
            if (string.IsNullOrEmpty(filePath) || (!File.Exists(filePath) && !Directory.Exists(filePath)))
                return false;

            IShellFolder desktopFolder = null;
            IShellFolder targetFolder = null;
            IntPtr parentPidl = IntPtr.Zero;
            IntPtr filePidl = IntPtr.Zero;
            IntPtr pContextMenu = IntPtr.Zero;
            IContextMenu contextMenu = null;
            IntPtr hMenu = IntPtr.Zero;

            try
            {
                if (SHGetDesktopFolder(out desktopFolder) != 0 || desktopFolder == null)
                    return false;

                string parentDir = Path.GetDirectoryName(filePath);
                string fileName = Path.GetFileName(filePath);
                if (string.IsNullOrEmpty(parentDir) || string.IsNullOrEmpty(fileName))
                    return false;

                uint eaten = 0, attr = 0;
                if (desktopFolder.ParseDisplayName(hwndOwner, IntPtr.Zero, parentDir, out eaten, out parentPidl, ref attr) != 0 || parentPidl == IntPtr.Zero)
                    return false;

                Guid iidShellFolder = typeof(IShellFolder).GUID;
                if (desktopFolder.BindToObject(parentPidl, IntPtr.Zero, ref iidShellFolder, out IntPtr pv) != 0 || pv == IntPtr.Zero)
                    return false;

                try
                {
                    targetFolder = (IShellFolder)Marshal.GetObjectForIUnknown(pv);
                }
                finally
                {
                    Marshal.Release(pv);
                }

                if (targetFolder.ParseDisplayName(hwndOwner, IntPtr.Zero, fileName, out eaten, out filePidl, ref attr) != 0 || filePidl == IntPtr.Zero)
                    return false;

                IntPtr[] pidls = new IntPtr[] { filePidl };
                Guid iidContextMenu = typeof(IContextMenu).GUID;
                uint reserved = 0;
                if (targetFolder.GetUIObjectOf(hwndOwner, 1, pidls, ref iidContextMenu, ref reserved, out pContextMenu) != 0 || pContextMenu == IntPtr.Zero)
                    return false;

                contextMenu = (IContextMenu)Marshal.GetObjectForIUnknown(pContextMenu);
                var cm2 = contextMenu as IContextMenu2;
                var cm3 = contextMenu as IContextMenu3;

                hMenu = CreatePopupMenu();
                if (hMenu == IntPtr.Zero) return false;

                uint idCmdFirst = 1;
                uint idCmdLast = 0x7FFF;
                contextMenu.QueryContextMenu(hMenu, 0, idCmdFirst, idCmdLast, CMF_NORMAL | CMF_EXPLORE);

                HwndSource hwndSource = HwndSource.FromHwnd(hwndOwner);
                IntPtr HookProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
                {
                    if (msg == WM_INITMENUPOPUP || msg == WM_DRAWITEM || msg == WM_MEASUREITEM || msg == WM_MENUCHAR)
                    {
                        if (cm3 != null && cm3.HandleMenuMsg2((uint)msg, wParam, lParam, out IntPtr lResult) == 0)
                        {
                            handled = true;
                            return msg == WM_MENUCHAR ? lResult : IntPtr.Zero;
                        }
                        if (cm2 != null && msg != WM_MENUCHAR && cm2.HandleMenuMsg((uint)msg, wParam, lParam) == 0)
                        {
                            handled = true;
                            return IntPtr.Zero;
                        }
                    }
                    return IntPtr.Zero;
                }

                int selectedCmd;
                hwndSource?.AddHook(HookProc);
                try
                {
                    selectedCmd = TrackPopupMenuEx(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, screenX, screenY, hwndOwner, IntPtr.Zero);
                }
                finally
                {
                    hwndSource?.RemoveHook(HookProc);
                }

                if (selectedCmd >= (int)idCmdFirst)
                {
                    var invokeInfo = new CMINVOKECOMMANDINFOEX
                    {
                        cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFOEX)),
                        fMask = CMIC_MASK_UNICODE,
                        hwnd = hwndOwner,
                        lpVerb = (IntPtr)(selectedCmd - idCmdFirst),
                        lpVerbW = (IntPtr)(selectedCmd - idCmdFirst),
                        lpDirectory = parentDir,
                        lpDirectoryW = parentDir,
                        nShow = SW_SHOWNORMAL,
                        ptInvoke = new POINT { X = screenX, Y = screenY }
                    };
                    contextMenu.InvokeCommand(ref invokeInfo);
                }

                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("ShowShellContextMenu failed", ex);
                return false;
            }
            finally
            {
                if (hMenu != IntPtr.Zero) DestroyMenu(hMenu);
                if (contextMenu != null) Marshal.ReleaseComObject(contextMenu);
                if (pContextMenu != IntPtr.Zero) Marshal.Release(pContextMenu);
                if (filePidl != IntPtr.Zero) ILFree(filePidl);
                if (parentPidl != IntPtr.Zero) ILFree(parentPidl);
                if (targetFolder != null) Marshal.ReleaseComObject(targetFolder);
                if (desktopFolder != null) Marshal.ReleaseComObject(desktopFolder);
            }
        }
    }
}
