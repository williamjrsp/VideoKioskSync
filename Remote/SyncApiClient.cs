using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class SyncApiClient {
        private readonly ClientConfig _config;
        private readonly object _sessionLock = new object();
        private volatile string _sessionId;
        private volatile bool _isReadOnly;
        private volatile string _activeOperator;
        private volatile int _lastHttpStatusCode;
        private volatile bool _lastErrorWasAuthFailure;
        private volatile bool _lastErrorWasCertMismatch;
        private volatile string _lastPeerCertFingerprint;

        public event Action<string> SessionLost;

        public string SessionId {
            get { return _sessionId; }
        }

        public SessionResponse LastSessionInfo { get; private set; }

        public int LastHttpStatusCode {
            get { return _lastHttpStatusCode; }
            private set { _lastHttpStatusCode = value; }
        }

        public bool LastErrorWasAuthFailure {
            get { return _lastErrorWasAuthFailure; }
            private set { _lastErrorWasAuthFailure = value; }
        }

        public bool LastErrorWasCertMismatch {
            get { return _lastErrorWasCertMismatch; }
            private set { _lastErrorWasCertMismatch = value; }
        }

        public string LastPeerCertFingerprint {
            get { return _lastPeerCertFingerprint; }
        }

        public void ClearLocalSession(bool isReadOnly, string activeOperator) {
            lock (_sessionLock) {
                _sessionId = null;
                _isReadOnly = isReadOnly;
                _activeOperator = activeOperator;
            }
        }

        public void PromoteLocalSession(string sessionId) {
            lock (_sessionLock) {
                if (!string.IsNullOrEmpty(sessionId)) {
                    _sessionId = sessionId;
                }
                _isReadOnly = false;
            }
        }

        public bool HasValidSession {
            get { return !string.IsNullOrEmpty(_sessionId); }
        }

        public bool IsReadOnly {
            get { return _isReadOnly; }
        }

        public string ActiveOperator {
            get { return _activeOperator; }
        }

        public string BaseUrl {
            get {
                string ip = string.IsNullOrEmpty(_config.LastKnownIp) ? "localhost" : _config.LastKnownIp.Trim();
                int port = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort;
                IPAddress parsedIp;
                if (IPAddress.TryParse(ip, out parsedIp) && parsedIp.AddressFamily == AddressFamily.InterNetworkV6) {
                    if (!ip.StartsWith("[", StringComparison.Ordinal)) {
                        ip = "[" + ip + "]";
                    }
                } else if (ip.IndexOf(':') >= 0 && !ip.StartsWith("[", StringComparison.Ordinal)) {
                    ip = "[" + ip + "]";
                }
                return string.Format("https://{0}:{1}", ip, port);
            }
        }

        static SyncApiClient() {
            ServicePointManager.DefaultConnectionLimit = 16;
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }

        private void ConfigureTlsPinning(HttpWebRequest req) {
            if (req == null) return;
            string expectedPin = (_config != null && !string.IsNullOrEmpty(_config.CertFingerprint))
                ? _config.CertFingerprint.Trim().ToUpperInvariant()
                : string.Empty;

            req.ServerCertificateValidationCallback = (sender, cert, chain, sslErrors) => {
                if (cert == null) return false;
                string peerFp = GetCertSha256Fingerprint(cert);
                _lastPeerCertFingerprint = peerFp;
                if (string.IsNullOrEmpty(peerFp)) return false;
                if (!string.IsNullOrEmpty(expectedPin)) {
                    return ConstantTimeEquals(expectedPin, peerFp);
                }
                // TOFU apenas durante pareamento inicial quando nenhum fingerprint está fixado ainda
                return true;
            };
        }

        private static string GetCertSha256Fingerprint(X509Certificate cert) {
            if (cert == null) return string.Empty;
            try {
                byte[] der = cert.GetRawCertData();
                using (var sha = SHA256.Create()) {
                    byte[] hash = sha.ComputeHash(der);
                    var sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++) {
                        sb.Append(hash[i].ToString("X2"));
                    }
                    return sb.ToString();
                }
            } catch {
                return string.Empty;
            }
        }

        public SyncApiClient(ClientConfig config) {
            if (config == null) throw new ArgumentNullException("config");
            _config = config;
        }

        private static JavaScriptSerializer CreateSerializer() {
            return new JavaScriptSerializer();
        }

        private static string SanitizeHeaderValue(string value) {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++) {
                char c = value[i];
                if (c >= 32 && c <= 126) {
                    sb.Append(c);
                } else if (c != '\r' && c != '\n') {
                    sb.Append('_');
                }
            }
            return sb.ToString().Trim();
        }

        private void ResetLastRequestStatus() {
            _lastHttpStatusCode = 0;
            _lastErrorWasAuthFailure = false;
            _lastErrorWasCertMismatch = false;
        }

        public bool TestConnection(out InfoResponse info, out string error, int timeoutMs = 1500) {
            info = null;
            error = null;
            try {
                string json = SendHttp("GET", "/api/info", null, false, false, timeoutMs);
                info = CreateSerializer().Deserialize<InfoResponse>(json);
                return info != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool VerifyTotemIdentity(string expectedTotemId, string expectedProofKey, out InfoResponse info, out string error, int timeoutMs = 1500) {
            info = null;
            error = null;
            try {
                if (string.IsNullOrEmpty(expectedProofKey)) {
                    return TestConnection(out info, out error, timeoutMs);
                }
                string nonce = Guid.NewGuid().ToString("N");
                string json = SendHttp("GET", "/api/info?nonce=" + Uri.EscapeDataString(nonce), null, false, false, timeoutMs);
                info = CreateSerializer().Deserialize<InfoResponse>(json);
                if (info == null) {
                    error = "Resposta inválida ao verificar identidade do Player.";
                    return false;
                }
                if (!string.IsNullOrEmpty(expectedTotemId) &&
                    !string.Equals(info.TotemId, expectedTotemId, StringComparison.OrdinalIgnoreCase)) {
                    error = "TotemId divergente durante verificação de identidade.";
                    return false;
                }
                if (string.IsNullOrEmpty(info.ProofHmac)) {
                    error = "Player não forneceu prova criptográfica de identidade.";
                    return false;
                }
                string expectedHmac = ComputeDiscoveryProofHmac(expectedProofKey, info.TotemId, nonce);
                if (!ConstantTimeEquals(expectedHmac, info.ProofHmac)) {
                    error = "Falha na verificação criptográfica de identidade do Player (possível spoofing).";
                    return false;
                }
                return true;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        private static string ComputeDiscoveryProofHmac(string proofKey, string totemId, string nonce) {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(proofKey ?? string.Empty))) {
                byte[] mac = hmac.ComputeHash(Encoding.UTF8.GetBytes((totemId ?? string.Empty) + ":" + (nonce ?? string.Empty)));
                var sb = new StringBuilder(mac.Length * 2);
                for (int i = 0; i < mac.Length; i++) {
                    sb.Append(mac[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static bool ConstantTimeEquals(string a, string b) {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }

        public bool Pair(string pin, string clientName, out PairResponse resp, out string error) {
            return PairInternal(pin, null, clientName, out resp, out error);
        }

        public bool PairWithFixedPassword(string fixedPassword, string clientName, out PairResponse resp, out string error) {
            return PairInternal(null, fixedPassword, clientName, out resp, out error);
        }

        private bool PairInternal(string pin, string fixedPassword, string clientName, out PairResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new PairRequest {
                    Pin = pin,
                    FixedPassword = fixedPassword,
                    ClientName = clientName,
                    Hostname = Environment.MachineName,
                    WindowsUser = Environment.UserName,
                    ClientVersion = AppInfo.Version
                };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/pair", body, false, false, 4000);
                resp = serializer.Deserialize<PairResponse>(json);
                if (resp != null && resp.Success) {
                    _config.AuthToken = resp.Token;
                    _config.PairedTotemId = resp.TotemId;
                    _config.ServerProofKey = resp.ProofKey ?? string.Empty;
                    string fp = !string.IsNullOrEmpty(_lastPeerCertFingerprint)
                        ? _lastPeerCertFingerprint
                        : (resp.CertFingerprint ?? string.Empty);
                    if (!string.IsNullOrEmpty(fp)) {
                        _config.CertFingerprint = fp.Trim().ToUpperInvariant();
                    }
                    if (!string.IsNullOrEmpty(resp.TotemName)) {
                        _config.PairedTotemName = resp.TotemName;
                    }
                    return true;
                }
                error = resp != null ? resp.Error : "Falha no pareamento.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetFixedPassword(string fixedPassword, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SetFixedPasswordRequest { FixedPassword = fixedPassword };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/pair/fixed-password", body, true, false, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao salvar senha fixa.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool RenewFixedPassword(string fixedPassword, out string message, out string error) {
            message = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SetFixedPasswordRequest { FixedPassword = fixedPassword };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/pair/renew-fixed-password", body, true, false, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) {
                    message = resp.Message;
                    return true;
                }
                error = resp != null ? resp.Error : "Falha ao renovar acesso com senha fixa.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetTrustedClients(out TrustedClientsResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                string json = SendHttp("GET", "/api/pair/clients", null, true, false, 3000);
                resp = serializer.Deserialize<TrustedClientsResponse>(json);
                if (resp != null && resp.Clients != null) return true;
                var errResp = serializer.Deserialize<ApiResponse>(json);
                error = errResp != null && !string.IsNullOrEmpty(errResp.Error) ? errResp.Error : "Falha ao listar clientes confiados.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool RevokeTrustedClient(string clientId, out string error) {
            error = null;
            try {
                if (string.IsNullOrEmpty(clientId)) {
                    error = "clientId invalido.";
                    return false;
                }
                var serializer = CreateSerializer();
                string json = SendHttp("DELETE", "/api/pair/clients/" + Uri.EscapeDataString(clientId), null, true, false, 3000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao revogar cliente.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetAuditLog(int limit, out AuditLogResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                string json = SendHttp("GET", "/api/audit?limit=" + limit, null, true, false, 3000);
                resp = serializer.Deserialize<AuditLogResponse>(json);
                if (resp != null && resp.Entries != null) return true;
                var errResp = serializer.Deserialize<ApiResponse>(json);
                error = errResp != null && !string.IsNullOrEmpty(errResp.Error) ? errResp.Error : "Falha ao ler auditoria.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool AcquireSession(out bool isReadOnly, out string activeOperator, out string error) {
            isReadOnly = false;
            activeOperator = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SessionRequest {
                    ClientName = _config.ClientName,
                    Hostname = Environment.MachineName,
                    SessionId = _sessionId
                };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/session/acquire", body, true, false, 4000);
                var resp = serializer.Deserialize<SessionResponse>(json);
                if (resp != null && resp.Success) {
                    lock (_sessionLock) {
                        LastSessionInfo = resp;
                        _sessionId = resp.SessionId;
                        _isReadOnly = resp.IsReadOnly;
                        _activeOperator = resp.ActiveClientName;
                    }
                    isReadOnly = resp.IsReadOnly;
                    activeOperator = resp.ActiveClientName;
                    return true;
                }
                error = resp != null ? resp.Error : "Não foi possível adquirir a sessão.";
                return false;
            } catch (Exception ex) {
                if (_lastHttpStatusCode == 429) {
                    lock (_sessionLock) {
                        _isReadOnly = true;
                    }
                    isReadOnly = true;
                }
                error = ex.Message;
                return false;
            }
        }

        public bool AcquireSession(out string error) {
            bool isReadOnly;
            string activeOp;
            return AcquireSession(out isReadOnly, out activeOp, out error);
        }

        public bool RenameTotem(string newName, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new RenameTotemRequest { NewName = newName };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/totem/rename", body, true, true, 3000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) {
                    _config.PairedTotemName = newName;
                    var saved = _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp);
                    if (saved != null) {
                        saved.TotemName = newName;
                    }
                    _config.Save();
                    return true;
                }
                error = resp != null ? resp.Error : "Falha ao renomear totem.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public void ReleaseSession() {
            if (string.IsNullOrEmpty(_sessionId)) return;
            try {
                SendHttp("POST", "/api/session/release", null, true, true, 1500);
            } catch { }
            finally {
                lock (_sessionLock) {
                    _sessionId = null;
                    _isReadOnly = false;
                    _activeOperator = null;
                    LastSessionInfo = null;
                }
            }
        }

        public bool Unpair(out string error) {
            error = null;
            try {
                string json = SendHttp("POST", "/api/pair/unpair", null, true, true, 3000);
                var resp = CreateSerializer().Deserialize<ApiResponse>(json);
                lock (_sessionLock) {
                    _sessionId = null;
                    _isReadOnly = false;
                    _activeOperator = null;
                    LastSessionInfo = null;
                }
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao desparear.";
                return false;
            } catch (Exception ex) {
                lock (_sessionLock) {
                    _sessionId = null;
                    _isReadOnly = false;
                    _activeOperator = null;
                    LastSessionInfo = null;
                }
                error = ex.Message;
                return false;
            }
        }

        public bool ForceUnlock(out string error) {
            error = null;
            try {
                string json = SendHttp("POST", "/api/session/force-unlock", null, true, false, 3000);
                var resp = CreateSerializer().Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao desbloquear sessão.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetStatus(out StatusResponse status, out string error) {
            status = null;
            error = null;
            try {
                string json = SendHttp("GET", "/api/status", null, true, true, 2500);
                status = CreateSerializer().Deserialize<StatusResponse>(json);
                return status != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetFolder(out FolderResponse folder, out string error) {
            folder = null;
            error = null;
            try {
                string json = SendHttp("GET", "/api/media", null, true, true, 4000);
                folder = CreateSerializer().Deserialize<FolderResponse>(json);
                return folder != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool BrowseRemoteFolder(string path, out RemoteBrowseResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                string url = string.IsNullOrEmpty(path)
                    ? "/api/folder/browse"
                    : "/api/folder/browse?path=" + Uri.EscapeDataString(path);
                string json = SendHttp("GET", url, null, true, true, 10000);
                resp = CreateSerializer().Deserialize<RemoteBrowseResponse>(json);
                return resp != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetFolder(string folderPath, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SetFolderRequest { FolderPath = folderPath };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/folder", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao definir pasta.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SelectMedia(string fileName, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SelectMediaRequest { FileName = fileName };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/control/select", body, true, true, 3000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao selecionar mídia.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SendControl(string action, out string error) {
            error = null;
            if (string.IsNullOrEmpty(action)) {
                error = "Ação de controle inválida.";
                return false;
            }
            try {
                string url = "/api/control/" + Uri.EscapeDataString(action.Trim().ToLowerInvariant());
                string json = SendHttp("POST", url, null, true, true, 3000);
                var resp = CreateSerializer().Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha no comando.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetMute(bool muted, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new MuteRequest { Muted = muted };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/control/mute", body, true, true, 3000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha no ajuste de áudio.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool DeleteMedia(string fileName, out string error) {
            error = null;
            if (string.IsNullOrEmpty(fileName)) {
                error = "Nome do arquivo inválido.";
                return false;
            }
            try {
                string url = "/api/media/" + Uri.EscapeDataString(fileName);
                string json = SendHttp("DELETE", url, null, true, true, 4000);
                var resp = CreateSerializer().Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao excluir arquivo.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetRemoteStartupMode(string mode, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SetStartupModeRequest { StartupMode = mode };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/config/startup", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao alterar modo de inicialização.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetRemoteLoopMode(bool playlistMode, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SetLoopModeRequest { PlaylistMode = playlistMode, LoopMode = playlistMode ? "playlist" : "single" };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/config/loop", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao alterar modo de repetição.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetImageDisplaySeconds(int seconds, out string error, System.Collections.Generic.Dictionary<string, int> perImageDurations = null) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SetImageDurationRequest {
                    ImageDisplaySeconds = seconds,
                    ImageDurations = perImageDurations
                };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/config/image-duration", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao alterar duração da imagem.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetRemoteConfig(out TotemConfigResponse config, out string error) {
            config = null;
            error = null;
            try {
                string json = SendHttp("GET", "/api/config", null, true, false, 3000);
                config = CreateSerializer().Deserialize<TotemConfigResponse>(json);
                return config != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool UploadMedia(string filePath, bool playImmediately, bool overwrite, out string error, Action<int> onProgress = null, CancellationToken cancellationToken = default(CancellationToken), Action<long> onBytesDelta = null, int? imageDurationSeconds = null) {
            error = null;
            ResetLastRequestStatus();
            if (cancellationToken.IsCancellationRequested) {
                error = "Envio cancelado.";
                return false;
            }
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) {
                error = "Arquivo local não encontrado.";
                return false;
            }

            try {
                string filename = Path.GetFileName(filePath);
                string url = string.Format("{0}/api/media/upload?filename={1}&playImmediately={2}&overwrite={3}",
                    BaseUrl, Uri.EscapeDataString(filename), playImmediately ? "true" : "false", overwrite ? "true" : "false");
                if (imageDurationSeconds.HasValue &&
                    imageDurationSeconds.Value >= AppInfo.MinImageDurationSeconds &&
                    imageDurationSeconds.Value <= AppInfo.MaxImageDurationSeconds) {
                    url += "&imageDuration=" + imageDurationSeconds.Value.ToString();
                }

                var req = (HttpWebRequest)WebRequest.Create(url);
                ConfigureTlsPinning(req);
                req.Method = "POST";
                req.Proxy = null;
                req.Timeout = 300000; // 5 minutos para vídeos grandes
                req.ReadWriteTimeout = 60000;
                req.KeepAlive = false;
                req.AllowWriteStreamBuffering = false;
                if (!string.IsNullOrEmpty(_config.AuthToken)) {
                    AddClientIdentityHeaders(req);
                }
                string currentSession = _sessionId;
                if (!string.IsNullOrEmpty(currentSession)) {
                    req.Headers.Add("X-Session-Id", currentSession);
                }

                using (cancellationToken.Register(() => { try { req.Abort(); } catch { } })) {
                    using (var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                        long totalBytes = fileStream.Length;
                        req.ContentLength = totalBytes;
                        using (var reqStream = req.GetRequestStream()) {
                            byte[] buf = new byte[65536];
                            long sent = 0;
                            int lastPct = -1;
                            while (!cancellationToken.IsCancellationRequested && sent < totalBytes) {
                                int toRead = (int)Math.Min(buf.Length, totalBytes - sent);
                                int read = fileStream.Read(buf, 0, toRead);
                                if (read <= 0) break;
                                reqStream.Write(buf, 0, read);
                                sent += read;
                                if (onBytesDelta != null) {
                                    onBytesDelta(read);
                                }
                                if (onProgress != null && totalBytes > 0) {
                                    int pct = (int)Math.Min(100, (sent * 100L) / totalBytes);
                                    if (pct != lastPct) {
                                        lastPct = pct;
                                        onProgress(pct);
                                    }
                                }
                            }
                            if (cancellationToken.IsCancellationRequested) {
                                try { req.Abort(); } catch { }
                                error = "Envio cancelado.";
                                return false;
                            }
                            if (sent != totalBytes) {
                                try { req.Abort(); } catch { }
                                error = "O arquivo local foi modificado durante o envio.";
                                return false;
                            }
                            if (onProgress != null && lastPct < 100) onProgress(100);
                        }
                    }

                    using (var resp = (HttpWebResponse)req.GetResponse()) {
                        _lastHttpStatusCode = (int)resp.StatusCode;
                        var respStream = resp.GetResponseStream();
                        if (respStream == null) {
                            error = "Resposta vazia do servidor no upload.";
                            return false;
                        }
                        using (var reader = new StreamReader(respStream, Encoding.UTF8)) {
                            string json = reader.ReadToEnd();
                            var apiResp = CreateSerializer().Deserialize<ApiResponse>(json);
                            if (apiResp != null && apiResp.Success) return true;
                            error = apiResp != null ? apiResp.Error : "Falha no upload.";
                            return false;
                        }
                    }
                }
            } catch (WebException wex) {
                if (cancellationToken.IsCancellationRequested) {
                    error = "Envio cancelado.";
                    return false;
                }
                error = HandleWebException(wex);
                return false;
            } catch (Exception ex) {
                if (cancellationToken.IsCancellationRequested) {
                    error = "Envio cancelado.";
                    return false;
                }
                error = ex.Message;
                return false;
            }
        }

        public bool UploadPlayerUpdate(string exePath, string sha256Hex, string targetVersion, out string error, Action<int> onProgress = null, CancellationToken cancellationToken = default(CancellationToken)) {
            return UploadPlayerUpdate(exePath, sha256Hex, targetVersion, null, out error, onProgress, cancellationToken);
        }

        public bool UploadPlayerUpdate(string exePath, string sha256Hex, string targetVersion, string signatureBase64, out string error, Action<int> onProgress = null, CancellationToken cancellationToken = default(CancellationToken)) {
            return UploadBinaryUpdateEndpoint("/api/system/update", exePath, sha256Hex, targetVersion, signatureBase64, out error, onProgress, cancellationToken);
        }

        public bool UploadRemotePackageCache(string exePath, string sha256Hex, string targetVersion, string signatureBase64, out string error) {
            return UploadBinaryUpdateEndpoint("/api/system/remote-cache", exePath, sha256Hex, targetVersion, signatureBase64, out error, null, default(CancellationToken));
        }

        public bool TriggerGithubUpdateCheck(out string message, out string error) {
            message = null;
            error = null;
            ResetLastRequestStatus();
            try {
                string json = SendHttp("POST", "/api/system/update/check-github", "{}", true, true, 8000);
                var serializer = CreateSerializer();
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) {
                    message = !string.IsNullOrEmpty(resp.Message) ? resp.Message : "Verificação no GitHub iniciada.";
                    return true;
                }
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Player não suporta verificação direta no GitHub.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        private bool UploadBinaryUpdateEndpoint(string endpointPath, string exePath, string sha256Hex, string targetVersion, string signatureBase64, out string error, Action<int> onProgress, CancellationToken cancellationToken) {
            error = null;
            ResetLastRequestStatus();
            if (cancellationToken.IsCancellationRequested) {
                error = "Atualização cancelada.";
                return false;
            }
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) {
                error = "Executável de atualização não encontrado.";
                return false;
            }
            if (string.IsNullOrEmpty(sha256Hex) || sha256Hex.Length != 64) {
                error = "SHA-256 inválido para atualização.";
                return false;
            }

            try {
                string url = BaseUrl + endpointPath;
                var req = (HttpWebRequest)WebRequest.Create(url);
                ConfigureTlsPinning(req);
                req.Method = "POST";
                req.Proxy = null;
                req.Timeout = 120000;
                req.ReadWriteTimeout = 30000;
                req.KeepAlive = false;
                req.AllowWriteStreamBuffering = false;
                req.Headers.Add("X-Update-Sha256", sha256Hex.ToLowerInvariant());
                if (!string.IsNullOrEmpty(targetVersion)) {
                    req.Headers.Add("X-Update-Version", SanitizeHeaderValue(targetVersion));
                }
                if (!string.IsNullOrEmpty(signatureBase64)) {
                    req.Headers.Add("X-Update-Signature", SanitizeHeaderValue(signatureBase64));
                }
                if (!string.IsNullOrEmpty(_config.AuthToken)) {
                    AddClientIdentityHeaders(req);
                }
                string currentSession = _sessionId;
                if (!string.IsNullOrEmpty(currentSession)) {
                    req.Headers.Add("X-Session-Id", currentSession);
                }

                using (cancellationToken.Register(() => { try { req.Abort(); } catch { } })) {
                    using (var fileStream = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                        long totalBytes = fileStream.Length;
                        req.ContentLength = totalBytes;
                        using (var reqStream = req.GetRequestStream()) {
                            byte[] buf = new byte[65536];
                            long sent = 0;
                            int lastPct = -1;
                            while (!cancellationToken.IsCancellationRequested && sent < totalBytes) {
                                int toRead = (int)Math.Min(buf.Length, totalBytes - sent);
                                int read = fileStream.Read(buf, 0, toRead);
                                if (read <= 0) break;
                                reqStream.Write(buf, 0, read);
                                sent += read;
                                if (onProgress != null && totalBytes > 0) {
                                    int pct = (int)Math.Min(100, (sent * 100L) / totalBytes);
                                    if (pct != lastPct) {
                                        lastPct = pct;
                                        onProgress(pct);
                                    }
                                }
                            }
                            if (cancellationToken.IsCancellationRequested) {
                                try { req.Abort(); } catch { }
                                error = "Atualização cancelada.";
                                return false;
                            }
                        }
                    }

                    using (var resp = (HttpWebResponse)req.GetResponse()) {
                        _lastHttpStatusCode = (int)resp.StatusCode;
                        var respStream = resp.GetResponseStream();
                        if (respStream == null) {
                            error = "Resposta vazia do servidor na atualização.";
                            return false;
                        }
                        using (var reader = new StreamReader(respStream, Encoding.UTF8)) {
                            string json = reader.ReadToEnd();
                            var apiResp = CreateSerializer().Deserialize<ApiResponse>(json);
                            if (apiResp != null && apiResp.Success) return true;
                            error = apiResp != null ? apiResp.Error : "Falha ao iniciar atualização.";
                            return false;
                        }
                    }
                }
            } catch (WebException wex) {
                if (cancellationToken.IsCancellationRequested) {
                    error = "Atualização cancelada.";
                    return false;
                }
                if (wex.Response != null) {
                    var httpErrResp = wex.Response as HttpWebResponse;
                    if (httpErrResp != null && (int)httpErrResp.StatusCode == 404) {
                        error = "Este Player ainda não possui suporte à atualização remota. Atualize-o manualmente uma única vez.";
                        return false;
                    }
                }
                string handled = HandleWebException(wex);
                if (wex.Status == WebExceptionStatus.SendFailure ||
                    wex.Status == WebExceptionStatus.ConnectionClosed ||
                    (!string.IsNullOrEmpty(handled) && handled.IndexOf("conexão existente", StringComparison.OrdinalIgnoreCase) >= 0)) {
                    error = "O Player encerrou a conexão durante o envio (versão anterior sem suporte a atualização remota ou rede instável).";
                    return false;
                }
                error = handled;
                return false;
            } catch (Exception ex) {
                if (cancellationToken.IsCancellationRequested) {
                    error = "Atualização cancelada.";
                    return false;
                }
                error = ex.Message;
                return false;
            }
        }

        public bool DownloadRemotePackage(string destPath, out string version, out string sha256Hex, out string signatureBase64, out string error, Action<int> onProgress = null, CancellationToken cancellationToken = default(CancellationToken)) {
            version = null;
            sha256Hex = null;
            signatureBase64 = null;
            error = null;
            ResetLastRequestStatus();
            if (cancellationToken.IsCancellationRequested) {
                error = "Download cancelado.";
                return false;
            }
            if (string.IsNullOrEmpty(destPath)) {
                error = "Destino inválido.";
                return false;
            }

            string tempPart = destPath + ".part_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try {
                string dir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string url = BaseUrl + "/api/system/remote-package";
                var req = (HttpWebRequest)WebRequest.Create(url);
                ConfigureTlsPinning(req);
                req.Method = "GET";
                req.Proxy = null;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                req.KeepAlive = false;
                if (!string.IsNullOrEmpty(_config.AuthToken)) {
                    req.Headers.Add("Authorization", "Bearer " + _config.AuthToken);
                }

                using (cancellationToken.Register(() => { try { req.Abort(); } catch { } })) {
                    using (var resp = (HttpWebResponse)req.GetResponse()) {
                        _lastHttpStatusCode = (int)resp.StatusCode;
                        version = resp.Headers["X-Remote-Version"] ?? string.Empty;
                        sha256Hex = (resp.Headers["X-Remote-Sha256"] ?? string.Empty).Trim().ToLowerInvariant();
                        signatureBase64 = (resp.Headers["X-Update-Signature"] ?? string.Empty).Trim();
                        long expectedLen = resp.ContentLength;
                        long totalRead = 0;
                        int lastPct = -1;
                        byte[] computedHash;

                        using (var stream = resp.GetResponseStream()) {
                            if (stream == null) {
                                error = "Resposta vazia ao baixar pacote do Remote.";
                                return false;
                            }
                            using (var sha = System.Security.Cryptography.SHA256.Create())
                            using (var fs = new FileStream(tempPart, FileMode.Create, FileAccess.Write, FileShare.None)) {
                                byte[] buf = new byte[65536];
                                int read;
                                while (!cancellationToken.IsCancellationRequested && (read = stream.Read(buf, 0, buf.Length)) > 0) {
                                    sha.TransformBlock(buf, 0, read, null, 0);
                                    fs.Write(buf, 0, read);
                                    totalRead += read;
                                    if (onProgress != null && expectedLen > 0) {
                                        int pct = (int)Math.Min(100, (totalRead * 100L) / expectedLen);
                                        if (pct != lastPct) {
                                            lastPct = pct;
                                            onProgress(pct);
                                        }
                                    }
                                }
                                sha.TransformFinalBlock(new byte[0], 0, 0);
                                computedHash = sha.Hash;
                            }
                        }

                        if (cancellationToken.IsCancellationRequested) {
                            error = "Download cancelado.";
                            return false;
                        }
                        if (expectedLen > 0 && totalRead != expectedLen) {
                            error = "Download incompleto do pacote do Remote.";
                            return false;
                        }

                        var sb = new StringBuilder(computedHash.Length * 2);
                        for (int i = 0; i < computedHash.Length; i++) {
                            sb.Append(computedHash[i].ToString("x2"));
                        }
                        string actualSha = sb.ToString();
                        if (!string.IsNullOrEmpty(sha256Hex) && !string.Equals(actualSha, sha256Hex, StringComparison.OrdinalIgnoreCase)) {
                            error = "Falha de integridade (SHA-256 divergente).";
                            return false;
                        }
                        if (!string.IsNullOrEmpty(AppInfo.EffectiveOtaPublicKeyXml) && !AppInfo.VerifyOtaSignature(computedHash, signatureBase64)) {
                            error = "Assinatura digital RSA do pacote do VKS Remote ausente ou inválida.";
                            return false;
                        }
                        sha256Hex = actualSha;
                    }

                    if (File.Exists(destPath)) {
                        try {
                            File.Replace(tempPart, destPath, null, true);
                            tempPart = null;
                        } catch {
                            File.Delete(destPath);
                            File.Move(tempPart, destPath);
                            tempPart = null;
                        }
                    } else {
                        File.Move(tempPart, destPath);
                        tempPart = null;
                    }
                    return true;
                }
            } catch (WebException wex) {
                error = HandleWebException(wex);
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            } finally {
                if (!string.IsNullOrEmpty(tempPart)) {
                    try { if (File.Exists(tempPart)) File.Delete(tempPart); } catch { }
                }
            }
        }

        public bool DownloadMediaForPreview(string filename, string destPath, out string error, CancellationToken cancellationToken = default(CancellationToken)) {
            error = null;
            ResetLastRequestStatus();
            if (cancellationToken.IsCancellationRequested) {
                error = "Download cancelado.";
                return false;
            }
            if (string.IsNullOrEmpty(filename) || string.IsNullOrEmpty(destPath)) {
                error = "Arquivo inválido para pré-visualização.";
                return false;
            }
            string tempPart = destPath + ".part_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try {
                string url = BaseUrl + "/api/media/file?name=" + Uri.EscapeDataString(filename);
                var req = (HttpWebRequest)WebRequest.Create(url);
                ConfigureTlsPinning(req);
                req.Method = "GET";
                req.Proxy = null;
                req.Timeout = 15000;
                req.ReadWriteTimeout = 30000;
                req.KeepAlive = false;
                if (!string.IsNullOrEmpty(_config.AuthToken)) {
                    req.Headers.Add("Authorization", "Bearer " + _config.AuthToken);
                }
                string currentSession = _sessionId;
                if (!string.IsNullOrEmpty(currentSession)) {
                    req.Headers.Add("X-Session-Id", currentSession);
                }

                using (cancellationToken.Register(() => { try { req.Abort(); } catch { } })) {
                    long expectedLength = -1;
                    long totalRead = 0;

                    using (var resp = (HttpWebResponse)req.GetResponse()) {
                        _lastHttpStatusCode = (int)resp.StatusCode;
                        expectedLength = resp.ContentLength;
                        using (var stream = resp.GetResponseStream()) {
                            if (stream == null) {
                                error = "Resposta vazia ao baixar mídia.";
                                return false;
                            }
                            using (var fs = new FileStream(tempPart, FileMode.Create, FileAccess.Write, FileShare.None)) {
                                byte[] buffer = new byte[65536];
                                int read;
                                while (!cancellationToken.IsCancellationRequested && (read = stream.Read(buffer, 0, buffer.Length)) > 0) {
                                    fs.Write(buffer, 0, read);
                                    totalRead += read;
                                }
                            }
                        }
                    }

                    if (cancellationToken.IsCancellationRequested) {
                        error = "Download cancelado.";
                        return false;
                    }
                    if (expectedLength > 0 && totalRead != expectedLength) {
                        error = "Download incompleto ou corrompido.";
                        return false;
                    }

                    if (File.Exists(destPath)) {
                        try {
                            File.Replace(tempPart, destPath, null, true);
                            tempPart = null;
                        } catch {
                            File.Delete(destPath);
                            File.Move(tempPart, destPath);
                            tempPart = null;
                        }
                    } else {
                        File.Move(tempPart, destPath);
                        tempPart = null;
                    }
                    return true;
                }
            } catch (WebException wex) {
                if (cancellationToken.IsCancellationRequested) {
                    error = "Download cancelado.";
                    return false;
                }
                error = HandleWebException(wex);
                return false;
            } catch (Exception ex) {
                if (cancellationToken.IsCancellationRequested) {
                    error = "Download cancelado.";
                    return false;
                }
                error = ex.Message;
                return false;
            } finally {
                if (!string.IsNullOrEmpty(tempPart)) {
                    try { if (File.Exists(tempPart)) File.Delete(tempPart); } catch { }
                }
            }
        }

        public bool GetDisplays(out DisplaysResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                string json = SendHttp("GET", "/api/displays", null, true, false, 3000);
                resp = serializer.Deserialize<DisplaysResponse>(json);
                if (resp != null && resp.Displays != null) return true;
                var errResp = serializer.Deserialize<ApiResponse>(json);
                error = errResp != null && !string.IsNullOrEmpty(errResp.Error) ? errResp.Error : "Falha ao listar monitores.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetDisplay(int displayIndex, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                string body = serializer.Serialize(new SetDisplayRequest { DisplayIndex = displayIndex });
                string json = SendHttp("POST", "/api/config/display", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao definir monitor alvo.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetUpdateConfig(out UpdateConfigResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                string json = SendHttp("GET", "/api/config/updates", null, true, false, 3000);
                resp = serializer.Deserialize<UpdateConfigResponse>(json);
                if (resp != null && resp.Success) return true;
                var errResp = serializer.Deserialize<ApiResponse>(json);
                error = errResp != null && !string.IsNullOrEmpty(errResp.Error) ? errResp.Error : "Player não suporta configuração remota de atualização.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetUpdateConfig(bool autoCheckUpdates, bool autoInstallOffHours, string autoInstallTime, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                string body = serializer.Serialize(new UpdateConfigRequest {
                    AutoCheckUpdates = autoCheckUpdates,
                    AutoInstallOffHours = autoInstallOffHours,
                    AutoInstallTime = string.IsNullOrWhiteSpace(autoInstallTime) ? "03:00" : autoInstallTime.Trim()
                });
                string json = SendHttp("POST", "/api/config/updates", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao salvar configuração de atualização no Player.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetWeatherConfig(WeatherConfigRequest req, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                string body = serializer.Serialize(req ?? new WeatherConfigRequest());
                string json = SendHttp("POST", "/api/config/weather", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao salvar configuração de clima no Player.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetRssConfig(RssConfigRequest req, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                string body = serializer.Serialize(req ?? new RssConfigRequest());
                string json = SendHttp("POST", "/api/config/rss", body, true, true, 5000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao salvar configuração de RSS no Player.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetLayoutConfig(LayoutConfigRequest req, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                string body = serializer.Serialize(req ?? new LayoutConfigRequest());
                string json = SendHttp("POST", "/api/config/layout", body, true, true, 5000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao salvar layout da tela no Player.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetTotemConfig(out TotemConfigResponse cfg, out string error) {
            cfg = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                string json = SendHttp("GET", "/api/config", null, true, false, 4000);
                cfg = serializer.Deserialize<TotemConfigResponse>(json);
                return cfg != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetMediaOrder(List<string> order, out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                var req = new SetMediaOrderRequest { Order = order ?? new List<string>() };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/media/order", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao salvar ordem da playlist.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool ToggleMedia(string fileName, bool disabled, out string error) {
            error = null;
            if (string.IsNullOrEmpty(fileName)) {
                error = "Nome do arquivo inválido.";
                return false;
            }
            try {
                var serializer = CreateSerializer();
                var req = new ToggleMediaRequest { FileName = fileName, Disabled = disabled };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/media/toggle", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao alterar estado da mídia.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetMediaSchedule(string fileName, MediaScheduleRule schedule, out string error) {
            error = null;
            if (string.IsNullOrEmpty(fileName)) {
                error = "Nome do arquivo inválido.";
                return false;
            }
            try {
                var serializer = CreateSerializer();
                var req = new SetMediaScheduleRequest {
                    FileName = fileName,
                    Schedule = schedule ?? new MediaScheduleRule { Enabled = false }
                };
                string body = serializer.Serialize(req);
                string json = SendHttp("POST", "/api/media/schedule", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao salvar agendamento da mídia.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SendOrScheduleAlert(EmergencyAlertRequest alert, out string message, out string error) {
            message = null;
            error = null;
            if (alert == null) {
                error = "Dados do alerta inválidos.";
                return false;
            }
            try {
                var serializer = CreateSerializer();
                string body = serializer.Serialize(alert);
                string json = SendHttp("POST", "/api/control/alert", body, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) {
                    message = resp.Message;
                    return true;
                }
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao enviar alerta.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool ClearActiveAlert(out string error) {
            error = null;
            try {
                var serializer = CreateSerializer();
                string json = SendHttp("DELETE", "/api/control/alert", null, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao encerrar alerta ativo.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetAlerts(out ScheduledAlertsResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                var serializer = CreateSerializer();
                string json = SendHttp("GET", "/api/control/alerts", null, true, false, 3000);
                resp = serializer.Deserialize<ScheduledAlertsResponse>(json);
                if (resp != null) {
                    if (resp.ScheduledAlerts == null) {
                        resp.ScheduledAlerts = new List<EmergencyAlertRequest>();
                    }
                    return true;
                }
                var errResp = serializer.Deserialize<ApiResponse>(json);
                error = errResp != null && !string.IsNullOrEmpty(errResp.Error) ? errResp.Error : "Falha ao consultar alertas.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool CancelScheduledAlert(string alertId, out string error) {
            error = null;
            if (string.IsNullOrEmpty(alertId)) {
                error = "ID do alerta inválido.";
                return false;
            }
            try {
                var serializer = CreateSerializer();
                string url = "/api/control/alerts/" + Uri.EscapeDataString(alertId);
                string json = SendHttp("DELETE", url, null, true, true, 4000);
                var resp = serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null && !string.IsNullOrEmpty(resp.Error) ? resp.Error : "Falha ao cancelar alerta agendado.";
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool GetScreenshotBytes(out byte[] bytes, out string error) {
            bytes = null;
            error = null;
            ResetLastRequestStatus();
            try {
                string url = BaseUrl + "/api/control/screenshot";
                var req = (HttpWebRequest)WebRequest.Create(url);
                ConfigureTlsPinning(req);
                req.Method = "GET";
                req.Proxy = null;
                req.Timeout = 8000;
                req.ReadWriteTimeout = 10000;
                req.KeepAlive = false;
                if (!string.IsNullOrEmpty(_config.AuthToken)) {
                    req.Headers.Add("Authorization", "Bearer " + _config.AuthToken);
                }
                string currentSession = _sessionId;
                if (!string.IsNullOrEmpty(currentSession)) {
                    req.Headers.Add("X-Session-Id", currentSession);
                }
                using (var resp = (HttpWebResponse)req.GetResponse()) {
                    _lastHttpStatusCode = (int)resp.StatusCode;
                    using (var stream = resp.GetResponseStream()) {
                        if (stream == null) {
                            error = "Resposta vazia na captura.";
                            return false;
                        }
                        const int MaxScreenshotBytes = 20 * 1024 * 1024;
                        if (resp.ContentLength > MaxScreenshotBytes) {
                            error = "Captura excede o limite máximo permitido (20 MB).";
                            return false;
                        }
                        using (var ms = new MemoryStream()) {
                            byte[] buffer = new byte[32768];
                            int read;
                            long total = 0;
                            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) {
                                total += read;
                                if (total > MaxScreenshotBytes) {
                                    error = "Captura excede o limite máximo permitido (20 MB).";
                                    return false;
                                }
                                ms.Write(buffer, 0, read);
                            }
                            bytes = ms.ToArray();
                            return bytes.Length > 0;
                        }
                    }
                }
            } catch (WebException wex) {
                error = HandleWebException(wex);
                return false;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        private void AddClientIdentityHeaders(HttpWebRequest req) {
            if (req == null || _config == null || string.IsNullOrEmpty(_config.AuthToken)) return;
            req.Headers.Add("Authorization", "Bearer " + _config.AuthToken);
            if (!string.IsNullOrEmpty(_config.ClientName)) {
                req.Headers.Add("X-Client-Name", Uri.EscapeDataString(_config.ClientName));
            }
            string safeHost = SanitizeHeaderValue(Environment.MachineName);
            if (!string.IsNullOrEmpty(safeHost)) {
                req.Headers.Add("X-Client-Hostname", safeHost);
            }
            string safeWinUser = SanitizeHeaderValue(Environment.UserName);
            if (!string.IsNullOrEmpty(safeWinUser)) {
                req.Headers.Add("X-Client-Windows-User", safeWinUser);
            }
            string safeVer = SanitizeHeaderValue(AppInfo.Version);
            if (!string.IsNullOrEmpty(safeVer)) {
                req.Headers.Add("X-Client-Version", safeVer);
            }
        }

        private string SendHttp(string method, string relativePath, string body, bool auth, bool session, int timeoutMs) {
            ResetLastRequestStatus();
            string url = BaseUrl + relativePath;
            var req = (HttpWebRequest)WebRequest.Create(url);
            ConfigureTlsPinning(req);
            req.Method = method;
            req.Proxy = null;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.KeepAlive = false;

            if (auth && !string.IsNullOrEmpty(_config.AuthToken)) {
                AddClientIdentityHeaders(req);
            }
            string currentSession = _sessionId;
            if (session && !string.IsNullOrEmpty(currentSession)) {
                req.Headers.Add("X-Session-Id", currentSession);
            }

            if (!string.IsNullOrEmpty(body)) {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                req.ContentType = "application/json; charset=utf-8";
                req.ContentLength = bytes.Length;
                using (var stream = req.GetRequestStream()) {
                    stream.Write(bytes, 0, bytes.Length);
                }
            } else if (method == "POST") {
                req.ContentLength = 0;
            }

            try {
                using (var resp = (HttpWebResponse)req.GetResponse()) {
                    _lastHttpStatusCode = (int)resp.StatusCode;
                    var respStream = resp.GetResponseStream();
                    if (respStream == null) return string.Empty;
                    using (var reader = new StreamReader(respStream, Encoding.UTF8)) {
                        return reader.ReadToEnd();
                    }
                }
            } catch (WebException wex) {
                throw new Exception(HandleWebException(wex), wex);
            }
        }

        private static bool IsExplicitAuthRevokedMessage(string message) {
            if (string.IsNullOrEmpty(message)) return false;
            string lower = message.ToLowerInvariant();
            return lower.IndexOf("revogad", StringComparison.Ordinal) >= 0 ||
                   lower.IndexOf("não pareado", StringComparison.Ordinal) >= 0 ||
                   lower.IndexOf("nao pareado", StringComparison.Ordinal) >= 0 ||
                   lower.IndexOf("token inválido", StringComparison.Ordinal) >= 0 ||
                   lower.IndexOf("token invalido", StringComparison.Ordinal) >= 0;
        }

        private string HandleWebException(WebException wex) {
            if (wex != null && wex.Status == WebExceptionStatus.TrustFailure) {
                _lastErrorWasCertMismatch = true;
                return "Certificado TLS do Player divergiu do fingerprint salvo (possível alteração/reinstalação do Player).";
            }

            int statusCode = 0;
            string rawBody = null;
            using (var httpResp = wex.Response as HttpWebResponse) {
                if (httpResp != null) {
                    statusCode = (int)httpResp.StatusCode;
                    try {
                        using (var stream = httpResp.GetResponseStream()) {
                            if (stream != null) {
                                using (var reader = new StreamReader(stream, Encoding.UTF8)) {
                                    rawBody = reader.ReadToEnd();
                                }
                            }
                        }
                    } catch { }
                }
            }

            _lastHttpStatusCode = statusCode;

            string parsedError = null;
            if (!string.IsNullOrEmpty(rawBody)) {
                try {
                    var apiResp = CreateSerializer().Deserialize<ApiResponse>(rawBody);
                    if (apiResp != null) {
                        parsedError = !string.IsNullOrEmpty(apiResp.Error) ? apiResp.Error : apiResp.Message;
                    }
                } catch { }
            }

            _lastErrorWasAuthFailure = (statusCode == 401) || (statusCode == 403 && IsExplicitAuthRevokedMessage(parsedError));

            string message = !string.IsNullOrEmpty(parsedError) ? parsedError : wex.Message;
            if (statusCode == 423) {
                if (string.IsNullOrEmpty(parsedError)) {
                    message = "Sessão bloqueada ou expirada no Totem. Assuma o controle para continuar.";
                }
                bool fireSessionLost = false;
                lock (_sessionLock) {
                    if (!_isReadOnly) {
                        _sessionId = null;
                        _isReadOnly = true;
                        fireSessionLost = true;
                    }
                }
                if (fireSessionLost) {
                    Action<string> handler = SessionLost;
                    if (handler != null) {
                        try { handler(message); } catch { }
                    }
                }
            } else if (statusCode == 401) {
                lock (_sessionLock) {
                    _sessionId = null;
                }
            }

            return message;
        }
    }
}
