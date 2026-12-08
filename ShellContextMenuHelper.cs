using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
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

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool InsertMenuW(IntPtr hMenu, uint uPosition, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

        [DllImport("user32.dll")]
        private static extern int GetMenuItemCount(IntPtr hMenu);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetMenuStringW(IntPtr hMenu, uint uIDItem, StringBuilder lpString, int cchMax, uint flags);

        [DllImport("user32.dll")]
        private static extern uint GetMenuItemID(IntPtr hMenu, int nPos);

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

        private const uint MF_BYPOSITION = 0x00000400;
        private const uint MF_STRING = 0x00000000;
        private const uint MF_SEPARATOR = 0x00000800;

        private const uint IdCmdFirst = 1;
        private const uint IdCmdLast = 0x7FFF;
        private const int CmdOpenFolder = 0x9001;
        private const int CmdCopyPath = 0x9002;
        private const int CmdCopyDir = 0x9003;

        public sealed class CustomMenuActions
        {
            public string OpenFolderLabel { get; set; }
            public string CopyPathLabel { get; set; }
            public string CopyDirLabel { get; set; }
            public Action OnOpenFolder { get; set; }
            public Action OnCopyPath { get; set; }
            public Action OnCopyDir { get; set; }
        }

        private sealed class PreparedMenu : IDisposable
        {
            public IShellFolder DesktopFolder;
            public IShellFolder TargetFolder;
            public IntPtr ParentPidl;
            public IntPtr FilePidl;
            public IntPtr PContextMenu;
            public IContextMenu ContextMenu;
            public IntPtr HMenu;
            public string ParentDir;

            public void Dispose()
            {
                if (HMenu != IntPtr.Zero) DestroyMenu(HMenu);
                if (ContextMenu != null) Marshal.ReleaseComObject(ContextMenu);
                if (PContextMenu != IntPtr.Zero) Marshal.Release(PContextMenu);
                if (FilePidl != IntPtr.Zero) ILFree(FilePidl);
                if (ParentPidl != IntPtr.Zero) ILFree(ParentPidl);
                if (TargetFolder != null) Marshal.ReleaseComObject(TargetFolder);
                if (DesktopFolder != null) Marshal.ReleaseComObject(DesktopFolder);
            }
        }

        private static PreparedMenu PrepareShellMenu(string filePath, IntPtr hwndOwner, CustomMenuActions customActions)
        {
            var menu = new PreparedMenu();
            try
            {
                if (SHGetDesktopFolder(out menu.DesktopFolder) != 0 || menu.DesktopFolder == null)
                {
                    menu.Dispose();
                    return null;
                }

                menu.ParentDir = Path.GetDirectoryName(filePath);
                string fileName = Path.GetFileName(filePath);
                if (string.IsNullOrEmpty(menu.ParentDir) || string.IsNullOrEmpty(fileName))
                {
                    menu.Dispose();
                    return null;
                }

                uint eaten = 0, attr = 0;
                if (menu.DesktopFolder.ParseDisplayName(hwndOwner, IntPtr.Zero, menu.ParentDir, out eaten, out menu.ParentPidl, ref attr) != 0 || menu.ParentPidl == IntPtr.Zero)
                {
                    menu.Dispose();
                    return null;
                }

                Guid iidShellFolder = typeof(IShellFolder).GUID;
                if (menu.DesktopFolder.BindToObject(menu.ParentPidl, IntPtr.Zero, ref iidShellFolder, out IntPtr pv) != 0 || pv == IntPtr.Zero)
                {
                    menu.Dispose();
                    return null;
                }

                try
                {
                    menu.TargetFolder = (IShellFolder)Marshal.GetObjectForIUnknown(pv);
                }
                finally
                {
                    Marshal.Release(pv);
                }

                if (menu.TargetFolder.ParseDisplayName(hwndOwner, IntPtr.Zero, fileName, out eaten, out menu.FilePidl, ref attr) != 0 || menu.FilePidl == IntPtr.Zero)
                {
                    menu.Dispose();
                    return null;
                }

                IntPtr[] pidls = new IntPtr[] { menu.FilePidl };
                Guid iidContextMenu = typeof(IContextMenu).GUID;
                uint reserved = 0;
                if (menu.TargetFolder.GetUIObjectOf(hwndOwner, 1, pidls, ref iidContextMenu, ref reserved, out menu.PContextMenu) != 0 || menu.PContextMenu == IntPtr.Zero)
                {
                    menu.Dispose();
                    return null;
                }

                menu.ContextMenu = (IContextMenu)Marshal.GetObjectForIUnknown(menu.PContextMenu);
                menu.HMenu = CreatePopupMenu();
                if (menu.HMenu == IntPtr.Zero)
                {
                    menu.Dispose();
                    return null;
                }

                menu.ContextMenu.QueryContextMenu(menu.HMenu, 0, IdCmdFirst, IdCmdLast, CMF_NORMAL | CMF_EXPLORE);
                PrependCustomMenuItems(menu.HMenu, customActions);
                return menu;
            }
            catch
            {
                menu.Dispose();
                throw;
            }
        }

        private static void PrependCustomMenuItems(IntPtr hMenu, CustomMenuActions customActions)
        {
            if (customActions == null) return;

            uint pos = 0;
            if (!string.IsNullOrEmpty(customActions.OpenFolderLabel))
                InsertMenuW(hMenu, pos++, MF_BYPOSITION | MF_STRING, (UIntPtr)CmdOpenFolder, customActions.OpenFolderLabel);
            if (!string.IsNullOrEmpty(customActions.CopyPathLabel))
                InsertMenuW(hMenu, pos++, MF_BYPOSITION | MF_STRING, (UIntPtr)CmdCopyPath, customActions.CopyPathLabel);
            if (!string.IsNullOrEmpty(customActions.CopyDirLabel))
                InsertMenuW(hMenu, pos++, MF_BYPOSITION | MF_STRING, (UIntPtr)CmdCopyDir, customActions.CopyDirLabel);
            if (pos > 0)
                InsertMenuW(hMenu, pos, MF_BYPOSITION | MF_SEPARATOR, UIntPtr.Zero, null);
        }

        public static List<string> InspectMenuItemsForTest(string filePath, CustomMenuActions customActions)
        {
            var items = new List<string>();
            if (string.IsNullOrEmpty(filePath) || (!File.Exists(filePath) && !Directory.Exists(filePath)))
                return items;

            using (var prepared = PrepareShellMenu(filePath, IntPtr.Zero, customActions))
            {
                if (prepared == null) return items;
                int count = GetMenuItemCount(prepared.HMenu);
                var sb = new StringBuilder(256);
                for (int i = 0; i < count; i++)
                {
                    sb.Clear();
                    GetMenuStringW(prepared.HMenu, (uint)i, sb, sb.Capacity, MF_BYPOSITION);
                    uint id = GetMenuItemID(prepared.HMenu, i);
                    items.Add($"[{i}] id=0x{id:X} text='{sb}'");
                }
            }
            return items;
        }

        public static bool ShowShellContextMenu(string filePath, int screenX, int screenY, IntPtr hwndOwner, CustomMenuActions customActions = null)
        {
            if (string.IsNullOrEmpty(filePath) || (!File.Exists(filePath) && !Directory.Exists(filePath)))
                return false;

            try
            {
                using (var prepared = PrepareShellMenu(filePath, hwndOwner, customActions))
                {
                    if (prepared == null) return false;

                    var cm2 = prepared.ContextMenu as IContextMenu2;
                    var cm3 = prepared.ContextMenu as IContextMenu3;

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
                        selectedCmd = TrackPopupMenuEx(prepared.HMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, screenX, screenY, hwndOwner, IntPtr.Zero);
                    }
                    finally
                    {
                        hwndSource?.RemoveHook(HookProc);
                    }

                    if (selectedCmd == CmdOpenFolder)
                    {
                        customActions?.OnOpenFolder?.Invoke();
                    }
                    else if (selectedCmd == CmdCopyPath)
                    {
                        customActions?.OnCopyPath?.Invoke();
                    }
                    else if (selectedCmd == CmdCopyDir)
                    {
                        customActions?.OnCopyDir?.Invoke();
                    }
                    else if (selectedCmd >= (int)IdCmdFirst && selectedCmd <= (int)IdCmdLast)
                    {
                        var invokeInfo = new CMINVOKECOMMANDINFOEX
                        {
                            cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFOEX)),
                            fMask = CMIC_MASK_UNICODE,
                            hwnd = hwndOwner,
                            lpVerb = (IntPtr)(selectedCmd - IdCmdFirst),
                            lpVerbW = (IntPtr)(selectedCmd - IdCmdFirst),
                            lpDirectory = prepared.ParentDir,
                            lpDirectoryW = prepared.ParentDir,
                            nShow = SW_SHOWNORMAL,
                            ptInvoke = new POINT { X = screenX, Y = screenY }
                        };
                        prepared.ContextMenu.InvokeCommand(ref invokeInfo);
                    }

                    return true;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("ShowShellContextMenu failed", ex);
                return false;
            }
        }
    }
}
