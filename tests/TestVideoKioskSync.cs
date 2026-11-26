using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VideoKioskSync;
using VideoKioskSync.Client;

namespace VideoKioskSyncTests {
    class DummyPlayer : IPlayerController {
        private string _folder;
        private string _currentFile;
        private bool _isPlaying = true;
        private bool _isMuted = false;

        public DummyPlayer(string folder) {
            _folder = folder;
        }

        public StatusResponse GetStatus() {
            return new StatusResponse {
                IsPlaying = _isPlaying,
                CurrentFile = _currentFile,
                CurrentFileName = string.IsNullOrEmpty(_currentFile) ? "" : Path.GetFileName(_currentFile),
                PositionSeconds = 45.0,
                DurationSeconds = 120.0,
                PositionText = "00:45",
                DurationText = "02:00",
                IsMuted = _isMuted,
                FolderPath = _folder
            };
        }

        public string GetCurrentFolder() { return _folder; }

        public bool ChangeFolder(string path) {
            if (!Directory.Exists(path)) return false;
            _folder = path;
            return true;
        }

        public void PlayFile(string filePath) {
            _currentFile = filePath;
            _isPlaying = true;
        }

        public void Play() { _isPlaying = true; }
        public void Pause() { _isPlaying = false; }
        public void Stop() { _isPlaying = false; }
        public void PlayNext() { }
        public void PlayPrevious() { }
        public void SetMuted(bool muted) { _isMuted = muted; }
        public List<string> GetPlaylistFiles() {
            if (Directory.Exists(_folder)) {
                return new List<string>(Directory.GetFiles(_folder));
            }
            return new List<string>();
        }
    }

    class RemoteBackedPlayerController : IPlayerController {
        private readonly Func<KioskPlayerWindow> _getKiosk;
        private readonly PlaylistManager _playlist;
        private readonly SyncConfig _config;

        public RemoteBackedPlayerController(Func<KioskPlayerWindow> getKiosk, PlaylistManager playlist, SyncConfig config) {
            _getKiosk = getKiosk;
            _playlist = playlist;
            _config = config;
        }

        public StatusResponse GetStatus() {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) {
                return kiosk.GetStatus();
            }
            return new StatusResponse {
                IsPlaying = false,
                CurrentFile = _config.LastVideoPath,
                CurrentFileName = string.IsNullOrEmpty(_config.LastVideoPath) ? string.Empty : Path.GetFileName(_config.LastVideoPath),
                PositionText = "00:00",
                DurationText = "00:00",
                IsMuted = _config.Muted,
                MediaCount = _playlist.Files.Count,
                LoopMode = _config.PlaylistMode ? "Playlist" : "Single",
                FolderPath = _playlist.FolderPath
            };
        }

        public void Play() {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.Play();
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
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.PlayNext();
        }

        public void PlayPrevious() {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.PlayPrevious();
        }

        public void PlayFile(string filePath) {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.PlayVideo(filePath);
        }

        public void SetMuted(bool muted) {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.SetMuted(muted);
        }

        public bool ChangeFolder(string folderPath) {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) return kiosk.ChangeFolder(folderPath);
            _playlist.LoadFolder(folderPath);
            return true;
        }

        public string GetCurrentFolder() { return _playlist.FolderPath; }
        public List<string> GetPlaylistFiles() { return _playlist.Files; }
    }

    class Program {
        static int _passed = 0;
        static int _failed = 0;
        static readonly Dictionary<string, byte[]> _appDataBackup = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        static void Assert(bool condition, string message) {
            if (condition) {
                Console.WriteLine("  [OK] " + message);
                _passed++;
            } else {
                Console.WriteLine("  [FALHA] " + message);
                _failed++;
            }
        }

        static void BackupAppData() {
            string dir = SyncConfig.GetConfigDirectory();
            string[] files = new string[] { "player_settings.json", "paired_clients.json", "client_settings.json" };
            foreach (string name in files) {
                string path = Path.Combine(dir, name);
                _appDataBackup[path] = File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
        }

        static void RestoreAppData() {
            foreach (var kv in _appDataBackup) {
                try {
                    if (kv.Value == null) {
                        if (File.Exists(kv.Key)) File.Delete(kv.Key);
                    } else {
                        File.WriteAllBytes(kv.Key, kv.Value);
                    }
                } catch { }
            }
        }

        [STAThread]
        static int Main(string[] args) {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== Iniciando Testes Unitarios e de Integracao: VideoKioskSync ===");

            BackupAppData();
            try {
                TestPairingService();
                TestSessionManager();
                TestHttpApiAndEndpoints();
                TestMediaOrientation();
                TestPortStrategyAndDiscovery();
                TestKioskPlayerAndCrossThread();
            } finally {
                RestoreAppData();
            }

            Console.WriteLine();
            Console.WriteLine(string.Format("Resultado: {0} passaram, {1} falharam.", _passed, _failed));

            if (_failed == 0) {
                Console.WriteLine("TODOS OS TESTES PASSARAM");
                return 0;
            }
            return 1;
        }

        static int FindFreePort(int startPort) {
            for (int p = startPort; p < startPort + 200; p++) {
                try {
                    var l = new TcpListener(IPAddress.Any, p);
                    l.Start();
                    l.Stop();
                    return p;
                } catch { }
            }
            return HttpServer.FindAvailablePort();
        }

        static int FindFreeUdpPort(int startPort) {
            for (int p = startPort; p < startPort + 200; p++) {
                try {
                    using (var u = new UdpClient(new IPEndPoint(IPAddress.Any, p))) {
                        return p;
                    }
                } catch { }
            }
            return startPort;
        }

        static void TestPairingService() {
            Console.WriteLine("\n[1] Testando PairingService...");

            var service = new PairingService();

            string pin = service.CurrentPin;
            Assert(!string.IsNullOrEmpty(pin) && pin.Length == 6, "PIN gerado com 6 digitos: " + pin);

            string token, err;
            bool ok = service.ValidatePinAndPair("000000", "Operador 1", out token, out err);
            Assert(!ok && token == null, "PIN incorreto foi rejeitado");

            ok = service.ValidatePinAndPair(pin, "Operador 1", out token, out err);
            Assert(ok && !string.IsNullOrEmpty(token), "PIN correto foi aceito e gerou AuthToken: " + (token != null ? token.Substring(0, 8) + "..." : ""));

            string clientName;
            Assert(service.IsTokenValid(token, out clientName) && clientName == "Operador 1", "Token validado com sucesso para Operador 1");
            Assert(!service.IsTokenValid("token-invalido", out clientName), "Token invalido rejeitado");
        }

        static void TestSessionManager() {
            Console.WriteLine("\n[2] Testando SessionManager (Sessao Exclusiva e Anti-Lockout)...");

            var sm = new SessionManager();
            Assert(!sm.IsSessionActive, "Sessao inicialmente livre");

            string s1, err;
            bool ok = sm.TryAcquireSession("token-client-A", "Operador A", out s1, out err);
            Assert(ok && !string.IsNullOrEmpty(s1), "Operador A adquiriu a sessao com sucesso");
            Assert(sm.IsSessionActive && sm.ActiveClientName == "Operador A", "Sessao marcada como ativa por Operador A");

            string s1Renew;
            ok = sm.TryAcquireSession("token-client-A", "Operador A", out s1Renew, out err);
            Assert(ok && s1Renew == s1, "Operador A reconectou com o mesmo token e renovou a sessao");

            string s2;
            ok = sm.TryAcquireSession("token-client-B", "Operador B", out s2, out err);
            Assert(!ok && s2 == null, "Operador B bloqueado (Sessao exclusiva protegida)");

            Assert(sm.ValidateSession(s1, out err), "ValidateSession aceitou o sessionId correto de A");
            Assert(!sm.ValidateSession("sessao-fake", out err), "ValidateSession rejeitou sessionId invalido");
            Assert(sm.HeartbeatIfOwner(s1), "HeartbeatIfOwner renovou sessao do operador ativo A");
            Assert(!sm.HeartbeatIfOwner("sessao-fake"), "HeartbeatIfOwner rejeitou sessionId nao-proprietario");

            sm.ForceUnlock();
            Assert(!sm.IsSessionActive, "ForceUnlock liberou a sessao");

            ok = sm.TryAcquireSession("token-client-B", "Operador B", out s2, out err);
            Assert(ok && sm.ActiveClientName == "Operador B", "Apos desbloqueio, Operador B conseguiu conectar");

            sm.ReleaseSession(s2);
            Assert(!sm.IsSessionActive, "ReleaseSession liberou a sessao normalmente");
        }

        static void TestHttpApiAndEndpoints() {
            Console.WriteLine("\n[3] Testando Servidor HTTP e Rotas da API...");

            string testDir = Path.Combine(Path.GetTempPath(), "VideoKioskSyncTest_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(testDir);

            string sampleVideo = Path.Combine(testDir, "video_promo.mp4");
            File.WriteAllText(sampleVideo, "fake-video-bytes");
            string sampleImage = Path.Combine(testDir, "banner.png");
            File.WriteAllText(sampleImage, "fake-image-bytes");

            var config = new SyncConfig();
            config.TotemName = "Totem Teste";
            var pairingService = new PairingService();
            var sessionManager = new SessionManager();
            var player = new DummyPlayer(testDir);

            int testPort = FindFreePort(18895);
            config.RuntimeHttpPort = testPort;
            var appliedStartupModes = new List<StartupModeKind>();
            var router = new ApiRouter(config, pairingService, sessionManager, player);
            router.ApplyStartupModeOverride = delegate(StartupModeKind mode, out string startupErr) {
                startupErr = null;
                appliedStartupModes.Add(mode);
                return true;
            };
            var server = new HttpServer(testPort, router);

            string serverErr;
            bool started = server.Start(out serverErr);
            Assert(started, "HttpServer iniciado na porta " + testPort + (started ? "" : " (Erro: " + serverErr + ")"));

            if (!started) {
                Console.WriteLine("Servidor nao pode ser iniciado. Pulando testes HTTP.");
                return;
            }

            try {
                var clientConfig = new ClientConfig {
                    LastKnownIp = "localhost",
                    HttpPort = testPort,
                    ClientName = "Operador Teste"
                };
                var api = new SyncApiClient(clientConfig);

                InfoResponse info;
                string err;
                bool ok = api.TestConnection(out info, out err);
                Assert(ok && info != null && info.TotemName == "Totem Teste" && info.HttpPort == testPort,
                    "GET /api/info retornou dados do Totem e EffectiveHttpPort=" + testPort);

                PairResponse pairRes;
                ok = api.Pair("000000", "Operador Teste", out pairRes, out err);
                Assert(!ok, "Pareamento com PIN incorreto rejeitado pela API");

                ok = api.Pair(pairingService.CurrentPin, "Operador Teste", out pairRes, out err);
                Assert(ok && !string.IsNullOrEmpty(clientConfig.AuthToken), "Pareamento com PIN correto bem-sucedido");

                ok = api.AcquireSession(out err);
                Assert(ok && !string.IsNullOrEmpty(api.SessionId), "Adquiriu sessao de controle exclusiva");

                StatusResponse status;
                ok = api.GetStatus(out status, out err);
                Assert(ok && status != null && status.DurationSeconds == 120.0, "GET /api/status retornou telemetria em tempo real");
                Assert(status != null && status.IsSessionOwner, "GET /api/status confirmou IsSessionOwner=true para o operador ativo");

                FolderResponse folder;
                ok = api.GetFolder(out folder, out err);
                Assert(ok && folder != null && folder.Files.Count == 2, "GET /api/media listou os 2 arquivos da pasta");

                ok = api.SelectMedia("video_promo.mp4", out err);
                Assert(ok, "POST /api/control/select selecionou video_promo.mp4");

                ok = api.SendControl("pause", out err);
                Assert(ok, "POST /api/control/pause executado" + (ok ? "" : " (Erro: " + err + ")"));
                ok = api.SendControl("play", out err);
                Assert(ok, "POST /api/control/play executado" + (ok ? "" : " (Erro: " + err + ")"));
                ok = api.SetMute(true, out err);
                Assert(ok, "POST /api/control/mute executado" + (ok ? "" : " (Erro: " + err + ")"));

                string localUploadFile = Path.Combine(Path.GetTempPath(), "novo_video_teste.mp4");
                File.WriteAllText(localUploadFile, "conteudo-do-video-novo-para-totem");
                ok = api.UploadMedia(localUploadFile, false, true, out err);
                Assert(ok, "POST /api/media/upload enviou midia remotamente com sucesso");

                string uploadedInTotem = Path.Combine(testDir, "novo_video_teste.mp4");
                Assert(File.Exists(uploadedInTotem), "Arquivo recebido e salvo na pasta do Totem");
                try { File.Delete(localUploadFile); } catch { }

                ok = api.DeleteMedia("novo_video_teste.mp4", out err);
                Assert(ok && !File.Exists(uploadedInTotem), "DELETE /api/media apagou o arquivo no Totem com sucesso");

                ok = api.RenameTotem("Totem Sala VIP", out err);
                Assert(ok && config.TotemName == "Totem Sala VIP", "POST /api/totem/rename alterou apelido remotamente para 'Totem Sala VIP'");

                TotemConfigResponse totemCfg;
                ok = api.GetRemoteConfig(out totemCfg, out err);
                Assert(ok && totemCfg != null && totemCfg.TotemName == "Totem Sala VIP", "GET /api/config obteve configuracoes do Totem");

                ok = api.SetRemoteStartupMode("Kiosk", out err);
                Assert(ok && config.StartupMode == StartupModeKind.Kiosk && appliedStartupModes.Contains(StartupModeKind.Kiosk),
                    "POST /api/config/startup alterou modo para Kiosk (isolado)");

                ok = api.SetRemoteStartupMode("Normal", out err);
                Assert(ok && config.StartupMode == StartupModeKind.Normal && appliedStartupModes.Contains(StartupModeKind.Normal),
                    "POST /api/config/startup desativou inicializacao (Normal)");

                string profileFolder = StartupEngine.GetDeploymentFolder();
                Assert(StartupEngine.MaskUserProfile(profileFolder).StartsWith("%USERPROFILE%"),
                    "StartupEngine.MaskUserProfile mascara o caminho do usuario");

                ok = api.SetRemoteLoopMode(true, out err);
                Assert(ok && config.PlaylistMode == true && !config.LoopSingle, "POST /api/config/loop ativou repeticao da pasta inteira");

                ok = api.SetRemoteLoopMode(false, out err);
                Assert(ok && config.PlaylistMode == false && config.LoopSingle, "POST /api/config/loop configurou repeticao de arquivo unico");

                string tokenB;
                pairingService.ValidatePinAndPair(pairingService.CurrentPin, "Operador Observador", out tokenB, out err);
                var clientConfigB = new ClientConfig {
                    LastKnownIp = "localhost",
                    HttpPort = testPort,
                    ClientName = "Operador Observador",
                    AuthToken = tokenB
                };
                var apiB = new SyncApiClient(clientConfigB);
                bool isReadOnlyB;
                string activeOpB;
                bool okB = apiB.AcquireSession(out isReadOnlyB, out activeOpB, out err);
                Assert(okB && isReadOnlyB && activeOpB == "Operador Teste", "Segundo cliente conectado com sucesso em Modo Observador (Somente Leitura)");

                StatusResponse obsStatus;
                ok = apiB.GetStatus(out obsStatus, out err);
                Assert(ok && obsStatus != null && obsStatus.TotemName == "Totem Sala VIP" && !obsStatus.IsSessionOwner, "Cliente observador visualizou status sem propriedade da sessao");

                ok = apiB.SendControl("pause", out err);
                Assert(!ok && !string.IsNullOrEmpty(err) && !err.Contains("(423)"), "Cliente observador bloqueado com mensagem amigavel (Recebido: " + err + ")");

                ok = apiB.SetRemoteStartupMode("Kiosk", out err);
                Assert(!ok, "Cliente observador foi bloqueado ao tentar alterar modo de inicializacao");
                ok = apiB.SetRemoteLoopMode(true, out err);
                Assert(!ok, "Cliente observador foi bloqueado ao tentar alterar modo de repeticao");

                string lostMessage = null;
                api.SessionLost += msg => { lostMessage = msg; };
                ok = api.ForceUnlock(out err);
                Assert(ok, "POST /api/session/force-unlock executado com sucesso" + (ok ? "" : " (Erro: " + err + ")"));
                bool afterUnlock = api.SendControl("pause", out err);
                Assert(!afterUnlock && !api.HasValidSession && !string.IsNullOrEmpty(lostMessage), "Apos unlock, erro 423 limpou _sessionId e disparou SessionLost");

                api.ReleaseSession();
                Assert(!sessionManager.IsSessionActive, "Sessao liberada (Status: active=" + sessionManager.IsSessionActive + ")");

                // Verificar /api/control/stop, ActiveClientHostname/IP, Unpair e Favoritos
                ok = api.AcquireSession(out err);
                StatusResponse hostStatus;
                ok = api.GetStatus(out hostStatus, out err);
                Assert(ok && hostStatus != null && !string.IsNullOrEmpty(hostStatus.ActiveClientHostname) && !string.IsNullOrEmpty(hostStatus.ActiveClientIp),
                    "GET /api/status informou Hostname e IP do Client ativo");
                ok = api.SendControl("stop", out err);
                Assert(ok, "POST /api/control/stop executado com sucesso");
                ok = api.Unpair(out err);
                Assert(ok, "POST /api/pair/unpair removeu confianca do Client");
                StatusResponse afterUnpair;
                bool stillAuthorized = api.GetStatus(out afterUnpair, out err);
                Assert(!stillAuthorized, "Apos Unpair, token antigo e rejeitado com 401");

                var favCfg = new ClientConfig();
                Assert(favCfg.ClientName == "Usuario1", "Nome padrao do Client e Usuario1");
                var defaultPlayerCfg = new SyncConfig();
                Assert(defaultPlayerCfg.TotemName == "KIOSK TELA1", "Nome padrao do Player e KIOSK TELA1");
                favCfg.UpsertSavedTotem("id-1", "Tela A", "192.168.1.10", 8899, "t1");
                favCfg.UpsertSavedTotem("id-2", "Tela B", "192.168.1.11", 8899, "t2");
                favCfg.ToggleFavorite("id-1", "192.168.1.10");
                Assert(favCfg.SavedTotems.Count == 2 && favCfg.SavedTotems[0].TotemId == "id-1" && favCfg.SavedTotems[0].IsFavorite,
                    "Favoritar conexao move o totem favorito para o topo");

                Assert(SyncConfig.GetConfigDirectory().EndsWith("VideoKioskSync"), "Pasta AppData do servidor e VideoKioskSync");
                Assert(ClientConfig.GetConfigDirectory().EndsWith("VideoKioskSync"), "Pasta AppData do cliente e VideoKioskSync");
            } finally {
                server.Stop();
                try { Directory.Delete(testDir, true); } catch { }
            }
        }

        static void TestMediaOrientation() {
            Console.WriteLine("\n[4] Testando MediaOrientationHelper (Rotacao de Video MP4 e hdlr=='vide')...");

            string tmpDir = Path.Combine(Path.GetTempPath(), "VideoKioskOrient_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpDir);
            try {
                int[] angles = new int[] { 0, 90, 180, 270 };
                foreach (int expected in angles) {
                    string mp4 = Path.Combine(tmpDir, "test_" + expected + ".mp4");
                    WriteSyntheticMp4(mp4, expected);
                    int actualDeg;
                    uint w, h;
                    bool found = MediaOrientationHelper.TryGetVideoInfo(mp4, out actualDeg, out w, out h);
                    Assert(found && actualDeg == expected && w == 1920 && h == 1080,
                        "MP4 com matriz tkhd " + expected + "° detectado como " + actualDeg + "° (" + w + "x" + h + ")");
                }

                // Trak não-vídeo (hdlr='subt' com 1920x1080 e 0°) antes do trak 'vide' (90°) deve ser ignorada
                string subtBeforeVide = Path.Combine(tmpDir, "subt_before_vide.mp4");
                WriteSyntheticMp4WithHandlers(subtBeforeVide, 90, 1920, 1080);
                int videAngle;
                uint vw, vh;
                bool videFound = MediaOrientationHelper.TryGetVideoInfo(subtBeforeVide, out videAngle, out vw, out vh);
                Assert(videFound && videAngle == 90 && vw == 1920 && vh == 1080,
                    "Track 'subt' com dimensoes nao-zero ignorada em favor do track 'vide' (90°)");
            } finally {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        static void TestPortStrategyAndDiscovery() {
            Console.WriteLine("\n[5] Testando Estrategia de Portas (R3) e Coexistencia HTTP/UDP...");

            int basePort = FindFreePort(18910);
            int udpPort = FindFreeUdpPort(18950);

            var config = new SyncConfig();
            config.TotemName = "Totem R3";
            config.HttpPort = basePort;
            config.DiscoveryPort = udpPort;

            var pairingService = new PairingService();
            var sessionManager = new SessionManager();
            var player = new DummyPlayer(Path.GetTempPath());
            var router = new ApiRouter(config, pairingService, sessionManager, player);

            // Ocupa basePort para forçar fallback determinístico basePort + 1
            var blocker = new TcpListener(IPAddress.Any, basePort);
            blocker.Start();

            HttpServer server = new HttpServer(basePort, router);
            DiscoveryService discovery = new DiscoveryService(config);

            try {
                int actualPort;
                string err;
                bool started = server.StartWithFallback(basePort, 10, out actualPort, out err);
                Assert(started && actualPort == basePort + 1,
                    "HttpServer.StartWithFallback usou fallback deterministico " + actualPort + " quando " + basePort + " estava ocupada");

                config.RuntimeHttpPort = actualPort;
                Assert(config.HttpPort == basePort && config.EffectiveHttpPort == actualPort,
                    "SyncConfig preservou HttpPort=" + basePort + " com EffectiveHttpPort=" + actualPort);

                var ser = new JavaScriptSerializer();
                string json = ser.Serialize(config);
                Assert(!json.Contains("RuntimeHttpPort") && !json.Contains("EffectiveHttpPort"),
                    "RuntimeHttpPort e EffectiveHttpPort marcados com [ScriptIgnore] na serializacao JSON");

                discovery.Start();
                Assert(discovery.IsRunning && discovery.BoundPort == udpPort,
                    "DiscoveryService ativo na porta UDP " + udpPort + " coexistindo com HTTP :" + actualPort);

                string foundIp;
                int foundHttpPort;
                string foundName;
                bool discovered = DiscoveryClient.TryFindTotemByUuid(config.TotemId, 2000, out foundIp, out foundHttpPort, out foundName, udpPort);
                Assert(discovered && foundHttpPort == actualPort,
                    "DiscoveryClient descobriu Totem via UDP anunciando HttpPort=" + foundHttpPort);

                var api = new SyncApiClient(new ClientConfig { LastKnownIp = foundIp ?? "127.0.0.1", HttpPort = foundHttpPort });
                InfoResponse info;
                bool infoOk = api.TestConnection(out info, out err);
                Assert(infoOk && info != null && info.HttpPort == actualPort,
                    "GET /api/info confirmou HttpPort efetivo=" + (info != null ? info.HttpPort : 0));

                // Verifica parser manual host:port do PairingDialog
                string parsedHost;
                int parsedPort;
                bool p1 = PairingDialog.TryParseHostAndPort("192.168.1.50:8902", out parsedHost, out parsedPort);
                Assert(p1 && parsedHost == "192.168.1.50" && parsedPort == 8902, "PairingDialog.TryParseHostAndPort extraiu IP e porta customizada");
                bool p2 = PairingDialog.TryParseHostAndPort("10.0.0.5", out parsedHost, out parsedPort);
                Assert(p2 && parsedHost == "10.0.0.5" && parsedPort == 0, "PairingDialog.TryParseHostAndPort aceita IP sem porta");
            } finally {
                discovery.Dispose();
                server.Dispose();
                blocker.Stop();
            }
        }

        static void TestKioskPlayerAndCrossThread() {
            Console.WriteLine("\n[6] Testando KioskPlayerWindow (R1 Render/Orientacao) e Seguranca Entre Threads / Reconexao (R2)...");

            string tmpMediaDir = Path.Combine(Path.GetTempPath(), "VideoKioskRender_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpMediaDir);

            string horizAvi = Path.Combine(tmpMediaDir, "01_horiz.avi");
            string vertAvi = Path.Combine(tmpMediaDir, "02_vert.avi");
            string samplePng = Path.Combine(tmpMediaDir, "03_banner.png");
            WriteUncompressedRgbAvi(horizAvi, 320, 180, 15, 15, 40, 150, 240);
            WriteUncompressedRgbAvi(vertAvi, 180, 320, 15, 15, 240, 140, 30);
            WriteTestPng(samplePng, 320, 180);

            // Testa samples reais de C:\Users\WJR\Desktop\VideoKiosk se acessiveis fora do sandbox
            var realSamples = new List<string>();
            string desktopSamplesDir = @"C:\Users\WJR\Desktop\VideoKiosk";
            string tempRot90 = null;
            string tempRot270 = null;
            try {
                if (Directory.Exists(desktopSamplesDir)) {
                    foreach (string f in Directory.GetFiles(desktopSamplesDir, "*.mp4")) {
                        realSamples.Add(f);
                        if (tempRot90 == null && Path.GetFileName(f).StartsWith("V_2019", StringComparison.OrdinalIgnoreCase)) {
                            tempRot90 = Path.Combine(tmpMediaDir, "rot90_sample.mp4");
                            tempRot270 = Path.Combine(tmpMediaDir, "rot270_sample.mp4");
                            File.Copy(f, tempRot90, true);
                            File.Copy(f, tempRot270, true);
                            PatchMp4TkhdRotation(tempRot90, 90);
                            PatchMp4TkhdRotation(tempRot270, 270);
                        }
                    }
                }
            } catch {
                // Sandbox pode negar leitura de Desktop; os AVIs e PNGs sintetizados continuam sendo validados
            }

            try {
                if (Application.Current == null) {
                    var app = new Application();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                }

                var config = new SyncConfig {
                    TotemName = "Totem Render",
                    FolderPath = tmpMediaDir,
                    LastVideoPath = string.Empty,
                    Muted = true,
                    PlaylistMode = false
                };
                var playlist = new PlaylistManager();
                playlist.LoadFolder(tmpMediaDir, null);
                var pairingService = new PairingService();
                var sessionManager = new SessionManager();

                // 6A. Simula arranque com LastVideoPath vazio usando fallback _playlist.Current + PlayVideo pré-Loaded
                KioskPlayerWindow kiosk = new KioskPlayerWindow(playlist, config, pairingService, sessionManager, playlist.Current);
                Assert(!kiosk.IsReadyForRemote, "IsReadyForRemote e false antes de Loaded");
                kiosk.Show();
                PumpDispatcher(1500, () => kiosk.IsReadyForRemote && kiosk.IsPlaying);

                Assert(kiosk.IsReadyForRemote, "IsReadyForRemote tornou-se true apos Loaded");
                Assert(Math.Abs(kiosk.ActualWidth - SystemParameters.PrimaryScreenWidth) <= 1.5 &&
                       Math.Abs(kiosk.ActualHeight - SystemParameters.PrimaryScreenHeight) <= 1.5,
                    string.Format("Janela fullscreen sem sobra de borda ({0:0}x{1:0} vs tela {2:0}x{3:0})",
                        kiosk.ActualWidth, kiosk.ActualHeight, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight));

                // Verifica renderização do AVI horizontal
                VerifyRenderedMedia(kiosk, horizAvi, true, "AVI Horizontal 320x180");

                // Verifica renderização do AVI vertical
                kiosk.PlayVideo(vertAvi);
                VerifyRenderedMedia(kiosk, vertAvi, false, "AVI Vertical 180x320");

                // Verifica renderização de imagem PNG
                kiosk.PlayVideo(samplePng);
                PumpDispatcher(600, () => kiosk.IsPlaying);
                Assert(kiosk.IsPlaying && string.Equals(kiosk.CurrentVideoPath, samplePng, StringComparison.OrdinalIgnoreCase),
                    "Imagem PNG carregada e ativa no KioskPlayerWindow");

                // Verifica vídeos reais da pasta de amostra do usuário (quando acessíveis)
                foreach (string mp4 in realSamples) {
                    int deg;
                    uint tw, th;
                    MediaOrientationHelper.TryGetVideoInfo(mp4, out deg, out tw, out th);
                    bool expectLandscape = (deg == 90 || deg == 270) ? (th > tw) : (tw >= th);
                    kiosk.PlayVideo(mp4);
                    VerifyRenderedMedia(kiosk, mp4, expectLandscape, "Amostra real " + Path.GetFileName(mp4));
                }

                if (tempRot90 != null && File.Exists(tempRot90)) {
                    kiosk.PlayVideo(tempRot90);
                    VerifyRenderedMedia(kiosk, tempRot90, false, "MP4 tkhd=90° rotacionado vertical");
                }
                if (tempRot270 != null && File.Exists(tempRot270)) {
                    kiosk.PlayVideo(tempRot270);
                    VerifyRenderedMedia(kiosk, tempRot270, false, "MP4 tkhd=270° rotacionado vertical");
                }

                // 6B. Volta para AVI horizontal e testa chamadas concorrentes de threads HTTP (R2)
                kiosk.PlayVideo(horizAvi);
                PumpDispatcher(1200, () => kiosk.IsPlaying);

                int r2Port = FindFreePort(18930);
                config.RuntimeHttpPort = r2Port;
                var controller = new RemoteBackedPlayerController(() => kiosk, playlist, config);
                var router = new ApiRouter(config, pairingService, sessionManager, controller);
                var server = new HttpServer(r2Port, router);
                string srvErr;
                bool srvOk = server.Start(out srvErr);
                Assert(srvOk, "HttpServer R2 iniciado na porta " + r2Port);

                string token;
                string pairErr;
                pairingService.ValidatePinAndPair(pairingService.CurrentPin, "Cliente R2", out token, out pairErr);
                var cCfg = new ClientConfig {
                    PairedTotemId = config.TotemId,
                    LastKnownIp = "127.0.0.1",
                    HttpPort = r2Port,
                    AuthToken = token,
                    ClientName = "Cliente R2"
                };
                var api = new SyncApiClient(cCfg);
                string acqErr;
                bool acqOk = api.AcquireSession(out acqErr);
                Assert(acqOk && api.HasValidSession, "Cliente R2 adquiriu sessao exclusiva com Kiosk aberto");

                // Executa GET /api/status e Play/Pause em paralelo de threads do ThreadPool enquanto bombeia o Dispatcher
                int bgErrors = 0;
                int bgSuccess = 0;
                var bgTask = Task.Run(() => {
                    for (int i = 0; i < 6; i++) {
                        StatusResponse st;
                        string e;
                        if (api.GetStatus(out st, out e) && st != null) Interlocked.Increment(ref bgSuccess);
                        else Interlocked.Increment(ref bgErrors);

                        string f = playlist.FolderPath;
                        if (string.IsNullOrEmpty(f)) Interlocked.Increment(ref bgErrors);
                    }
                    string ctrlErr;
                    if (api.SendControl("pause", out ctrlErr)) Interlocked.Increment(ref bgSuccess);
                    else Interlocked.Increment(ref bgErrors);
                    if (api.SendControl("play", out ctrlErr)) Interlocked.Increment(ref bgSuccess);
                    else Interlocked.Increment(ref bgErrors);
                });

                PumpDispatcher(4000, () => bgTask.IsCompleted);
                bgTask.Wait(2000);
                Assert(bgErrors == 0 && bgSuccess >= 8,
                    string.Format("Telemetria e comandos remotos em background com Kiosk aberto sem erro de thread cruzada (ok={0}, err={1})", bgSuccess, bgErrors));

                // Simula queda e reconexão em porta fallback
                server.Stop();
                StatusResponse failStatus;
                string failErr;
                bool statusDuringDown = api.GetStatus(out failStatus, out failErr);
                Assert(!statusDuringDown, "GetStatus detectou queda do servidor sem travar");

                int fallbackPort = r2Port + 1;
                var server2 = new HttpServer(fallbackPort, router);
                bool srv2Ok = server2.Start(out srvErr);
                config.RuntimeHttpPort = fallbackPort;
                cCfg.HttpPort = fallbackPort;
                var api2 = new SyncApiClient(cCfg);
                InfoResponse info2;
                bool info2Ok = api2.TestConnection(out info2, out failErr);
                bool reAcqOk = api2.AcquireSession(out acqErr);
                Assert(srv2Ok && info2Ok && info2 != null && info2.TotemId == config.TotemId && reAcqOk,
                    "Reconexao bem-sucedida apos reinicio do servidor na porta fallback " + fallbackPort);

                server2.Dispose();

                // Testa arquivo inexistente sem travar com MessageBox modal
                string missingPath = Path.Combine(tmpMediaDir, "nao_existe.mp4");
                kiosk.PlayVideo(missingPath);
                PumpDispatcher(300, () => false);
                var missingPanel = GetPrivateField<Border>(kiosk, "_missingMediaPanel");
                Assert(missingPanel != null && missingPanel.Visibility == Visibility.Visible && !kiosk.IsPlaying,
                    "Arquivo ausente exibiu painel de aviso nao-bloqueante sem MessageBox modal");

                kiosk.Close();
                PumpDispatcher(300, () => !kiosk.IsReadyForRemote);
                Assert(!kiosk.IsReadyForRemote, "IsReadyForRemote voltou para false apos fechar KioskPlayerWindow");
            } finally {
                try { Directory.Delete(tmpMediaDir, true); } catch { }
            }
        }

        static void VerifyRenderedMedia(KioskPlayerWindow kiosk, string filePath, bool expectLandscape, string label) {
            var media = GetPrivateField<MediaElement>(kiosk, "_media");
            var osd = GetPrivateField<Border>(kiosk, "_osdBar");
            var trans = GetPrivateField<TextBlock>(kiosk, "_lblTransition");
            var pinOverlay = GetPrivateField<Border>(kiosk, "_pinOverlay");

            PumpDispatcher(4500, () =>
                media != null &&
                media.NaturalVideoWidth > 0 &&
                media.NaturalVideoHeight > 0 &&
                media.Position > TimeSpan.FromMilliseconds(120));

            Assert(media != null && media.NaturalVideoWidth > 0 && media.NaturalVideoHeight > 0,
                string.Format("{0}: NaturalVideo={1}x{2}", label, media != null ? media.NaturalVideoWidth : 0, media != null ? media.NaturalVideoHeight : 0));

            if (osd != null) osd.Visibility = Visibility.Collapsed;
            if (trans != null) trans.Visibility = Visibility.Collapsed;
            if (pinOverlay != null) pinOverlay.Visibility = Visibility.Collapsed;
            kiosk.UpdateLayout();
            PumpDispatcher(180, () => false);

            Rect bounds = media.TransformToAncestor(kiosk).TransformBounds(new Rect(0, 0, media.ActualWidth, media.ActualHeight));
            bool orientOk = expectLandscape ? (bounds.Width > bounds.Height) : (bounds.Height > bounds.Width);
            Assert(orientOk && bounds.Width > 50 && bounds.Height > 50,
                string.Format("{0}: orientacao renderizada ({1:0}x{2:0}, esperado {3})", label, bounds.Width, bounds.Height, expectLandscape ? "horizontal" : "vertical"));

            int w = Math.Max(1, (int)Math.Round(kiosk.ActualWidth));
            int h = Math.Max(1, (int)Math.Round(kiosk.ActualHeight));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(kiosk);

            byte[] pixels = new byte[w * h * 4];
            rtb.CopyPixels(pixels, w * 4, 0);

            int x0 = Math.Max(0, (int)Math.Floor(bounds.Left));
            int y0 = Math.Max(0, (int)Math.Floor(bounds.Top));
            int x1 = Math.Min(w - 1, (int)Math.Ceiling(bounds.Right));
            int y1 = Math.Min(h - 1, (int)Math.Ceiling(bounds.Bottom));

            long nonBlack = 0;
            long sampled = 0;
            for (int y = y0; y <= y1; y += 2) {
                int rowOffset = y * w * 4;
                for (int x = x0; x <= x1; x += 2) {
                    int idx = rowOffset + x * 4;
                    byte b = pixels[idx];
                    byte g = pixels[idx + 1];
                    byte r = pixels[idx + 2];
                    sampled++;
                    if (r > 12 || g > 12 || b > 12) nonBlack++;
                }
            }

            double ratio = sampled > 0 ? (double)nonBlack / sampled : 0.0;
            Assert(nonBlack > 500 && ratio >= 0.01,
                string.Format("{0}: quadro visivel nao-preto ({1}/{2} amostras = {3:P1})", label, nonBlack, sampled, ratio));
        }

        static T GetPrivateField<T>(object target, string name) where T : class {
            FieldInfo fi = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            return fi != null ? fi.GetValue(target) as T : null;
        }

        static void PumpDispatcher(int maxMs, Func<bool> stopCondition) {
            DateTime start = DateTime.UtcNow;
            while ((DateTime.UtcNow - start).TotalMilliseconds < maxMs) {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new DispatcherOperationCallback(delegate(object arg) {
                        ((DispatcherFrame)arg).Continue = false;
                        return null;
                    }),
                    frame);
                Dispatcher.PushFrame(frame);
                if (stopCondition != null && stopCondition()) break;
                Thread.Sleep(25);
            }
        }

        static void WriteTestPng(string path, int width, int height) {
            var bmp = new System.Drawing.Bitmap(width, height);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) {
                g.Clear(System.Drawing.Color.FromArgb(30, 120, 210));
                using (var br = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(245, 200, 50))) {
                    g.FillRectangle(br, width / 4, height / 4, width / 2, height / 2);
                }
            }
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            bmp.Dispose();
        }

        static void WriteUncompressedRgbAvi(string path, int width, int height, int frameCount, int fps, byte r, byte g, byte b) {
            int stride = ((width * 3 + 3) / 4) * 4;
            int frameSize = stride * height;
            int moviListPayloadSize = 4 + frameCount * (8 + frameSize);
            int strlPayloadSize = 4 + (8 + 56) + (8 + 40);
            int hdrlListPayloadSize = 4 + (8 + 56) + (8 + strlPayloadSize);
            int idx1Size = frameCount * 16;
            int riffPayloadSize = 4 + (8 + hdrlListPayloadSize) + (8 + moviListPayloadSize) + (8 + idx1Size);

            using (var fs = File.Create(path))
            using (var bw = new BinaryWriter(fs)) {
                // RIFF header
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(riffPayloadSize);
                bw.Write(Encoding.ASCII.GetBytes("AVI "));

                // LIST 'hdrl'
                bw.Write(Encoding.ASCII.GetBytes("LIST"));
                bw.Write(hdrlListPayloadSize);
                bw.Write(Encoding.ASCII.GetBytes("hdrl"));

                // 'avih' (56 bytes)
                bw.Write(Encoding.ASCII.GetBytes("avih"));
                bw.Write(56);
                bw.Write(1000000 / fps); // dwMicroSecPerFrame
                bw.Write(frameSize * fps); // dwMaxBytesPerSec
                bw.Write(0); // dwPaddingGranularity
                bw.Write(0x10); // dwFlags = AVIF_HASINDEX
                bw.Write(frameCount); // dwTotalFrames
                bw.Write(0); // dwInitialFrames
                bw.Write(1); // dwStreams
                bw.Write(frameSize); // dwSuggestedBufferSize
                bw.Write(width);
                bw.Write(height);
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0); // dwReserved[4]

                // LIST 'strl'
                bw.Write(Encoding.ASCII.GetBytes("LIST"));
                bw.Write(strlPayloadSize);
                bw.Write(Encoding.ASCII.GetBytes("strl"));

                // 'strh' (56 bytes)
                bw.Write(Encoding.ASCII.GetBytes("strh"));
                bw.Write(56);
                bw.Write(Encoding.ASCII.GetBytes("vids"));
                bw.Write(0); // fccHandler = uncompressed DIB
                bw.Write(0); // dwFlags
                bw.Write((ushort)0); // wPriority
                bw.Write((ushort)0); // wLanguage
                bw.Write(0); // dwInitialFrames
                bw.Write(1); // dwScale
                bw.Write(fps); // dwRate
                bw.Write(0); // dwStart
                bw.Write(frameCount); // dwLength
                bw.Write(frameSize); // dwSuggestedBufferSize
                bw.Write(-1); // dwQuality
                bw.Write(0); // dwSampleSize
                bw.Write((short)0); bw.Write((short)0); bw.Write((short)width); bw.Write((short)height);

                // 'strf' BITMAPINFOHEADER (40 bytes)
                bw.Write(Encoding.ASCII.GetBytes("strf"));
                bw.Write(40);
                bw.Write(40); // biSize
                bw.Write(width);
                bw.Write(height);
                bw.Write((ushort)1); // biPlanes
                bw.Write((ushort)24); // biBitCount
                bw.Write(0); // biCompression = BI_RGB
                bw.Write(frameSize); // biSizeImage
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);

                // LIST 'movi'
                bw.Write(Encoding.ASCII.GetBytes("LIST"));
                bw.Write(moviListPayloadSize);
                bw.Write(Encoding.ASCII.GetBytes("movi"));

                byte[] frameBytes = new byte[frameSize];
                for (int y = 0; y < height; y++) {
                    for (int x = 0; x < width; x++) {
                        int off = y * stride + x * 3;
                        bool centerBox = x > width / 4 && x < (width * 3) / 4 && y > height / 4 && y < (height * 3) / 4;
                        frameBytes[off] = centerBox ? (byte)245 : b;
                        frameBytes[off + 1] = centerBox ? (byte)245 : g;
                        frameBytes[off + 2] = centerBox ? (byte)245 : r;
                    }
                }

                for (int f = 0; f < frameCount; f++) {
                    bw.Write(Encoding.ASCII.GetBytes("00db"));
                    bw.Write(frameSize);
                    bw.Write(frameBytes);
                }

                // 'idx1'
                bw.Write(Encoding.ASCII.GetBytes("idx1"));
                bw.Write(idx1Size);
                int offsetInMovi = 4;
                for (int f = 0; f < frameCount; f++) {
                    bw.Write(Encoding.ASCII.GetBytes("00db"));
                    bw.Write(0x10); // AVIIF_KEYFRAME
                    bw.Write(offsetInMovi);
                    bw.Write(frameSize);
                    offsetInMovi += 8 + frameSize;
                }
            }
        }

        static void PatchMp4TkhdRotation(string mp4Path, int degrees) {
            byte[] data = File.ReadAllBytes(mp4Path);
            int pos = FindAsciiSequence(data, "tkhd");
            while (pos >= 4) {
                int contentStart = pos + 4;
                if (contentStart + 84 <= data.Length) {
                    int version = data[contentStart];
                    int matrixOffset = contentStart + 4 + (version == 1 ? 32 : 20) + 16;
                    if (matrixOffset + 44 <= data.Length) {
                        uint w = (uint)((data[matrixOffset + 36] << 24) | (data[matrixOffset + 37] << 16) | (data[matrixOffset + 38] << 8) | data[matrixOffset + 39]);
                        uint h = (uint)((data[matrixOffset + 40] << 24) | (data[matrixOffset + 41] << 16) | (data[matrixOffset + 42] << 8) | data[matrixOffset + 43]);
                        if (w > 0 && h > 0) {
                            int a = 0x00010000, b = 0, c = 0, d = 0x00010000;
                            if (degrees == 90) { a = 0; b = 0x00010000; c = -0x00010000; d = 0; }
                            else if (degrees == 180) { a = -0x00010000; b = 0; c = 0; d = -0x00010000; }
                            else if (degrees == 270) { a = 0; b = -0x00010000; c = 0x00010000; d = 0; }
                            WriteInt32BE(data, matrixOffset, a);
                            WriteInt32BE(data, matrixOffset + 4, b);
                            WriteInt32BE(data, matrixOffset + 12, c);
                            WriteInt32BE(data, matrixOffset + 16, d);
                            File.WriteAllBytes(mp4Path, data);
                            return;
                        }
                    }
                }
                pos = FindAsciiSequence(data, "tkhd", pos + 4);
            }
        }

        static int FindAsciiSequence(byte[] data, string ascii, int startIndex = 0) {
            byte[] needle = Encoding.ASCII.GetBytes(ascii);
            for (int i = startIndex; i <= data.Length - needle.Length; i++) {
                bool match = true;
                for (int j = 0; j < needle.Length; j++) {
                    if (data[i + j] != needle[j]) { match = false; break; }
                }
                if (match) return i;
            }
            return -1;
        }

        static void WriteSyntheticMp4(string path, int degrees) {
            byte[] ftyp = MakeBox("ftyp", Encoding.ASCII.GetBytes("isom\x00\x00\x02\x00isom"));
            byte[] audioTkhd = MakeTkhd(0, 0, 0);
            byte[] audioTrak = MakeBox("trak", audioTkhd);
            byte[] videoTkhd = MakeTkhd(degrees, 1920, 1080);
            byte[] videoTrak = MakeBox("trak", videoTkhd);
            byte[] moov = MakeBox("moov", Combine(audioTrak, videoTrak));
            byte[] mdat = MakeBox("mdat", new byte[16]);

            using (var fs = File.Create(path)) {
                fs.Write(ftyp, 0, ftyp.Length);
                fs.Write(mdat, 0, mdat.Length);
                fs.Write(moov, 0, moov.Length);
            }
        }

        static void WriteSyntheticMp4WithHandlers(string path, int videoDegrees, uint width, uint height) {
            byte[] ftyp = MakeBox("ftyp", Encoding.ASCII.GetBytes("isom\x00\x00\x02\x00isom"));
            byte[] subtTrak = MakeBox("trak", Combine(MakeTkhd(0, width, height), MakeBox("mdia", MakeHdlr("subt"))));
            byte[] videTrak = MakeBox("trak", Combine(MakeTkhd(videoDegrees, width, height), MakeBox("mdia", MakeHdlr("vide"))));
            byte[] moov = MakeBox("moov", Combine(subtTrak, videTrak));
            byte[] mdat = MakeBox("mdat", new byte[16]);

            using (var fs = File.Create(path)) {
                fs.Write(ftyp, 0, ftyp.Length);
                fs.Write(mdat, 0, mdat.Length);
                fs.Write(moov, 0, moov.Length);
            }
        }

        static byte[] MakeHdlr(string handlerType) {
            byte[] payload = new byte[24];
            Encoding.ASCII.GetBytes(handlerType, 0, 4, payload, 8);
            return MakeBox("hdlr", payload);
        }

        static byte[] MakeTkhd(int degrees, uint width, uint height) {
            byte[] payload = new byte[84];
            int a = 0x00010000, b = 0, c = 0, d = 0x00010000;
            if (degrees == 90) { a = 0; b = 0x00010000; c = -0x00010000; d = 0; }
            else if (degrees == 180) { a = -0x00010000; b = 0; c = 0; d = -0x00010000; }
            else if (degrees == 270) { a = 0; b = -0x00010000; c = 0x00010000; d = 0; }

            WriteInt32BE(payload, 40, a);
            WriteInt32BE(payload, 44, b);
            WriteInt32BE(payload, 52, c);
            WriteInt32BE(payload, 56, d);
            WriteInt32BE(payload, 72, 0x40000000);
            WriteInt32BE(payload, 76, (int)(width << 16));
            WriteInt32BE(payload, 80, (int)(height << 16));
            return MakeBox("tkhd", payload);
        }

        static byte[] MakeBox(string type, byte[] payload) {
            byte[] box = new byte[8 + payload.Length];
            WriteInt32BE(box, 0, box.Length);
            Encoding.ASCII.GetBytes(type, 0, 4, box, 4);
            Buffer.BlockCopy(payload, 0, box, 8, payload.Length);
            return box;
        }

        static byte[] Combine(byte[] first, byte[] second) {
            byte[] res = new byte[first.Length + second.Length];
            Buffer.BlockCopy(first, 0, res, 0, first.Length);
            Buffer.BlockCopy(second, 0, res, first.Length, second.Length);
            return res;
        }

        static void WriteInt32BE(byte[] buf, int offset, int val) {
            buf[offset] = (byte)((val >> 24) & 0xFF);
            buf[offset + 1] = (byte)((val >> 16) & 0xFF);
            buf[offset + 2] = (byte)((val >> 8) & 0xFF);
            buf[offset + 3] = (byte)(val & 0xFF);
        }
    }
}
