using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace Baps;

/// <summary>Win32 通用文件/文件夹对话框（同步、无需 WinRT picker）。</summary>
public static class DialogUtil
{
    private const int OFN_HIDEREADONLY = 0x00000004;
    private const int OFN_NOCHANGEDIR = 0x00000008;
    private const int OFN_ALLOWMULTISELECT = 0x00000200;
    private const int OFN_PATHMUSTEXIST = 0x00000800;
    private const int OFN_FILEMUSTEXIST = 0x00001000;
    private const int OFN_EXPLORER = 0x00080000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OPENFILENAMEW
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public string lpstrFilter;
        public string lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public IntPtr lpstrFileTitle;
        public int nMaxFileTitle;
        public string lpstrInitialDir;
        public string lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        public string lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string lpTemplateName;
        public IntPtr pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BROWSEINFOW
    {
        public IntPtr hwndOwner;
        public IntPtr pidlRoot;
        public IntPtr pszDisplayName;
        public string lpszTitle;
        public int ulFlags;
        public IntPtr lpfn;
        public IntPtr lParam;
        public int iImage;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetOpenFileNameW(ref OPENFILENAMEW ofn);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHBrowseForFolderW(ref BROWSEINFOW bi);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SHGetPathFromIDListW(IntPtr pidl, [Out] char[] path);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

    private delegate int BrowseCallbackProc(IntPtr hwnd, uint msg, IntPtr lParam, IntPtr lpData);

    private static IntPtr HwndOf(Window owner)
    {
        try
        {
            if (owner != null) return WindowNative.GetWindowHandle(owner);
            if (App.MainWindowInstance != null) return WindowNative.GetWindowHandle(App.MainWindowInstance);
        }
        catch { }
        return IntPtr.Zero;
    }

    private static string BuildFilter(string filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return "";
        var parts = filter.Split('|');
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i + 1 < parts.Length; i += 2)
        {
            sb.Append(parts[i]).Append('\0').Append(parts[i + 1]).Append('\0');
        }
        if (sb.Length == 0) { sb.Append(L.T("所有文件 (*.*)")).Append('\0').Append("*.*").Append('\0'); }
        sb.Append('\0');
        return sb.ToString();
    }

    public static string[] PickFiles(Window owner, string title, string filter)
    {
        return ShowOpen(owner, title, filter, true);
    }

    public static string PickFile(Window owner, string title, string filter)
    {
        var files = ShowOpen(owner, title, filter, false);
        return files.Length > 0 ? files[0] : null;
    }

    private static string[] ShowOpen(Window owner, string title, string filter, bool multi)
    {
        IntPtr fileBuf = IntPtr.Zero;
        try
        {
            const int maxChars = 32768;
            fileBuf = Marshal.AllocHGlobal(maxChars * 2);
            Marshal.WriteInt16(fileBuf, 0);
            var ofn = new OPENFILENAMEW
            {
                lStructSize = Marshal.SizeOf<OPENFILENAMEW>(),
                hwndOwner = HwndOf(owner),
                lpstrFilter = BuildFilter(filter),
                nFilterIndex = 1,
                lpstrFile = fileBuf,
                nMaxFile = maxChars,
                lpstrTitle = title ?? "",
                Flags = OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR
                        | OFN_HIDEREADONLY | (multi ? OFN_ALLOWMULTISELECT : 0),
            };
            if (!GetOpenFileNameW(ref ofn)) return Array.Empty<string>();

            var results = new List<string>();
            string first = Marshal.PtrToStringUni(fileBuf, maxChars);
            first ??= "";
            var parts = first.Split('\0');
            if (parts.Length > 1 && parts[1].Length > 0 && multi)
            {
                string dir = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    if (parts[i].Length == 0) break;
                    results.Add(System.IO.Path.Combine(dir, parts[i]));
                }
            }
            else
            {
                if (parts[0].Length > 0) results.Add(parts[0]);
            }
            return results.ToArray();
        }
        catch
        {
            return Array.Empty<string>();
        }
        finally
        {
            if (fileBuf != IntPtr.Zero) Marshal.FreeHGlobal(fileBuf);
        }
    }

    public static string PickFolder(Window owner, string title, string initial)
    {
        IntPtr pidl = IntPtr.Zero;
        BrowseCallbackProc cb = null;
        try
        {
            string initialDir = "";
            if (!string.IsNullOrWhiteSpace(initial))
            {
                try
                {
                    string full = System.IO.Path.GetFullPath(initial);
                    if (System.IO.Directory.Exists(full)) initialDir = full;
                    else
                    {
                        string parent = System.IO.Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(parent) && System.IO.Directory.Exists(parent)) initialDir = parent;
                    }
                }
                catch { }
            }

            if (!string.IsNullOrEmpty(initialDir))
            {
                cb = (hwnd, msg, lParam, lpData) =>
                {
                    if (msg == 1) // BFFM_INITIALIZED
                    {
                        SendMessageW(hwnd, 0x0467 /* BFFM_SETSELECTIONW */, new IntPtr(1), lpData);
                    }
                    return 0;
                };
            }
            IntPtr initPtr = IntPtr.Zero;
            if (!string.IsNullOrEmpty(initialDir)) initPtr = Marshal.StringToHGlobalUni(initialDir);

            var bi = new BROWSEINFOW
            {
                hwndOwner = HwndOf(owner),
                pidlRoot = IntPtr.Zero,
                pszDisplayName = IntPtr.Zero,
                lpszTitle = title ?? "",
                ulFlags = 0x00000001 /* BIF_RETURNONLYFSDIRS */ | 0x00000040 /* BIF_NEWDIALOGSTYLE */,
                lpfn = cb != null ? Marshal.GetFunctionPointerForDelegate(cb) : IntPtr.Zero,
                lParam = initPtr,
            };
            pidl = SHBrowseForFolderW(ref bi);
            if (pidl == IntPtr.Zero) return null;
            var path = new char[260];
            if (!SHGetPathFromIDListW(pidl, path)) return null;
            return new string(path).TrimEnd('\0');
        }
        catch
        {
            return null;
        }
        finally
        {
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
            GC.KeepAlive(cb);
        }
    }
}
