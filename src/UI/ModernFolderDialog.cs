using System;
using System.IO;
using System.Reflection;
using System.Windows;
using Forms = System.Windows.Forms;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// Displays the modern Windows Explorer folder picker dialog ("选择文件夹")
    /// by driving the OS Vista FileOpenDialog path built into System.Windows.Forms.OpenFileDialog,
    /// avoiding legacy XP tree-view FolderBrowserDialog with zero external dependencies.
    /// </summary>
    public static class ModernFolderDialog
    {
        public static string PickFolder(Window owner, string title, string initialDirectory)
        {
            string picked = TryPickViaModernOpenFileDialog(title, initialDirectory);
            if (picked != null)
                return picked;

            // Safe fallback if the system blocks reflection on FileDialog internals
            using (Forms.FolderBrowserDialog fbd = new Forms.FolderBrowserDialog())
            {
                fbd.Description = title ?? "选择文件夹";
                if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
                    fbd.SelectedPath = initialDirectory;
                return fbd.ShowDialog() == Forms.DialogResult.OK ? fbd.SelectedPath : null;
            }
        }

        private static string TryPickViaModernOpenFileDialog(string title, string initialDirectory)
        {
            try
            {
                using (Forms.OpenFileDialog ofd = new Forms.OpenFileDialog())
                {
                    ofd.Title = string.IsNullOrWhiteSpace(title) ? "选择文件夹" : title;
                    ofd.CheckFileExists = false;
                    ofd.CheckPathExists = true;
                    ofd.ValidateNames = false;
                    ofd.FileName = "选择此文件夹";
                    if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
                        ofd.InitialDirectory = initialDirectory;

                    Assembly winFormsAsm = typeof(Forms.FileDialog).Assembly;
                    Type nativeType = winFormsAsm.GetType("System.Windows.Forms.FileDialogNative+IFileDialog");
                    Type fosEnum = winFormsAsm.GetType("System.Windows.Forms.FileDialogNative+FOS");
                    MethodInfo createVista = typeof(Forms.OpenFileDialog).GetMethod("CreateVistaDialog", BindingFlags.Instance | BindingFlags.NonPublic);
                    MethodInfo onBeforeVista = typeof(Forms.FileDialog).GetMethod("OnBeforeVistaDialog", BindingFlags.Instance | BindingFlags.NonPublic);
                    MethodInfo getOptions = typeof(Forms.FileDialog).GetMethod("GetOptions", BindingFlags.Instance | BindingFlags.NonPublic);

                    if (nativeType == null || fosEnum == null || createVista == null || onBeforeVista == null || getOptions == null)
                        return null;

                    object vistaDlg = createVista.Invoke(ofd, new object[0]);
                    onBeforeVista.Invoke(ofd, new object[] { vistaDlg });

                    uint baseOpts = Convert.ToUInt32(getOptions.Invoke(ofd, new object[0]));
                    uint pickFoldersFlag = Convert.ToUInt32(Enum.Parse(fosEnum, "FOS_PICKFOLDERS"));
                    uint finalOpts = baseOpts | pickFoldersFlag;

                    MethodInfo setOptions = nativeType.GetMethod("SetOptions");
                    setOptions.Invoke(vistaDlg, new object[] { Enum.ToObject(fosEnum, finalOpts) });

                    MethodInfo setTitle = nativeType.GetMethod("SetTitle");
                    if (setTitle != null)
                        setTitle.Invoke(vistaDlg, new object[] { ofd.Title });

                    MethodInfo showMethod = nativeType.GetMethod("Show");
                    int hr = Convert.ToInt32(showMethod.Invoke(vistaDlg, new object[] { IntPtr.Zero }));
                    if (hr != 0)
                        return string.Empty; // User cancelled

                    MethodInfo getResult = nativeType.GetMethod("GetResult");
                    object[] outArgs = new object[] { null };
                    getResult.Invoke(vistaDlg, outArgs);
                    object shellItem = outArgs[0];
                    if (shellItem == null)
                        return string.Empty;

                    Type shellItemType = winFormsAsm.GetType("System.Windows.Forms.FileDialogNative+IShellItem");
                    Type sigdnType = winFormsAsm.GetType("System.Windows.Forms.FileDialogNative+SIGDN");
                    MethodInfo getDisplayName = shellItemType.GetMethod("GetDisplayName");
                    object fileSysFlag = Enum.Parse(sigdnType, "SIGDN_FILESYSPATH");
                    object[] nameArgs = new object[] { fileSysFlag, null };
                    getDisplayName.Invoke(shellItem, nameArgs);
                    return nameArgs[1] as string ?? string.Empty;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
