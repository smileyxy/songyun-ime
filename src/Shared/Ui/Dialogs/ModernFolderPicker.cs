// Native Windows Explorer folder picker (IFileDialog + FOS_PICKFOLDERS | FOS_FORCESHOWHIDDEN) with FolderBrowserDialog fallback.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RimeWeaselSuite
{
    public static class ModernFolderPicker
    {
        private const uint FOS_NOCHANGEDIR = 0x00000008u;
        private const uint FOS_PICKFOLDERS = 0x00000020u;
        private const uint FOS_FORCEFILESYSTEM = 0x00000040u;
        private const uint FOS_PATHMUSTEXIST = 0x00000800u;
        private const uint FOS_FORCESHOWHIDDEN = 0x10000000u;
        private const uint SIGDN_FILESYSPATH = 0x80058000u;
        private const int HRESULT_CANCELLED = unchecked((int)0x800704C7);
        private static readonly Guid ShellItemIid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");

        /// <summary>
        /// Opens the modern Windows Explorer folder picker (address bar + editable box + hidden folders visible).
        /// Falls back to FolderBrowserDialog if the COM dialog cannot be initialized.
        /// </summary>
        public static bool TryPickFolder(IWin32Window owner, string title, string initialDirectory, out string selectedPath)
        {
            selectedPath = "";
            string initDir = ResolveExistingBrowseDirectory(initialDirectory);

            try
            {
                return TryShowNativeDialog(owner, title, initDir, out selectedPath);
            }
            catch
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    fbd.ShowNewFolderButton = true;
                    if (!string.IsNullOrEmpty(title)) fbd.Description = title;
                    if (!string.IsNullOrEmpty(initDir)) fbd.SelectedPath = initDir;
                    if (fbd.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrWhiteSpace(fbd.SelectedPath))
                    {
                        selectedPath = fbd.SelectedPath.Trim();
                        return true;
                    }
                    return false;
                }
            }
        }

        /// <summary>
        /// Resolves an existing directory for browsing, walking up parent folders when the path does not yet exist.
        /// </summary>
        public static string ResolveExistingBrowseDirectory(string rawPath)
        {
            string expanded = SystemIntegration.ExpandUserPath(rawPath);
            if (string.IsNullOrEmpty(expanded)) return "";
            try
            {
                string cur = Path.GetFullPath(expanded);
                while (!string.IsNullOrEmpty(cur))
                {
                    if (cur.Length > 3) cur = cur.TrimEnd('\\', '/');
                    if (Directory.Exists(cur)) return cur;
                    string parent = Path.GetDirectoryName(cur);
                    if (string.IsNullOrEmpty(parent) || string.Equals(parent, cur, StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                    cur = parent;
                }
            }
            catch { }
            return "";
        }

        /// <summary>
        /// Verifies COM IFileDialog creation and folder-picker options without displaying UI.
        /// </summary>
        public static bool CanCreateNativeDialog()
        {
            IFileDialog dialog = null;
            try
            {
                dialog = (IFileDialog)new FileOpenDialogCom();
                uint opts;
                dialog.GetOptions(out opts);
                dialog.SetOptions(opts | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_NOCHANGEDIR | FOS_PATHMUSTEXIST | FOS_FORCESHOWHIDDEN);
                uint updated;
                dialog.GetOptions(out updated);
                return (updated & (FOS_PICKFOLDERS | FOS_FORCESHOWHIDDEN)) == (FOS_PICKFOLDERS | FOS_FORCESHOWHIDDEN);
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseCom(dialog);
            }
        }

        private static bool TryShowNativeDialog(IWin32Window owner, string title, string initDir, out string selectedPath)
        {
            selectedPath = "";
            IFileDialog dialog = null;
            IShellItem initItem = null;
            IShellItem resultItem = null;
            try
            {
                dialog = (IFileDialog)new FileOpenDialogCom();
                uint curOpts;
                dialog.GetOptions(out curOpts);
                dialog.SetOptions(curOpts | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_NOCHANGEDIR | FOS_PATHMUSTEXIST | FOS_FORCESHOWHIDDEN);

                if (!string.IsNullOrEmpty(title))
                {
                    dialog.SetTitle(title);
                }
                dialog.SetOkButtonLabel("选择文件夹");

                if (!string.IsNullOrEmpty(initDir))
                {
                    Guid iid = ShellItemIid;
                    if (SHCreateItemFromParsingName(initDir, IntPtr.Zero, ref iid, out initItem) == 0 && initItem != null)
                    {
                        dialog.SetFolder(initItem);
                    }
                }

                IntPtr hwnd = (owner != null) ? owner.Handle : IntPtr.Zero;
                int hr = dialog.Show(hwnd);
                if (hr == HRESULT_CANCELLED)
                {
                    return false;
                }
                if (hr != 0)
                {
                    Marshal.ThrowExceptionForHR(hr);
                }

                dialog.GetResult(out resultItem);
                if (resultItem == null) return false;
                string fsPath;
                resultItem.GetDisplayName(SIGDN_FILESYSPATH, out fsPath);
                if (string.IsNullOrWhiteSpace(fsPath)) return false;
                selectedPath = fsPath.Trim();
                return true;
            }
            finally
            {
                ReleaseCom(resultItem);
                ReleaseCom(initItem);
                ReleaseCom(dialog);
            }
        }

        private static void ReleaseCom(object obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
            {
                try { Marshal.FinalReleaseComObject(obj); } catch { }
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(
            string pszPath,
            IntPtr pbc,
            ref Guid riid,
            out IShellItem ppv);

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogCom
        {
        }

        [ComImport]
        [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig]
            int Show([In] IntPtr parent);
            void SetFileTypes([In] uint cFileTypes, [In] IntPtr rgFilterSpec);
            void SetFileTypeIndex([In] uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise([In] IntPtr pfde, out uint pdwCookie);
            void Unadvise([In] uint dwCookie);
            void SetOptions([In] uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder([In] IShellItem psi);
            void SetFolder([In] IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([In, MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([In, MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([In, MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([In, MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
            void AddPlace([In] IShellItem psi, [In] int alignment);
            void SetDefaultExtension([In, MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close([In] int hr);
            void SetClientGuid([In] ref Guid guid);
            void ClearClientData();
            void SetFilter([In] IntPtr pFilter);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler([In] IntPtr pbc, [In] ref Guid bhid, [In] ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName([In] uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes([In] uint sfgaoMask, out uint psfgaoAttribs);
            void Compare([In] IShellItem psi, [In] uint hint, out int piOrder);
        }
    }
}
