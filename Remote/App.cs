using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace VideoKioskSync.Client
{
    public class App : Application
    {
        private const string AppMutexName = "VideoKioskSync_Official_Remote_Mutex_2026";
        private static Mutex _appMutex;
        private static int _uiExceptionDepth;
        private static int _uiExceptionCount;
        private static DateTime _lastUiExceptionUtc = DateTime.MinValue;

        [STAThread]
        public static void Main(string[] args)
        {
            if (SelfUpdater.TryHandleApplyUpdateArgs(args))
            {
                return;
            }
            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--configure-remote-firewall", StringComparison.OrdinalIgnoreCase))
                    {
                        int udpPort = AppInfo.DefaultDiscoveryPort;
                        string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        if (i + 1 < args.Length) int.TryParse(args[i + 1], out udpPort);
                        if (i + 2 < args.Length) exePath = args[i + 2];
                        string fwErr;
                        bool ok = RemoteFirewallHelper.ConfigureFirewallElevated(udpPort, exePath, out fwErr);
                        Environment.Exit(ok ? 0 : 1);
                        return;
                    }
                }
            }
            AlertLibraryStore.ConfigDirectoryProvider = ClientConfig.GetConfigDirectory;
            Theme.EnterpriseRemoteMode = true;
            Theme.Apply(ThemeKind.Dark);

            bool isPostUpdate = HasArg(args, "--post-update");
            bool isUpdateFailed = HasArg(args, "--update-failed");

            bool isFirstInstance = false;
            try
            {
                for (int waitIdx = 0; waitIdx < ((isPostUpdate || isUpdateFailed) ? 10 : 1); waitIdx++)
                {
                    if (_appMutex != null)
                    {
                        try { _appMutex.Dispose(); } catch { }
                        _appMutex = null;
                    }
                    _appMutex = new Mutex(true, AppMutexName, out isFirstInstance);
                    if (isFirstInstance || !(isPostUpdate || isUpdateFailed)) break;
                    Thread.Sleep(250);
                }
                if (!isFirstInstance)
                {
                    UiStyles.ShowThemedMessage(
                        null,
                        "O VideoKioskSync Remote já está em execução.",
                        "VideoKioskSync Remote",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                if (isPostUpdate)
                {
                    try
                    {
                        string bak = System.Reflection.Assembly.GetExecutingAssembly().Location + ".bak";
                        if (File.Exists(bak)) File.Delete(bak);
                    }
                    catch { }
                }

                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    LogCrash("AppDomain.UnhandledException", e.ExceptionObject as Exception);
                };

                TaskScheduler.UnobservedTaskException += (s, e) =>
                {
                    LogCrash("TaskScheduler.UnobservedTaskException", e.Exception);
                    e.SetObserved();
                };

                var app = new App();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    LogCrash("DispatcherUnhandledException", e.Exception);

                    if (e.Exception is OutOfMemoryException || e.Exception is StackOverflowException)
                    {
                        return;
                    }

                    DateTime now = DateTime.UtcNow;
                    if ((now - _lastUiExceptionUtc).TotalSeconds > 10)
                    {
                        _uiExceptionCount = 0;
                    }
                    _lastUiExceptionUtc = now;
                    _uiExceptionCount++;

                    // Evita loop infinito de popups modais em falhas recorrentes de layout/render
                    if (_uiExceptionCount > 3)
                    {
                        return;
                    }

                    e.Handled = true;
                    if (Interlocked.CompareExchange(ref _uiExceptionDepth, 1, 0) == 0)
                    {
                        try
                        {
                            UiStyles.ShowThemedMessage(
                                null,
                                "Ocorreu um erro no VideoKioskSync Remote:\n\n" + e.Exception.Message,
                                "VideoKioskSync Remote",
                                MessageBoxButton.OK,
                                MessageBoxImage.Error);
                        }
                        catch { }
                        finally
                        {
                            Interlocked.Exchange(ref _uiExceptionDepth, 0);
                        }
                    }
                };

                var window = new MainWindow();
                if (isPostUpdate)
                {
                    window.Loaded += (ls, le) =>
                    {
                        try { window.ShowPostUpdateNotice(true, null); } catch { }
                    };
                }
                else if (isUpdateFailed)
                {
                    string failMsg = null;
                    try
                    {
                        string resPath = Path.Combine(ClientConfig.GetConfigDirectory(), "remote_update_result.json");
                        if (File.Exists(resPath))
                        {
                            string raw = File.ReadAllText(resPath, System.Text.Encoding.UTF8);
                            var parsed = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<ApiResponse>(raw);
                            if (parsed != null && !string.IsNullOrEmpty(parsed.Error)) failMsg = parsed.Error;
                            File.Delete(resPath);
                        }
                    }
                    catch { }
                    window.Loaded += (ls, le) =>
                    {
                        try { window.ShowPostUpdateNotice(false, failMsg); } catch { }
                    };
                }
                app.Run(window);
            }
            finally
            {
                if (_appMutex != null)
                {
                    if (isFirstInstance)
                    {
                        try { _appMutex.ReleaseMutex(); } catch { }
                    }
                    try { _appMutex.Dispose(); } catch { }
                    _appMutex = null;
                }
            }
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null || args.Length == 0) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void LogCrash(string source, Exception ex)
        {
            try
            {
                string dir = ClientConfig.GetConfigDirectory();
                string logPath = Path.Combine(dir, "remote_crash.log");
                try
                {
                    if (File.Exists(logPath) && new FileInfo(logPath).Length > 1024 * 1024)
                    {
                        string prevPath = Path.Combine(dir, "remote_crash.prev.log");
                        if (File.Exists(prevPath)) File.Delete(prevPath);
                        File.Move(logPath, prevPath);
                    }
                }
                catch { }
                string entry = string.Format("[{0:yyyy-MM-dd HH:mm:ss} UTC] {1}: {2}{3}{4}",
                    DateTime.UtcNow,
                    source,
                    ex != null ? ex.ToString() : "(unknown)",
                    Environment.NewLine,
                    Environment.NewLine);
                File.AppendAllText(logPath, entry);
            }
            catch { }
        }
    }
}
