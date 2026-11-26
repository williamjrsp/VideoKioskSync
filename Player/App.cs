using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;

namespace VideoKioskSync {
    public class App : Application {
        private const string AppMutexName = "VideoKioskSync_Official_Player_Mutex_2026";
        private static Mutex _appMutex;

        private static SyncConfig _config;
        private static PlaylistManager _playlist;
        private static PairingService _pairingService;
        private static SessionManager _sessionManager;
        private static DiscoveryService _discoveryService;
        private static HttpServer _httpServer;

        private static MainWindow _mainWindow;
        private static KioskPlayerWindow _kioskWindow;

        [STAThread]
        public static void Main(string[] args) {
            bool isFirstInstance;
            _appMutex = new Mutex(true, AppMutexName, out isFirstInstance);
            if (!isFirstInstance) {
                MessageBox.Show("O VideoKioskSync Player já está em execução.", "VideoKioskSync", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try {
                var app = new App();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;

                _config = SyncConfig.Load();
                _playlist = new PlaylistManager();
                if (!string.IsNullOrEmpty(_config.FolderPath) && Directory.Exists(_config.FolderPath)) {
                    _playlist.LoadFolder(_config.FolderPath, _config.LastVideoPath);
                }

                _pairingService = new PairingService();
                _sessionManager = new SessionManager();

                var controller = new AppPlayerController(() => (_mainWindow != null && _mainWindow.KioskWindow != null) ? _mainWindow.KioskWindow : _kioskWindow, () => _mainWindow, _playlist, _config);
                var router = new ApiRouter(_config, _pairingService, _sessionManager, controller);
                router.TotemRenamed += name => {
                    if (_mainWindow != null) _mainWindow.UpdateTotemNameFromRemote(name);
                };

                int preferredPort = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort;
                _httpServer = new HttpServer(preferredPort, router);
                int actualPort;
                string httpErr;
                if (_httpServer.StartWithFallback(preferredPort, 10, out actualPort, out httpErr)) {
                    _config.RuntimeHttpPort = actualPort;
                } else {
                    _config.RuntimeHttpPort = 0;
                }

                _discoveryService = new DiscoveryService(_config);
                _discoveryService.Start();

                bool isAutoStart = HasArg(args, "--autostart") || HasArg(args, "-autostart");
                bool isTaskMode = HasArg(args, "--task-mode") || HasArg(args, "-task-mode");
                bool isWindowed = HasArg(args, "--windowed") || HasArg(args, "-w") || HasArg(args, "-windowed");

                if (isTaskMode) {
                    StartupEngine.EnsureExplorerRunning();
                    if (_config.TaskDelaySeconds > 0) {
                        Thread.Sleep(_config.TaskDelaySeconds * 1000);
                    }
                }

                if (isAutoStart || isTaskMode || isWindowed) {
                    string initialPath = (!string.IsNullOrEmpty(_config.LastVideoPath) && File.Exists(_config.LastVideoPath))
                        ? _config.LastVideoPath
                        : _playlist.Current;

                    _kioskWindow = new KioskPlayerWindow(_playlist, _config, _pairingService, _sessionManager, initialPath);
                    _kioskWindow.Closed += (ks, ke) => {
                        if (object.ReferenceEquals(_kioskWindow, ks)) {
                            _kioskWindow = null;
                        }
                    };
                    if (isWindowed) {
                        _kioskWindow.ToggleWindowedMode();
                    }
                    _mainWindow = new MainWindow(_config, _playlist, _pairingService, _sessionManager, _kioskWindow);
                    _mainWindow.WindowState = WindowState.Minimized;
                    app.MainWindow = _mainWindow;
                    _mainWindow.Show();
                    _kioskWindow.Show();
                    if (string.IsNullOrEmpty(initialPath)) {
                        _kioskWindow.LoadCurrentVideo();
                    }
                } else {
                    _mainWindow = new MainWindow(_config, _playlist, _pairingService, _sessionManager);
                    app.MainWindow = _mainWindow;
                    _mainWindow.Show();
                }

                app.Run();
            } finally {
                StartupEngine.EnsureExplorerRunning();
                if (_httpServer != null) {
                    _httpServer.Dispose();
                    _httpServer = null;
                }
                if (_discoveryService != null) {
                    _discoveryService.Dispose();
                    _discoveryService = null;
                }
                if (_playlist != null) {
                    _playlist.Dispose();
                    _playlist = null;
                }
                if (_appMutex != null) {
                    _appMutex.ReleaseMutex();
                    _appMutex.Dispose();
                }
            }
        }

        private static bool HasArg(string[] args, string flag) {
            if (args == null || args.Length == 0) return false;
            for (int i = 0; i < args.Length; i++) {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static void SetKioskWindow(KioskPlayerWindow window) {
            _kioskWindow = window;
        }

        public static bool RestartHttpServer(int requestedPort, out int actualPort, out string error) {
            actualPort = _config != null ? _config.EffectiveHttpPort : AppInfo.DefaultHttpPort;
            error = null;
            if (_config == null) return false;

            int portToTry = requestedPort > 0 ? requestedPort : AppInfo.DefaultHttpPort;
            var controller = new AppPlayerController(() => (_mainWindow != null && _mainWindow.KioskWindow != null) ? _mainWindow.KioskWindow : _kioskWindow, () => _mainWindow, _playlist, _config);
            var router = new ApiRouter(_config, _pairingService, _sessionManager, controller);

            var nextServer = new HttpServer(portToTry, router);
            if (!nextServer.Start(out error)) {
                return false;
            }

            if (_httpServer != null) {
                try { _httpServer.Dispose(); } catch { }
            }
            _httpServer = nextServer;
            actualPort = portToTry;
            _config.HttpPort = actualPort;
            _config.RuntimeHttpPort = actualPort;
            _config.Save();
            if (_discoveryService != null) {
                _discoveryService.SendBeaconNow();
            }
            return true;
        }

        private class AppPlayerController : IPlayerController {
            private readonly Func<KioskPlayerWindow> _getKiosk;
            private readonly Func<MainWindow> _getMain;
            private readonly PlaylistManager _playlist;
            private readonly SyncConfig _config;

            public AppPlayerController(Func<KioskPlayerWindow> getKiosk, Func<MainWindow> getMain, PlaylistManager playlist, SyncConfig config) {
                _getKiosk = getKiosk;
                _getMain = getMain;
                _playlist = playlist;
                _config = config;
            }

            public StatusResponse GetStatus() {
                var kiosk = _getKiosk();
                if (kiosk != null && kiosk.IsReadyForRemote) {
                    return kiosk.GetStatus();
                }

                string fallbackFile = (!string.IsNullOrEmpty(_config.LastVideoPath) && File.Exists(_config.LastVideoPath))
                    ? _config.LastVideoPath
                    : _playlist.Current;

                return new StatusResponse {
                    IsPlaying = false,
                    CurrentFile = fallbackFile,
                    CurrentFileName = string.IsNullOrEmpty(fallbackFile) ? string.Empty : Path.GetFileName(fallbackFile),
                    PositionSeconds = 0,
                    DurationSeconds = 0,
                    PositionText = "00:00",
                    DurationText = "00:00",
                    IsMuted = _config.Muted,
                    MediaCount = _playlist.Files.Count,
                    LoopMode = _config.PlaylistMode ? "Playlist" : "Single",
                    FolderPath = _playlist.FolderPath
                };
            }

            public void Play() {
                EnsureKioskActive();
                var kiosk = _getKiosk();
                if (kiosk != null) kiosk.Play();
            }

            public void Pause() {
                var kiosk = _getKiosk();
                if (kiosk != null && kiosk.IsReadyForRemote) kiosk.Pause();
            }

            public void Stop() {
                var kiosk = _getKiosk();
                if (kiosk != null && kiosk.IsReadyForRemote) kiosk.Stop();
            }

            public void PlayNext() {
                EnsureKioskActive();
                var kiosk = _getKiosk();
                if (kiosk != null) kiosk.PlayNext();
            }

            public void PlayPrevious() {
                EnsureKioskActive();
                var kiosk = _getKiosk();
                if (kiosk != null) kiosk.PlayPrevious();
            }

            public void PlayFile(string filePath) {
                var kiosk = _getKiosk();
                if (kiosk == null || !kiosk.IsReadyForRemote) {
                    EnsureKioskActive(filePath);
                    return;
                }
                kiosk.PlayVideo(filePath);
            }

            public void SetMuted(bool muted) {
                var kiosk = _getKiosk();
                if (kiosk != null && kiosk.IsReadyForRemote) kiosk.SetMuted(muted);
                else {
                    _config.Muted = muted;
                    _config.Save();
                }
            }

            public bool ChangeFolder(string folderPath) {
                var main = _getMain();
                if (main != null && main.Dispatcher.Thread != Thread.CurrentThread) {
                    return (bool)main.Dispatcher.Invoke(new Func<bool>(() => ChangeFolder(folderPath)));
                }

                _playlist.LoadFolder(folderPath);
                _config.FolderPath = folderPath;
                _config.Save();

                var kiosk = _getKiosk();
                if (kiosk != null && kiosk.IsReadyForRemote) {
                    kiosk.LoadCurrentVideo();
                }
                return true;
            }

            public string GetCurrentFolder() {
                return _playlist.FolderPath;
            }

            public List<string> GetPlaylistFiles() {
                return _playlist.Files;
            }

            private void EnsureKioskActive(string initialFilePath = null) {
                var kiosk = _getKiosk();
                if (kiosk == null || !kiosk.IsReadyForRemote) {
                    var main = _getMain();
                    if (main != null) {
                        main.Dispatcher.Invoke(new Action(() => {
                            main.StartKioskPlayback(initialFilePath);
                            App.SetKioskWindow(main.KioskWindow);
                        }));
                    }
                }
            }
        }
    }
}
