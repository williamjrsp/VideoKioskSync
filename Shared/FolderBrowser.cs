using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace VideoKioskSync {
    /// <summary>
    /// Seletor moderno de pasta do Windows usando IFileDialog (IFileOpenDialog com FOS_PICKFOLDERS).
    /// Permite navegar pelas pastas e visualizar os arquivos dentro delas.
    /// </summary>
    public static class FolderBrowser {
        private const uint FOS_NOCHANGEDIR = 0x00000008;
        private const uint FOS_PICKFOLDERS = 0x00000020;
        private const uint FOS_FORCEFILESYSTEM = 0x00000040;
        private const uint FOS_PATHMUSTEXIST = 0x00000800;

        private const int SIGDN_FILESYSPATH = unchecked((int)0x80058000);
        private const int ERROR_CANCELLED = 1223;
        private const int RPC_E_CANCELLED = unchecked((int)0x800704C7);

        private static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRcw { }

        [ComImport]
        [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog {
            void Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder([MarshalAs(UnmanagedType.Interface)] IShellItem psi);
            void SetFolder([MarshalAs(UnmanagedType.Interface)] IShellItem psi);
            void GetFolder([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void GetCurrentSelection([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void AddPlace([MarshalAs(UnmanagedType.Interface)] IShellItem psi, int fdap);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
        }

        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem {
            void BindToHandler(ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void GetDisplayName(int sigdnName, out IntPtr ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare([MarshalAs(UnmanagedType.Interface)] IShellItem psi, uint hint, out int piOrder);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string path,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out object item);

        [DllImport("ole32.dll")]
        private static extern void CoTaskMemFree(IntPtr pv);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BrowseInfo {
            public IntPtr hwndOwner;
            public IntPtr pidlRoot;
            [MarshalAs(UnmanagedType.LPWStr)] public StringBuilder pszDisplayName;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszTitle;
            public uint ulFlags;
            public IntPtr lpfn;
            public IntPtr lParam;
            public int iImage;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHBrowseForFolder(
            ref BrowseInfo lpBrowseInfo,
            [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName,
            uint ulFlags,
            IntPtr hwndParent,
            out IntPtr ppidl);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHGetPathFromIDList")]
        private static extern bool SHGetPathFromIDList(IntPtr pidl, StringBuilder pszPath);

        private const uint BIF_RETURNONLYFSDIRS = 0x00000001;
        private const uint BIF_NEWDIALOGSTYLE = 0x00000040;
        private const uint BIF_EDITBOX = 0x00000020;
        private const int MAX_PATH = 260;

        public static string ShowDialog(string title, string initialPath = null) {
            string safeTitle = string.IsNullOrEmpty(title) ? "Selecione a Pasta de Mídias" : title;

            try {
                return ShowModernDialog(safeTitle, initialPath);
            } catch (COMException ex) {
                if (ex.ErrorCode == RPC_E_CANCELLED || (ex.ErrorCode & 0xFFFF) == ERROR_CANCELLED) {
                    return null;
                }
                return ShowLegacyDialog(safeTitle, initialPath);
            } catch {
                return ShowLegacyDialog(safeTitle, initialPath);
            }
        }

        private static string ShowModernDialog(string title, string initialPath) {
            IFileOpenDialog dialog = (IFileOpenDialog)new FileOpenDialogRcw();
            try {
                uint options;
                dialog.GetOptions(out options);
                options |= FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST | FOS_NOCHANGEDIR;
                dialog.SetOptions(options);
                dialog.SetTitle(title);

                if (!string.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath)) {
                    IShellItem folder = CreateShellItem(initialPath);
                    if (folder != null) {
                        try {
                            dialog.SetFolder(folder);
                        } finally {
                            Marshal.ReleaseComObject(folder);
                        }
                    }
                }

                dialog.Show(IntPtr.Zero);

                IShellItem item;
                dialog.GetResult(out item);
                try {
                    IntPtr namePtr;
                    item.GetDisplayName(SIGDN_FILESYSPATH, out namePtr);
                    if (namePtr == IntPtr.Zero) return null;
                    try {
                        string selected = Marshal.PtrToStringUni(namePtr);
                        return string.IsNullOrEmpty(selected) ? null : selected;
                    } finally {
                        CoTaskMemFree(namePtr);
                    }
                } finally {
                    Marshal.ReleaseComObject(item);
                }
            } finally {
                Marshal.ReleaseComObject(dialog);
            }
        }

        private static IShellItem CreateShellItem(string path) {
            object item;
            Guid iid = IID_IShellItem;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item);
            return item as IShellItem;
        }

        private static string ShowLegacyDialog(string title, string initialPath) {
            IntPtr pidl = IntPtr.Zero;
            try {
                BrowseInfo info = new BrowseInfo();
                info.hwndOwner = IntPtr.Zero;
                info.pidlRoot = IntPtr.Zero;
                info.pszDisplayName = new StringBuilder(MAX_PATH);
                info.lpszTitle = title;
                info.ulFlags = BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE | BIF_EDITBOX;

                IntPtr result = SHBrowseForFolder(ref info, null, info.ulFlags, IntPtr.Zero, out pidl);
                if (result == IntPtr.Zero || pidl == IntPtr.Zero) return null;

                StringBuilder sb = new StringBuilder(MAX_PATH);
                if (!SHGetPathFromIDList(pidl, sb)) return null;

                string selected = sb.ToString();
                return string.IsNullOrEmpty(selected) ? null : selected;
            } catch {
                return null;
            } finally {
                if (pidl != IntPtr.Zero) CoTaskMemFree(pidl);
            }
        }
    }
}
