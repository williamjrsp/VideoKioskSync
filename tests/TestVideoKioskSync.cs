using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
        private int _targetDisplayIndex = -1;
        private EmergencyAlertRequest _activeAlert;
        private int _reloadPlaylistRulesCount;

        public int TargetDisplayIndex { get { return _targetDisplayIndex; } }
        public int ReloadPlaylistRulesCount { get { return _reloadPlaylistRulesCount; } }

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
                FolderPath = _folder,
                SelectedDisplayIndex = _targetDisplayIndex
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
        public void OpenStandby() { _isPlaying = false; }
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
        public void SetTargetDisplay(int displayIndex) { _targetDisplayIndex = displayIndex; }
        public byte[] CaptureScreenshot() { return new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }; }
        public void ShowEmergencyAlert(EmergencyAlertRequest alert) { _activeAlert = alert; }
        public void ClearEmergencyAlert() { _activeAlert = null; }
        public EmergencyAlertRequest GetActiveAlert() { return _activeAlert; }
        public List<EmergencyAlertRequest> GetQueuedAlerts() { return new List<EmergencyAlertRequest>(); }
        public void ReloadPlaylistRules() { _reloadPlaylistRulesCount++; }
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

        public void OpenStandby() {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.Stop();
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

        public void SetTargetDisplay(int displayIndex) {
            _config.TargetDisplayIndex = displayIndex;
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.ApplyTargetDisplay(displayIndex);
        }

        public byte[] CaptureScreenshot() {
            return DisplayHelper.CaptureDisplayJpeg(_config.TargetDisplayIndex, 1280, 75);
        }

        public void ShowEmergencyAlert(EmergencyAlertRequest alert) {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.ShowEmergencyAlert(alert);
        }

        public void ClearEmergencyAlert() {
            var kiosk = _getKiosk();
            if (kiosk != null && kiosk.IsReadyForRemote) kiosk.ClearEmergencyAlert();
        }

        public EmergencyAlertRequest GetActiveAlert() {
            var kiosk = _getKiosk();
            return (kiosk != null && kiosk.IsReadyForRemote) ? kiosk.GetActiveAlert() : null;
        }

        public List<EmergencyAlertRequest> GetQueuedAlerts() {
            var kiosk = _getKiosk();
            return (kiosk != null && kiosk.IsReadyForRemote) ? kiosk.GetQueuedAlerts() : new List<EmergencyAlertRequest>();
        }

        public void ReloadPlaylistRules() {
            _playlist.ReloadRules();
        }
    }

    class Program {
        static int _passed = 0;
        static int _failed = 0;
        static string _isolatedConfigRoot;
        static string _isolatedConfigDir;

        static void Assert(bool condition, string message) {
            if (condition) {
                Console.WriteLine("  [OK] " + message);
                _passed++;
            } else {
                Console.WriteLine("  [FALHA] " + message);
                _failed++;
            }
        }

        static void SetupIsolatedConfig() {
            _isolatedConfigRoot = Path.Combine(Path.GetTempPath(), "VideoKioskSyncTestCfg_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            _isolatedConfigDir = Path.Combine(_isolatedConfigRoot, "VideoKioskSync");
            Directory.CreateDirectory(_isolatedConfigDir);
            SyncConfig.ConfigDirectoryOverride = _isolatedConfigDir;
            ClientConfig.ConfigDirectoryOverride = _isolatedConfigDir;
            AlertLibraryStore.ConfigDirectoryProvider = () => _isolatedConfigDir;
            AlertLibraryStore.ClearCache();
        }

        static void CleanupIsolatedConfig() {
            AppInfo.OtaPublicKeyXmlOverride = null;
            PlaylistRulesStore.RulesFilePathOverride = null;
            PlaylistRulesStore.ClearCache();
            ScheduledAlertStore.StoreFilePathOverride = null;
            ScheduledAlertStore.ClearCache();
            SyncConfig.ConfigDirectoryOverride = null;
            ClientConfig.ConfigDirectoryOverride = null;
            try {
                if (!string.IsNullOrEmpty(_isolatedConfigRoot) && Directory.Exists(_isolatedConfigRoot)) {
                    Directory.Delete(_isolatedConfigRoot, true);
                }
            } catch { }
        }

        [STAThread]
        static int Main(string[] args) {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== Iniciando Testes Unitarios e de Integracao: VideoKioskSync ===");

            SetupIsolatedConfig();
            try {
                TestPairingService();
                TestPairingServiceListAndRevokeById();
                TestSessionManager();
                TestHttpApiAndEndpoints();
                TestPhase2To5ApiEndpointsAndOtaSignature();
                TestAuditLogger();
                TestDisplayHelper();
                TestPlaylistRulesStoreAndManagerFallback();
                TestScheduledAlertStore();
                TestAlertLibraryQrAndPriorityQueue();
                TestMediaOrientation();
                TestPortStrategyAndDiscovery();
                TestClientConfigPairingFilters();
                TestClientConfigDpapiProtection();
                TestClientConfigGroups();
                TestSoftwareUpdateCore();
                TestKioskPlayerAndCrossThread();
            } finally {
                CleanupIsolatedConfig();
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
            Console.WriteLine("\n[1] Testando PairingService (PIN 4 digitos / 30d, Senha Fixa / 90d, Sliding Renewal, SHA-256 e Revogacao)...");

            var service = new PairingService();

            string pin = service.CurrentPin;
            Assert(!string.IsNullOrEmpty(pin) && pin.Length == 4 && AppInfo.IsValidFourDigitPin(pin),
                "PIN gerado com 4 digitos sem repeticao/sequencia: " + pin);
            Assert(!AppInfo.IsValidFourDigitPin("1111") && !AppInfo.IsValidFourDigitPin("1234") && !AppInfo.IsValidFourDigitPin("4321"),
                "IsValidFourDigitPin rejeitou PINs fracos (1111, 1234, 4321)");

            string token, err;
            bool ok = service.ValidatePinAndPair("0000", "Operador 1", out token, out err);
            Assert(!ok && token == null, "PIN incorreto foi rejeitado");

            ok = service.ValidatePinAndPair(pin, "Operador 1", out token, out err);
            Assert(ok && !string.IsNullOrEmpty(token), "PIN correto foi aceito e gerou AuthToken: " + (token != null ? token.Substring(0, 8) + "..." : ""));
            Assert(service.CurrentPin != pin, "PIN rotacionou automaticamente apos novo pareamento");

            string clientName;
            Assert(service.IsTokenValid(token, out clientName) && clientName == "Operador 1", "Token validado com sucesso para Operador 1");
            Assert(!service.IsTokenValid("token-invalido", out clientName), "Token invalido rejeitado");

            int remDays;
            string expAt;
            service.GetTokenValidity(token, out remDays, out expAt);
            Assert(AppInfo.PinTokenValidityDays == 30 && remDays == AppInfo.PinTokenValidityDays && !string.IsNullOrEmpty(expAt),
                "Validade do token PIN de " + AppInfo.PinTokenValidityDays + " dias retornada corretamente: " + remDays + "d");

            // Validacao da senha fixa
            string pwdErr;
            Assert(!AppInfo.IsValidFixedPassword("12345678", out pwdErr), "Senha sequencial 12345678 rejeitada");
            Assert(!AppInfo.IsValidFixedPassword("87654321", out pwdErr), "Senha sequencial 87654321 rejeitada");
            Assert(!AppInfo.IsValidFixedPassword("11111111", out pwdErr), "Senha repetida 11111111 rejeitada");
            Assert(!AppInfo.IsValidFixedPassword("12121212", out pwdErr), "Senha bloco repetido 12121212 rejeitada");
            Assert(!AppInfo.IsValidFixedPassword("11223344", out pwdErr), "Senha pares repetidos 11223344 rejeitada");
            Assert(AppInfo.IsValidFixedPassword("48291057", out pwdErr), "Senha forte 48291057 aceita");

            var cfg = new SyncConfig();
            Assert(service.SetFixedPassword(cfg, "48291057", out err) && cfg.HasFixedPassword, "Senha fixa salva no SyncConfig");
            Assert(service.CanTokenSetFixedPassword(token), "Token pareado via PIN pode definir/alterar senha fixa");
            Assert(service.IsPinPairedToken(token), "IsPinPairedToken retornou true para token pareado via PIN");

            string fixedToken;
            Assert(service.ValidateFixedPasswordAndPair(cfg, "48291057", "Operador Fixo", out fixedToken, out err) && !string.IsNullOrEmpty(fixedToken),
                "Pareamento/renovacao via senha fixa aceito");
            Assert(!service.CanTokenSetFixedPassword(fixedToken), "Token renovado via senha fixa NAO pode alterar senha fixa");
            Assert(!service.IsPinPairedToken(fixedToken), "IsPinPairedToken retornou false para token de senha fixa");

            int fixedRemDays;
            string fixedExpAt;
            service.GetTokenValidity(fixedToken, out fixedRemDays, out fixedExpAt);
            Assert(AppInfo.FixedPasswordTokenValidityDays == 90 && fixedRemDays == AppInfo.FixedPasswordTokenValidityDays && !string.IsNullOrEmpty(fixedExpAt),
                "Validade do token de senha fixa de 90 dias retornada corretamente: " + fixedRemDays + "d");

            // Sliding renewal (>50% restante NAO renova; <=50% restante renova para +30d/+90d)
            int slideRemDays, slideRemHours;
            string slideExpAt;
            Assert(!service.TrySlidingRenewToken(token, out slideRemDays, out slideRemHours, out slideExpAt) &&
                   slideRemDays == AppInfo.PinTokenValidityDays,
                "TrySlidingRenewToken nao renovou token PIN com >50% restante (" + slideRemDays + "d)");
            Assert(!service.TrySlidingRenewToken(fixedToken, out slideRemDays, out slideRemHours, out slideExpAt) &&
                   slideRemDays == AppInfo.FixedPasswordTokenValidityDays,
                "TrySlidingRenewToken nao renovou token Senha Fixa com >50% restante (" + slideRemDays + "d)");

            var pairedListForSlide = SyncConfig.LoadPairedClients();
            string pinHash = PairingService.HashToken(token);
            string fixedHash = PairingService.HashToken(fixedToken);
            for (int i = 0; i < pairedListForSlide.Count; i++) {
                if (string.Equals(pairedListForSlide[i].Token, pinHash, StringComparison.OrdinalIgnoreCase)) {
                    pairedListForSlide[i].ExpiresAt = DateTime.UtcNow.AddDays(10).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                } else if (string.Equals(pairedListForSlide[i].Token, fixedHash, StringComparison.OrdinalIgnoreCase)) {
                    pairedListForSlide[i].ExpiresAt = DateTime.UtcNow.AddDays(40).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            SyncConfig.SavePairedClients(pairedListForSlide);

            Assert(service.TrySlidingRenewToken(token, out slideRemDays, out slideRemHours, out slideExpAt) &&
                   slideRemDays == AppInfo.PinTokenValidityDays,
                "TrySlidingRenewToken renovou token PIN (<=50% restante) de volta para " + slideRemDays + "d");
            Assert(!service.TrySlidingRenewToken(token, out slideRemDays, out slideRemHours, out slideExpAt),
                "TrySlidingRenewToken nao renovou token PIN novamente logo apos renovacao");
            Assert(service.TrySlidingRenewToken(fixedToken, out slideRemDays, out slideRemHours, out slideExpAt) &&
                   slideRemDays == AppInfo.FixedPasswordTokenValidityDays,
                "TrySlidingRenewToken renovou token Senha Fixa (<=50% restante) de volta para " + slideRemDays + "d");
            Assert(!service.TrySlidingRenewToken(fixedToken, out slideRemDays, out slideRemHours, out slideExpAt),
                "TrySlidingRenewToken nao renovou token Senha Fixa novamente logo apos renovacao");

            string badFixedToken;
            Assert(!service.ValidateFixedPasswordAndPair(cfg, "99999999", "Operador Fixo", out badFixedToken, out err),
                "Senha fixa incorreta rejeitada");

            // Armazenamento com hash SHA-256 em paired_clients.json
            string pairedPath = SyncConfig.GetPairedClientsPath();
            string rawPairedJson = File.Exists(pairedPath) ? File.ReadAllText(pairedPath) : string.Empty;
            Assert(!string.IsNullOrEmpty(rawPairedJson) && !rawPairedJson.Contains(token) && !rawPairedJson.Contains(fixedToken) && rawPairedJson.Contains("sha256:"),
                "Tokens salvos como hash SHA-256 em paired_clients.json (sem texto puro em disco)");

            // Revogacao de tokens de senha fixa ao alterar a senha fixa
            Assert(service.IsTokenValid(fixedToken, out clientName), "Token de senha fixa valido antes da troca");
            Assert(service.SetFixedPassword(cfg, "73915028", token, out err), "Alteracao de senha fixa executada com sucesso");
            Assert(!service.IsTokenValid(fixedToken, out clientName), "Token de senha fixa revogado automaticamente apos troca de senha fixa");
            Assert(service.IsTokenValid(token, out clientName), "Token pareado via PIN permanece valido apos troca de senha fixa");
        }

        static void TestSessionManager() {
            Console.WriteLine("\n[2] Testando SessionManager (Fila FIFO ate 3 Conexoes e Promocao)...");

            var sm = new SessionManager();
            Assert(!sm.IsSessionActive, "Sessao inicialmente livre");

            string s1, s2, s3, s4, err;
            bool ro1, ro2, ro3, ro4;
            int q1, q2, q3, q4;

            bool ok = sm.TryAcquireQueuedSession("token-client-A", "Operador A", "HOST-A", "10.0.0.1", null, out s1, out ro1, out q1, out err);
            Assert(ok && !ro1 && q1 == 1 && !string.IsNullOrEmpty(s1), "Operador A adquiriu a sessao (1o da fila)");
            Assert(sm.IsSessionActive && sm.ActiveClientName == "Operador A", "Sessao marcada como ativa por Operador A");

            string s1Renew;
            ok = sm.TryAcquireQueuedSession("token-client-A", "Operador A", "HOST-A", "10.0.0.1", s1, out s1Renew, out ro1, out q1, out err);
            Assert(ok && !ro1 && s1Renew == s1, "Operador A reconectou com o mesmo token e renovou a sessao");

            ok = sm.TryAcquireQueuedSession("token-client-B", "Observador B", "HOST-B", "10.0.0.2", null, out s2, out ro2, out q2, out err);
            Assert(ok && ro2 && q2 == 2 && !string.IsNullOrEmpty(s2), "Observador B entrou como 2o da fila (somente leitura)");

            ok = sm.TryAcquireQueuedSession("token-client-C", "Observador C", "HOST-C", "10.0.0.3", null, out s3, out ro3, out q3, out err);
            Assert(ok && ro3 && q3 == 3 && !string.IsNullOrEmpty(s3), "Observador C entrou como 3o da fila (somente leitura)");

            ok = sm.TryAcquireQueuedSession("token-client-D", "Bloqueado D", "HOST-D", "10.0.0.4", null, out s4, out ro4, out q4, out err);
            Assert(!ok && s4 == null, "4a conexao bloqueada pelo limite de 3 conexoes simultaneas");

            Assert(sm.ValidateSession(s1, out err), "ValidateSession aceitou o sessionId do Operador A");
            Assert(sm.ValidateSession(s1, "token-client-A", out err), "ValidateSession aceitou par valido (s1 + token-client-A)");
            Assert(!sm.ValidateSession(s1, "token-client-B", out err), "ValidateSession rejeitou s1 quando chamado com token errado (token-client-B)");
            Assert(!sm.ValidateSession(s2, out err), "ValidateSession rejeitou comando de Observador B");
            Assert(!sm.ValidateSession("sessao-fake", out err), "ValidateSession rejeitou sessionId invalido");
            Assert(sm.HeartbeatIfOwner(s1), "HeartbeatIfOwner confirmou propriedade do Operador A");
            Assert(sm.HeartbeatIfOwner(s1, null, null, null, "token-client-A"), "HeartbeatIfOwner confirmou propriedade com token correspondente");
            Assert(!sm.HeartbeatIfOwner(s1, null, null, null, "token-client-B"), "HeartbeatIfOwner rejeitou s1 com token errado");

            int hbQueuePos, hbRemSec, hbConnCount;
            string hbPromoted;
            bool hbWrongTok = sm.HeartbeatConnection(s1, "token-client-B", null, null, null, out hbQueuePos, out hbRemSec, out hbConnCount, out hbPromoted);
            Assert(!hbWrongTok && hbQueuePos == 0 && hbPromoted == null,
                "HeartbeatConnection rejeitou heartbeat de s1 com token errado");

            Assert(!sm.ReleaseSession(s1, "token-client-B") && sm.IsSessionActive && sm.ActiveClientName == "Operador A",
                "ReleaseSession rejeitou liberacao de s1 com token errado");

            string hijackSid, hijackErr;
            bool hijackRo;
            int hijackPos;
            bool hijackOk = sm.TryAcquireQueuedSession("token-client-B", "Observador B", "HOST-B", "10.0.0.2", s1, out hijackSid, out hijackRo, out hijackPos, out hijackErr);
            Assert(hijackOk && hijackRo && hijackSid != s1 && hijackSid == s2 && sm.ActiveClientName == "Operador A",
                "TryAcquireQueuedSession com token B e existingSessionId de A nao sequestrou a sessao de A");

            Assert(!sm.HeartbeatIfOwner(s2), "HeartbeatIfOwner retornou false para Observador B");

            sm.ForceUnlock();
            Assert(sm.IsSessionActive && sm.ActiveClientName == "Observador B", "ForceUnlock promoveu Observador B para Operador automaticamente");
            Assert(sm.ValidateSession(s2, "token-client-B", out err), "Observador B promovido passou a ter permissao de controle com seu token");

            Assert(sm.ReleaseSession(s2, "token-client-B"), "ReleaseSession de B com token correto foi aceita");
            Assert(sm.IsSessionActive && sm.ActiveClientName == "Observador C", "ReleaseSession de B promoveu Observador C para Operador");

            Assert(sm.ReleaseSession(s3, "token-client-C"), "ReleaseSession de C com token correto foi aceita");
            Assert(!sm.IsSessionActive, "ReleaseSession de C deixou o totem livre novamente");

            // Teste da janela de prioridade de 1 minuto apos expiracao de sessao
            var smGrace = new SessionManager(TimeSpan.FromMilliseconds(120), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(350));
            string g1, g2, gErr;
            bool gRo1, gRo2;
            int gQ1, gQ2;
            smGrace.TryAcquireQueuedSession("tok-1", "Op 1", "H1", "10.0.1.1", null, out g1, out gRo1, out gQ1, out gErr);
            smGrace.TryAcquireQueuedSession("tok-2", "Obs 2", "H2", "10.0.1.2", null, out g2, out gRo2, out gQ2, out gErr);
            System.Threading.Thread.Sleep(160);

            Assert(!smGrace.IsSessionActive && smGrace.PriorityGraceRemainingSeconds > 0,
                "Apos expirar sessao, entra em janela de prioridade (Observador 2 ainda nao assume)");
            Assert(!smGrace.HeartbeatIfOwner(g2), "Observador 2 continua em leitura durante janela de prioridade");

            // Operador 1 reconecta dentro da janela de prioridade e retoma o controle
            string g1Re;
            ok = smGrace.TryAcquireQueuedSession("tok-1", "Op 1", "H1", "10.0.1.1", null, out g1Re, out gRo1, out gQ1, out gErr);
            Assert(ok && !gRo1 && gQ1 == 1 && smGrace.ActiveClientName == "Op 1",
                "Operador 1 recuperou o controle com prioridade dentro da janela");

            // Deixa expirar novamente e aguarda a janela de prioridade vencer -> Observador 2 assume
            System.Threading.Thread.Sleep(160);
            Assert(smGrace.PriorityGraceRemainingSeconds > 0, "Janela de prioridade ativa apos 2a expiracao");
            System.Threading.Thread.Sleep(400);
            Assert(smGrace.IsSessionActive && smGrace.ActiveClientName == "Obs 2" && smGrace.HeartbeatIfOwner(g2),
                "Apos vencer a janela de prioridade, Observador 2 assumiu o controle automaticamente");
        }

        static void TestHttpApiAndEndpoints() {
            Console.WriteLine("\n[3] Testando Servidor HTTP e Rotas da API...");

            string testRoot = Path.Combine(Path.GetTempPath(), "VideoKioskSyncTest_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string testDir = Path.Combine(testRoot, "media");
            string subFolder = Path.Combine(testDir, "subpasta");
            Directory.CreateDirectory(subFolder);

            string sampleVideo = Path.Combine(testDir, "video_promo.mp4");
            File.WriteAllText(sampleVideo, "fake-video-bytes");
            string sampleImage = Path.Combine(testDir, "banner.png");
            File.WriteAllText(sampleImage, "fake-image-bytes");
            string nonMediaFile = Path.Combine(testDir, "segredo.txt");
            File.WriteAllText(nonMediaFile, "conteudo-nao-midia");
            string outsideVideo = Path.Combine(testRoot, "outside_secret.mp4");
            File.WriteAllText(outsideVideo, "video-fora-da-pasta");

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
            var tlsCert = TlsCertificateManager.LoadOrCreate(config.TotemId);
            config.RuntimeCertFingerprint = TlsCertificateManager.GetSha256Fingerprint(tlsCert);
            var server = new HttpServer(testPort, router, tlsCert);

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
                Assert(!string.IsNullOrEmpty(clientConfig.CertFingerprint) &&
                       string.Equals(clientConfig.CertFingerprint, config.RuntimeCertFingerprint, StringComparison.OrdinalIgnoreCase),
                    "Pareamento fixou CertFingerprint SHA-256 do servidor (TOFU)");

                var badPinConfig = new ClientConfig {
                    LastKnownIp = "localhost",
                    HttpPort = testPort,
                    AuthToken = clientConfig.AuthToken,
                    CertFingerprint = new string('0', 64),
                    ClientName = "Cliente Pin Invalido"
                };
                var badPinApi = new SyncApiClient(badPinConfig);
                StatusResponse badPinStatus;
                string badPinErr;
                Assert(!badPinApi.GetStatus(out badPinStatus, out badPinErr) && badPinApi.LastErrorWasCertMismatch,
                    "Certificate Pinning rejeitou conexao TLS quando CertFingerprint divergiu e marcou LastErrorWasCertMismatch=true");

                InfoResponse badPinInfo;
                Assert(!badPinApi.TestConnection(out badPinInfo, out badPinErr) && badPinApi.LastErrorWasCertMismatch,
                    "TestConnection tambem marcou LastErrorWasCertMismatch=true em divergencia de TLS");

                badPinConfig.CertFingerprint = config.RuntimeCertFingerprint;
                Assert(badPinApi.TestConnection(out badPinInfo, out badPinErr) && !badPinApi.LastErrorWasCertMismatch,
                    "LastErrorWasCertMismatch foi resetado para false apos requisicao TLS bem-sucedida");

                ok = api.AcquireSession(out err);
                Assert(ok && !string.IsNullOrEmpty(api.SessionId), "Adquiriu sessao de controle exclusiva");

                StatusResponse status;
                ok = api.GetStatus(out status, out err);
                Assert(ok && status != null && status.DurationSeconds == 120.0, "GET /api/status retornou telemetria em tempo real");
                Assert(status != null && status.IsSessionOwner, "GET /api/status confirmou IsSessionOwner=true para o operador ativo");

                FolderResponse folder;
                ok = api.GetFolder(out folder, out err);
                Assert(ok && folder != null && folder.Files.Count == 2, "GET /api/media listou os 2 arquivos da pasta");

                string envFolder = "%TEMP%\\" + Path.GetFileName(testRoot) + "\\media";
                ok = api.SetFolder(envFolder, out err);
                Assert(!ok, "POST /api/folder rejeitou caminho com variavel de ambiente (%TEMP%)");

                ok = api.SetFolder(subFolder, out err);
                Assert(ok, "POST /api/folder aceitou subpasta valida dentro do diretorio de teste");
                ok = api.SetFolder(testDir, out err);
                Assert(ok, "POST /api/folder retornou para a pasta principal de midias");

                RemoteBrowseResponse browseResp;
                ok = api.BrowseRemoteFolder(testRoot, out browseResp, out err);
                Assert(ok && browseResp != null && browseResp.Success && string.Equals(browseResp.CurrentPath, testRoot, StringComparison.OrdinalIgnoreCase) && browseResp.Drives.Count > 0 && browseResp.FolderHistory.Count > 0,
                    "GET /api/folder/browse navegou para pasta solicitada (" + (browseResp != null ? browseResp.CurrentPath : "") + ") e retornou FolderHistory");

                ok = api.SelectMedia("video_promo.mp4", out err);
                Assert(ok, "POST /api/control/select selecionou video_promo.mp4");

                ok = api.SendControl("pause", out err);
                Assert(ok, "POST /api/control/pause executado" + (ok ? "" : " (Erro: " + err + ")"));
                ok = api.SendControl("play", out err);
                Assert(ok, "POST /api/control/play executado" + (ok ? "" : " (Erro: " + err + ")"));
                ok = api.SetMute(true, out err);
                Assert(ok, "POST /api/control/mute executado" + (ok ? "" : " (Erro: " + err + ")"));

                string localUploadFile = Path.Combine(testRoot, "novo_video_teste.mp4");
                File.WriteAllText(localUploadFile, "conteudo-do-video-novo-para-totem");
                ok = api.UploadMedia(localUploadFile, false, true, out err);
                Assert(ok, "POST /api/media/upload enviou midia remotamente com sucesso");

                string uploadedInTotem = Path.Combine(testDir, "novo_video_teste.mp4");
                Assert(File.Exists(uploadedInTotem), "Arquivo recebido e salvo na pasta do Totem");
                try { File.Delete(localUploadFile); } catch { }

                ok = api.DeleteMedia("novo_video_teste.mp4", out err);
                Assert(ok && !File.Exists(uploadedInTotem), "DELETE /api/media apagou o arquivo no Totem com sucesso");

                // [3b] Testes de Seguranca P0 do ApiRouter
                Console.WriteLine("\n[3b] Testando Seguranca P0 do ApiRouter (CORS, QueryAuth, Midias, Traversal, Pastas, ForceUnlock, Truncated Upload)...");
                int rawCode;
                WebHeaderCollection rawHeaders;
                string rawBody;

                // Sem wildcard CORS '*'
                SendRawHttp(testPort, "GET", "/api/info", null, null, null, out rawCode, out rawHeaders, out rawBody);
                string acaoGet = rawHeaders != null ? rawHeaders["Access-Control-Allow-Origin"] : null;
                Assert(rawCode == 200 && !string.Equals(acaoGet, "*", StringComparison.Ordinal),
                    "GET /api/info nao envia Access-Control-Allow-Origin: *");

                SendRawHttp(testPort, "OPTIONS", "/api/info", null, null, null, out rawCode, out rawHeaders, out rawBody);
                string acaoOpt = rawHeaders != null ? rawHeaders["Access-Control-Allow-Origin"] : null;
                Assert(!string.Equals(acaoOpt, "*", StringComparison.Ordinal),
                    "OPTIONS /api/info nao envia Access-Control-Allow-Origin: *");

                // Sem autenticacao por token na query string
                SendRawHttp(testPort, "GET", "/api/status?token=" + Uri.EscapeDataString(clientConfig.AuthToken), null, null, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode == 401, "GET /api/status?token=... rejeitado com 401 (recebido: " + rawCode + ")");

                // Rejeitar upload, download e delete de arquivos nao-midia
                string localNonMediaUpload = Path.Combine(testRoot, "payload.exe");
                File.WriteAllText(localNonMediaUpload, "MZ-not-media");
                ok = api.UploadMedia(localNonMediaUpload, false, true, out err);
                Assert(!ok && !File.Exists(Path.Combine(testDir, "payload.exe")),
                    "POST /api/media/upload rejeitou extensao nao-midia (.exe)");

                SendRawHttp(testPort, "GET", "/api/media/file?name=segredo.txt", clientConfig.AuthToken, api.SessionId, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode >= 400 && rawCode < 500, "GET /api/media/file rejeitou download de arquivo nao-midia (HTTP " + rawCode + ")");

                ok = api.DeleteMedia("segredo.txt", out err);
                Assert(!ok && File.Exists(nonMediaFile), "DELETE /api/media rejeitou exclusao de arquivo nao-midia (.txt)");

                // Rejeitar path traversal e nao-midia em /api/control/select
                ok = api.SelectMedia("..\\outside_secret.mp4", out err);
                Assert(!ok, "POST /api/control/select rejeitou path traversal (..\\outside_secret.mp4)");
                ok = api.SelectMedia("../outside_secret.mp4", out err);
                Assert(!ok, "POST /api/control/select rejeitou path traversal (../outside_secret.mp4)");
                ok = api.SelectMedia("segredo.txt", out err);
                Assert(!ok, "POST /api/control/select rejeitou arquivo nao-midia (segredo.txt)");

                // Rejeitar pastas sensiveis e UNC em /api/folder e /api/folder/browse
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string cfgDir = SyncConfig.GetConfigDirectory();
                Assert(!api.SetFolder(@"\\localhost\c$", out err), "POST /api/folder rejeitou caminho UNC");
                Assert(!api.SetFolder(winDir, out err), "POST /api/folder rejeitou pasta do sistema (Windows)");
                Assert(!api.SetFolder(cfgDir, out err), "POST /api/folder rejeitou pasta de configuracao do VideoKioskSync");

                SendRawHttp(testPort, "GET", "/api/folder/browse?path=" + Uri.EscapeDataString(@"\\localhost\c$"), clientConfig.AuthToken, api.SessionId, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode >= 400 && rawCode < 500, "GET /api/folder/browse rejeitou caminho UNC (HTTP " + rawCode + ")");
                SendRawHttp(testPort, "GET", "/api/folder/browse?path=" + Uri.EscapeDataString(winDir), clientConfig.AuthToken, api.SessionId, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode >= 400 && rawCode < 500, "GET /api/folder/browse rejeitou pasta Windows (HTTP " + rawCode + ")");
                SendRawHttp(testPort, "GET", "/api/folder/browse?path=" + Uri.EscapeDataString(cfgDir), clientConfig.AuthToken, api.SessionId, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode >= 400 && rawCode < 500, "GET /api/folder/browse rejeitou pasta de configuracao (HTTP " + rawCode + ")");
                SendRawHttp(testPort, "GET", "/api/folder/browse?path=" + Uri.EscapeDataString(testRoot), clientConfig.AuthToken, null, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode == 423, "GET /api/folder/browse sem X-Session-Id rejeitado com 423 (HTTP " + rawCode + ")");

                // Upload truncado NAO deve sobrescrever midia valida existente
                string originalVideoContent = File.ReadAllText(sampleVideo);
                SendTruncatedUploadOverTcp(testPort, "video_promo.mp4", clientConfig.AuthToken, api.SessionId, 4096, Encoding.ASCII.GetBytes("TRUNCATED"));
                Thread.Sleep(250);
                string afterTruncatedContent = File.ReadAllText(sampleVideo);
                string[] leftoverTemps = Directory.GetFiles(testDir, "*.vks_tmp_*");
                Assert(afterTruncatedContent == originalVideoContent && leftoverTemps.Length == 0,
                    "Upload truncado nao sobrescreveu video_promo.mp4 valido nem deixou arquivos .vks_tmp_*");

                // Token de senha fixa NAO pode executar force-unlock (403)
                string fixedPwdErr;
                Assert(pairingService.SetFixedPassword(config, "69417382", clientConfig.AuthToken, out fixedPwdErr),
                    "Senha fixa definida para testar restricao de force-unlock");
                string fixedOnlyToken;
                Assert(pairingService.ValidateFixedPasswordAndPair(config, "69417382", "Cliente Senha Fixa", out fixedOnlyToken, out fixedPwdErr),
                    "Cliente autenticado via senha fixa criado para teste de privilegio");
                SendRawHttp(testPort, "POST", "/api/session/force-unlock", fixedOnlyToken, null, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode == 403 && sessionManager.IsSessionActive && sessionManager.ActiveClientName == "Operador Teste",
                    "POST /api/session/force-unlock rejeitado com 403 para token de senha fixa (HTTP " + rawCode + ")");

                // /api/info nao vaza dados do cliente ativo e prova identidade via ProofKey/HMAC
                InfoResponse unauthInfo;
                Assert(api.TestConnection(out unauthInfo, out err) && unauthInfo != null &&
                       string.IsNullOrEmpty(unauthInfo.ActiveClientName) &&
                       string.IsNullOrEmpty(unauthInfo.ActiveClientHostname) &&
                       string.IsNullOrEmpty(unauthInfo.ActiveClientIp),
                    "GET /api/info nao vaza ActiveClientName/Hostname/Ip sem autenticacao");

                InfoResponse verifiedInfo;
                Assert(!string.IsNullOrEmpty(clientConfig.ServerProofKey) &&
                       api.VerifyTotemIdentity(config.TotemId, clientConfig.ServerProofKey, out verifiedInfo, out err),
                    "VerifyTotemIdentity validou prova HMAC do Player autentico");
                Assert(!api.VerifyTotemIdentity(config.TotemId, "chave_falsa_spoofing", out verifiedInfo, out err),
                    "VerifyTotemIdentity bloqueou resposta com ProofKey divergente (anti-spoofing UDP)");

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

                string profileFolder = Path.Combine(StartupEngine.GetUserProfileFolder(), "Videos");
                Assert(StartupEngine.MaskUserProfile(profileFolder).StartsWith("%USERPROFILE%"),
                    "StartupEngine.MaskUserProfile mascara o caminho do usuario");

                string deployFolder = StartupEngine.GetDeploymentFolder();
                string deployCfgDir = SyncConfig.GetConfigDirectory();
                Assert(!string.IsNullOrEmpty(deployFolder) && !string.IsNullOrEmpty(deployCfgDir) &&
                    deployFolder.StartsWith(deployCfgDir, StringComparison.OrdinalIgnoreCase) &&
                    deployFolder.EndsWith(Path.DirectorySeparatorChar + "app", StringComparison.OrdinalIgnoreCase),
                    "StartupEngine.GetDeploymentFolder aponta para diretorio per-user ...\\app");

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

                // Token B tentando usar sessionId de A via HTTP (vinculo token <-> sessionId)
                SendRawHttp(testPort, "POST", "/api/control/pause", tokenB, api.SessionId, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode == 423, "Token B usando X-Session-Id do Operador A foi bloqueado em /api/control/pause (HTTP " + rawCode + ")");
                SendRawHttp(testPort, "POST", "/api/session/release", tokenB, api.SessionId, null, out rawCode, out rawHeaders, out rawBody);
                Assert(sessionManager.IsSessionActive && sessionManager.ActiveClientName == "Operador Teste",
                    "Token B usando X-Session-Id do Operador A NAO conseguiu liberar a sessao do Operador A");

                string lostMessage = null;
                api.SessionLost += msg => { lostMessage = msg; };
                ok = api.ForceUnlock(out err);
                Assert(ok, "POST /api/session/force-unlock executado com sucesso" + (ok ? "" : " (Erro: " + err + ")"));
                bool afterUnlock = api.SendControl("pause", out err);
                Assert(!afterUnlock && !api.HasValidSession && !string.IsNullOrEmpty(lostMessage), "Apos unlock, erro 423 limpou _sessionId e disparou SessionLost");

                StatusResponse promotedStatus;
                ok = apiB.GetStatus(out promotedStatus, out err);
                Assert(ok && promotedStatus != null && promotedStatus.IsSessionOwner, "Apos unlock do operador, Observador B foi promovido a Operador");

                api.ReleaseSession();
                apiB.ReleaseSession();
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
                Assert(favCfg.ClientName == "Usuario", "Nome padrao do Client e Usuario");
                var defaultPlayerCfg = new SyncConfig();
                Assert(defaultPlayerCfg.TotemName == "KIOSK TELA1", "Nome padrao do Player e KIOSK TELA1");
                favCfg.UpsertSavedTotem("id-1", "Tela A", "192.168.1.10", 8899, "t1");
                favCfg.UpsertSavedTotem("id-2", "Tela B", "192.168.1.11", 8899, "t2");
                favCfg.ToggleFavorite("id-1", "192.168.1.10");
                Assert(favCfg.SavedTotems.Count == 2 && favCfg.SavedTotems[0].TotemId == "id-1" && favCfg.SavedTotems[0].IsFavorite,
                    "Favoritar conexao move o totem favorito para o topo");

                string realAppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKioskSync");
                Assert(string.Equals(SyncConfig.GetConfigDirectory(), _isolatedConfigDir, StringComparison.OrdinalIgnoreCase) &&
                       !string.Equals(SyncConfig.GetConfigDirectory(), realAppDataDir, StringComparison.OrdinalIgnoreCase),
                    "SyncConfig isolado em diretorio temporario de teste (sem mutar AppData real)");
                Assert(string.Equals(ClientConfig.GetConfigDirectory(), _isolatedConfigDir, StringComparison.OrdinalIgnoreCase) &&
                       !string.Equals(ClientConfig.GetConfigDirectory(), realAppDataDir, StringComparison.OrdinalIgnoreCase),
                    "ClientConfig isolado em diretorio temporario de teste (sem mutar AppData real)");
            } finally {
                server.Stop();
                try { Directory.Delete(testRoot, true); } catch { }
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

                // 6B. Volta para AVI horizontal e testa chamadas concorrentes de threads HTTP (R2)
                kiosk.PlayVideo(horizAvi);
                PumpDispatcher(1200, () => kiosk.IsPlaying);

                int r2Port = FindFreePort(18930);
                config.RuntimeHttpPort = r2Port;
                var controller = new RemoteBackedPlayerController(() => kiosk, playlist, config);
                var router = new ApiRouter(config, pairingService, sessionManager, controller);
                var tlsCert = TlsCertificateManager.LoadOrCreate(config.TotemId);
                config.RuntimeCertFingerprint = TlsCertificateManager.GetSha256Fingerprint(tlsCert);
                var server = new HttpServer(r2Port, router, tlsCert);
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
                    CertFingerprint = config.RuntimeCertFingerprint,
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
                var server2 = new HttpServer(fallbackPort, router, tlsCert);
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

        static void SendRawHttp(
            int port,
            string method,
            string pathAndQuery,
            string bearerToken,
            string sessionId,
            string jsonBody,
            out int statusCode,
            out WebHeaderCollection headers,
            out string body)
        {
            statusCode = 0;
            headers = null;
            body = string.Empty;
            var req = (HttpWebRequest)WebRequest.Create(string.Format("https://127.0.0.1:{0}{1}", port, pathAndQuery));
            req.ServerCertificateValidationCallback = (s, cert, chain, errs) => true;
            req.Method = method;
            req.Proxy = null;
            req.KeepAlive = false;
            req.Timeout = 4000;
            req.ReadWriteTimeout = 4000;
            if (!string.IsNullOrEmpty(bearerToken)) {
                req.Headers.Add("Authorization", "Bearer " + bearerToken);
            }
            if (!string.IsNullOrEmpty(sessionId)) {
                req.Headers.Add("X-Session-Id", sessionId);
            }
            if (!string.IsNullOrEmpty(jsonBody)) {
                byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                req.ContentType = "application/json; charset=utf-8";
                req.ContentLength = bytes.Length;
                using (var rs = req.GetRequestStream()) {
                    rs.Write(bytes, 0, bytes.Length);
                }
            } else if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase)) {
                req.ContentLength = 0;
            }

            try {
                using (var resp = (HttpWebResponse)req.GetResponse()) {
                    statusCode = (int)resp.StatusCode;
                    headers = resp.Headers;
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                        body = sr.ReadToEnd();
                    }
                }
            } catch (WebException wex) {
                var errResp = wex.Response as HttpWebResponse;
                if (errResp != null) {
                    using (errResp) {
                        statusCode = (int)errResp.StatusCode;
                        headers = errResp.Headers;
                        try {
                            using (var stream = errResp.GetResponseStream()) {
                                if (stream != null) {
                                    using (var sr = new StreamReader(stream, Encoding.UTF8)) {
                                        body = sr.ReadToEnd();
                                    }
                                }
                            }
                        } catch { }
                    }
                }
            }
        }

        static void SendTruncatedUploadOverTcp(int port, string fileName, string bearerToken, string sessionId, int declaredContentLength, byte[] partialBytes) {
            try {
                using (var client = new TcpClient()) {
                    client.Connect("127.0.0.1", port);
                    using (var ns = client.GetStream())
                    using (var ssl = new SslStream(ns, false, (s, cert, chain, errs) => true)) {
                        ssl.AuthenticateAsClient("localhost", null, SslProtocols.Tls12, false);
                        string reqHead =
                            "POST /api/media/upload?filename=" + Uri.EscapeDataString(fileName) + "&overwrite=true&playImmediately=false HTTP/1.1\r\n" +
                            "Host: 127.0.0.1:" + port + "\r\n" +
                            "Authorization: Bearer " + bearerToken + "\r\n" +
                            "X-Session-Id: " + sessionId + "\r\n" +
                            "Content-Length: " + declaredContentLength + "\r\n" +
                            "Connection: close\r\n\r\n";
                        byte[] headBytes = Encoding.ASCII.GetBytes(reqHead);
                        ssl.Write(headBytes, 0, headBytes.Length);
                        if (partialBytes != null && partialBytes.Length > 0) {
                            ssl.Write(partialBytes, 0, partialBytes.Length);
                        }
                        ssl.Flush();
                    }
                }
            } catch { }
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

        static void TestClientConfigPairingFilters() {
            Console.WriteLine("\n[5b] Testando ClientConfig (IsTotemPaired, FilterUnpairedTotems e exclusao)...");
            var cfg = new ClientConfig();
            cfg.UpsertSavedTotem("totem-1", "PC 1", "192.168.1.10", 8899, "tok-1");
            cfg.UpsertSavedTotem("totem-2", "PC 2", "192.168.1.11", 8899, "tok-2");

            var discovered = new List<DiscoveredTotem> {
                new DiscoveredTotem { TotemId = "totem-1", TotemName = "PC 1", IpAddress = "192.168.1.99", HttpPort = 8899 },
                new DiscoveredTotem { TotemId = "totem-3", TotemName = "PC Local", IpAddress = "192.168.1.10", HttpPort = 8899 }
            };

            var unpaired = cfg.FilterUnpairedTotems(discovered);
            Assert(unpaired.Count == 1 && unpaired[0].TotemId == "totem-3",
                "Player pareado (mesmo com IP alterado) foi ocultado da busca e novo player com mesmo IP nao foi confundido");

            cfg.RemoveSavedTotem("totem-1", "192.168.1.10");
            var unpairedAfterRemove = cfg.FilterUnpairedTotems(discovered);
            Assert(unpairedAfterRemove.Count == 2,
                "Apos excluir player pareado, ele voltou a ser listado na busca como nao pareado");
        }

        static void TestClientConfigDpapiProtection() {
            Console.WriteLine("\n[5c] Testando ClientConfig (Protecao DPAPI de tokens em disco e round-trip)...");
            const string secretTokenA = "vks-secret-token-alpha-9f8e7d6c5b4a";
            const string secretTokenB = "vks-secret-token-beta-1a2b3c4d5e6f";

            var cfg = new ClientConfig { ClientName = "Operador DPAPI" };
            cfg.UpsertSavedTotem("totem-dpapi-1", "Totem DPAPI 1", "192.168.10.21", 48899, secretTokenA);
            cfg.UpsertSavedTotem("totem-dpapi-2", "Totem DPAPI 2", "192.168.10.22", 48899, secretTokenB);

            string cfgPath = ClientConfig.GetConfigPath();
            Assert(File.Exists(cfgPath), "client_settings.json salvo no diretorio isolado de teste");

            string rawJson = File.Exists(cfgPath) ? File.ReadAllText(cfgPath) : string.Empty;
            Assert(!rawJson.Contains(secretTokenA) && !rawJson.Contains(secretTokenB) && rawJson.Contains("dpapi:"),
                "Tokens protegidos com DPAPI em client_settings.json (nenhum token em texto puro no disco)");

            var reloaded = ClientConfig.Load();
            Assert(reloaded != null && reloaded.AuthToken == secretTokenB,
                "ClientConfig.Load() restaurou AuthToken principal em texto claro via DPAPI");

            var savedA = reloaded != null ? reloaded.FindSavedTotem("totem-dpapi-1") : null;
            var savedB = reloaded != null ? reloaded.FindSavedTotem("totem-dpapi-2") : null;
            Assert(savedA != null && savedA.AuthToken == secretTokenA && savedB != null && savedB.AuthToken == secretTokenB,
                "ClientConfig.Load() restaurou todos os tokens de SavedTotems com integridade");
        }

        static void TestPairingServiceListAndRevokeById() {
            Console.WriteLine("\n[1b] Testando PairingService (ListPairedClients e RevokeClientById)...");

            var service = new PairingService();
            service.RevokeAllTokens();

            string tokA, tokB, err;
            Assert(service.ValidatePinAndPair(service.CurrentPin, "Dispositivo Alfa", "10.10.0.1", out tokA, out err) && !string.IsNullOrEmpty(tokA),
                "Dispositivo Alfa pareado via PIN");
            Assert(service.ValidatePinAndPair(service.CurrentPin, "Dispositivo Beta", "10.10.0.2", out tokB, out err) && !string.IsNullOrEmpty(tokB),
                "Dispositivo Beta pareado via PIN");

            service.TouchClientActivity(tokA, "10.10.0.1");
            service.TouchClientActivity(tokB, "10.10.0.2");

            var list = service.ListPairedClients(tokA);
            Assert(list != null && list.Count == 2, "ListPairedClients retornou exatamente 2 clientes confiados");

            TrustedClientSummary alfa = null;
            TrustedClientSummary beta = null;
            for (int i = 0; i < list.Count; i++) {
                if (list[i].ClientName == "Dispositivo Alfa") alfa = list[i];
                if (list[i].ClientName == "Dispositivo Beta") beta = list[i];
            }

            Assert(alfa != null && !string.IsNullOrEmpty(alfa.ClientId) && alfa.IsCurrent && alfa.PairedViaPin,
                "ListPairedClients marcou Dispositivo Alfa como IsCurrent=true com ClientId preenchido");
            Assert(beta != null && !string.IsNullOrEmpty(beta.ClientId) && !beta.IsCurrent && beta.PairedViaPin,
                "ListPairedClients marcou Dispositivo Beta como IsCurrent=false com ClientId preenchido");

            string revokedHash = null, revokedName = null;
            bool revoked = beta != null && service.RevokeClientById(beta.ClientId, out revokedHash, out revokedName);
            Assert(revoked && revokedName == "Dispositivo Beta" && !string.IsNullOrEmpty(revokedHash),
                "RevokeClientById revogou Dispositivo Beta e retornou hash e nome corretos");

            string ignoredName;
            Assert(!service.IsTokenValid(tokB, out ignoredName), "Token do Dispositivo Beta foi invalidado apos RevokeClientById");
            Assert(service.IsTokenValid(tokA, out ignoredName) && ignoredName == "Dispositivo Alfa",
                "Token do Dispositivo Alfa permaneceu valido apos revogar Beta");

            var listAfter = service.ListPairedClients(tokA);
            Assert(listAfter.Count == 1 && listAfter[0].ClientName == "Dispositivo Alfa",
                "ListPairedClients passou a listar apenas 1 cliente apos revogacao");

            string missingHash, missingName;
            Assert(!service.RevokeClientById("id-inexistente-999", out missingHash, out missingName),
                "RevokeClientById retornou false para ClientId inexistente");
        }

        static void TestAuditLogger() {
            Console.WriteLine("\n[2b] Testando AuditLogger (Logs Diarios CSV BOM + JSONL, Campos Corporativos e Retencao 15 Dias)...");

            string logsDir = AuditLogger.GetLogsDirectory();
            CleanupAuditFiles(logsDir);

            try {
                AuditLogger.Log("TEST_EVENT_1", "Operador 1", "10.0.0.10", "Primeiro evento");
                AuditLogger.Log("TEST_EVENT_2", "Operador 2", "10.0.0.11", "Segundo evento");
                AuditLogger.Log(new AuditLogEntry {
                    EventType = "ENVIO_MIDIA",
                    Result = "OK",
                    Actor = "WJR",
                    WindowsUser = "william.jr",
                    Hostname = "NB-CORP-01",
                    Ip = "10.0.0.12",
                    ClientVersion = "1.0.6.101226",
                    AuthMethod = "PIN",
                    Target = "promo_natal.mp4",
                    SizeBytes = 1048576,
                    Detail = "Tamanho=1.0 MB, sobrescrever=sim, tocar_agora=nao"
                });

                var recentAll = AuditLogger.ReadRecent(10);
                Assert(recentAll != null && recentAll.Count == 3, "AuditLogger.ReadRecent retornou 3 registros gravados");
                Assert(recentAll.Count >= 3 &&
                       recentAll[0].EventType == "ENVIO_MIDIA" &&
                       recentAll[0].Result == "OK" &&
                       recentAll[0].Actor == "WJR" &&
                       recentAll[0].WindowsUser == "william.jr" &&
                       recentAll[0].Hostname == "NB-CORP-01" &&
                       recentAll[0].Ip == "10.0.0.12" &&
                       recentAll[0].ClientVersion == "1.0.6.101226" &&
                       recentAll[0].AuthMethod == "PIN" &&
                       recentAll[0].Target == "promo_natal.mp4" &&
                       recentAll[0].SizeBytes == 1048576 &&
                       !string.IsNullOrEmpty(recentAll[0].TimestampLocal) &&
                       !string.IsNullOrEmpty(recentAll[0].TimestampUtc),
                    "AuditLogger.ReadRecent retornou eventos em ordem mais-recente-primeiro com todos os campos corporativos");

                var recentLimited = AuditLogger.ReadRecent(2);
                Assert(recentLimited.Count == 2 &&
                       recentLimited[0].EventType == "ENVIO_MIDIA" &&
                       recentLimited[1].EventType == "TEST_EVENT_2",
                    "AuditLogger.ReadRecent respeitou parametro limit=2");

                string csvPath = AuditLogger.GetDailyCsvPath(DateTime.Now);
                Assert(File.Exists(csvPath), "Arquivo CSV diario criado em logs\\: " + Path.GetFileName(csvPath));
                byte[] csvBytes = File.ReadAllBytes(csvPath);
                Assert(csvBytes.Length >= 3 && csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF,
                    "CSV diario possui UTF-8 BOM para acentuacao correta no Excel");
                string csvText = Encoding.UTF8.GetString(csvBytes);
                Assert(csvText.IndexOf("DataHoraLocal;Evento;Resultado;Operador;UsuarioWindows;Hostname;IP;VersaoRemote;MetodoAuth;ArquivoOuAlvo;TamanhoBytes;Detalhes", StringComparison.Ordinal) >= 0 &&
                       csvText.IndexOf(";ENVIO_MIDIA;OK;WJR;william.jr;NB-CORP-01;10.0.0.12;1.0.6.101226;PIN;promo_natal.mp4;1048576;", StringComparison.Ordinal) >= 0,
                    "CSV diario contem cabecalho e linha formatada com separador ';'");

                // Testa retencao de 15 dias
                DateTime refDate = DateTime.Now.Date;
                string expiredCsv = AuditLogger.GetDailyCsvPath(refDate.AddDays(-16));
                string expiredJsonl = AuditLogger.GetDailyJsonlPath(refDate.AddDays(-16));
                string boundaryCsv = AuditLogger.GetDailyCsvPath(refDate.AddDays(-15));
                File.WriteAllText(expiredCsv, "old", Encoding.UTF8);
                File.WriteAllText(expiredJsonl, "{}", Encoding.UTF8);
                File.WriteAllText(boundaryCsv, "keep", Encoding.UTF8);

                int removed = AuditLogger.CleanupOldLogs(15, refDate);
                Assert(removed >= 2 && !File.Exists(expiredCsv) && !File.Exists(expiredJsonl),
                    "Retencao de 15 dias removeu arquivos diarios anteriores a 15 dias");
                Assert(File.Exists(boundaryCsv),
                    "Retencao de 15 dias preservou arquivo exatamente no limite de 15 dias");
            } finally {
                CleanupAuditFiles(logsDir);
            }
        }

        static void CleanupAuditFiles(string logsDir) {
            if (string.IsNullOrEmpty(logsDir)) return;
            try {
                if (Directory.Exists(logsDir)) {
                    string[] files = Directory.GetFiles(logsDir, "vks-audit-*.*");
                    for (int i = 0; i < files.Length; i++) {
                        try { File.Delete(files[i]); } catch { }
                    }
                }
            } catch { }
        }

        static void TestDisplayHelper() {
            Console.WriteLine("\n[2c] Testando DisplayHelper (GetDisplays e Fallback sem Corromper Config)...");

            var displays = DisplayHelper.GetDisplays();
            Assert(displays != null && displays.Count >= 1,
                "DisplayHelper.GetDisplays retornou " + (displays != null ? displays.Count : 0) + " monitor(es)");

            if (displays != null && displays.Count > 0) {
                var first = displays[0];
                Assert(first.Index == 0 && first.Width > 0 && first.Height > 0 && !string.IsNullOrEmpty(first.FriendlyName),
                    string.Format("Monitor 0 valido: {0} ({1}x{2})", first.FriendlyName, first.Width, first.Height));
            }

            bool fbAuto;
            int effAuto = DisplayHelper.ResolveEffectiveDisplayIndex(-1, out fbAuto);
            Assert(effAuto >= 0 && !fbAuto,
                "ResolveEffectiveDisplayIndex(-1) resolveu monitor principal (" + effAuto + ") sem fallback");

            bool fbValid;
            int effValid = DisplayHelper.ResolveEffectiveDisplayIndex(0, out fbValid);
            Assert(effValid == 0 && !fbValid,
                "ResolveEffectiveDisplayIndex(0) retornou 0 sem fallback");

            var cfg = new SyncConfig();
            cfg.TargetDisplayIndex = 99;
            bool fbOutOfRange;
            int effOutOfRange = DisplayHelper.ResolveEffectiveDisplayIndex(cfg.TargetDisplayIndex, out fbOutOfRange);
            Assert(fbOutOfRange && effOutOfRange >= 0 && effOutOfRange < Math.Max(1, displays.Count) && cfg.TargetDisplayIndex == 99,
                "ResolveEffectiveDisplayIndex(99) ativou fallback para monitor " + effOutOfRange + " sem corromper SyncConfig.TargetDisplayIndex=" + cfg.TargetDisplayIndex);
        }

        static void TestPlaylistRulesStoreAndManagerFallback() {
            Console.WriteLine("\n[2d] Testando PlaylistRulesStore (Ordem, Toggle, Agendamento, Meia-Noite) e Fallback do PlaylistManager...");

            string tmpRoot = Path.Combine(Path.GetTempPath(), "VideoKioskRules_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string mediaDir = Path.Combine(tmpRoot, "media");
            string rulesPath = Path.Combine(tmpRoot, "playlist_rules_test.json");
            Directory.CreateDirectory(mediaDir);

            string fileA = Path.Combine(mediaDir, "a_intro.mp4");
            string fileB = Path.Combine(mediaDir, "b_promo.mp4");
            string fileC = Path.Combine(mediaDir, "c_banner.png");
            File.WriteAllText(fileA, "video-a");
            File.WriteAllText(fileB, "video-b");
            File.WriteAllText(fileC, "image-c");

            PlaylistRulesStore.RulesFilePathOverride = rulesPath;
            PlaylistRulesStore.ClearCache();

            PlaylistManager pm = null;
            try {
                // 1. Ordem customizada + persistencia
                PlaylistRulesStore.SetOrder(mediaDir, new List<string> { "c_banner.png", "a_intro.mp4" });
                PlaylistRulesStore.ClearCache();
                var ordered = PlaylistRulesStore.ApplyOrder(mediaDir, new List<string> { fileA, fileB, fileC });
                Assert(ordered.Count == 3 &&
                       string.Equals(Path.GetFileName(ordered[0]), "c_banner.png", StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(Path.GetFileName(ordered[1]), "a_intro.mp4", StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(Path.GetFileName(ordered[2]), "b_promo.mp4", StringComparison.OrdinalIgnoreCase),
                    "PlaylistRulesStore.ApplyOrder aplicou ordem customizada [c, a] seguida pelos restantes em ordem alfabetica [b]");

                // 2. Desativar / reativar midia
                PlaylistRulesStore.SetDisabled(mediaDir, "b_promo.mp4", true);
                PlaylistRulesStore.ClearCache();
                Assert(PlaylistRulesStore.IsDisabled(mediaDir, "b_promo.mp4") && !PlaylistRulesStore.IsDisabled(mediaDir, "a_intro.mp4"),
                    "PlaylistRulesStore.SetDisabled persistiu estado desativado apenas para b_promo.mp4");

                // 3. Janela de agendamento normal (data + dia da semana + horario)
                var dayRule = new MediaScheduleRule {
                    Enabled = true,
                    StartDate = "2026-06-01",
                    EndDate = "2026-06-30",
                    StartTime = "08:00",
                    EndTime = "18:00",
                    DaysOfWeek = new List<int> { 1, 2, 3, 4, 5 } // Seg-Sex
                };
                PlaylistRulesStore.SetSchedule(mediaDir, "a_intro.mp4", dayRule);
                PlaylistRulesStore.ClearCache();
                var loadedRule = PlaylistRulesStore.GetSchedule(mediaDir, "a_intro.mp4");
                Assert(loadedRule != null && loadedRule.Enabled && loadedRule.StartTime == "08:00" && loadedRule.EndTime == "18:00" && loadedRule.DaysOfWeek.Count == 5,
                    "PlaylistRulesStore.SetSchedule/GetSchedule persistiu regra completa");

                // 2026-06-10 eh quarta-feira (DayOfWeek == 3)
                Assert(PlaylistRulesStore.IsScheduleActiveAt(loadedRule, new DateTime(2026, 6, 10, 12, 0, 0)),
                    "IsScheduleActiveAt retornou true dentro da janela (Qua 12:00)");
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(loadedRule, new DateTime(2026, 6, 10, 7, 59, 0)),
                    "IsScheduleActiveAt retornou false antes do StartTime (Qua 07:59)");
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(loadedRule, new DateTime(2026, 6, 10, 18, 1, 0)),
                    "IsScheduleActiveAt retornou false apos EndTime (Qua 18:01)");
                // 2026-06-13 eh sabado (DayOfWeek == 6)
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(loadedRule, new DateTime(2026, 6, 13, 12, 0, 0)),
                    "IsScheduleActiveAt retornou false fora do DaysOfWeek (Sab 12:00)");
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(loadedRule, new DateTime(2026, 5, 31, 12, 0, 0)),
                    "IsScheduleActiveAt retornou false antes de StartDate");
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(loadedRule, new DateTime(2026, 7, 1, 12, 0, 0)),
                    "IsScheduleActiveAt retornou false apos EndDate");
                Assert(PlaylistRulesStore.IsScheduleActiveAt(new MediaScheduleRule { Enabled = false, StartTime = "00:00", EndTime = "00:01" }, new DateTime(2026, 6, 10, 15, 0, 0)),
                    "IsScheduleActiveAt retornou true quando Enabled=false");

                // 4. Janela com virada de meia-noite (22:00 - 06:00)
                var nightRule = new MediaScheduleRule {
                    Enabled = true,
                    StartTime = "22:00",
                    EndTime = "06:00"
                };
                Assert(PlaylistRulesStore.IsScheduleActiveAt(nightRule, new DateTime(2026, 6, 10, 22, 0, 0)),
                    "Virada de meia-noite (22:00-06:00): ativo as 22:00");
                Assert(PlaylistRulesStore.IsScheduleActiveAt(nightRule, new DateTime(2026, 6, 10, 23, 30, 0)),
                    "Virada de meia-noite (22:00-06:00): ativo as 23:30");
                Assert(PlaylistRulesStore.IsScheduleActiveAt(nightRule, new DateTime(2026, 6, 11, 2, 15, 0)),
                    "Virada de meia-noite (22:00-06:00): ativo as 02:15");
                Assert(PlaylistRulesStore.IsScheduleActiveAt(nightRule, new DateTime(2026, 6, 11, 6, 0, 0)),
                    "Virada de meia-noite (22:00-06:00): ativo as 06:00");
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(nightRule, new DateTime(2026, 6, 11, 12, 0, 0)),
                    "Virada de meia-noite (22:00-06:00): inativo as 12:00");
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(nightRule, new DateTime(2026, 6, 11, 21, 59, 0)),
                    "Virada de meia-noite (22:00-06:00): inativo as 21:59");
                Assert(!PlaylistRulesStore.IsScheduleActiveAt(nightRule, new DateTime(2026, 6, 11, 6, 1, 0)),
                    "Virada de meia-noite (22:00-06:00): inativo as 06:01");

                // 5. PlaylistManager: fallback repetindo a ultima midia exibida quando todas estao desativadas ou fora de horario
                PlaylistRulesStore.SetDisabled(mediaDir, "b_promo.mp4", false);
                PlaylistRulesStore.SetSchedule(mediaDir, "a_intro.mp4", null);
                pm = new PlaylistManager();
                pm.LoadFolder(mediaDir, fileA);

                Assert(pm.AllFiles.Count == 3 && pm.Files.Count == 3 && !pm.IsUsingScheduleFallback,
                    "PlaylistManager carregou 3 arquivos na ordem customizada sem fallback");
                Assert(string.Equals(pm.Current, fileA, StringComparison.OrdinalIgnoreCase),
                    "PlaylistManager iniciou com ultima midia selecionada (a_intro.mp4)");

                // Desativa TODOS os arquivos -> deve manter repetindo a_intro.mp4 (ultima midia exibida)
                PlaylistRulesStore.SetDisabled(mediaDir, "a_intro.mp4", true);
                PlaylistRulesStore.SetDisabled(mediaDir, "b_promo.mp4", true);
                PlaylistRulesStore.SetDisabled(mediaDir, "c_banner.png", true);
                pm.ReloadRules(new DateTime(2026, 6, 10, 12, 0, 0));

                Assert(pm.AllFiles.Count == 3 && pm.Files.Count == 1 && pm.IsUsingScheduleFallback,
                    "PlaylistManager ativou fallback quando todas as midias foram desativadas");
                Assert(string.Equals(pm.Current, fileA, StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(pm.Next(), fileA, StringComparison.OrdinalIgnoreCase),
                    "Fallback manteve repetindo a ultima midia exibida (a_intro.mp4) sem tela preta");

                // Reativa b_promo.mp4 mas fora da janela de agendamento -> continua em fallback repetindo a_intro.mp4
                PlaylistRulesStore.SetDisabled(mediaDir, "b_promo.mp4", false);
                PlaylistRulesStore.SetSchedule(mediaDir, "b_promo.mp4", new MediaScheduleRule {
                    Enabled = true,
                    StartTime = "22:00",
                    EndTime = "06:00"
                });
                pm.ReloadRules(new DateTime(2026, 6, 10, 14, 0, 0));
                Assert(pm.IsUsingScheduleFallback && pm.Files.Count == 1 &&
                       string.Equals(pm.Files[0], fileA, StringComparison.OrdinalIgnoreCase),
                    "Com unica midia habilitada fora da janela de horario, fallback continuou repetindo a_intro.mp4");

                // Quando entra na janela de horario (23:00), sai do fallback e toca b_promo.mp4
                pm.ReloadRules(new DateTime(2026, 6, 10, 23, 0, 0));
                Assert(!pm.IsUsingScheduleFallback && pm.Files.Count == 1 &&
                       string.Equals(pm.Files[0], fileB, StringComparison.OrdinalIgnoreCase),
                    "Ao entrar na janela de horario (23:00), PlaylistManager saiu do fallback e passou a exibir b_promo.mp4");

                // Garante que nenhuma arquivo de regra foi escrito dentro da pasta de midia
                Assert(Directory.GetFiles(mediaDir).Length == 3,
                    "PlaylistRulesStore nao gravou nenhum arquivo dentro da pasta de midias");
            } finally {
                if (pm != null) {
                    try { pm.Dispose(); } catch { }
                }
                PlaylistRulesStore.RulesFilePathOverride = null;
                PlaylistRulesStore.ClearCache();
                try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
            }
        }

        static void TestScheduledAlertStore() {
            Console.WriteLine("\n[2e] Testando ScheduledAlertStore (Limite 14 dias, AddOrUpdate, Remove, PopDueAlerts)...");

            string tmpFile = Path.Combine(_isolatedConfigDir, "scheduled_alerts_test_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".json");
            ScheduledAlertStore.StoreFilePathOverride = tmpFile;
            ScheduledAlertStore.ClearCache();

            try {
                DateTime nowUtc = DateTime.UtcNow;
                string err;

                // Aceita agendamento <= 14 dias
                var validAlert = new EmergencyAlertRequest {
                    Title = "Aviso Limite 14d",
                    Message = "Mensagem agendada dentro do limite de 14 dias.",
                    Mode = "ticker",
                    Severity = "info",
                    DurationSeconds = 300,
                    ScheduledStartUtc = nowUtc.AddDays(13).AddHours(23).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
                };
                Assert(ScheduledAlertStore.AddOrUpdate(validAlert, out err) && !string.IsNullOrEmpty(validAlert.AlertId),
                    "ScheduledAlertStore aceitou aviso agendado dentro de 14 dias (ID=" + validAlert.AlertId + ")");

                // Rejeita agendamento > 14 dias
                var tooFarAlert = new EmergencyAlertRequest {
                    Title = "Aviso Alem de 14d",
                    Message = "Nao deve ser aceito.",
                    Mode = "fullscreen",
                    Severity = "critical",
                    ScheduledStartUtc = nowUtc.AddDays(14).AddMinutes(10).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
                };
                Assert(!ScheduledAlertStore.AddOrUpdate(tooFarAlert, out err) && !string.IsNullOrEmpty(err),
                    "ScheduledAlertStore rejeitou aviso alem de 14 dias (" + err + ")");

                // Atualiza registro existente pelo mesmo AlertId
                validAlert.Title = "Aviso Atualizado";
                Assert(ScheduledAlertStore.AddOrUpdate(validAlert, out err),
                    "ScheduledAlertStore.AddOrUpdate atualizou aviso existente por AlertId");
                ScheduledAlertStore.ClearCache();
                var allAfterUpdate = ScheduledAlertStore.ListAll();
                Assert(allAfterUpdate.Count == 1 && allAfterUpdate[0].Title == "Aviso Atualizado",
                    "ScheduledAlertStore persistiu atualizacao sem duplicar entrada");

                // Remove por AlertId
                Assert(ScheduledAlertStore.Remove(validAlert.AlertId), "ScheduledAlertStore.Remove removeu aviso existente");
                Assert(!ScheduledAlertStore.Remove(validAlert.AlertId), "ScheduledAlertStore.Remove retornou false ao remover ID inexistente");
                Assert(ScheduledAlertStore.ListAll().Count == 0, "Lista de alertas agendados vazia apos Remove");

                // PopDueAlerts
                var soonAlert = new EmergencyAlertRequest {
                    AlertId = "alert-soon",
                    Title = "Curto Prazo",
                    Message = "Disparar em 2 minutos",
                    Mode = "ticker",
                    Severity = "warning",
                    DurationSeconds = 120,
                    ScheduledStartUtc = nowUtc.AddMinutes(2).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
                };
                var laterAlert = new EmergencyAlertRequest {
                    AlertId = "alert-later",
                    Title = "Longo Prazo",
                    Message = "Disparar em 2 horas",
                    Mode = "fullscreen",
                    Severity = "critical",
                    DurationSeconds = 0,
                    ScheduledStartUtc = nowUtc.AddHours(2).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
                };
                Assert(ScheduledAlertStore.AddOrUpdate(soonAlert, out err) && ScheduledAlertStore.AddOrUpdate(laterAlert, out err),
                    "Dois alertas adicionados para teste de PopDueAlerts");

                var dueBefore = ScheduledAlertStore.PopDueAlerts(nowUtc.AddMinutes(1));
                Assert(dueBefore.Count == 0 && ScheduledAlertStore.ListAll().Count == 2,
                    "PopDueAlerts antes do horario nao disparou nenhum alerta");

                var dueNow = ScheduledAlertStore.PopDueAlerts(nowUtc.AddMinutes(5));
                Assert(dueNow.Count == 1 && dueNow[0].AlertId == "alert-soon",
                    "PopDueAlerts disparou apenas o alerta vencido (alert-soon)");

                var remaining = ScheduledAlertStore.ListAll();
                Assert(remaining.Count == 1 && remaining[0].AlertId == "alert-later",
                    "PopDueAlerts manteve alerta futuro (alert-later) persistido");
            } finally {
                ScheduledAlertStore.StoreFilePathOverride = null;
                ScheduledAlertStore.ClearCache();
                try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
            }
        }

        static void TestAlertLibraryQrAndPriorityQueue() {
            Console.WriteLine("\n[2f] Testando QrCodeGenerator, AlertLibraryStore (Tags, Modelos, Padrao, Historico) e Fila com Prioridade...");

            // 1. QrCodeGenerator
            string qrErr;
            Assert(QrCodeGenerator.IsSupportedUrl("https://rumo.example/chamado/123", out qrErr),
                "QrCodeGenerator aceitou URL HTTPS valida");
            Assert(!QrCodeGenerator.IsSupportedUrl("ftp://invalido", out qrErr) && !string.IsNullOrEmpty(qrErr),
                "QrCodeGenerator rejeitou esquema nao HTTP/HTTPS");
            bool[,] matrix = QrCodeGenerator.EncodeMatrix("https://rumo.example/chamado/123");
            Assert(matrix != null && matrix.GetLength(0) >= 21 && matrix.GetLength(0) == matrix.GetLength(1),
                "QrCodeGenerator gerou matriz quadrada valida (" + (matrix != null ? matrix.GetLength(0) : 0) + "x" + (matrix != null ? matrix.GetLength(1) : 0) + ")");

            // 2. AlertLibraryStore
            string libFile = Path.Combine(_isolatedConfigDir, "alert_library_test_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".json");
            AlertLibraryStore.StoreFilePathOverride = libFile;
            AlertLibraryStore.ClearCache();

            try {
                Assert(AlertLibraryStore.ListTags().Count == 0,
                    "AlertLibraryStore inicia sem tags pre-cadastradas (zero presets)");

                Assert(AlertLibraryStore.AddTag("NOC") && AlertLibraryStore.AddTag("Portaria"),
                    "AlertLibraryStore.AddTag adicionou tags configuraveis");
                Assert(!AlertLibraryStore.AddTag("noc"),
                    "AlertLibraryStore.AddTag ignorou tag duplicada case-insensitive");

                var tpl = AlertLibraryStore.UpsertTemplate(new SavedAlertTemplate {
                    Name = "Chamado Portaria",
                    Title = "{Pessoa}",
                    Message = "{Remetente} te aguarda em {Local}.",
                    Mode = "ticker",
                    Severity = "info",
                    DurationSeconds = 180,
                    QrUrl = "https://rumo.example/ok",
                    Tags = new List<string> { "Portaria" }
                });
                Assert(tpl != null && !string.IsNullOrEmpty(tpl.Id),
                    "AlertLibraryStore.UpsertTemplate salvou modelo com variaveis");

                var vars = AlertLibraryStore.ExtractPlaceholders(tpl.Title + "\n" + tpl.Message);
                Assert(vars.Count == 3 && vars[0] == "Pessoa" && vars[1] == "Remetente" && vars[2] == "Local",
                    "ExtractPlaceholders extraiu 3 variaveis na ordem correta");

                var resolved = AlertLibraryStore.ApplyPlaceholders(tpl.Message, new Dictionary<string, string> {
                    { "Remetente", "Renan" },
                    { "Local", "Outback" }
                });
                Assert(resolved == "Renan te aguarda em Outback.",
                    "ApplyPlaceholders substituiu variaveis corretamente");

                Assert(AlertLibraryStore.RenameTag("Portaria", "Recepção"),
                    "AlertLibraryStore.RenameTag renomeou tag e propagou aos modelos");
                var reloadedTpls = AlertLibraryStore.ListTemplates();
                Assert(reloadedTpls.Count == 1 && reloadedTpls[0].Tags.Contains("Recepção"),
                    "Modelo salvo refletiu tag renomeada");

                AlertLibraryStore.SaveDefaults(new DefaultAlertSettings {
                    DefaultMode = "ticker",
                    DefaultSeverity = "warning",
                    DefaultDurationSeconds = 300,
                    DefaultTitlePrefix = "NOC",
                    DefaultSignature = "Equipe Rumo"
                });
                var def = AlertLibraryStore.GetDefaults();
                Assert(def.DefaultSeverity == "warning" && def.DefaultDurationSeconds == 300 && def.DefaultSignature == "Equipe Rumo",
                    "AlertLibraryStore persistiu configuracao de Mensagem Padrao");

                for (int i = 0; i < 25; i++) {
                    AlertLibraryStore.RecordSent(new EmergencyAlertRequest {
                        Title = "Msg " + i,
                        Message = "Conteudo " + i
                    }, "PlayerTeste");
                }
                Assert(AlertLibraryStore.ListHistory().Count == AlertLibraryStore.MaxHistoryEntries,
                    "AlertLibraryStore limitou historico a " + AlertLibraryStore.MaxHistoryEntries + " itens");

                // 3. ScheduledAlertStore com Tags, QrUrl e Priority
                string schedFile = Path.Combine(_isolatedConfigDir, "sched_tags_test_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".json");
                ScheduledAlertStore.StoreFilePathOverride = schedFile;
                ScheduledAlertStore.ClearCache();
                try {
                    string sErr;
                    var sAlert = new EmergencyAlertRequest {
                        AlertId = "edit-01",
                        Title = "Manutencao",
                        Message = "Teste tags e QR",
                        ScheduledStartUtc = DateTime.UtcNow.AddMinutes(30).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                        Tags = new List<string> { "NOC", "noc", "Manutencao" },
                        QrUrl = "https://rumo.example/status"
                    };
                    Assert(ScheduledAlertStore.AddOrUpdate(sAlert, out sErr),
                        "ScheduledAlertStore aceitou agendamento com Tags e QrUrl");
                    ScheduledAlertStore.ClearCache();
                    var loadedSched = ScheduledAlertStore.ListAll();
                    Assert(loadedSched.Count == 1 && loadedSched[0].Tags.Count == 2 && loadedSched[0].QrUrl == "https://rumo.example/status",
                        "ScheduledAlertStore persistiu Tags deduplicadas e QrUrl");
                } finally {
                    ScheduledAlertStore.StoreFilePathOverride = null;
                    ScheduledAlertStore.ClearCache();
                    try { if (File.Exists(schedFile)) File.Delete(schedFile); } catch { }
                }

                // 4. Fila com prioridade no KioskPlayerWindow
                var kiosk = new KioskPlayerWindow(
                    new PlaylistManager(),
                    new SyncConfig { TotemName = "FilaTest" },
                    new PairingService(),
                    new SessionManager(),
                    null);
                kiosk.ShowEmergencyAlert(new EmergencyAlertRequest { AlertId = "i1", Title = "Info 1", Message = "Msg 1", Severity = "info", DurationSeconds = 60 });
                kiosk.ShowEmergencyAlert(new EmergencyAlertRequest { AlertId = "i2", Title = "Info 2", Message = "Msg 2", Severity = "info", DurationSeconds = 60 });
                Assert(kiosk.GetActiveAlert().AlertId == "i1" && kiosk.GetQueuedAlerts().Count == 1 && kiosk.GetQueuedAlerts()[0].AlertId == "i2",
                    "Segundo informativo entrou na fila sem interromper o ativo (i1 ativo, i2 na fila)");

                kiosk.ShowEmergencyAlert(new EmergencyAlertRequest { AlertId = "c1", Title = "Critico", Message = "Urgente", Severity = "critical", DurationSeconds = 60 });
                Assert(kiosk.GetActiveAlert().AlertId == "c1" && kiosk.GetQueuedAlerts().Count == 2 && kiosk.GetQueuedAlerts()[0].AlertId == "i1",
                    "Alerta critico furou a fila imediatamente e preservou i1 na frente da fila");

                kiosk.ClearEmergencyAlert();
                Assert(kiosk.GetActiveAlert() != null && kiosk.GetActiveAlert().AlertId == "i1",
                    "ClearEmergencyAlert avancou automaticamente para o proximo item da fila (i1)");
                kiosk.ClearEmergencyAlert();
                kiosk.ClearEmergencyAlert();
                Assert(kiosk.GetActiveAlert() == null && kiosk.GetQueuedAlerts().Count == 0,
                    "Fila esvaziada corretamente apos encerrar todos os alertas");
                kiosk.Close();
            } finally {
                AlertLibraryStore.StoreFilePathOverride = null;
                AlertLibraryStore.ClearCache();
                try { if (File.Exists(libFile)) File.Delete(libFile); } catch { }
            }
        }

        static void TestPhase2To5ApiEndpointsAndOtaSignature() {
            Console.WriteLine("\n[3c] Testando Endpoints Fases 2-5 (RSA OTA, Displays, Regras de Playlist, Alertas, Clientes e Auditoria)...");

            string testRoot = Path.Combine(Path.GetTempPath(), "VideoKioskPhaseApi_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string mediaDir = Path.Combine(testRoot, "media");
            Directory.CreateDirectory(mediaDir);

            File.WriteAllText(Path.Combine(mediaDir, "01_video.mp4"), "video-01");
            File.WriteAllText(Path.Combine(mediaDir, "02_banner.png"), "image-02");
            File.WriteAllText(Path.Combine(mediaDir, "03_spot.mp4"), "video-03");

            string rulesOverride = Path.Combine(testRoot, "rules.json");
            string alertsOverride = Path.Combine(testRoot, "alerts.json");
            PlaylistRulesStore.RulesFilePathOverride = rulesOverride;
            PlaylistRulesStore.ClearCache();
            ScheduledAlertStore.StoreFilePathOverride = alertsOverride;
            ScheduledAlertStore.ClearCache();

            var config = new SyncConfig { TotemName = "Totem API Fases", FolderPath = mediaDir };
            var pairingService = new PairingService();
            pairingService.RevokeAllTokens();
            var sessionManager = new SessionManager();
            var player = new DummyPlayer(mediaDir);

            int port = FindFreePort(18960);
            config.RuntimeHttpPort = port;
            var router = new ApiRouter(config, pairingService, sessionManager, player);

            string capturedUpdateSha = null;
            string capturedUpdateVersion = null;
            int updateApplyCalls = 0;
            router.ApplySelfUpdate = delegate(string stagedExePath, string sha256Hex, string targetVersion, out string applyErr) {
                applyErr = null;
                updateApplyCalls++;
                capturedUpdateSha = sha256Hex;
                capturedUpdateVersion = targetVersion;
                try { if (File.Exists(stagedExePath)) File.Delete(stagedExePath); } catch { }
                return true;
            };

            var tlsCert = TlsCertificateManager.LoadOrCreate(config.TotemId);
            config.RuntimeCertFingerprint = TlsCertificateManager.GetSha256Fingerprint(tlsCert);
            var server = new HttpServer(port, router, tlsCert);

            string srvErr;
            bool started = server.Start(out srvErr);
            Assert(started, "HttpServer Fases 2-5 iniciado na porta " + port);
            if (!started) return;

            string prevOtaOverride = AppInfo.OtaPublicKeyXmlOverride;
            try {
                // Pareia operador principal (PIN) + cliente secundario (PIN) + cliente senha fixa
                var clientCfg = new ClientConfig { LastKnownIp = "127.0.0.1", HttpPort = port, ClientName = "Admin Fases" };
                var api = new SyncApiClient(clientCfg);
                PairResponse pr;
                string err;
                Assert(api.Pair(pairingService.CurrentPin, "Admin Fases", out pr, out err), "Admin Fases pareado via PIN");
                Assert(api.AcquireSession(out err), "Admin Fases adquiriu sessao exclusiva");

                string tokSecond;
                Assert(pairingService.ValidatePinAndPair(pairingService.CurrentPin, "Cliente Secundario", "127.0.0.1", out tokSecond, out err),
                    "Cliente Secundario pareado via PIN");

                Assert(pairingService.SetFixedPassword(config, "49281736", clientCfg.AuthToken, out err), "Senha fixa definida para teste de permissao");
                string tokFixed;
                Assert(pairingService.ValidateFixedPasswordAndPair(config, "49281736", "Cliente Fixo", "127.0.0.1", out tokFixed, out err),
                    "Cliente Fixo pareado via senha fixa");

                // 1. RSA OTA Signature (direto + via POST /api/system/update)
                string fakeExePath = Path.Combine(testRoot, "fake_player_update.exe");
                byte[] fakeExeBytes = new byte[512];
                fakeExeBytes[0] = 0x4D; // 'M'
                fakeExeBytes[1] = 0x5A; // 'Z'
                for (int i = 2; i < fakeExeBytes.Length; i++) fakeExeBytes[i] = (byte)(i % 251);
                File.WriteAllBytes(fakeExePath, fakeExeBytes);

                byte[] hashBytes;
                string hashHex;
                using (var sha = SHA256.Create()) {
                    hashBytes = sha.ComputeHash(fakeExeBytes);
                    var sb = new StringBuilder(64);
                    for (int i = 0; i < hashBytes.Length; i++) sb.Append(hashBytes[i].ToString("x2"));
                    hashHex = sb.ToString();
                }

                string testPrivateXml;
                string testPublicXml;
                using (var rsa = new RSACryptoServiceProvider(2048)) {
                    testPrivateXml = rsa.ToXmlString(true);
                    testPublicXml = rsa.ToXmlString(false);
                }

                AppInfo.OtaPublicKeyXmlOverride = testPublicXml;
                string validSig = AppInfo.SignSha256Hash(hashBytes, testPrivateXml);
                Assert(AppInfo.VerifyOtaSignature(hashBytes, validSig), "AppInfo.VerifyOtaSignature aceitou assinatura RSA-SHA256 valida");
                Assert(!AppInfo.VerifyOtaSignature(hashBytes, ""), "AppInfo.VerifyOtaSignature rejeitou assinatura ausente");
                Assert(!AppInfo.VerifyOtaSignature(hashBytes, Convert.ToBase64String(new byte[256])), "AppInfo.VerifyOtaSignature rejeitou assinatura adulterada");

                bool otaMissing = api.UploadPlayerUpdate(fakeExePath, hashHex, "2.0.0", null, out err);
                Assert(!otaMissing && api.LastHttpStatusCode == 403 && updateApplyCalls == 0,
                    "POST /api/system/update rejeitou OTA sem assinatura com HTTP 403 (recebido: " + api.LastHttpStatusCode + ")");

                bool otaInvalid = api.UploadPlayerUpdate(fakeExePath, hashHex, "2.0.0", Convert.ToBase64String(new byte[256]), out err);
                Assert(!otaInvalid && api.LastHttpStatusCode == 403 && updateApplyCalls == 0,
                    "POST /api/system/update rejeitou OTA com assinatura invalida com HTTP 403 (recebido: " + api.LastHttpStatusCode + ")");

                bool otaValid = api.UploadPlayerUpdate(fakeExePath, hashHex, "2.0.0", validSig, out err);
                Assert(otaValid && api.LastHttpStatusCode == 200 && updateApplyCalls == 1 &&
                       string.Equals(capturedUpdateSha, hashHex, StringComparison.OrdinalIgnoreCase) &&
                       capturedUpdateVersion == "2.0.0",
                    "POST /api/system/update aceitou OTA com assinatura RSA-SHA256 valida (HTTP 200)");

                // 2. /api/displays e /api/config/display
                DisplaysResponse dispResp;
                Assert(api.GetDisplays(out dispResp, out err) && dispResp != null && dispResp.Displays != null && dispResp.Displays.Count >= 1,
                    "GET /api/displays listou monitores disponiveis (" + (dispResp != null && dispResp.Displays != null ? dispResp.Displays.Count : 0) + ")");
                Assert(api.SetDisplay(0, out err) && config.TargetDisplayIndex == 0 && player.TargetDisplayIndex == 0,
                    "POST /api/config/display atualizou monitor alvo para 0");

                // 3. /api/media/order, /api/media/toggle, /api/media/schedule
                int reloadsBefore = player.ReloadPlaylistRulesCount;
                Assert(api.SetMediaOrder(new List<string> { "03_spot.mp4", "01_video.mp4", "02_banner.png" }, out err),
                    "POST /api/media/order salvou nova ordem de playlist");
                Assert(player.ReloadPlaylistRulesCount == reloadsBefore + 1,
                    "POST /api/media/order acionou ReloadPlaylistRules no Player");

                FolderResponse orderedFolder;
                Assert(api.GetFolder(out orderedFolder, out err) && orderedFolder != null && orderedFolder.Files.Count == 3 &&
                       orderedFolder.Files[0].FileName == "03_spot.mp4" && orderedFolder.Files[0].OrderIndex == 0 &&
                       orderedFolder.Files[1].FileName == "01_video.mp4" && orderedFolder.Files[1].OrderIndex == 1 &&
                       orderedFolder.Files[2].FileName == "02_banner.png" && orderedFolder.Files[2].OrderIndex == 2,
                    "GET /api/media retornou arquivos na ordem customizada com OrderIndex correto");

                Assert(api.ToggleMedia("02_banner.png", true, out err), "POST /api/media/toggle pausou 02_banner.png");
                FolderResponse toggledFolder;
                Assert(api.GetFolder(out toggledFolder, out err) && toggledFolder != null && toggledFolder.Files[2].IsDisabled,
                    "GET /api/media refletiu IsDisabled=true para 02_banner.png");
                Assert(api.ToggleMedia("02_banner.png", false, out err), "POST /api/media/toggle reativou 02_banner.png");

                var futureRule = new MediaScheduleRule {
                    Enabled = true,
                    StartDate = "2099-01-01",
                    EndDate = "2099-12-31",
                    StartTime = "09:00",
                    EndTime = "17:00",
                    DaysOfWeek = new List<int> { 1, 3, 5 }
                };
                Assert(api.SetMediaSchedule("01_video.mp4", futureRule, out err), "POST /api/media/schedule salvou agendamento em 01_video.mp4");
                FolderResponse schedFolder;
                MediaItem item01 = null;
                if (api.GetFolder(out schedFolder, out err) && schedFolder != null) {
                    for (int i = 0; i < schedFolder.Files.Count; i++) {
                        if (schedFolder.Files[i].FileName == "01_video.mp4") item01 = schedFolder.Files[i];
                    }
                }
                Assert(item01 != null && item01.Schedule != null && item01.Schedule.Enabled &&
                       item01.Schedule.StartDate == "2099-01-01" && !item01.IsCurrentlyScheduled,
                    "GET /api/media refletiu Schedule e IsCurrentlyScheduled=false para midia fora da janela");

                // 4. /api/control/alert (imediato + agendado) e /api/control/alerts
                string alertMsg;
                var immediateAlert = new EmergencyAlertRequest {
                    Title = "Alerta Teste",
                    Message = "Evacuacao simulada",
                    Mode = "fullscreen",
                    Severity = "critical",
                    DurationSeconds = 120
                };
                Assert(api.SendOrScheduleAlert(immediateAlert, out alertMsg, out err),
                    "POST /api/control/alert exibiu alerta imediato");

                ScheduledAlertsResponse alertsResp;
                Assert(api.GetAlerts(out alertsResp, out err) && alertsResp != null &&
                       alertsResp.ActiveAlert != null && alertsResp.ActiveAlert.Title == "Alerta Teste",
                    "GET /api/control/alerts retornou ActiveAlert ativo");

                StatusResponse alertStatus;
                Assert(api.GetStatus(out alertStatus, out err) && alertStatus != null &&
                       alertStatus.ActiveAlertTitle == "Alerta Teste" && alertStatus.ActiveAlertMode == "fullscreen",
                    "GET /api/status reportou ActiveAlertTitle e ActiveAlertMode");

                Assert(api.ClearActiveAlert(out err) && player.GetActiveAlert() == null,
                    "DELETE /api/control/alert encerrou alerta ativo");

                // Alerta agendado futuro dentro de 14 dias
                var scheduledAlert = new EmergencyAlertRequest {
                    AlertId = "sched-api-01",
                    Title = "Aviso Agendado API",
                    Message = "Reuniao geral as 15h",
                    Mode = "ticker",
                    Severity = "warning",
                    DurationSeconds = 600,
                    ScheduledStartUtc = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
                };
                Assert(api.SendOrScheduleAlert(scheduledAlert, out alertMsg, out err),
                    "POST /api/control/alert agendou aviso futuro dentro de 14 dias");

                // Alerta agendado >14 dias deve ser rejeitado (HTTP 400)
                var invalidSchedAlert = new EmergencyAlertRequest {
                    Title = "Muito Distante",
                    Message = "Alem do limite",
                    Mode = "ticker",
                    Severity = "info",
                    ScheduledStartUtc = DateTime.UtcNow.AddDays(20).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
                };
                Assert(!api.SendOrScheduleAlert(invalidSchedAlert, out alertMsg, out err) && api.LastHttpStatusCode == 400,
                    "POST /api/control/alert rejeitou agendamento >14 dias com HTTP 400");

                Assert(api.GetAlerts(out alertsResp, out err) && alertsResp != null &&
                       alertsResp.ScheduledAlerts.Count == 1 && alertsResp.ScheduledAlerts[0].AlertId == "sched-api-01",
                    "GET /api/control/alerts listou alerta agendado sched-api-01");

                Assert(api.GetStatus(out alertStatus, out err) && alertStatus != null && alertStatus.ScheduledAlertCount == 1,
                    "GET /api/status reportou ScheduledAlertCount=1");

                Assert(api.CancelScheduledAlert("sched-api-01", out err),
                    "DELETE /api/control/alerts/sched-api-01 cancelou alerta agendado");
                Assert(api.GetAlerts(out alertsResp, out err) && alertsResp != null && alertsResp.ScheduledAlerts.Count == 0,
                    "GET /api/control/alerts confirmou lista agendada vazia apos cancelamento");

                // 5. /api/pair/clients (GET + DELETE + 403 para token senha fixa)
                TrustedClientsResponse clientsResp;
                Assert(api.GetTrustedClients(out clientsResp, out err) && clientsResp != null && clientsResp.Clients.Count >= 3,
                    "GET /api/pair/clients retornou lista de clientes confiados (" + (clientsResp != null ? clientsResp.Clients.Count : 0) + ")");

                string secondClientId = null;
                if (clientsResp != null) {
                    for (int i = 0; i < clientsResp.Clients.Count; i++) {
                        if (clientsResp.Clients[i].ClientName == "Cliente Secundario") {
                            secondClientId = clientsResp.Clients[i].ClientId;
                            break;
                        }
                    }
                }
                Assert(!string.IsNullOrEmpty(secondClientId), "Cliente Secundario localizado com ClientId=" + secondClientId);

                int rawCode;
                WebHeaderCollection rawHeaders;
                string rawBody;
                SendRawHttp(port, "DELETE", "/api/pair/clients/" + secondClientId, tokFixed, null, null, out rawCode, out rawHeaders, out rawBody);
                Assert(rawCode == 403, "DELETE /api/pair/clients/{id} bloqueado com 403 para token de senha fixa (HTTP " + rawCode + ")");

                Assert(api.RevokeTrustedClient(secondClientId, out err), "DELETE /api/pair/clients/{id} revogou Cliente Secundario via token PIN");
                string tmpName;
                Assert(!pairingService.IsTokenValid(tokSecond, out tmpName), "Token do Cliente Secundario invalidado apos revogacao pela API");

                // 6. /api/audit
                AuditLogResponse auditResp;
                Assert(api.GetAuditLog(50, out auditResp, out err) && auditResp != null && auditResp.Entries.Count > 0,
                    "GET /api/audit retornou " + (auditResp != null ? auditResp.Entries.Count : 0) + " registros de auditoria");

                bool hasMediaOrder = false;
                bool hasAlertShow = false;
                bool hasClientRevoked = false;
                if (auditResp != null && auditResp.Entries != null) {
                    for (int i = 0; i < auditResp.Entries.Count; i++) {
                        string et = auditResp.Entries[i].EventType;
                        if (et == "MEDIA_ORDER") hasMediaOrder = true;
                        if (et == "ALERT_SHOW") hasAlertShow = true;
                        if (et == "CLIENT_REVOKED") hasClientRevoked = true;
                    }
                }
                Assert(hasMediaOrder && hasAlertShow && hasClientRevoked,
                    "GET /api/audit registrou eventos MEDIA_ORDER, ALERT_SHOW e CLIENT_REVOKED");

                // 7. Atualizacao bidirecional Player -> Remote (remote-cache + /api/info + DownloadRemotePackage + CompareVersions)
                Assert(AppInfo.CompareVersions("1.0.1.091226", "1.0.0.091226") > 0, "CompareVersions detectou versao maior (minor/patch)");
                Assert(AppInfo.CompareVersions("1.0.0.101226", "1.0.0.091226") > 0, "CompareVersions detectou data mais recente (DDMMYY)");
                Assert(AppInfo.CompareVersions("1.0.0.091226", "1.0.0.091226") == 0, "CompareVersions detectou igualdade");
                Assert(AppInfo.FormatShortVersion("1.1.2.211226") == "1.1.2", "FormatShortVersion removeu data (1.1.2.211226 -> 1.1.2)");
                Assert(AppInfo.FormatShortVersion("v1.1.3.1226") == "1.1.3", "FormatShortVersion removeu prefixo v e data");

                string fakeRemoteSrc = Path.Combine(testRoot, "fake_remote_pkg.exe");
                byte[] fakeRemoteBytes = new byte[512];
                fakeRemoteBytes[0] = 0x4D;
                fakeRemoteBytes[1] = 0x5A;
                for (int bi = 2; bi < fakeRemoteBytes.Length; bi++) fakeRemoteBytes[bi] = (byte)(bi & 0xFF);
                File.WriteAllBytes(fakeRemoteSrc, fakeRemoteBytes);

                byte[] remoteHashBytes;
                using (var sha = SHA256.Create()) {
                    remoteHashBytes = sha.ComputeHash(fakeRemoteBytes);
                }
                string remoteShaHex = BitConverter.ToString(remoteHashBytes).Replace("-", string.Empty).ToLowerInvariant();
                string remoteValidSig = AppInfo.SignSha256Hash(remoteHashBytes, testPrivateXml);

                string rcErr;
                Assert(!api.UploadRemotePackageCache(fakeRemoteSrc, remoteShaHex, "9.9.9.101226", "bad-sig", out rcErr) && api.LastHttpStatusCode == 403,
                    "POST /api/system/remote-cache rejeitou assinatura invalida com HTTP 403");
                Assert(api.UploadRemotePackageCache(fakeRemoteSrc, remoteShaHex, "9.9.9.101226", remoteValidSig, out rcErr),
                    "POST /api/system/remote-cache aceitou pacote Remote assinado (" + (rcErr ?? "ok") + ")");

                InfoResponse infoAfterCache;
                string infoAfterErr;
                Assert(api.TestConnection(out infoAfterCache, out infoAfterErr) && infoAfterCache != null && infoAfterCache.HasRemotePackage && infoAfterCache.RemotePackageVersion == "9.9.9.101226",
                    "GET /api/info anunciou HasRemotePackage=true e RemotePackageVersion=9.9.9.101226");

                string dlRemoteDest = Path.Combine(testRoot, "downloaded_remote.exe");
                string dlVer, dlSha, dlSig, dlErr;
                Assert(api.DownloadRemotePackage(dlRemoteDest, out dlVer, out dlSha, out dlSig, out dlErr) && File.Exists(dlRemoteDest) && dlVer == "9.9.9.101226" && dlSha == remoteShaHex,
                    "SyncApiClient.DownloadRemotePackage baixou e validou SHA-256 + RSA-SHA256 (" + (dlErr ?? "ok") + ")");

                // Configuracao remota de atualizacao (/api/config/updates)
                string updCfgErr;
                Assert(!api.SetUpdateConfig(true, true, "99:99", out updCfgErr),
                    "POST /api/config/updates rejeitou horario invalido (99:99)");
                Assert(api.SetUpdateConfig(false, true, "04:15", out updCfgErr),
                    "POST /api/config/updates salvou configuracao valida");
                UpdateConfigResponse updCfgResp;
                Assert(api.GetUpdateConfig(out updCfgResp, out updCfgErr) && updCfgResp != null &&
                       !updCfgResp.AutoCheckUpdates && updCfgResp.AutoInstallOffHours && updCfgResp.AutoInstallTime == "04:15",
                    "GET /api/config/updates retornou AutoCheck=false, OffHours=true, Time=04:15");

                api.ReleaseSession();
            } finally {
                AppInfo.OtaPublicKeyXmlOverride = prevOtaOverride;
                PlaylistRulesStore.RulesFilePathOverride = null;
                PlaylistRulesStore.ClearCache();
                ScheduledAlertStore.StoreFilePathOverride = null;
                ScheduledAlertStore.ClearCache();
                server.Dispose();
                try { if (Directory.Exists(testRoot)) Directory.Delete(testRoot, true); } catch { }
            }
        }

        static void TestClientConfigGroups() {
            Console.WriteLine("\n[5d] Testando ClientConfig (Grupos de Players: Default Geral, SetTotemGroup e GetDistinctGroups)...");

            var defaultEntry = new SavedTotemEntry();
            Assert(defaultEntry.GroupName == "Geral", "SavedTotemEntry inicia com GroupName='Geral' por padrao");

            var cfg = new ClientConfig { ClientName = "Operador Grupos" };
            cfg.UpsertSavedTotem("grp-t1", "Recepcao 1", "192.168.50.10", 48899, "tok-g1");
            cfg.UpsertSavedTotem("grp-t2", "Refeitorio 1", "192.168.50.11", 48899, "tok-g2");
            cfg.UpsertSavedTotem("grp-t3", "Patio 1", "192.168.50.12", 48899, "tok-g3");

            var e1 = cfg.FindSavedTotem("grp-t1");
            Assert(e1 != null && e1.GroupName == "Geral", "UpsertSavedTotem inicializou GroupName='Geral'");

            cfg.SetTotemGroup("grp-t1", "192.168.50.10", 48899, "  Recepção  ");
            cfg.SetTotemGroup("grp-t2", "192.168.50.11", 48899, "Operação");
            cfg.SetTotemGroup("grp-t3", "192.168.50.12", 48899, "   "); // vazio -> fallback Geral

            Assert(cfg.FindSavedTotem("grp-t1").GroupName == "Recepção", "SetTotemGroup aplicou Trim em GroupName ('Recepção')");
            Assert(cfg.FindSavedTotem("grp-t2").GroupName == "Operação", "SetTotemGroup definiu 'Operação'");
            Assert(cfg.FindSavedTotem("grp-t3").GroupName == "Geral", "SetTotemGroup converteu string vazia/espacos para 'Geral'");

            var distinct = cfg.GetDistinctGroups();
            Assert(distinct.Count == 3 && distinct[0] == "Geral" && distinct[1] == "Operação" && distinct[2] == "Recepção",
                "GetDistinctGroups retornou grupos distintos ordenados: [" + string.Join(", ", distinct.ToArray()) + "]");

            // Persistencia e preservacao do grupo ao atualizar o totem via UpsertSavedTotem
            cfg.UpsertSavedTotem("grp-t1", "Recepcao 1 Atualizada", "192.168.50.10", 48899, "tok-g1-new");
            var reloaded = ClientConfig.Load();
            var reloadedE1 = reloaded != null ? reloaded.FindSavedTotem("grp-t1") : null;
            Assert(reloadedE1 != null && reloadedE1.GroupName == "Recepção",
                "GroupName sobreviveu a UpsertSavedTotem e recarregamento de ClientConfig.Load()");

            // Simula JSON legado sem campo GroupName -> Load deve normalizar para "Geral"
            string cfgPath = ClientConfig.GetConfigPath();
            File.WriteAllText(cfgPath, "{\"ClientName\":\"Legacy\",\"SavedTotems\":[{\"TotemId\":\"leg-1\",\"TotemName\":\"Legado\",\"LastKnownIp\":\"10.0.0.5\",\"HttpPort\":48899,\"AuthToken\":\"\"}]}", Encoding.UTF8);
            var legacyLoaded = ClientConfig.Load();
            var legacyEntry = legacyLoaded != null ? legacyLoaded.FindSavedTotem("leg-1") : null;
            Assert(legacyEntry != null && legacyEntry.GroupName == "Geral",
                "ClientConfig.Load() normalizou GroupName ausente em JSON legado para 'Geral'");
        }

        static void TestSoftwareUpdateCore() {
            Console.WriteLine("\n[5e] Testando Software Update (Markdown, Agendamento fora do horario e UpdateManager)...");

            // 1) Parser Markdown das notas da versao
            string sampleMd = "# VideoKioskSync v1.1.1\n\n## Novidades\n- Novo **rodape** com `O que ha de novo`\n1. Correcao de stability\n\nTexto normal.";
            var blocks = ReleaseNotesWindow.ParseMarkdownBlocks(sampleMd);
            Assert(blocks.Count == 5 &&
                   blocks[0].Kind == MarkdownBlockKind.Heading && blocks[0].Level == 1 &&
                   blocks[1].Kind == MarkdownBlockKind.Heading && blocks[1].Level == 2 &&
                   blocks[2].Kind == MarkdownBlockKind.Bullet && blocks[2].Marker == "•" &&
                   blocks[3].Kind == MarkdownBlockKind.Numbered && blocks[3].Marker == "1." &&
                   blocks[4].Kind == MarkdownBlockKind.Paragraph,
                "ReleaseNotesWindow.ParseMarkdownBlocks interpretou titulos, lista com marcador, numerada e paragrafo");

            var spans = ReleaseNotesWindow.ParseInlineSpans("Novo **rodape** com `codigo`!");
            Assert(spans.Count == 5 &&
                   spans[0].Kind == MarkdownSpanKind.Plain &&
                   spans[1].Kind == MarkdownSpanKind.Bold && spans[1].Text == "rodape" &&
                   spans[3].Kind == MarkdownSpanKind.Code && spans[3].Text == "codigo",
                "ReleaseNotesWindow.ParseInlineSpans interpretou negrito e codigo inline");

            Assert(ReleaseNotesWindow.ParseMarkdownBlocks("   ").Count == 0,
                "ReleaseNotesWindow.ParseMarkdownBlocks retornou lista vazia para texto em branco");

            // 2) Validacao e janela de instalacao automatica fora do horario
            int hh, mm;
            Assert(SharedGitHubUpdateService.IsValidInstallTime("03:30", out hh, out mm) && hh == 3 && mm == 30,
                "IsValidInstallTime aceitou 03:30");
            Assert(!SharedGitHubUpdateService.IsValidInstallTime("25:00", out hh, out mm),
                "IsValidInstallTime rejeitou 25:00");
            Assert(SharedGitHubUpdateService.NormalizeInstallTime("invalido") == "03:00",
                "NormalizeInstallTime aplicou fallback 03:00");

            DateTime tInside = new DateTime(2026, 12, 21, 3, 2, 0);
            DateTime tBefore = new DateTime(2026, 12, 21, 2, 59, 0);
            DateTime tAfter = new DateTime(2026, 12, 21, 3, 6, 0);
            Assert(!SharedGitHubUpdateService.ShouldAutoInstallNow(false, "03:00", tInside, null),
                "ShouldAutoInstallNow respeitou desativado");
            Assert(!SharedGitHubUpdateService.ShouldAutoInstallNow(true, "03:00", tBefore, null),
                "ShouldAutoInstallNow nao disparou antes do horario");
            Assert(SharedGitHubUpdateService.ShouldAutoInstallNow(true, "03:00", tInside, null),
                "ShouldAutoInstallNow disparou dentro da janela de 5 minutos");
            Assert(!SharedGitHubUpdateService.ShouldAutoInstallNow(true, "03:00", tInside, tInside.Date),
                "ShouldAutoInstallNow nao repetiu no mesmo dia");
            Assert(!SharedGitHubUpdateService.ShouldAutoInstallNow(true, "03:00", tAfter, null),
                "ShouldAutoInstallNow nao disparou apos a janela de 5 minutos");

            // 3) Maquina de estados do UpdateManager (deterministica, sem rede)
            string tempUpdDir = Path.Combine(Path.GetTempPath(), "VksUpdMgrTest_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tempUpdDir);
            try {
                string fakeExe = Path.Combine(tempUpdDir, "fake_player.exe");
                File.WriteAllBytes(fakeExe, new byte[] { 0x4D, 0x5A, 0x01, 0x02 });

                using (var mgr = new UpdateManager(false, tempUpdDir, () => false, null)) {
                    mgr.CurrentVersionOverride = "1.1.0.211226";

                    // UpToDate
                    mgr.CheckReleaseOverride = (out GitHubReleaseInfo info, out string err) => {
                        err = null;
                        info = new GitHubReleaseInfo { Version = "1.1.0.211226", ReleaseNotes = "## Notas\n- Atual" };
                        return true;
                    };
                    mgr.CheckAndDownloadAsync(false).GetAwaiter().GetResult();
                    Assert(mgr.State == UpdateState.UpToDate && !mgr.IsUpdateReady && mgr.LastCheckedLocal.HasValue,
                        "UpdateManager entrou em UpToDate quando a versao remota e igual");

                    // Erro de rede
                    mgr.CheckReleaseOverride = (out GitHubReleaseInfo info, out string err) => {
                        info = null;
                        err = "Sem internet";
                        return false;
                    };
                    mgr.CheckAndDownloadAsync(false).GetAwaiter().GetResult();
                    Assert(mgr.State == UpdateState.Error && mgr.ErrorMessage == "Sem internet",
                        "UpdateManager entrou em Error ao falhar verificacao");

                    // Versao mais nova -> download do Remote + companion Player -> Ready
                    int downloadCalls = 0;
                    mgr.CheckReleaseOverride = (out GitHubReleaseInfo info, out string err) => {
                        err = null;
                        info = new GitHubReleaseInfo {
                            Version = "1.1.1.221226",
                            RemoteExeApiUrl = "https://example.invalid/remote.exe",
                            PlayerExeApiUrl = "https://example.invalid/player.exe",
                            ReleaseNotes = "## v1.1.1\n- Novidade"
                        };
                        return true;
                    };
                    mgr.DownloadAssetOverride = (string url, string sha, string sig, string name, out string staged, out string err) => {
                        downloadCalls++;
                        staged = fakeExe;
                        err = null;
                        return true;
                    };
                    mgr.CheckAndDownloadAsync(false).GetAwaiter().GetResult();
                    Assert(mgr.State == UpdateState.Ready && mgr.IsUpdateReady && downloadCalls == 2 &&
                           mgr.StagedCompanionVersion == "1.1.1.221226",
                        "UpdateManager baixou Remote + companion Player e entrou em Ready");

                    // ForceDownload com mesma versao
                    mgr.CurrentVersionOverride = "1.1.1.221226";
                    downloadCalls = 0;
                    mgr.CheckAndDownloadAsync(true).GetAwaiter().GetResult();
                    Assert(mgr.State == UpdateState.Ready && downloadCalls == 2,
                        "UpdateManager baixou novamente quando forceDownload=true");
                }

                // 4) Limpeza da pasta updates (mantem no maximo 1 executavel + remove temporarios)
                string cleanDir = Path.Combine(tempUpdDir, "clean_test");
                string cleanCache = Path.Combine(cleanDir, "player_cache");
                Directory.CreateDirectory(cleanCache);
                string oldUpdater = Path.Combine(cleanDir, "vks_updater_old.exe");
                string tmpFile = Path.Combine(cleanDir, "dl_abc.tmp");
                string oldExe = Path.Combine(cleanDir, "old_staged.exe");
                string newExe = Path.Combine(cleanDir, "staged_VideoKioskSyncPlayer.exe");
                File.WriteAllBytes(oldUpdater, new byte[] { 1, 2 });
                File.WriteAllBytes(tmpFile, new byte[] { 1, 2 });
                File.WriteAllBytes(oldExe, new byte[] { 1, 2 });
                File.WriteAllBytes(newExe, new byte[] { 1, 2 });
                File.SetLastWriteTimeUtc(oldExe, DateTime.UtcNow.AddHours(-2));
                File.SetLastWriteTimeUtc(newExe, DateTime.UtcNow);
                string cacheOld = Path.Combine(cleanCache, "old_player.exe");
                string cacheNew = Path.Combine(cleanCache, "VideoKioskSyncPlayer.exe");
                File.WriteAllBytes(cacheOld, new byte[] { 1, 2 });
                File.WriteAllBytes(cacheNew, new byte[] { 1, 2 });
                File.SetLastWriteTimeUtc(cacheOld, DateTime.UtcNow.AddHours(-2));
                File.SetLastWriteTimeUtc(cacheNew, DateTime.UtcNow);

                UpdateManager.CleanupUpdatesDirectory(cleanDir, newExe);
                Assert(!File.Exists(oldUpdater) && !File.Exists(tmpFile) && !File.Exists(oldExe) && File.Exists(newExe),
                    "CleanupUpdatesDirectory removeu temporarios/antigos e manteve apenas 1 executavel em updates");
                Assert(!File.Exists(cacheOld) && File.Exists(cacheNew),
                    "CleanupUpdatesDirectory manteve apenas 1 executavel em player_cache");

                // 5) Rate limit de 3 verificacoes manuais por hora (persistido)
                string rlDir = Path.Combine(tempUpdDir, "rl_test");
                Directory.CreateDirectory(rlDir);
                DateTime fakeNow = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
                int apiCalls = 0;
                using (var rlMgr = new UpdateManager(true, rlDir, () => false, null)) {
                    rlMgr.UtcNowOverride = () => fakeNow;
                    rlMgr.CurrentVersionOverride = "1.1.0.211226";
                    rlMgr.CheckReleaseOverride = (out GitHubReleaseInfo info, out string err) => {
                        apiCalls++;
                        err = null;
                        info = new GitHubReleaseInfo { Version = "1.1.0.211226" };
                        return true;
                    };
                    rlMgr.CheckAndDownloadAsync(false, true).GetAwaiter().GetResult();
                    rlMgr.CheckAndDownloadAsync(false, true).GetAwaiter().GetResult();
                    rlMgr.CheckAndDownloadAsync(false, true).GetAwaiter().GetResult();
                    Assert(apiCalls == 3 && rlMgr.RemainingManualChecksThisHour == 0,
                        "UpdateManager permitiu exatamente 3 verificacoes manuais dentro de 1 hora");

                    rlMgr.CheckAndDownloadAsync(false, true).GetAwaiter().GetResult();
                    Assert(apiCalls == 3 && rlMgr.State == UpdateState.UpToDate && !rlMgr.StatusMessage.Contains("Limite"),
                        "UpdateManager bloqueou a 4a verificacao manual silenciosamente sem chamar o GitHub nem exibir aviso de limite");
                }
                // Persistencia apos recriar UpdateManager e liberacao apos 1 hora
                using (var rlMgr2 = new UpdateManager(true, rlDir, () => false, null, () => fakeNow.AddMinutes(30))) {
                    rlMgr2.CurrentVersionOverride = "1.1.0.211226";
                    rlMgr2.CheckReleaseOverride = (out GitHubReleaseInfo info, out string err) => {
                        apiCalls++;
                        err = null;
                        info = new GitHubReleaseInfo { Version = "1.1.0.211226" };
                        return true;
                    };
                    rlMgr2.CheckAndDownloadAsync(false, true).GetAwaiter().GetResult();
                    Assert(apiCalls == 3,
                        "UpdateManager manteve o limite de 3 verificacoes por hora apos reiniciar o app");

                    rlMgr2.UtcNowOverride = () => fakeNow.AddMinutes(61);
                    rlMgr2.CheckAndDownloadAsync(false, true).GetAwaiter().GetResult();
                    Assert(apiCalls == 4,
                        "UpdateManager liberou nova verificacao manual apos 1 hora");
                }
            } finally {
                try { if (Directory.Exists(tempUpdDir)) Directory.Delete(tempUpdDir, true); } catch { }
            }
        }

        static void WriteInt32BE(byte[] buf, int offset, int val) {
            buf[offset] = (byte)((val >> 24) & 0xFF);
            buf[offset + 1] = (byte)((val >> 16) & 0xFF);
            buf[offset + 2] = (byte)((val >> 8) & 0xFF);
            buf[offset + 3] = (byte)(val & 0xFF);
        }
    }
}
