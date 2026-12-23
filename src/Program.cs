using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using AstaPSLauncher.UI;

namespace AstaPSLauncher
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string staleOld = System.IO.Path.Combine(baseDir, "AstaLauncher.exe.old");
                if (System.IO.File.Exists(staleOld)) System.IO.File.Delete(staleOld);
                string staleLegacyOld = System.IO.Path.Combine(baseDir, "SnezhnayaGI.exe.old");
                if (System.IO.File.Exists(staleLegacyOld)) System.IO.File.Delete(staleLegacyOld);
                string staleVid = System.IO.Path.Combine(baseDir, "assets", "background.mp4.old");
                if (System.IO.File.Exists(staleVid)) System.IO.File.Delete(staleVid);
            }
            catch { }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Global\\AstaLauncher_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("AstaLauncher 已经在运行中，请查看任务栏窗口。\nAstaLauncher is already running.", "AstaLauncher", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException += (s, e) =>
                {
                    MessageBox.Show("启动器遇到未处理的异常：" + e.Exception.Message, "运行提示", MessageBoxButton.OK, MessageBoxImage.Error);
                    e.Handled = true;
                };

                MainWindow mainWin = new MainWindow();
                app.MainWindow = mainWin;
                app.Run(mainWin);
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                    _singleInstanceMutex.Dispose();
                }
            }
        }
    }
}
