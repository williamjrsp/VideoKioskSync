using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

namespace VideoKioskSync {
    public class App : Application {
        private const string AppMutexName = "VideoKioskSync_Official_Player_Mutex_2026";
        private const string ShowWindowEventName = "VideoKioskSync_Official_Player_Show_Event_2026";
        private const string UpdateReadyEventName = "VideoKioskSync_Official_Player_UpdateReady_2026";
        private static Mutex _appMutex;
        private static EventWaitHandle _showWindowEvent;
        private static RegisteredWaitHandle _showWindowWaitHandle;
        private static readonly object _httpServerLock = new object();

        private static SyncConfig _config;
        private static PlaylistManager _playlist;
        private static PairingService _pairingService;
        private static SessionManager _sessionManager;
        private static DiscoveryService _discoveryService;
        private static HttpServer _httpServer;
        private static ApiRouter _router;
        private static X509Certificate2 _tlsCertificate;

        private static volatile MainWindow _mainWindow;
        private static volatile KioskPlayerWindow _kioskWindow;

        private class UpdateResumeState {
            public string PreviousVersion { get; set; }
            public string TargetVersion { get; set; }
            public bool WasKioskOpen { get; set; }
            public bool WasStandby { get; set; }
            public bool WasPlaying { get; set; }
            public bool WasWindowed { get; set; }
            public bool WasTrayHidden { get; set; }
            public string MediaPath { get; set; }
            public double PositionSeconds { get; set; }
            public bool Muted { get; set; }
        }

        private class UpdateResultRecord {
            public bool Success { get; set; }
            public string Error { get; set; }
        }

        private static bool TryHandleElevatedHelperArgs(string[] args) {
            if (args == null || args.Length == 0) return false;

            for (int i = 0; i < args.Length; i++) {
                if (string.Equals(args[i], "--deploy-system", StringComparison.OrdinalIgnoreCase)) {
                    string sourceExe = (i + 1 < args.Length) ? args[i + 1] : StartupEngine.GetCurrentExePath();
                    string deployed;
                    bool ok = StartupEngine.DeployFromSource(sourceExe, out deployed, false);
                    Environment.Exit(ok ? 0 : 1);
                    return true;
                }
                if (string.Equals(args[i], "--configure-firewall", StringComparison.OrdinalIgnoreCase)) {
                    int httpPort = AppInfo.DefaultHttpPort;
                    int udpPort = AppInfo.DefaultDiscoveryPort;
                    string exePath = null;
                    if (i + 1 < args.Length) int.TryParse(args[i + 1], out httpPort);
                    if (i + 2 < args.Length) int.TryParse(args[i + 2], out udpPort);
                    if (i + 3 < args.Length) exePath = args[i + 3];
                    string err;
                    bool ok = FirewallHelper.ConfigureFirewallElevated(httpPort, udpPort, exePath, out err);
                    Environment.Exit(ok ? 0 : 1);
                    return true;
                }
            }
            return false;
        }

        [STAThread]
        public static void Main(string[] args) {
            if (TryHandleElevatedHelperArgs(args)) {
                return;
            }
            bool isPostUpdateArg = HasArg(args, "--post-update");
            bool isUpdateFailedArg = HasArg(args, "--update-failed");
            bool isFirstInstance = false;
            int maxWaitAttempts = (isPostUpdateArg || isUpdateFailedArg) ? 20 : 1;
            for (int attempt = 0; attempt < maxWaitAttempts; attempt++) {
                if (_appMutex != null) {
                    try { _appMutex.Dispose(); } catch { }
                    _appMutex = null;
                }
                _appMutex = new Mutex(true, AppMutexName, out isFirstInstance);
                if (isFirstInstance || attempt + 1 >= maxWaitAttempts) break;
                Thread.Sleep(250);
            }
            if (!isFirstInstance) {
                try { _appMutex.Dispose(); } catch { }
                _appMutex = null;
                bool signaledExisting = false;
                try {
                    using (var existingEvent = EventWaitHandle.OpenExisting(ShowWindowEventName)) {
                        signaledExisting = existingEvent.Set();
                    }
                } catch { }
                if (!signaledExisting) {
                    UiStyles.ShowThemedMessage(null, "O VideoKioskSync Player já está em execução.", "VideoKioskSync", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += (s, e) => {
                try { StartupEngine.EnsureExplorerRunning(); } catch { }
            };

            try {
                var app = new App();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException += (s, e) => {
                    try { StartupEngine.EnsureExplorerRunning(); } catch { }
                };
                app.SessionEnding += (s, e) => {
                    var mw = _mainWindow;
                    if (mw != null) mw.RequestForceExit();
                };

                try {
                    _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
                    _showWindowWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                        _showWindowEvent,
                        (state, timedOut) => {
                            var mw = _mainWindow;
                            if (mw != null) mw.RestoreFromTray();
                        },
                        null,
                        -1,
                        false);
                } catch { }

                _config = SyncConfig.Load();
                _playlist = new PlaylistManager();
                if (!string.IsNullOrEmpty(_config.FolderPath) && Directory.Exists(_config.FolderPath)) {
                    _playlist.LoadFolder(_config.FolderPath, _config.LastVideoPath);
                }

                _pairingService = new PairingService();
                _sessionManager = new SessionManager();

                var controller = new AppPlayerController(
                    () => {
                        var mw = _mainWindow;
                        return (mw != null && mw.KioskWindow != null) ? mw.KioskWindow : _kioskWindow;
                    },
                    () => _mainWindow,
                    _playlist,
                    _config);

                _router = CreateWiredRouter(app, controller);

                bool isAutoStart = HasArg(args, "--autostart") || HasArg(args, "-autostart");
                bool isTaskMode = HasArg(args, "--task-mode") || HasArg(args, "-task-mode");
                bool isWindowed = HasArg(args, "--windowed") || HasArg(args, "-w") || HasArg(args, "-windowed");
                bool isPostUpdate = HasArg(args, "--post-update");
                bool isUpdateFailed = HasArg(args, "--update-failed");

                UpdateResumeState resumeState = LoadAndConsumePostUpdateState(isPostUpdate, isUpdateFailed);

                if (isTaskMode) {
                    StartupEngine.EnsureExplorerRunning();
                    if (_config.TaskDelaySeconds > 0) {
                        Thread.Sleep(_config.TaskDelaySeconds * 1000);
                    }
                }

                // Inicia servidor HTTPS e descoberta antes de exibir as janelas para evitar bloqueio da UI thread antes do app.Run()
                lock (_httpServerLock) {
                    if (_tlsCertificate == null) {
                        _tlsCertificate = TlsCertificateManager.LoadOrCreate(_config.TotemId);
                        _config.RuntimeCertFingerprint = TlsCertificateManager.GetSha256Fingerprint(_tlsCertificate);
                    }
                    int preferredPort = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort;
                    _httpServer = new HttpServer(preferredPort, _router, _tlsCertificate);
                    int actualPort;
                    string httpErr;
                    int primaryRetries = (isPostUpdate || isUpdateFailed) ? 12 : 4;
                    if (_httpServer.StartWithFallback(preferredPort, 10, out actualPort, out httpErr, primaryRetries)) {
                        _config.RuntimeHttpPort = actualPort;
                        _discoveryService = new DiscoveryService(_config);
                        _discoveryService.Start();
                    } else {
                        _config.RuntimeHttpPort = 0;
                    }
                }

                bool shouldOpenKiosk = isAutoStart || isTaskMode || isWindowed || (resumeState != null && resumeState.WasKioskOpen);
                if (shouldOpenKiosk) {
                    string initialPath = (resumeState != null && !string.IsNullOrEmpty(resumeState.MediaPath) && File.Exists(resumeState.MediaPath))
                        ? resumeState.MediaPath
                        : ((!string.IsNullOrEmpty(_config.LastVideoPath) && File.Exists(_config.LastVideoPath))
                            ? _config.LastVideoPath
                            : _playlist.Current);

                    if (resumeState != null) {
                        _config.Muted = resumeState.Muted;
                    }

                    var kioskWin = new KioskPlayerWindow(_playlist, _config, _pairingService, _sessionManager, initialPath);
                    _kioskWindow = kioskWin;
                    kioskWin.Closed += (ks, ke) => {
                        if (object.ReferenceEquals(_kioskWindow, ks)) {
                            _kioskWindow = null;
                        }
                        // No modo Kiosk (custom shell), garante que o Explorer carregue assim que sair do vídeo (ESC / Sair)
                        ThreadPool.QueueUserWorkItem(_ => StartupEngine.EnsureExplorerRunning());
                    };
                    if (isWindowed || (resumeState != null && resumeState.WasWindowed)) {
                        kioskWin.ToggleWindowedMode();
                    }
                    if (resumeState != null && !resumeState.WasStandby) {
                        kioskWin.SetPendingResumeState(resumeState.PositionSeconds, !resumeState.WasPlaying);
                    }
                    kioskWin.Show();
                    if (resumeState != null && resumeState.WasStandby) {
                        kioskWin.ShowStandbyScreen();
                    } else if (string.IsNullOrEmpty(initialPath)) {
                        kioskWin.LoadCurrentVideo();
                    }

                    var mainWin = new MainWindow(_config, _playlist, _pairingService, _sessionManager, kioskWin);
                    _mainWindow = mainWin;
                    app.MainWindow = mainWin;
                    if (resumeState != null && resumeState.WasTrayHidden) {
                        mainWin.ShowInTaskbar = false;
                    } else {
                        mainWin.Show();
                        mainWin.PositionControlWindowOppositeKioskIfMultiMonitor();
                    }
                } else {
                    var mainWin = new MainWindow(_config, _playlist, _pairingService, _sessionManager);
                    _mainWindow = mainWin;
                    app.MainWindow = mainWin;
                    if (resumeState != null && resumeState.WasTrayHidden) {
                        mainWin.ShowInTaskbar = false;
                    } else {
                        mainWin.Show();
                        if (!isAutoStart && !isTaskMode && !isPostUpdate && !isUpdateFailed) {
                            mainWin.PromptFirewallOnFirstRunIfNeeded();
                        }
                    }
                }

                var mwRef = _mainWindow;
                if (mwRef != null) {
                    mwRef.CancelIncomingUploadRequested += () => {
                        var r = _router;
                        if (r != null) r.CancelActiveUpload();
                    };
                    // Encerra serviços de rede apenas quando o fechamento não for cancelado (minimizar para bandeja)
                    mwRef.Closing += (s, e) => {
                        if (!e.Cancel) StopNetworkServices();
                    };
                }

                // Sinaliza para o splash de atualização (se ativo) fechar agora que o novo Player e o Kiosk já subiram
                if (isPostUpdate || isUpdateFailed) {
                    ThreadPool.QueueUserWorkItem(_ => {
                        Thread.Sleep(600);
                        try {
                            using (var readyEvt = EventWaitHandle.OpenExisting(UpdateReadyEventName)) {
                                readyEvt.Set();
                            }
                        } catch { }
                    });
                }

                app.Run();
            } finally {
                try { StartupEngine.EnsureExplorerRunning(); } catch { }
                StopNetworkServices();
                try {
                    if (_playlist != null) {
                        _playlist.Dispose();
                        _playlist = null;
                    }
                } catch { }
                if (_showWindowWaitHandle != null) {
                    try { _showWindowWaitHandle.Unregister(null); } catch { }
                    _showWindowWaitHandle = null;
                }
                if (_showWindowEvent != null) {
                    try { _showWindowEvent.Dispose(); } catch { }
                    _showWindowEvent = null;
                }
                if (_appMutex != null) {
                    try { _appMutex.ReleaseMutex(); } catch { }
                    try { _appMutex.Dispose(); } catch { }
                    _appMutex = null;
                }
            }
        }

        private static ApiRouter CreateWiredRouter(App app, IPlayerController controller) {
            var router = new ApiRouter(_config, _pairingService, _sessionManager, controller);
            router.TotemRenamed += name => {
                var mw = _mainWindow;
                if (mw != null) mw.UpdateTotemNameFromRemote(name);
            };
            router.RemoteConfigChanged += () => {
                var mw = _mainWindow;
                if (mw != null) mw.RefreshConfigFromRemote();
            };
            router.CloseKioskRequested += () => {
                if (app != null && !app.Dispatcher.HasShutdownStarted && !app.Dispatcher.HasShutdownFinished) {
                    app.Dispatcher.BeginInvoke(new Action(() => {
                        var mw = _mainWindow;
                        var kw = (mw != null && mw.KioskWindow != null) ? mw.KioskWindow : _kioskWindow;
                        if (kw != null && kw.IsLoaded) {
                            kw.Close();
                        }
                    }));
                }
            };
            router.MediaUploadProgress += (filename, percent, isCompleted, err) => {
                var mw = _mainWindow;
                if (mw != null) mw.UpdateUploadTransferStatus(filename, percent, isCompleted, err);
            };
            router.ApplySelfUpdate = (string stagedExePath, string sha256Hex, string targetVersion, out string error) =>
                BeginSelfUpdate(app, stagedExePath, targetVersion, out error);
            return router;
        }

        private static UpdateResumeState LoadAndConsumePostUpdateState(bool isPostUpdate, bool isUpdateFailed) {
            string resumePath = Path.Combine(SyncConfig.GetConfigDirectory(), "pending_update_resume.json");
            string resultPath = Path.Combine(SyncConfig.GetConfigDirectory(), "update_result.json");
            UpdateResumeState state = null;
            var js = new JavaScriptSerializer();

            try {
                if (File.Exists(resumePath)) {
                    state = js.Deserialize<UpdateResumeState>(File.ReadAllText(resumePath, Encoding.UTF8));
                    try { File.Delete(resumePath); } catch { }
                }
            } catch { }

            UpdateResultRecord rec = null;
            try {
                if (File.Exists(resultPath)) {
                    rec = js.Deserialize<UpdateResultRecord>(File.ReadAllText(resultPath, Encoding.UTF8));
                    try { File.Delete(resultPath); } catch { }
                }
            } catch { }

            if (isUpdateFailed || (rec != null && !rec.Success)) {
                AppInfo.LastUpdateStatus = "failed";
                AppInfo.LastUpdateVersion = AppInfo.Version;
                AppInfo.LastUpdateError = (rec != null && !string.IsNullOrEmpty(rec.Error))
                    ? rec.Error
                    : "Falha ao iniciar a nova versão; versão anterior restaurada.";
            } else if (isPostUpdate || state != null) {
                AppInfo.LastUpdateStatus = "success";
                AppInfo.LastUpdateVersion = AppInfo.Version;
                AppInfo.LastUpdateError = string.Empty;
                try {
                    string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    string bakPath = exePath + ".bak";
                    if (File.Exists(bakPath)) File.Delete(bakPath);
                } catch { }
            }

            return state;
        }

        private static bool BeginSelfUpdate(App app, string stagedExePath, string targetVersion, out string error) {
            error = null;
            try {
                string currentExePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(currentExePath) || !File.Exists(currentExePath)) {
                    error = "Caminho do executável atual não encontrado.";
                    return false;
                }

                UpdateResumeState state = new UpdateResumeState {
                    PreviousVersion = AppInfo.Version,
                    TargetVersion = targetVersion ?? string.Empty,
                    Muted = _config != null && _config.Muted
                };

                if (app != null && !app.Dispatcher.HasShutdownStarted && !app.Dispatcher.HasShutdownFinished) {
                    try {
                        app.Dispatcher.Invoke(new Action(() => {
                            var mw = _mainWindow;
                            var kw = (mw != null && mw.KioskWindow != null) ? mw.KioskWindow : _kioskWindow;
                            state.WasTrayHidden = mw != null && !mw.IsVisible;
                            if (kw != null && !kw.IsClosingOrClosed && kw.IsLoaded) {
                                state.WasKioskOpen = true;
                                state.WasStandby = kw.IsInStandbyMode;
                                state.WasWindowed = kw.IsWindowedMode;
                                var st = kw.GetStatus();
                                state.WasPlaying = st != null && st.IsPlaying;
                                state.MediaPath = (st != null && !string.IsNullOrEmpty(st.CurrentFile)) ? st.CurrentFile : kw.CurrentVideoPath;
                                state.PositionSeconds = st != null ? st.PositionSeconds : 0;
                                kw.ShowUpdatingScreen();
                            }
                        }), TimeSpan.FromSeconds(2));
                    } catch {
                        var kwFallback = _kioskWindow;
                        if (kwFallback != null && !kwFallback.IsClosingOrClosed) {
                            state.WasKioskOpen = true;
                        }
                    }
                }

                Directory.CreateDirectory(SyncConfig.GetConfigDirectory());
                string resumePath = Path.Combine(SyncConfig.GetConfigDirectory(), "pending_update_resume.json");
                string resultPath = Path.Combine(SyncConfig.GetConfigDirectory(), "update_result.json");
                string updateLogPath = Path.Combine(Path.Combine(SyncConfig.GetConfigDirectory(), "updates"), "last_self_update.log");
                try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { }
                File.WriteAllText(resumePath, new JavaScriptSerializer().Serialize(state), Encoding.UTF8);

                int currentPid = Process.GetCurrentProcess().Id;
                string exeDir = Path.GetDirectoryName(currentExePath) ?? Environment.CurrentDirectory;
                string bakPath = currentExePath + ".bak";
                string scriptPath = Path.Combine(Path.GetTempPath(), "vks_self_update_" + currentPid + ".ps1");

                bool dispFb;
                var targetScreen = DisplayHelper.ResolveScreen(_config != null ? _config.TargetDisplayIndex : -1, out dispFb);
                int scrX = targetScreen != null ? targetScreen.Bounds.X : 0;
                int scrY = targetScreen != null ? targetScreen.Bounds.Y : 0;
                int scrW = targetScreen != null ? targetScreen.Bounds.Width : 1920;
                int scrH = targetScreen != null ? targetScreen.Bounds.Height : 1080;
                string playerDisplayName = (_config != null && !string.IsNullOrWhiteSpace(_config.TotemName))
                    ? _config.TotemName.Trim()
                    : "VKS Player";
                string subHintText = state.WasKioskOpen && !state.WasStandby
                    ? "Atualizando o VKS Player... A reprodução será retomada em tela cheia do mesmo ponto."
                    : "Atualizando o VKS Player... Aguarde o reinício automático.";

                string ps = string.Join("\r\n", new string[] {
                    "$ErrorActionPreference = 'Continue'",
                    "$oldPid = " + currentPid,
                    "$staged = '" + stagedExePath.Replace("'", "''") + "'",
                    "$target = '" + currentExePath.Replace("'", "''") + "'",
                    "$bak = '" + bakPath.Replace("'", "''") + "'",
                    "$workdir = '" + exeDir.Replace("'", "''") + "'",
                    "$resFile = '" + resultPath.Replace("'", "''") + "'",
                    "$logFile = '" + updateLogPath.Replace("'", "''") + "'",
                    "$readyEventName = '" + UpdateReadyEventName + "'",
                    "function Write-UpdLog($msg) { try { Add-Content -LiteralPath $logFile -Value ((Get-Date).ToString('HH:mm:ss.fff') + ' ' + $msg) -Encoding UTF8 } catch {} }",
                    "Write-UpdLog ('Iniciando self-update PID=' + $oldPid + ' target=' + $target)",
                    "$readyEvent = $null",
                    "try { $readyEvent = New-Object System.Threading.EventWaitHandle($false, [System.Threading.EventResetMode]::ManualReset, $readyEventName); $readyEvent.Reset() | Out-Null } catch {}",
                    (state.WasKioskOpen && !state.WasWindowed) ? "try {" : "if ($false) {",
                    "  Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue",
                    "  Add-Type -AssemblyName System.Drawing -ErrorAction SilentlyContinue",
                    "  $csSplash = @'",
                    "using System;",
                    "using System.Drawing;",
                    "using System.Threading;",
                    "using System.Windows.Forms;",
                    "public static class VksUpdateSplash {",
                    "    public static void Start(int sx, int sy, int sw, int sh, string pName, string pSub, string evName) {",
                    "        var t = new Thread(() => {",
                    "            try {",
                    "                var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(sx, sy, sw, sh), BackColor = Color.Black, TopMost = true, ShowInTaskbar = false };",
                    "                var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };",
                    "                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 40f));",
                    "                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));",
                    "                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));",
                    "                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));",
                    "                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 60f));",
                    "                panel.Controls.Add(new Label { Text = pName, AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Color.FromArgb(56, 189, 248), Font = new Font(\"Segoe UI Semibold\", 44f) }, 0, 1);",
                    "                panel.Controls.Add(new Label { Text = \"Atualizando VKS Player...\", AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Color.White, Font = new Font(\"Segoe UI\", 22f), Padding = new Padding(0, 14, 0, 6) }, 0, 2);",
                    "                panel.Controls.Add(new Label { Text = pSub, AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Color.FromArgb(148, 163, 184), Font = new Font(\"Segoe UI\", 14f) }, 0, 3);",
                    "                f.Controls.Add(panel);",
                    "                var timer = new System.Windows.Forms.Timer { Interval = 250 };",
                    "                DateTime startUtc = DateTime.UtcNow;",
                    "                timer.Tick += (s, e) => {",
                    "                    if ((DateTime.UtcNow - startUtc).TotalSeconds > 15) { timer.Stop(); f.Close(); return; }",
                    "                    try {",
                    "                        using (var ev = EventWaitHandle.OpenExisting(evName)) {",
                    "                            if (ev.WaitOne(0)) { timer.Stop(); f.Close(); }",
                    "                        }",
                    "                    } catch { }",
                    "                };",
                    "                timer.Start();",
                    "                Application.Run(f);",
                    "            } catch { }",
                    "        });",
                    "        t.SetApartmentState(ApartmentState.STA);",
                    "        t.IsBackground = true;",
                    "        t.Start();",
                    "    }",
                    "}",
                    "'@",
                    "  Add-Type -TypeDefinition $csSplash -ReferencedAssemblies System.Windows.Forms,System.Drawing -ErrorAction Stop",
                    "  [VksUpdateSplash]::Start(" + scrX + ", " + scrY + ", " + scrW + ", " + scrH + ", '" + playerDisplayName.Replace("'", "''") + "', '" + subHintText.Replace("'", "''") + "', $readyEventName)",
                    "} catch { Write-UpdLog ('Splash aviso: ' + $_.Exception.Message) }",
                    "for ($i = 0; $i -lt 60; $i++) {",
                    "  if (-not (Get-Process -Id $oldPid -ErrorAction SilentlyContinue)) { break }",
                    "  Start-Sleep -Milliseconds 250",
                    "}",
                    "if (Get-Process -Id $oldPid -ErrorAction SilentlyContinue) {",
                    "  Write-UpdLog 'Forcando encerramento do PID antigo'",
                    "  try { Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue } catch {}",
                    "  Start-Sleep -Milliseconds 500",
                    "  if (Get-Process -Id $oldPid -ErrorAction SilentlyContinue) {",
                    "    try { & taskkill.exe /F /T /PID $oldPid 2>$null | Out-Null } catch {}",
                    "    Start-Sleep -Milliseconds 500",
                    "  }",
                    "}",
                    "$swapped = $false",
                    "$swapErr = ''",
                    "for ($r = 0; $r -lt 15; $r++) {",
                    "  try {",
                    "    if (Test-Path -LiteralPath $target) { Copy-Item -LiteralPath $target -Destination $bak -Force -ErrorAction Stop }",
                    "    Copy-Item -LiteralPath $staged -Destination $target -Force -ErrorAction Stop",
                    "    try { Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue } catch {}",
                    "    $swapped = $true",
                    "    break",
                    "  } catch {",
                    "    $swapErr = $_.Exception.Message",
                    "    Start-Sleep -Milliseconds 400",
                    "  }",
                    "}",
                    "if (-not $swapped) {",
                    "  Write-UpdLog ('Falha no swap: ' + $swapErr)",
                    "  '{\"Success\":false,\"Error\":\"Nao foi possivel substituir o executavel em uso.\"}' | Set-Content -LiteralPath $resFile -Encoding UTF8",
                    "  if ($readyEvent -ne $null) { try { $readyEvent.Set() | Out-Null } catch {} }",
                    "  if (Test-Path -LiteralPath $target) { Start-Process -FilePath $target -WorkingDirectory $workdir -ArgumentList '--update-failed' }",
                    "  Start-Sleep -Seconds 1",
                    "  exit 1",
                    "}",
                    "Write-UpdLog 'Swap concluido; iniciando novo Player --post-update'",
                    "Start-Sleep -Milliseconds 350",
                    "$proc = Start-Process -FilePath $target -WorkingDirectory $workdir -ArgumentList '--post-update' -PassThru",
                    "Start-Sleep -Seconds 2",
                    "if ($proc -eq $null -or $proc.HasExited) {",
                    "  Write-UpdLog 'Novo Player encerrou prematuramente; aplicando rollback'",
                    "  if (Test-Path -LiteralPath $bak) { try { Copy-Item -LiteralPath $bak -Destination $target -Force } catch {} }",
                    "  '{\"Success\":false,\"Error\":\"Novo executavel encerrou inesperadamente; versao anterior restaurada.\"}' | Set-Content -LiteralPath $resFile -Encoding UTF8",
                    "  if ($readyEvent -ne $null) { try { $readyEvent.Set() | Out-Null } catch {} }",
                    "  Start-Process -FilePath $target -WorkingDirectory $workdir -ArgumentList '--update-failed'",
                    "  Start-Sleep -Seconds 1",
                    "  exit 1",
                    "}",
                    "Write-UpdLog ('Novo Player ativo PID=' + $proc.Id)",
                    "if ($readyEvent -ne $null) { $readyEvent.WaitOne(8000) | Out-Null; try { $readyEvent.Set() | Out-Null; $readyEvent.Dispose() } catch {} }",
                    "Start-Sleep -Milliseconds 400",
                    "try { Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue } catch {}"
                });
                File.WriteAllText(scriptPath, ps, Encoding.UTF8);

                var psi = new ProcessStartInfo {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);

                ThreadPool.QueueUserWorkItem(_ => {
                    Thread.Sleep(350);
                    try { StopNetworkServices(); } catch { }
                    try {
                        var mw = _mainWindow;
                        if (mw != null) {
                            mw.RequestForceExit();
                        }
                        if (app != null && !app.Dispatcher.HasShutdownStarted && !app.Dispatcher.HasShutdownFinished) {
                            app.Dispatcher.BeginInvoke(new Action(() => {
                                try {
                                    if (!app.Dispatcher.HasShutdownStarted) app.Shutdown(0);
                                } catch { }
                            }));
                        }
                    } catch { }
                    Thread.Sleep(900);
                    Environment.Exit(0);
                });
                return true;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        private static void StopNetworkServices() {
            lock (_httpServerLock) {
                try {
                    if (_discoveryService != null) {
                        _discoveryService.Dispose();
                        _discoveryService = null;
                    }
                } catch { }
                try {
                    if (_httpServer != null) {
                        _httpServer.Dispose();
                        _httpServer = null;
                    }
                } catch { }
                try {
                    if (_tlsCertificate != null) {
                        _tlsCertificate.Dispose();
                        _tlsCertificate = null;
                    }
                } catch { }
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

            lock (_httpServerLock) {
                if (_router == null) {
                    var controller = new AppPlayerController(
                        () => {
                            var mw = _mainWindow;
                            return (mw != null && mw.KioskWindow != null) ? mw.KioskWindow : _kioskWindow;
                        },
                        () => _mainWindow,
                        _playlist,
                        _config);
                    _router = CreateWiredRouter(Application.Current as App, controller);
                }

                bool samePort = _httpServer != null && _httpServer.Port == portToTry;
                int previousPort = _httpServer != null ? _httpServer.Port : 0;

                if (samePort && _httpServer != null) {
                    try { _httpServer.Dispose(); } catch { }
                    _httpServer = null;
                }

                if (_tlsCertificate == null) {
                    _tlsCertificate = TlsCertificateManager.LoadOrCreate(_config.TotemId);
                    _config.RuntimeCertFingerprint = TlsCertificateManager.GetSha256Fingerprint(_tlsCertificate);
                }

                var nextServer = new HttpServer(portToTry, _router, _tlsCertificate);
                if (!nextServer.Start(out error)) {
                    if (samePort && previousPort > 0) {
                        string rollbackErr;
                        var rollback = new HttpServer(previousPort, _router, _tlsCertificate);
                        if (rollback.Start(out rollbackErr)) {
                            _httpServer = rollback;
                        }
                    }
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

                if (_discoveryService == null) {
                    _discoveryService = new DiscoveryService(_config);
                    _discoveryService.Start();
                } else if (!_discoveryService.IsRunning) {
                    _discoveryService.Start();
                } else {
                    _discoveryService.SendBeaconNow();
                }
                return true;
            }
        }

        private class AppPlayerController : IPlayerController {
            private static readonly TimeSpan UiInvokeTimeout = TimeSpan.FromSeconds(10);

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

            private bool TryInvokeOnMainUi(Action action) {
                var main = _getMain();
                if (main == null) return false;
                var disp = main.Dispatcher;
                if (disp == null || disp.HasShutdownStarted || disp.HasShutdownFinished) return false;
                if (disp.CheckAccess()) {
                    action();
                    return true;
                }
                try {
                    disp.Invoke((Delegate)action, UiInvokeTimeout);
                    return true;
                } catch {
                    return false;
                }
            }

            private bool TryInvokeOnMainUi<T>(Func<T> func, out T result) {
                result = default(T);
                var main = _getMain();
                if (main == null) return false;
                var disp = main.Dispatcher;
                if (disp == null || disp.HasShutdownStarted || disp.HasShutdownFinished) return false;
                if (disp.CheckAccess()) {
                    result = func();
                    return true;
                }
                try {
                    object raw = disp.Invoke((Delegate)func, UiInvokeTimeout);
                    if (raw is T) {
                        result = (T)raw;
                        return true;
                    }
                    return false;
                } catch {
                    return false;
                }
            }

            public StatusResponse GetStatus() {
                var kiosk = _getKiosk();
                if (kiosk != null && kiosk.IsReadyForRemote) {
                    var st = kiosk.GetStatus();
                    if (st != null) st.IsKioskOpen = true;
                    return st;
                }

                var files = _playlist.Files;
                string fallbackFile = (!string.IsNullOrEmpty(_config.LastVideoPath) && File.Exists(_config.LastVideoPath))
                    ? _config.LastVideoPath
                    : _playlist.Current;

                long diskFree, diskTotal;
                DisplayHelper.GetDiskFreeBytes(_playlist.FolderPath, out diskFree, out diskTotal);
                var displays = DisplayHelper.GetDisplays();
                bool dispFallback;
                int effDisp = DisplayHelper.ResolveEffectiveDisplayIndex(_config.TargetDisplayIndex, out dispFallback);
                string dispResolution = string.Empty;
                for (int i = 0; i < displays.Count; i++) {
                    if (displays[i].Index == effDisp) {
                        dispResolution = string.Format("{0}x{1}", displays[i].Width, displays[i].Height);
                        break;
                    }
                }
                string folderPath = _playlist.FolderPath;

                return new StatusResponse {
                    IsPlaying = false,
                    IsKioskOpen = false,
                    CurrentFile = fallbackFile,
                    CurrentFileName = string.IsNullOrEmpty(fallbackFile) ? string.Empty : Path.GetFileName(fallbackFile),
                    PositionSeconds = 0,
                    DurationSeconds = 0,
                    PositionText = "00:00",
                    DurationText = "00:00",
                    IsMuted = _config.Muted,
                    MediaCount = files.Count,
                    LoopMode = _config.PlaylistMode ? "Playlist" : "Single",
                    FolderPath = folderPath,
                    DiskFreeBytes = diskFree,
                    DiskTotalBytes = diskTotal,
                    UptimeSeconds = AppInfo.ProcessUptimeSeconds,
                    DisplayCount = displays.Count,
                    SelectedDisplayIndex = _config.TargetDisplayIndex,
                    DisplayResolution = dispResolution,
                    FolderEmptyWarning = files.Count == 0 && !string.IsNullOrEmpty(folderPath),
                    ActiveAlertTitle = string.Empty,
                    ActiveAlertMode = string.Empty,
                    ScheduledAlertCount = ScheduledAlertStore.ListAll().Count
                };
            }

            public void Play() {
                EnsureKioskActive();
                var kiosk = _getKiosk();
                if (kiosk != null) kiosk.Play();
            }

            public void OpenStandby() {
                TryInvokeOnMainUi(() => {
                    var main = _getMain();
                    if (main != null) {
                        main.OpenKioskStandby();
                        App.SetKioskWindow(main.KioskWindow);
                    }
                });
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
                if (kiosk != null && kiosk.IsReadyForRemote) {
                    kiosk.SetMuted(muted);
                } else {
                    _config.Muted = muted;
                }
            }

            public bool ChangeFolder(string folderPath) {
                bool changed;
                if (TryInvokeOnMainUi(() => {
                    _playlist.LoadFolder(folderPath);
                    _config.FolderPath = folderPath;

                    var kiosk = _getKiosk();
                    if (kiosk != null && kiosk.IsReadyForRemote) {
                        kiosk.LoadCurrentVideo();
                    }
                    return true;
                }, out changed)) {
                    return changed;
                }
                return false;
            }

            public string GetCurrentFolder() {
                return _playlist.FolderPath;
            }

            public List<string> GetPlaylistFiles() {
                return _playlist.Files;
            }

            public void SetTargetDisplay(int displayIndex) {
                _config.TargetDisplayIndex = displayIndex;
                _config.Save();
                TryInvokeOnMainUi(() => {
                    var kiosk = _getKiosk();
                    if (kiosk != null && !kiosk.IsClosingOrClosed) {
                        kiosk.ApplyTargetDisplay(displayIndex);
                    }
                    var main = _getMain();
                    if (main != null) {
                        main.RefreshConfigFromRemote();
                    }
                });
            }

            public byte[] CaptureScreenshot() {
                return DisplayHelper.CaptureDisplayJpeg(_config.TargetDisplayIndex, 1280, 75);
            }

            public void ShowEmergencyAlert(EmergencyAlertRequest alert) {
                if (alert == null) return;
                if (string.Equals(alert.Mode, "clear", StringComparison.OrdinalIgnoreCase)) {
                    ClearEmergencyAlert();
                    return;
                }
                var kiosk = _getKiosk();
                if (kiosk == null || !kiosk.IsReadyForRemote) {
                    if (_playlist.Files.Count > 0) {
                        EnsureKioskActive();
                    } else {
                        OpenStandby();
                    }
                    kiosk = _getKiosk();
                }
                if (kiosk != null && !kiosk.IsClosingOrClosed) {
                    kiosk.ShowEmergencyAlert(alert);
                }
            }

            public void ClearEmergencyAlert() {
                var kiosk = _getKiosk();
                if (kiosk != null && !kiosk.IsClosingOrClosed) {
                    kiosk.ClearEmergencyAlert();
                }
            }

            public EmergencyAlertRequest GetActiveAlert() {
                var kiosk = _getKiosk();
                return (kiosk != null && !kiosk.IsClosingOrClosed) ? kiosk.GetActiveAlert() : null;
            }

            public List<EmergencyAlertRequest> GetQueuedAlerts() {
                var kiosk = _getKiosk();
                return (kiosk != null && !kiosk.IsClosingOrClosed) ? kiosk.GetQueuedAlerts() : new List<EmergencyAlertRequest>();
            }

            public void ReloadPlaylistRules() {
                _playlist.ReloadRules();
            }

            private void EnsureKioskActive(string initialFilePath = null) {
                var kiosk = _getKiosk();
                if (kiosk == null || !kiosk.IsReadyForRemote) {
                    TryInvokeOnMainUi(() => {
                        var main = _getMain();
                        if (main != null) {
                            main.StartKioskPlayback(initialFilePath);
                            App.SetKioskWindow(main.KioskWindow);
                        }
                    });
                }
            }
        }
    }
}
