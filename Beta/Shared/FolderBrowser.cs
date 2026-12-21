using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace VideoKioskSync {
    /// <summary>
    /// Seletor moderno de pasta do Windows usando IFileDialog (IFileOpenDialog com FOS_PICKFOLDERS),
    /// com fallback seguro para System.Windows.Forms.FolderBrowserDialog.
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
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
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

        private sealed class Win32WindowWrapper : System.Windows.Forms.IWin32Window {
            private readonly IntPtr _handle;
            public Win32WindowWrapper(IntPtr handle) { _handle = handle; }
            public IntPtr Handle { get { return _handle; } }
        }

        public static string ShowDialog(string title = null, string initialPath = null) {
            return ShowDialogInternal(IntPtr.Zero, title, initialPath);
        }

        public static string ShowDialog(Window owner, string title = null, string initialPath = null) {
            IntPtr ownerHwnd = IntPtr.Zero;
            if (owner != null) {
                try {
                    ownerHwnd = new WindowInteropHelper(owner).Handle;
                } catch { }
            }
            return ShowDialogInternal(ownerHwnd, title, initialPath);
        }

        private static string ShowDialogInternal(IntPtr ownerHwnd, string title, string initialPath) {
            string safeTitle = string.IsNullOrEmpty(title) ? "Selecione a Pasta de Mídias" : title;

            try {
                return ShowModernDialog(ownerHwnd, safeTitle, initialPath);
            } catch (COMException ex) {
                if (ex.ErrorCode == RPC_E_CANCELLED || (ex.ErrorCode & 0xFFFF) == ERROR_CANCELLED) {
                    return null;
                }
                return ShowLegacyDialog(ownerHwnd, safeTitle, initialPath);
            } catch {
                return ShowLegacyDialog(ownerHwnd, safeTitle, initialPath);
            }
        }

        private static string ShowModernDialog(IntPtr ownerHwnd, string title, string initialPath) {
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

                dialog.Show(ownerHwnd);

                IShellItem item;
                dialog.GetResult(out item);
                if (item == null) return null;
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

        private static string ShowLegacyDialog(IntPtr ownerHwnd, string title, string initialPath) {
            try {
                using (var dlg = new System.Windows.Forms.FolderBrowserDialog()) {
                    dlg.Description = title;
                    dlg.ShowNewFolderButton = true;
                    if (!string.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath)) {
                        dlg.SelectedPath = initialPath;
                    }
                    System.Windows.Forms.DialogResult dr = ownerHwnd != IntPtr.Zero
                        ? dlg.ShowDialog(new Win32WindowWrapper(ownerHwnd))
                        : dlg.ShowDialog();
                    if (dr == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath)) {
                        return dlg.SelectedPath;
                    }
                    return null;
                }
            } catch {
                return null;
            }
        }
    }
}
