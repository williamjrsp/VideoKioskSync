using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class ApiRouter {
        public delegate bool StartupModeHandler(StartupModeKind mode, out string error);

        private sealed class PayloadTooLargeException : Exception {
            public PayloadTooLargeException(string message) : base(message) { }
        }

        private const int MaxJsonBodyBytes = 65536; // 64 KB
        private const long MaxUploadBytes = 4L * 1024L * 1024L * 1024L; // 4 GB
        private const int MaxTotemNameLength = 64;

        private readonly SyncConfig _config;
        private readonly PairingService _pairingService;
        private readonly SessionManager _sessionManager;
        private readonly IPlayerController _player;

        public event Action<string> TotemRenamed;
        public event Action RemoteConfigChanged;
        public event Action CloseKioskRequested;
        public event Action<string, int, bool, string> MediaUploadProgress;
        public delegate bool SelfUpdateHandler(string stagedExePath, string sha256Hex, string targetVersion, out string error);
        public SelfUpdateHandler ApplySelfUpdate { get; set; }
        public StartupModeHandler ApplyStartupModeOverride { get; set; }

        private readonly object _activeUploadLock = new object();
        private CancellationTokenSource _activeUploadCts;
        private volatile Stream _activeUploadInputStream;

        public bool CancelActiveUpload() {
            lock (_activeUploadLock) {
                if (_activeUploadCts == null) return false;
                try { _activeUploadCts.Cancel(); } catch { }
                try {
                    if (_activeUploadInputStream != null) {
                        _activeUploadInputStream.Close();
                    }
                } catch { }
                return true;
            }
        }

        public ApiRouter(
            SyncConfig config,
            PairingService pairingService,
            SessionManager sessionManager,
            IPlayerController player)
        {
            _config = config;
            _pairingService = pairingService;
            _sessionManager = sessionManager;
            _player = player;
        }

        public void HandleRequest(SimpleHttpContext context) {
            SimpleHttpRequest req = context.Request;
            SimpleHttpResponse res = context.Response;

            if (string.Equals(req.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase)) {
                res.StatusCode = 405;
                res.Close();
                return;
            }

            try {
                string path = req.Url.AbsolutePath.ToLowerInvariant().TrimEnd('/');

                // 1. Endpoints Abertos
                if (string.Equals(path, "/api/info", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetInfo(req, res);
                    return;
                }

                if (string.Equals(path, "/api/pair", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandlePair(req, res);
                    return;
                }

                // 2. Autenticação por Token (somente Header Authorization: Bearer)
                string token = ExtractBearerToken(req);
                string clientName;
                if (!_pairingService.IsTokenValid(token, out clientName)) {
                    SendJson(res, 401, new ApiResponse { Success = false, Error = "Acesso não autorizado. Token inválido ou não pareado." });
                    return;
                }

                // Identificador hash do token usado no SessionManager (compatível com paired_clients.json)
                string tokenKey = PairingService.HashToken(token);

                // 3. Gerenciamento de Sessão Exclusiva
                if (string.Equals(path, "/api/session/acquire", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleAcquireSession(req, res, token, tokenKey, clientName);
                    return;
                }

                if (string.Equals(path, "/api/session/release", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleReleaseSession(req, res, tokenKey);
                    return;
                }

                if (string.Equals(path, "/api/session/force-unlock", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    if (!_pairingService.IsPinPairedToken(token)) {
                        SendJson(res, 403, new ApiResponse {
                            Success = false,
                            Error = "Apenas dispositivos pareados via PIN podem forçar o desbloqueio da sessão."
                        });
                        return;
                    }
                    _sessionManager.ForceUnlock();
                    AuditLogger.Log("SESSION_FORCE_UNLOCK", clientName, req.RemoteIpAddress, "Desbloqueio forçado pelo Remote");
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Sessão desbloqueada com sucesso." });
                    return;
                }

                if (string.Equals(path, "/api/pair/unpair", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _sessionManager.DisconnectByTokenOrSession(null, tokenKey);
                    _sessionManager.RemoveRecentByToken(tokenKey);
                    _pairingService.RevokeToken(token);
                    AuditLogger.Log("UNPAIR", clientName, req.RemoteIpAddress, "Dispositivo despareado pelo Remote");
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Dispositivo despareado e confiança removida." });
                    return;
                }

                if (string.Equals(path, "/api/pair/clients", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    var clients = _pairingService.ListPairedClients(token);
                    SendJson(res, 200, new TrustedClientsResponse { Clients = clients });
                    return;
                }

                if (path.StartsWith("/api/pair/clients/") && req.HttpMethod == "DELETE") {
                    if (!_pairingService.IsPinPairedToken(token)) {
                        SendJson(res, 403, new ApiResponse { Success = false, Error = "Apenas dispositivos pareados via PIN podem revogar outros dispositivos." });
                        return;
                    }
                    string clientId = path.Substring("/api/pair/clients/".Length).Trim('/');
                    string revokedHash;
                    string revokedName;
                    if (_pairingService.RevokeClientById(clientId, out revokedHash, out revokedName)) {
                        if (!string.IsNullOrEmpty(revokedHash)) {
                            _sessionManager.DisconnectByTokenOrSession(null, revokedHash);
                            _sessionManager.RemoveRecentByToken(revokedHash);
                        }
                        AuditLogger.Log("CLIENT_REVOKED", clientName, req.RemoteIpAddress, "Revogado dispositivo: " + (revokedName ?? clientId));
                        SendJson(res, 200, new ApiResponse { Success = true, Message = "Dispositivo revogado com sucesso." });
                    } else {
                        SendJson(res, 404, new ApiResponse { Success = false, Error = "Dispositivo confiado não encontrado." });
                    }
                    return;
                }

                if (string.Equals(path, "/api/audit", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    int limit = 100;
                    int parsedLimit;
                    string rawLimit = req.QueryString != null ? req.QueryString["limit"] : null;
                    if (!string.IsNullOrEmpty(rawLimit) && int.TryParse(rawLimit, out parsedLimit)) {
                        limit = parsedLimit;
                    }
                    SendJson(res, 200, new AuditLogResponse { Entries = AuditLogger.ReadRecent(limit) });
                    return;
                }

                if (string.Equals(path, "/api/pair/fixed-password", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetFixedPassword(req, res, token);
                    return;
                }

                if (string.Equals(path, "/api/pair/renew-fixed-password", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleRenewFixedPassword(req, res, token);
                    return;
                }

                // 4. Endpoints de Consulta e Telemetria (Acessíveis pelo Operador Ativo e por Clientes Observadores)
                if (string.Equals(path, "/api/status", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleStatus(req, res, token, tokenKey);
                    return;
                }

                if (string.Equals(path, "/api/config", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetConfig(res);
                    return;
                }

                if (string.Equals(path, "/api/config/updates", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetUpdateConfig(res);
                    return;
                }

                if (string.Equals(path, "/api/folder", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetFolder(res);
                    return;
                }

                if (string.Equals(path, "/api/media", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetMedia(res);
                    return;
                }

                if (string.Equals(path, "/api/media/file", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetMediaFile(req, res);
                    return;
                }

                if (string.Equals(path, "/api/displays", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    SendJson(res, 200, new DisplaysResponse {
                        SelectedDisplayIndex = _config.TargetDisplayIndex,
                        Displays = DisplayHelper.GetDisplays()
                    });
                    return;
                }

                if (string.Equals(path, "/api/control/screenshot", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    byte[] jpg = _player != null ? _player.CaptureScreenshot() : null;
                    if (jpg == null || jpg.Length == 0) {
                        SendJson(res, 503, new ApiResponse { Success = false, Error = "Não foi possível capturar a tela do Player." });
                        return;
                    }
                    res.Headers.Add("Cache-Control", "no-store");
                    res.SendBytes(jpg, "image/jpeg");
                    return;
                }

                if (string.Equals(path, "/api/system/remote-package", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetRemotePackage(res);
                    return;
                }

                if (string.Equals(path, "/api/control/alerts", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    SendJson(res, 200, new ScheduledAlertsResponse {
                        ActiveAlert = _player != null ? _player.GetActiveAlert() : null,
                        ScheduledAlerts = ScheduledAlertStore.ListAll(),
                        QueuedAlerts = _player != null ? _player.GetQueuedAlerts() : new List<EmergencyAlertRequest>()
                    });
                    return;
                }

                // 5. Validação de Sessão EXCLUSIVA (vinculada ao token autenticado) para Controle e Modificação
                string sessionId = ExtractSessionId(req);
                string sessionError;
                if (!_sessionManager.ValidateSession(sessionId, tokenKey, out sessionError)) {
                    SendJson(res, 423, new ApiResponse { Success = false, Error = sessionError });
                    return;
                }

                // 6. Roteamento de Ações de Controle, Navegação e Modificação (Operador Exclusivo)
                if (string.Equals(path, "/api/folder/browse", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleBrowseFolder(req, res);
                } else if (string.Equals(path, "/api/totem/rename", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleRenameTotem(req, res);
                } else if (string.Equals(path, "/api/config/startup", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetStartupMode(req, res);
                } else if (string.Equals(path, "/api/config/loop", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetLoopMode(req, res);
                } else if (string.Equals(path, "/api/config/image-duration", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetImageDuration(req, res);
                } else if (string.Equals(path, "/api/config/display", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetDisplay(req, res);
                } else if (string.Equals(path, "/api/config/updates", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetUpdateConfig(req, res);
                } else if (string.Equals(path, "/api/config/weather", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetWeatherConfig(req, res);
                } else if (string.Equals(path, "/api/config/rss", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetRssConfig(req, res);
                } else if (string.Equals(path, "/api/config/layout", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetLayoutConfig(req, res);
                } else if (string.Equals(path, "/api/folder", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetFolder(req, res);
                } else if (string.Equals(path, "/api/media/upload", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleUploadMedia(req, res, sessionId, tokenKey);
                } else if (string.Equals(path, "/api/media/order", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetMediaOrder(req, res);
                } else if (string.Equals(path, "/api/media/toggle", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleToggleMedia(req, res);
                } else if (string.Equals(path, "/api/media/schedule", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetMediaSchedule(req, res);
                } else if (path.StartsWith("/api/media/") && req.HttpMethod == "DELETE") {
                    string filename = req.Url.AbsolutePath.Substring("/api/media/".Length);
                    HandleDeleteMedia(req, filename, res);
                } else if (string.Equals(path, "/api/control/alert", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandlePostAlert(req, res);
                } else if (string.Equals(path, "/api/control/alert", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "DELETE") {
                    HandleClearAlert(req, res);
                } else if (path.StartsWith("/api/control/alerts/") && req.HttpMethod == "DELETE") {
                    string alertId = req.Url.AbsolutePath.Substring("/api/control/alerts/".Length).Trim('/');
                    HandleCancelScheduledAlert(alertId, req, res);
                } else if (string.Equals(path, "/api/control/play", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _player.Play();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Play executado." });
                } else if (string.Equals(path, "/api/control/pause", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _player.Pause();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Pause executado." });
                } else if (string.Equals(path, "/api/control/stop", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _player.Stop();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Stop executado." });
                } else if (string.Equals(path, "/api/control/next", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _player.PlayNext();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Próximo executado." });
                } else if (string.Equals(path, "/api/control/prev", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _player.PlayPrevious();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Anterior executado." });
                } else if (string.Equals(path, "/api/control/select", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSelectMedia(req, res);
                } else if (string.Equals(path, "/api/control/mute", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleMute(req, res);
                } else if (string.Equals(path, "/api/control/close-kiosk", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    Action handler = CloseKioskRequested;
                    if (handler != null) handler();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Tela cheia fechada." });
                } else if (string.Equals(path, "/api/control/open-kiosk", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _player.Play();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Tela cheia aberta." });
                } else if (string.Equals(path, "/api/control/open-standby", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _player.OpenStandby();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Modo de espera aberto." });
                } else if (string.Equals(path, "/api/control/restart", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleRestartPlayer(req, res);
                } else if (string.Equals(path, "/api/system/update", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSystemUpdate(req, res, sessionId, tokenKey);
                } else if (string.Equals(path, "/api/system/update/check-github", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleCheckGithubUpdate(res);
                } else if (string.Equals(path, "/api/system/remote-cache", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleUploadRemoteCache(req, res, sessionId, tokenKey);
                } else {
                    SendJson(res, 404, new ApiResponse { Success = false, Error = "Rota não encontrada." });
                }
            } catch (PayloadTooLargeException ex) {
                SendJson(res, 413, new ApiResponse { Success = false, Error = ex.Message });
            } catch {
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Erro interno ao processar a requisição." });
            }
        }

        private void HandleGetInfo(SimpleHttpRequest req, SimpleHttpResponse res) {
            SessionSnapshot snap = _sessionManager.GetSnapshot();
            string nonce = (req != null && req.QueryString != null) ? req.QueryString["nonce"] : null;
            string proofHmac = null;
            if (!string.IsNullOrEmpty(nonce) && nonce.Length <= 64 && !string.IsNullOrEmpty(_config.DiscoveryProofKey)) {
                proofHmac = ComputeDiscoveryProofHmac(_config.DiscoveryProofKey, _config.TotemId, nonce);
            }
            string remotePkgPath, remotePkgVer, remotePkgSha, remotePkgSig;
            bool hasRemotePkg = TryGetBestRemotePackage(out remotePkgPath, out remotePkgVer, out remotePkgSha, out remotePkgSig);

            var info = new InfoResponse {
                TotemId = _config.TotemId,
                TotemName = _config.TotemName,
                Version = AppInfo.Version,
                HttpPort = _config.EffectiveHttpPort,
                IsSessionActive = snap.IsSessionActive,
                HasPairedClients = _pairingService.HasPairedClients(),
                HasFixedPassword = _config.HasFixedPassword,
                ProofHmac = proofHmac,
                CertFingerprint = _config.RuntimeCertFingerprint,
                ProcessInstanceId = AppInfo.ProcessInstanceId,
                LastUpdateStatus = AppInfo.LastUpdateStatus,
                LastUpdateVersion = AppInfo.LastUpdateVersion,
                LastUpdateError = AppInfo.LastUpdateError,
                HasRemotePackage = hasRemotePkg,
                RemotePackageVersion = hasRemotePkg ? remotePkgVer : string.Empty
            };
            SendJson(res, 200, info);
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

        private void HandlePair(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            PairRequest pairReq;
            if (!TryDeserialize<PairRequest>(body, out pairReq) || pairReq == null ||
                (string.IsNullOrEmpty(pairReq.Pin) && string.IsNullOrEmpty(pairReq.FixedPassword))) {
                SendJson(res, 400, new PairResponse { Success = false, Error = "PIN ou senha fixa obrigatório." });
                return;
            }

            string token, error;
            bool ok = !string.IsNullOrEmpty(pairReq.FixedPassword)
                ? _pairingService.ValidateFixedPasswordAndPair(_config, pairReq.FixedPassword, pairReq.ClientName, req.RemoteIpAddress, out token, out error)
                : _pairingService.ValidatePinAndPair(pairReq.Pin, pairReq.ClientName, req.RemoteIpAddress, out token, out error);

            if (ok) {
                string pairMethod = !string.IsNullOrEmpty(pairReq.FixedPassword) ? "Senha Fixa" : "PIN";
                LogRemoteAudit(req, "PAREAMENTO_OK", "OK", _config.TotemName, 0,
                    !string.IsNullOrEmpty(pairReq.FixedPassword) ? "Pareado via senha fixa" : "Pareado via PIN",
                    pairReq.ClientName, pairReq.WindowsUser, pairReq.Hostname, pairReq.ClientVersion, pairMethod);
                SendJson(res, 200, new PairResponse {
                    Success = true,
                    Token = token,
                    TotemId = _config.TotemId,
                    TotemName = _config.TotemName,
                    ProofKey = _config.DiscoveryProofKey,
                    CertFingerprint = _config.RuntimeCertFingerprint
                });
            } else {
                string pairMethod = !string.IsNullOrEmpty(pairReq.FixedPassword) ? "Senha Fixa" : "PIN";
                LogRemoteAudit(req, "PAREAMENTO_FALHA", "REJECTED", _config.TotemName, 0,
                    error ?? "Falha no pareamento",
                    pairReq.ClientName, pairReq.WindowsUser, pairReq.Hostname, pairReq.ClientVersion, pairMethod);
                bool isLockedOut = !string.IsNullOrEmpty(error) &&
                    error.IndexOf("Muitas tentativas", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isLockedOut) {
                    res.Headers.Add("Retry-After", "120");
                    SendJson(res, 429, new PairResponse { Success = false, Error = error });
                } else {
                    SendJson(res, 400, new PairResponse { Success = false, Error = error });
                }
            }
        }

        private void HandleSetFixedPassword(SimpleHttpRequest req, SimpleHttpResponse res, string token) {
            if (!_pairingService.IsPinPairedToken(token)) {
                SendJson(res, 403, new ApiResponse {
                    Success = false,
                    Error = "Para definir ou alterar a senha fixa, pareie primeiro usando o PIN de 4 dígitos."
                });
                return;
            }
            string body = ReadBody(req);
            SetFixedPasswordRequest pwdReq;
            if (!TryDeserialize<SetFixedPasswordRequest>(body, out pwdReq)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Payload JSON inválido." });
                return;
            }
            string pwd = pwdReq != null ? pwdReq.FixedPassword : null;
            string error;
            if (_pairingService.SetFixedPassword(_config, pwd, token, out error)) {
                AuditLogger.Log("FIXED_PWD_SET", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Senha fixa definida/atualizada");
                SendJson(res, 200, new ApiResponse {
                    Success = true,
                    Message = string.Format("Senha fixa salva com sucesso (validade de {0} dias).", AppInfo.FixedPasswordTokenValidityDays)
                });
            } else {
                SendJson(res, 400, new ApiResponse { Success = false, Error = error ?? "Senha fixa inválida." });
            }
        }

        private void HandleRenewFixedPassword(SimpleHttpRequest req, SimpleHttpResponse res, string token) {
            string body = ReadBody(req);
            SetFixedPasswordRequest pwdReq;
            if (!TryDeserialize<SetFixedPasswordRequest>(body, out pwdReq)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Payload JSON inválido." });
                return;
            }
            string pwd = pwdReq != null ? pwdReq.FixedPassword : null;
            string newExpiresAt;
            string error;
            if (_pairingService.RenewTokenWithFixedPassword(_config, token, pwd, req.RemoteIpAddress, out newExpiresAt, out error)) {
                AuditLogger.Log("FIXED_PWD_RENEW", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Novo vencimento: " + newExpiresAt);
                SendJson(res, 200, new ApiResponse {
                    Success = true,
                    Message = string.Format("Senha fixa revalidada! Novo vencimento em {0} (+{1} dias).", newExpiresAt, AppInfo.FixedPasswordTokenValidityDays)
                });
            } else {
                SendJson(res, 400, new ApiResponse { Success = false, Error = error ?? "Falha ao renovar com senha fixa." });
            }
        }

        private void HandleAcquireSession(SimpleHttpRequest req, SimpleHttpResponse res, string token, string tokenKey, string clientName) {
            string body = ReadBody(req);
            SessionRequest sessReq = null;
            if (!string.IsNullOrWhiteSpace(body)) {
                if (!TryDeserialize<SessionRequest>(body, out sessReq)) {
                    SendJson(res, 400, new SessionResponse { Success = false, IsReadOnly = true, Error = "Payload JSON inválido." });
                    return;
                }
            }

            string effectiveName = (sessReq != null && !string.IsNullOrEmpty(sessReq.ClientName)) ? sessReq.ClientName.Trim() : clientName;
            string hostname = sessReq != null ? sessReq.Hostname : null;
            string existingSessionId = sessReq != null && !string.IsNullOrEmpty(sessReq.SessionId) ? sessReq.SessionId : ExtractSessionId(req);
            string remoteIp = req.RemoteIpAddress;

            string sessionId, error;
            bool isReadOnly;
            int queuePos;
            if (_sessionManager.TryAcquireQueuedSession(tokenKey, effectiveName, hostname, remoteIp, existingSessionId, out sessionId, out isReadOnly, out queuePos, out error)) {
                _pairingService.TouchClientActivity(token, remoteIp);
                LogRemoteAudit(req, "CONEXAO_ENTRADA", "OK", _config.TotemName, 0,
                    isReadOnly ? "Conectado como Observador" : "Sessão exclusiva adquirida",
                    effectiveName,
                    sessReq != null ? sessReq.WindowsUser : null,
                    hostname,
                    sessReq != null ? sessReq.ClientVersion : null);
                int tokenRemainingDays;
                int tokenRemainingHours;
                string tokenExpiresAt;
                _pairingService.TrySlidingRenewToken(token, out tokenRemainingDays, out tokenRemainingHours, out tokenExpiresAt);
                SessionSnapshot snap = _sessionManager.GetSnapshot();

                if (!isReadOnly) {
                    SendJson(res, 200, new SessionResponse {
                        Success = true,
                        SessionId = sessionId,
                        IsReadOnly = false,
                        TimeoutSeconds = AppInfo.SessionTimeoutSeconds,
                        SessionRemainingSeconds = snap.SessionRemainingSeconds,
                        TokenRemainingDays = tokenRemainingDays,
                        TokenRemainingHours = tokenRemainingHours,
                        TokenExpiresAt = tokenExpiresAt,
                        QueuePosition = queuePos,
                        ConnectedCount = snap.ConnectedCount,
                        MaxConnections = AppInfo.MaxConcurrentConnections,
                        PriorityGraceRemainingSeconds = snap.PriorityGraceRemainingSeconds,
                        IsInPriorityGrace = snap.IsInPriorityGrace,
                        ActiveClientName = snap.ActiveClientName,
                        ActiveClientHostname = snap.ActiveClientHostname,
                        ActiveClientIp = snap.ActiveClientIp,
                        Message = "Sessão de controle exclusiva adquirida com sucesso."
                    });
                } else {
                    SendJson(res, 200, new SessionResponse {
                        Success = true,
                        SessionId = sessionId,
                        IsReadOnly = true,
                        TimeoutSeconds = AppInfo.SessionTimeoutSeconds,
                        SessionRemainingSeconds = snap.SessionRemainingSeconds,
                        TokenRemainingDays = tokenRemainingDays,
                        TokenRemainingHours = tokenRemainingHours,
                        TokenExpiresAt = tokenExpiresAt,
                        QueuePosition = queuePos,
                        ConnectedCount = snap.ConnectedCount,
                        MaxConnections = AppInfo.MaxConcurrentConnections,
                        PriorityGraceRemainingSeconds = snap.PriorityGraceRemainingSeconds,
                        IsInPriorityGrace = snap.IsInPriorityGrace,
                        ActiveClientName = snap.ActiveClientName,
                        ActiveClientHostname = snap.ActiveClientHostname,
                        ActiveClientIp = snap.ActiveClientIp,
                        Message = snap.PriorityGraceRemainingSeconds > 0
                            ? string.Format("Modo Observador ({0}º da fila). Aguardando reconexão prioritária ({1}s).", queuePos, snap.PriorityGraceRemainingSeconds)
                            : string.Format("Modo Observador ({0}º da fila). '{1}' está no controle.", queuePos, snap.ActiveClientName)
                    });
                }
            } else {
                int tokenRemainingDays;
                int tokenRemainingHours;
                string tokenExpiresAt;
                _pairingService.GetTokenValidity(token, out tokenRemainingDays, out tokenRemainingHours, out tokenExpiresAt);
                SessionSnapshot snap = _sessionManager.GetSnapshot();
                SendJson(res, 429, new SessionResponse {
                    Success = false,
                    IsReadOnly = true,
                    ConnectedCount = snap.ConnectedCount,
                    MaxConnections = AppInfo.MaxConcurrentConnections,
                    TokenRemainingDays = tokenRemainingDays,
                    TokenRemainingHours = tokenRemainingHours,
                    TokenExpiresAt = tokenExpiresAt,
                    Error = error ?? "Não foi possível conectar ao Totem."
                });
            }
        }

        private void HandleReleaseSession(SimpleHttpRequest req, SimpleHttpResponse res, string tokenKey) {
            string sessionId = ExtractSessionId(req);
            LogRemoteAudit(req, "CONEXAO_SAIDA", "OK", _config.TotemName, 0, "Sessão encerrada pelo Remote");
            _sessionManager.ReleaseSession(sessionId, tokenKey);
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Sessão liberada." });
        }

        private void HandleRenameTotem(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            RenameTotemRequest renameReq;
            if (!TryDeserialize<RenameTotemRequest>(body, out renameReq) || renameReq == null || string.IsNullOrWhiteSpace(renameReq.NewName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nova identificação não informada." });
                return;
            }
            string cleanName = renameReq.NewName.Trim();
            if (cleanName.Length > MaxTotemNameLength) {
                SendJson(res, 400, new ApiResponse {
                    Success = false,
                    Error = string.Format("A identificação do Totem deve ter no máximo {0} caracteres.", MaxTotemNameLength)
                });
                return;
            }
            _config.TotemName = cleanName;
            _config.Save();
            LogRemoteAudit(req, "RENOMEAR_PLAYER", "OK", cleanName, 0, "Player renomeado para: " + cleanName);
            var renamedHandler = TotemRenamed;
            if (renamedHandler != null) {
                try { renamedHandler(cleanName); } catch { }
            }
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Identificação do Totem atualizada para: " + cleanName });
        }

        private void HandleStatus(SimpleHttpRequest req, SimpleHttpResponse res, string token, string tokenKey) {
            string sessionId = ExtractSessionId(req);
            string hdrName = req.Headers["X-Client-Name"];
            string hdrHost = req.Headers["X-Client-Hostname"];
            if (!string.IsNullOrEmpty(hdrName)) {
                try { hdrName = Uri.UnescapeDataString(hdrName); } catch { }
            }

            int queuePos;
            int sessionRemainingSec;
            int connectedCount;
            string promotedSessionId;
            bool isSessionOwner = _sessionManager.HeartbeatConnection(
                sessionId, tokenKey, hdrName, hdrHost, req.RemoteIpAddress,
                out queuePos, out sessionRemainingSec, out connectedCount, out promotedSessionId);
            _pairingService.TouchClientActivity(token, req.RemoteIpAddress);

            SessionSnapshot snap = _sessionManager.GetSnapshot();

            int tokenRemainingDays;
            int tokenRemainingHours;
            string tokenExpiresAt;
            _pairingService.GetTokenValidity(token, out tokenRemainingDays, out tokenRemainingHours, out tokenExpiresAt);

            StatusResponse status = _player.GetStatus();
            if (status == null) status = new StatusResponse();
            status.TotemName = _config.TotemName;
            status.ActiveClientName = snap.ActiveClientName;
            status.ActiveClientHostname = snap.ActiveClientHostname;
            status.ActiveClientIp = snap.ActiveClientIp;
            status.HasActiveSession = snap.IsSessionActive;
            status.IsSessionOwner = isSessionOwner;
            status.SessionRemainingSeconds = sessionRemainingSec;
            status.TokenRemainingDays = tokenRemainingDays;
            status.TokenRemainingHours = tokenRemainingHours;
            status.TokenExpiresAt = tokenExpiresAt;
            status.QueuePosition = queuePos;
            status.ConnectedCount = connectedCount;
            status.MaxConnections = AppInfo.MaxConcurrentConnections;
            status.PriorityGraceRemainingSeconds = snap.PriorityGraceRemainingSeconds;
            status.IsInPriorityGrace = snap.IsInPriorityGrace;
            status.HasFixedPassword = _config.HasFixedPassword;
            status.CanSetFixedPassword = _pairingService.IsPinPairedToken(token);
            status.PromotedSessionId = promotedSessionId;
            status.StartupMode = _config.StartupMode.ToString();
            status.PlaylistMode = _config.PlaylistMode;
            status.LoopSingle = _config.LoopSingle;
            status.LoopMode = _config.PlaylistMode ? "playlist" : "single";
            status.ImageDisplaySeconds = _config.ImageDisplaySeconds;
            status.IsMuted = _config.Muted;
            if (status.UptimeSeconds <= 0) status.UptimeSeconds = AppInfo.ProcessUptimeSeconds;
            if (status.DiskFreeBytes <= 0 && status.DiskTotalBytes <= 0) {
                long df, dt;
                DisplayHelper.GetDiskFreeBytes(_config.FolderPath, out df, out dt);
                status.DiskFreeBytes = df;
                status.DiskTotalBytes = dt;
            }
            status.SelectedDisplayIndex = _config.TargetDisplayIndex;
            if (status.DisplayCount <= 0 || string.IsNullOrEmpty(status.DisplayResolution)) {
                var displays = DisplayHelper.GetDisplays();
                status.DisplayCount = displays.Count;
                bool fb;
                int effIdx = DisplayHelper.ResolveEffectiveDisplayIndex(_config.TargetDisplayIndex, out fb);
                for (int i = 0; i < displays.Count; i++) {
                    if (displays[i].Index == effIdx) {
                        status.DisplayResolution = string.Format("{0}x{1}", displays[i].Width, displays[i].Height);
                        break;
                    }
                }
            }
            string statusFolder = !string.IsNullOrEmpty(status.FolderPath) ? status.FolderPath : _config.FolderPath;
            status.FolderEmptyWarning = status.MediaCount == 0 && !string.IsNullOrEmpty(statusFolder);
            status.ScheduledAlertCount = ScheduledAlertStore.ListAll().Count;
            if (string.IsNullOrEmpty(status.ActiveAlertTitle) && _player != null) {
                var activeAlert = _player.GetActiveAlert();
                if (activeAlert != null) {
                    status.ActiveAlertTitle = !string.IsNullOrEmpty(activeAlert.Title)
                        ? activeAlert.Title
                        : (activeAlert.Message ?? string.Empty);
                    status.ActiveAlertMode = activeAlert.Mode ?? string.Empty;
                }
            }
            SendJson(res, 200, status);
        }

        private void HandleGetConfig(SimpleHttpResponse res) {
            var cfg = new TotemConfigResponse {
                TotemId = _config.TotemId,
                TotemName = _config.TotemName,
                StartupMode = _config.StartupMode.ToString(),
                PlaylistMode = _config.PlaylistMode,
                LoopSingle = _config.LoopSingle,
                ImageDisplaySeconds = _config.ImageDisplaySeconds,
                ImageDurations = _config.GetImageDurationsSnapshot(),
                Muted = _config.Muted,
                FolderPath = _config.FolderPath,
                LastVideoPath = _config.LastVideoPath,
                TargetDisplayIndex = _config.TargetDisplayIndex,
                AutoCheckUpdates = _config.AutoCheckUpdates != false,
                AutoInstallOffHours = _config.AutoInstallOffHours,
                AutoInstallTime = SharedGitHubUpdateService.NormalizeInstallTime(_config.AutoInstallTime),
                WeatherEnabled = _config.WeatherEnabled != false,
                WeatherShowCity = _config.WeatherShowCity,
                WeatherMode = string.Equals(_config.WeatherMode, "manual", StringComparison.OrdinalIgnoreCase) ? "manual" : "ip",
                WeatherCity = _config.WeatherCity ?? string.Empty,
                WeatherRefreshMinutes = _config.WeatherRefreshMinutes >= 15 ? _config.WeatherRefreshMinutes : 30,
                TickerSpeed = string.IsNullOrWhiteSpace(_config.TickerSpeed) ? "normal" : _config.TickerSpeed,
                RssEnabled = _config.RssEnabled,
                RssRefreshMinutes = _config.RssRefreshMinutes >= 15 ? _config.RssRefreshMinutes : 30,
                RssMaxItemsPerFeed = _config.RssMaxItemsPerFeed >= 1 ? _config.RssMaxItemsPerFeed : 8,
                RssAlertPasses = _config.RssAlertPasses >= 1 ? Math.Min(10, _config.RssAlertPasses) : 1,
                RssHeadlinesPerCycle = _config.RssHeadlinesPerCycle >= 1 ? Math.Min(10, _config.RssHeadlinesPerCycle) : 3,
                RssFeeds = _config.RssFeeds ?? new List<RssFeedItem>(),
                ScreenLayout = ScreenLayoutHelper.Normalize(_config.ScreenLayout),
                RssShowQrCode = _config.RssShowQrCode,
                LayoutExtraText = _config.LayoutExtraText ?? string.Empty,
                LayoutAlwaysShowWeather = _config.LayoutAlwaysShowWeather
            };
            SendJson(res, 200, cfg);
        }

        private void HandleGetUpdateConfig(SimpleHttpResponse res) {
            SendJson(res, 200, new UpdateConfigResponse {
                Success = true,
                AutoCheckUpdates = _config.AutoCheckUpdates != false,
                AutoInstallOffHours = _config.AutoInstallOffHours,
                AutoInstallTime = SharedGitHubUpdateService.NormalizeInstallTime(_config.AutoInstallTime)
            });
        }

        private void HandleSetWeatherConfig(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            WeatherConfigRequest wReq;
            if (!TryDeserialize<WeatherConfigRequest>(body, out wReq) || wReq == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Configuração de clima inválida." });
                return;
            }
            string newMode = string.Equals(wReq.WeatherMode, "manual", StringComparison.OrdinalIgnoreCase) ? "manual" : "ip";
            string newCity = (wReq.WeatherCity ?? string.Empty).Trim();
            bool modeChanged = !string.Equals(_config.WeatherMode, newMode, StringComparison.OrdinalIgnoreCase);
            bool cityChanged = !string.Equals(_config.WeatherCity, newCity, StringComparison.OrdinalIgnoreCase);
            _config.WeatherEnabled = wReq.WeatherEnabled;
            _config.WeatherShowCity = wReq.WeatherShowCity;
            _config.WeatherMode = newMode;
            _config.WeatherCity = newCity;
            if (modeChanged || cityChanged) {
                _config.WeatherLat = 0;
                _config.WeatherLon = 0;
            }
            _config.WeatherRefreshMinutes = Math.Max(15, Math.Min(180, wReq.WeatherRefreshMinutes > 0 ? wReq.WeatherRefreshMinutes : 30));
            if (!string.IsNullOrWhiteSpace(wReq.TickerSpeed)) {
                string spd = wReq.TickerSpeed.Trim().ToLowerInvariant();
                _config.TickerSpeed = (spd == "slow" || spd == "fast") ? spd : "normal";
            }
            _config.Save();

            var cfgHandler = RemoteConfigChanged;
            if (cfgHandler != null) {
                try { cfgHandler(); } catch { }
            }

            SendJson(res, 200, new ApiResponse { Success = true, Message = "Configuração de clima atualizada." });
        }

        private void HandleSetRssConfig(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            RssConfigRequest rReq;
            if (!TryDeserialize<RssConfigRequest>(body, out rReq) || rReq == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Configuração de RSS inválida." });
                return;
            }
            _config.RssEnabled = rReq.RssEnabled;
            _config.RssRefreshMinutes = Math.Max(15, Math.Min(180, rReq.RssRefreshMinutes > 0 ? rReq.RssRefreshMinutes : 30));
            _config.RssMaxItemsPerFeed = Math.Max(1, Math.Min(20, rReq.RssMaxItemsPerFeed > 0 ? rReq.RssMaxItemsPerFeed : 8));
            _config.RssAlertPasses = Math.Max(1, Math.Min(10, rReq.RssAlertPasses > 0 ? rReq.RssAlertPasses : 1));
            _config.RssHeadlinesPerCycle = Math.Max(1, Math.Min(10, rReq.RssHeadlinesPerCycle > 0 ? rReq.RssHeadlinesPerCycle : 3));
            _config.RssFeeds = rReq.RssFeeds ?? new List<RssFeedItem>();
            _config.Save();

            var cfgHandler = RemoteConfigChanged;
            if (cfgHandler != null) {
                try { cfgHandler(); } catch { }
            }

            SendJson(res, 200, new ApiResponse { Success = true, Message = "Configuração de RSS atualizada." });
        }

        private void HandleSetLayoutConfig(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            LayoutConfigRequest lReq;
            if (!TryDeserialize<LayoutConfigRequest>(body, out lReq) || lReq == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Configuração de layout inválida." });
                return;
            }
            string extra = (lReq.LayoutExtraText ?? string.Empty).Trim();
            if (extra.Length > 140) extra = extra.Substring(0, 140).TrimEnd();
            _config.ScreenLayout = ScreenLayoutHelper.Normalize(lReq.ScreenLayout);
            _config.RssShowQrCode = lReq.RssShowQrCode;
            _config.LayoutExtraText = extra;
            _config.LayoutAlwaysShowWeather = lReq.LayoutAlwaysShowWeather;
            _config.Save();

            var cfgHandler = RemoteConfigChanged;
            if (cfgHandler != null) {
                try { cfgHandler(); } catch { }
            }

            SendJson(res, 200, new ApiResponse { Success = true, Message = "Layout da tela atualizado." });
        }

        private void HandleSetUpdateConfig(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            UpdateConfigRequest updReq;
            if (!TryDeserialize<UpdateConfigRequest>(body, out updReq) || updReq == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Configuração de atualização inválida." });
                return;
            }

            int h, m;
            if (!string.IsNullOrWhiteSpace(updReq.AutoInstallTime) &&
                !SharedGitHubUpdateService.IsValidInstallTime(updReq.AutoInstallTime, out h, out m)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Horário inválido. Use o formato HH:mm (ex.: 03:00)." });
                return;
            }

            _config.AutoCheckUpdates = updReq.AutoCheckUpdates;
            _config.AutoInstallOffHours = updReq.AutoInstallOffHours;
            _config.AutoInstallTime = SharedGitHubUpdateService.NormalizeInstallTime(updReq.AutoInstallTime);
            _config.Save();

            AuditLogger.Log(
                "CONFIG_UPDATES",
                _sessionManager.ActiveClientName,
                req.RemoteIpAddress,
                string.Format("AutoCheck={0}, OffHours={1}, Time={2}",
                    _config.AutoCheckUpdates != false,
                    _config.AutoInstallOffHours,
                    _config.AutoInstallTime));

            var cfgHandler = RemoteConfigChanged;
            if (cfgHandler != null) {
                try { cfgHandler(); } catch { }
            }

            SendJson(res, 200, new ApiResponse {
                Success = true,
                Message = "Configurações de atualização salvas."
            });
        }

        private void HandleSetDisplay(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SetDisplayRequest dispReq;
            if (!TryDeserialize<SetDisplayRequest>(body, out dispReq) || dispReq == null || dispReq.DisplayIndex < -1) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Índice de monitor inválido." });
                return;
            }
            _config.TargetDisplayIndex = dispReq.DisplayIndex;
            _config.Save();
            if (_player != null) {
                _player.SetTargetDisplay(dispReq.DisplayIndex);
            }
            AuditLogger.Log("CONFIG_MONITOR", _sessionManager.ActiveClientName, req.RemoteIpAddress, "TargetDisplayIndex=" + dispReq.DisplayIndex);
            var cfgHandler = RemoteConfigChanged;
            if (cfgHandler != null) {
                try { cfgHandler(); } catch { }
            }
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Monitor alvo atualizado." });
        }

        private void HandleSetLoopMode(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SetLoopModeRequest loopReq;
            if (!TryDeserialize<SetLoopModeRequest>(body, out loopReq) || loopReq == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Parâmetros de repetição inválidos." });
                return;
            }
            bool playlistMode = loopReq.PlaylistMode;
            if (!string.IsNullOrEmpty(loopReq.LoopMode)) {
                playlistMode = string.Equals(loopReq.LoopMode, "playlist", StringComparison.OrdinalIgnoreCase);
            }
            _config.PlaylistMode = playlistMode;
            _config.Save();
            LogRemoteAudit(req, "CONFIG_TEMPO_IMAGEM", "OK", _config.TotemName, 0,
                string.Format("Padrão {0}s", _config.ImageDisplaySeconds));
            var cfgChanged = RemoteConfigChanged;
            if (cfgChanged != null) {
                try { cfgChanged(); } catch { }
            }
            SendJson(res, 200, new ApiResponse {
                Success = true,
                Message = playlistMode ? "Modo de Repetição: Conteúdo da Pasta." : "Modo de Repetição: Arquivo Selecionado."
            });
        }

        private void HandleSetImageDuration(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SetImageDurationRequest durReq;
            if (!TryDeserialize<SetImageDurationRequest>(body, out durReq) || durReq == null ||
                durReq.ImageDisplaySeconds < AppInfo.MinImageDurationSeconds ||
                durReq.ImageDisplaySeconds > AppInfo.MaxImageDurationSeconds) {
                SendJson(res, 400, new ApiResponse {
                    Success = false,
                    Error = string.Format("Informe um tempo padrão entre {0} e {1} segundos.",
                        AppInfo.MinImageDurationSeconds, AppInfo.MaxImageDurationSeconds)
                });
                return;
            }
            _config.ImageDisplaySeconds = durReq.ImageDisplaySeconds;
            if (durReq.ImageDurations != null) {
                _config.UpdateImageDurations(durReq.ImageDurations);
            }
            _config.Save();
            LogRemoteAudit(req, "CONFIG_TEMPO_IMAGEM", "OK", _config.TotemName, 0,
                string.Format("Padrão {0}s", _config.ImageDisplaySeconds));
            var cfgChanged = RemoteConfigChanged;
            if (cfgChanged != null) {
                try { cfgChanged(); } catch { }
            }
            SendJson(res, 200, new ApiResponse {
                Success = true,
                Message = string.Format("Tempo de exibição das imagens atualizado (padrão {0}s).", _config.ImageDisplaySeconds)
            });
        }

        private void HandleSetStartupMode(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SetStartupModeRequest startupReq;
            if (!TryDeserialize<SetStartupModeRequest>(body, out startupReq) || startupReq == null || string.IsNullOrWhiteSpace(startupReq.StartupMode)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Modo de inicialização não informado." });
                return;
            }

            StartupModeKind targetMode;
            string m = startupReq.StartupMode.Trim();
            if (string.Equals(m, "Kiosk", StringComparison.OrdinalIgnoreCase)) {
                targetMode = StartupModeKind.Kiosk;
            } else if (string.Equals(m, "Task", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(m, "Desktop", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(m, "AreaDeTrabalho", StringComparison.OrdinalIgnoreCase)) {
                targetMode = StartupModeKind.Task;
            } else if (string.Equals(m, "Normal", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(m, "Off", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(m, "Desligado", StringComparison.OrdinalIgnoreCase)) {
                targetMode = StartupModeKind.Normal;
            } else {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Modo de inicialização inválido. Use Normal, Kiosk ou Task." });
                return;
            }

            string err;
            StartupModeHandler handler = ApplyStartupModeOverride != null ? ApplyStartupModeOverride : new StartupModeHandler(StartupEngine.ApplyStartupMode);
            if (handler(targetMode, out err)) {
                _config.StartupMode = targetMode;
                _config.Save();
                LogRemoteAudit(req, "CONFIG_INICIALIZACAO", "OK", targetMode.ToString(), 0,
                    "Modo de inicialização alterado para: " + targetMode.ToString());
                var cfgChanged = RemoteConfigChanged;
                if (cfgChanged != null) {
                    try { cfgChanged(); } catch { }
                }
                SendJson(res, 200, new ApiResponse {
                    Success = true,
                    Message = string.Format("Modo de inicialização do Totem alterado para: {0}", targetMode)
                });
            } else {
                SendJson(res, 500, new ApiResponse {
                    Success = false,
                    Error = "Falha ao aplicar inicialização no Totem: " + (err ?? "erro desconhecido")
                });
            }
        }

        private void HandleGetFolder(SimpleHttpResponse res) {
            string folder = _player.GetCurrentFolder() ?? string.Empty;
            SendJson(res, 200, new FolderResponse {
                FolderPath = folder,
                FolderHistory = _config.GetFolderHistorySnapshot()
            });
        }

        private void HandleBrowseFolder(SimpleHttpRequest req, SimpleHttpResponse res) {
            var resp = new RemoteBrowseResponse {
                Success = true,
                DesktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                VideosPath = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                FolderHistory = _config.GetFolderHistorySnapshot()
            };

            try {
                foreach (var d in DriveInfo.GetDrives()) {
                    try {
                        if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                        if (d.IsReady) resp.Drives.Add(d.Name);
                    } catch { }
                }
            } catch { }

            string queryPath = req.QueryString != null ? req.QueryString["path"] : null;
            if (string.IsNullOrWhiteSpace(queryPath)) {
                queryPath = _player.GetCurrentFolder();
            }

            if (!string.IsNullOrWhiteSpace(queryPath)) {
                string validatedPath;
                int pathErrStatus;
                string pathErr;
                if (!ValidateSafeFolderPath(queryPath, out validatedPath, out pathErrStatus, out pathErr)) {
                    resp.Success = false;
                    resp.Error = pathErr;
                    SendJson(res, pathErrStatus, resp);
                    return;
                }

                resp.CurrentPath = validatedPath;
                if (Directory.Exists(validatedPath)) {
                    try {
                        var parent = Directory.GetParent(validatedPath);
                        if (parent != null && !IsBlockedSensitivePath(parent.FullName)) {
                            resp.ParentPath = parent.FullName;
                        } else {
                            resp.ParentPath = string.Empty;
                        }
                    } catch { }

                    try {
                        var dirs = Directory.GetDirectories(validatedPath);
                        Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                        foreach (var d in dirs) {
                            try {
                                var di = new DirectoryInfo(d);
                                if ((di.Attributes & FileAttributes.System) != 0 || (di.Attributes & FileAttributes.Hidden) != 0) continue;
                                if (IsBlockedSensitivePath(di.FullName)) continue;
                                resp.Directories.Add(di.FullName);
                            } catch { }
                        }
                    } catch {
                        resp.Error = "Sem permissão para listar subpastas.";
                    }

                    try {
                        var files = Directory.GetFiles(validatedPath);
                        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                        foreach (var f in files) {
                            string ext = Path.GetExtension(f);
                            if (IsSupportedMedia(ext)) {
                                var fi = new FileInfo(f);
                                resp.Files.Add(new MediaItem {
                                    FileName = fi.Name,
                                    FilePath = fi.FullName,
                                    SizeBytes = fi.Length,
                                    SizeFormatted = FormatFileSize(fi.Length),
                                    IsImage = IsImageFile(ext)
                                });
                            }
                        }
                    } catch { }
                } else {
                    resp.Success = false;
                    resp.Error = "Pasta não encontrada no Totem.";
                }
            }

            SendJson(res, 200, resp);
        }

        private void HandleSetFolder(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SetFolderRequest reqDto;
            if (!TryDeserialize<SetFolderRequest>(body, out reqDto) || reqDto == null || string.IsNullOrWhiteSpace(reqDto.FolderPath)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Caminho da pasta obrigatório." });
                return;
            }

            string folder;
            int errStatus;
            string errMsg;
            if (!ValidateSafeFolderPath(reqDto.FolderPath, out folder, out errStatus, out errMsg)) {
                SendJson(res, errStatus, new ApiResponse { Success = false, Error = errMsg });
                return;
            }

            if (!Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "A pasta informada não existe no totem." });
                return;
            }

            string prevFolder = _player.GetCurrentFolder();
            if (_player.ChangeFolder(folder)) {
                if (!string.IsNullOrEmpty(prevFolder)) {
                    _config.AddFolderToHistory(prevFolder);
                }
                _config.AddFolderToHistory(folder);
                _config.FolderPath = folder;
                _config.Save();
                LogRemoteAudit(req, "CONFIG_PASTA", "OK", folder, 0, "Pasta de mídia alterada para: " + folder);
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Pasta do totem alterada com sucesso." });
            } else {
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Falha ao definir nova pasta no player." });
            }
        }

        private void HandleGetMedia(SimpleHttpResponse res) {
            string folder = _player.GetCurrentFolder() ?? string.Empty;
            var response = new FolderResponse {
                FolderPath = folder,
                FolderHistory = _config.GetFolderHistorySnapshot()
            };

            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) {
                try {
                    var dir = new DirectoryInfo(folder);
                    var rawPaths = new List<string>();
                    foreach (var f in dir.GetFiles("*.*", SearchOption.TopDirectoryOnly)) {
                        if (IsSupportedMedia(f.Extension)) {
                            rawPaths.Add(f.FullName);
                        }
                    }

                    var orderedPaths = PlaylistRulesStore.ApplyOrder(folder, rawPaths);
                    DateTime localNow = DateTime.Now;
                    for (int i = 0; i < orderedPaths.Count; i++) {
                        var fi = new FileInfo(orderedPaths[i]);
                        if (!fi.Exists) continue;
                        bool isDisabled = PlaylistRulesStore.IsDisabled(folder, fi.Name);
                        MediaScheduleRule sched = PlaylistRulesStore.GetSchedule(folder, fi.Name);
                        bool isScheduled = PlaylistRulesStore.IsScheduleActiveAt(sched, localNow);

                        response.Files.Add(new MediaItem {
                            FileName = fi.Name,
                            FilePath = fi.FullName,
                            SizeBytes = fi.Length,
                            SizeFormatted = FormatFileSize(fi.Length),
                            LastModified = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                            IsImage = IsImageFile(fi.Extension),
                            IsDisabled = isDisabled,
                            OrderIndex = i,
                            Schedule = sched,
                            IsCurrentlyScheduled = isScheduled
                        });
                    }
                } catch { }
            }

            SendJson(res, 200, response);
        }

        private void HandleSetMediaOrder(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SetMediaOrderRequest orderReq;
            if (!TryDeserialize<SetMediaOrderRequest>(body, out orderReq) || orderReq == null || orderReq.Order == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Lista de ordem de mídias inválida." });
                return;
            }
            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nenhuma pasta configurada no totem." });
                return;
            }
            PlaylistRulesStore.SetOrder(folder, orderReq.Order);
            _player.ReloadPlaylistRules();
            AuditLogger.Log("MEDIA_ORDER", _sessionManager.ActiveClientName, req.RemoteIpAddress, string.Format("{0} itens reordenados", orderReq.Order.Count));
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Ordem da playlist atualizada." });
        }

        private void HandleToggleMedia(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            ToggleMediaRequest toggleReq;
            if (!TryDeserialize<ToggleMediaRequest>(body, out toggleReq) || toggleReq == null || string.IsNullOrWhiteSpace(toggleReq.FileName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo obrigatório." });
                return;
            }
            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nenhuma pasta configurada no totem." });
                return;
            }
            string cleanName = Path.GetFileName(toggleReq.FileName.Trim());
            if (string.IsNullOrWhiteSpace(cleanName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo inválido." });
                return;
            }
            PlaylistRulesStore.SetDisabled(folder, cleanName, toggleReq.Disabled);
            _player.ReloadPlaylistRules();
            AuditLogger.Log("MEDIA_TOGGLE", _sessionManager.ActiveClientName, req.RemoteIpAddress,
                string.Format("{0} -> {1}", cleanName, toggleReq.Disabled ? "pausada" : "ativada"));
            SendJson(res, 200, new ApiResponse {
                Success = true,
                Message = toggleReq.Disabled ? "Mídia pausada na playlist." : "Mídia ativada na playlist."
            });
        }

        private void HandleSetMediaSchedule(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SetMediaScheduleRequest schedReq;
            if (!TryDeserialize<SetMediaScheduleRequest>(body, out schedReq) || schedReq == null || string.IsNullOrWhiteSpace(schedReq.FileName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo obrigatório." });
                return;
            }
            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nenhuma pasta configurada no totem." });
                return;
            }
            string cleanName = Path.GetFileName(schedReq.FileName.Trim());
            if (string.IsNullOrWhiteSpace(cleanName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo inválido." });
                return;
            }
            PlaylistRulesStore.SetSchedule(folder, cleanName, schedReq.Schedule);
            _player.ReloadPlaylistRules();
            bool enabled = schedReq.Schedule != null && schedReq.Schedule.Enabled;
            AuditLogger.Log("MEDIA_SCHEDULE", _sessionManager.ActiveClientName, req.RemoteIpAddress,
                string.Format("{0} (Agendamento {1})", cleanName, enabled ? "ativo" : "desativado"));
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Agendamento da mídia atualizado." });
        }

        private void HandlePostAlert(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            EmergencyAlertRequest alertReq;
            if (!TryDeserialize<EmergencyAlertRequest>(body, out alertReq) || alertReq == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Payload do aviso inválido." });
                return;
            }

            if (string.Equals(alertReq.Mode, "clear", StringComparison.OrdinalIgnoreCase) ||
                (string.IsNullOrWhiteSpace(alertReq.Message) && string.IsNullOrWhiteSpace(alertReq.Title))) {
                _player.ClearEmergencyAlert();
                AuditLogger.Log("ALERT_CLEAR", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Aviso encerrado via POST");
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Aviso encerrado." });
                return;
            }

            if ((alertReq.Title != null && alertReq.Title.Length > 200) ||
                (alertReq.Message != null && alertReq.Message.Length > 2000) ||
                (alertReq.Tags != null && alertReq.Tags.Count > 20)) {
                SendJson(res, 400, new ApiResponse {
                    Success = false,
                    Error = "Limites do aviso excedidos (Título máx. 200, Mensagem máx. 2000, Tags máx. 20)."
                });
                return;
            }

            if (!string.IsNullOrWhiteSpace(alertReq.ScheduledStartUtc)) {
                DateTime schedUtc;
                if (!ScheduledAlertStore.TryParseUtc(alertReq.ScheduledStartUtc, out schedUtc)) {
                    SendJson(res, 400, new ApiResponse { Success = false, Error = "Data/hora de agendamento inválida (use ISO-8601 UTC)." });
                    return;
                }
                if (schedUtc > DateTime.UtcNow.AddSeconds(5)) {
                    string storeErr;
                    if (!ScheduledAlertStore.AddOrUpdate(alertReq, out storeErr)) {
                        SendJson(res, 400, new ApiResponse { Success = false, Error = storeErr ?? "Falha ao agendar aviso." });
                        return;
                    }
                    AuditLogger.Log("ALERT_SCHEDULED", _sessionManager.ActiveClientName, req.RemoteIpAddress,
                        string.Format("{0} em {1} (ID={2})", alertReq.Title ?? alertReq.Message, alertReq.ScheduledStartUtc, alertReq.AlertId));
                    SendJson(res, 200, new {
                        Success = true,
                        AlertId = alertReq.AlertId,
                        Message = "Aviso agendado com sucesso."
                    });
                    return;
                }
            }

            _player.ShowEmergencyAlert(alertReq);
            AuditLogger.Log("ALERT_SHOW", _sessionManager.ActiveClientName, req.RemoteIpAddress,
                string.Format("[{0}/{1}] {2}", alertReq.Mode ?? "ticker", alertReq.Severity ?? "info", alertReq.Title ?? alertReq.Message));
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Aviso exibido na tela do Player." });
        }

        private void HandleClearAlert(SimpleHttpRequest req, SimpleHttpResponse res) {
            _player.ClearEmergencyAlert();
            AuditLogger.Log("ALERT_CLEAR", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Aviso encerrado");
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Aviso encerrado." });
        }

        private void HandleCancelScheduledAlert(string alertId, SimpleHttpRequest req, SimpleHttpResponse res) {
            string decoded = alertId;
            try { decoded = Uri.UnescapeDataString(alertId ?? string.Empty); } catch { }
            if (ScheduledAlertStore.Remove(decoded)) {
                AuditLogger.Log("ALERT_CANCELLED", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Aviso agendado cancelado: " + decoded);
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Aviso agendado cancelado." });
            } else {
                SendJson(res, 404, new ApiResponse { Success = false, Error = "Aviso agendado não encontrado." });
            }
        }

        private void HandleSelectMedia(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            SelectMediaRequest reqDto;
            if (!TryDeserialize<SelectMediaRequest>(body, out reqDto) || reqDto == null || string.IsNullOrWhiteSpace(reqDto.FileName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo obrigatório." });
                return;
            }

            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nenhuma pasta configurada no totem." });
                return;
            }

            string cleanName;
            string targetPath;
            string validationError;
            if (!TryResolveMediaFilePath(folder, reqDto.FileName, false, out cleanName, out targetPath, out validationError)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = validationError });
                return;
            }

            if (!File.Exists(targetPath)) {
                SendJson(res, 404, new ApiResponse { Success = false, Error = "Arquivo não encontrado na pasta do totem." });
                return;
            }

            _player.PlayFile(targetPath);
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Mídia selecionada e em reprodução." });
        }

        private void HandleMute(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            MuteRequest reqDto;
            if (TryDeserialize<MuteRequest>(body, out reqDto) && reqDto != null) {
                _player.SetMuted(reqDto.Muted);
                _config.Muted = reqDto.Muted;
                _config.Save();
                var cfgChanged = RemoteConfigChanged;
                if (cfgChanged != null) {
                    try { cfgChanged(); } catch { }
                }
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Estado de áudio alterado." });
            } else {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Parâmetro muted obrigatório." });
            }
        }

        private void HandleRestartPlayer(SimpleHttpRequest req, SimpleHttpResponse res) {
            AuditLogger.Log("APP_RESTART", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Reinício remoto solicitado");
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Reiniciando VKS Player..." });

            ThreadPool.QueueUserWorkItem(_ => {
                try {
                    Thread.Sleep(350);
                    string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    string workDir = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory;
                    var psi = new ProcessStartInfo {
                        FileName = "cmd.exe",
                        Arguments = string.Format("/c ping -n 3 127.0.0.1 >nul & start \"\" /D \"{0}\" \"{1}\" --post-update", workDir, exePath),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    Process.Start(psi);
                } catch { }
                try {
                    Environment.Exit(0);
                } catch { }
            });
        }

        private void HandleCheckGithubUpdate(SimpleHttpResponse res) {
            var handler = ApplySelfUpdate;
            if (handler == null) {
                SendJson(res, 501, new ApiResponse { Success = false, Error = "Atualização remota não habilitada neste host." });
                return;
            }
            string actor = _sessionManager.ActiveClientName;
            ThreadPool.QueueUserWorkItem(_ => {
                try {
                    GitHubReleaseInfo info;
                    string err;
                    if (!SharedGitHubUpdateService.CheckLatestRelease("VKS-Player/" + AppInfo.Version, out info, out err) || info == null) {
                        AuditLogger.Log("OTA_GITHUB_CHECK_ERR", actor, "-", err ?? "Falha ao consultar GitHub.");
                        return;
                    }
                    if (!SharedGitHubUpdateService.IsNewerVersion(info.Version, AppInfo.Version)) {
                        AuditLogger.Log("OTA_GITHUB_UPTODATE", actor, "-", "Já está na versão mais recente: " + AppInfo.Version);
                        return;
                    }
                    string updateDir = Path.Combine(SyncConfig.GetConfigDirectory(), "updates");
                    string stagedPath;
                    string dlErr;
                    if (!SharedGitHubUpdateService.DownloadAndVerifyAsset(
                        updateDir,
                        "VKS-Player/" + AppInfo.Version,
                        info.PlayerExeApiUrl,
                        info.PlayerSha256,
                        info.PlayerSignature,
                        "VideoKioskSyncPlayer.exe",
                        out stagedPath,
                        out dlErr)) {
                        AuditLogger.Log("OTA_GITHUB_DL_ERR", actor, "-", dlErr ?? "Falha ao baixar atualização.");
                        return;
                    }
                    string applyErr;
                    if (!handler(stagedPath, (info.PlayerSha256 ?? string.Empty).ToLowerInvariant(), info.Version, out applyErr)) {
                        AuditLogger.Log("OTA_GITHUB_APPLY_ERR", actor, "-", applyErr ?? "Falha ao aplicar atualização.");
                        return;
                    }
                    AuditLogger.Log("OTA_GITHUB_UPDATE", actor, "-", "Atualização via GitHub iniciada: v" + info.Version);
                } catch (Exception ex) {
                    AuditLogger.Log("OTA_GITHUB_ERR", actor, "-", ex.Message);
                }
            });
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Verificação de atualização no GitHub iniciada no Player." });
        }

        private void HandleSystemUpdate(SimpleHttpRequest req, SimpleHttpResponse res, string sessionId, string tokenKey) {
            const long maxUpdateBytes = 64L * 1024L * 1024L;
            string expectedSha = (req.Headers["X-Update-Sha256"] ?? string.Empty).Trim().ToLowerInvariant();
            if (expectedSha.Length != 64 || !IsLowerHex(expectedSha)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Cabeçalho X-Update-Sha256 inválido ou ausente." });
                return;
            }
            string targetVersion = (req.Headers["X-Update-Version"] ?? string.Empty).Trim();

            long totalBytes = req.ContentLength64;
            if (totalBytes <= 64 || totalBytes > maxUpdateBytes) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Tamanho do executável de atualização inválido." });
                return;
            }

            string updateDir = Path.Combine(SyncConfig.GetConfigDirectory(), "updates");
            Directory.CreateDirectory(updateDir);
            string stagedPath = Path.Combine(updateDir, "vks_player_staged_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");

            try {
                long receivedBytes = 0;
                byte[] headerBytes = new byte[2];
                int headerRead = 0;
                string actualSha;
                var heartbeatSw = Stopwatch.StartNew();

                using (var sha = SHA256.Create())
                using (var fs = new FileStream(stagedPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    byte[] buf = new byte[65536];
                    int read;
                    while ((read = req.InputStream.Read(buf, 0, buf.Length)) > 0) {
                        if (headerRead < 2) {
                            int copy = Math.Min(2 - headerRead, read);
                            Buffer.BlockCopy(buf, 0, headerBytes, headerRead, copy);
                            headerRead += copy;
                        }
                        sha.TransformBlock(buf, 0, read, null, 0);
                        fs.Write(buf, 0, read);
                        receivedBytes += read;
                        if (receivedBytes > maxUpdateBytes) {
                            throw new PayloadTooLargeException("Executável excede o limite máximo permitido.");
                        }
                        if (heartbeatSw.ElapsedMilliseconds >= 4000) {
                            _sessionManager.HeartbeatIfOwner(sessionId, null, null, null, tokenKey);
                            heartbeatSw.Restart();
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    fs.Flush(true);

                    byte[] hashBytes = sha.Hash;
                    var sb = new StringBuilder(hashBytes.Length * 2);
                    for (int i = 0; i < hashBytes.Length; i++) {
                        sb.Append(hashBytes[i].ToString("x2"));
                    }
                    actualSha = sb.ToString();
                }

                if (receivedBytes != totalBytes) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    SendJson(res, 400, new ApiResponse { Success = false, Error = "Transferência incompleta do executável de atualização." });
                    return;
                }

                if (headerRead < 2 || headerBytes[0] != 0x4D || headerBytes[1] != 0x5A) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    SendJson(res, 400, new ApiResponse { Success = false, Error = "Arquivo inválido: não é um executável Windows (.exe) válido." });
                    return;
                }

                if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase)) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    AuditLogger.Log("OTA_UPDATE_REJECTED", _sessionManager.ActiveClientName, req.RemoteIpAddress, "SHA-256 divergente");
                    SendJson(res, 400, new ApiResponse { Success = false, Error = "Falha de integridade: SHA-256 divergente." });
                    return;
                }

                string sigHeader = (req.Headers["X-Update-Signature"] ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(AppInfo.EffectiveOtaPublicKeyXml)) {
                    byte[] rawHashBytes = HexToBytes(actualSha);
                    if (!AppInfo.VerifyOtaSignature(rawHashBytes, sigHeader)) {
                        try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                        AuditLogger.Log("OTA_UPDATE_REJECTED", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Assinatura RSA-SHA256 ausente ou inválida");
                        SendJson(res, 403, new ApiResponse { Success = false, Error = "Assinatura digital OTA ausente ou inválida." });
                        return;
                    }
                }

                var handler = ApplySelfUpdate;
                if (handler == null) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    SendJson(res, 501, new ApiResponse { Success = false, Error = "Atualização remota não habilitada neste host." });
                    return;
                }

                string applyErr;
                if (!handler(stagedPath, actualSha, targetVersion, out applyErr)) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    SendJson(res, 500, new ApiResponse { Success = false, Error = applyErr ?? "Falha ao preparar reinício da atualização." });
                    return;
                }

                AuditLogger.Log("OTA_UPDATE", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Atualização aceita v" + targetVersion);
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Atualização recebida. Reiniciando Player..." });
            } catch (PayloadTooLargeException) {
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                throw;
            } catch (Exception ex) {
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Erro ao processar atualização: " + ex.Message });
            }
        }

        private class RemoteCacheMetaDto {
            public string Version { get; set; }
            public string Sha256 { get; set; }
            public string Signature { get; set; }
        }

        private class RootManifestRemoteDto {
            public string version { get; set; }
            public string remoteSha256 { get; set; }
            public string remoteSignature { get; set; }
        }

        private static string GetRemoteCacheDir() {
            return Path.Combine(Path.Combine(SyncConfig.GetConfigDirectory(), "updates"), "remote_cache");
        }

        private static string ComputeFileSha256HexLower(string filePath) {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static bool TryGetBestRemotePackage(out string exePath, out string version, out string sha256, out string signature) {
            exePath = null;
            version = null;
            sha256 = null;
            signature = null;

            try {
                // 1) Cache persistido em updates/remote_cache
                string cacheDir = GetRemoteCacheDir();
                string cachedExe = Path.Combine(cacheDir, "VideoKioskSyncRemote.exe");
                if (!File.Exists(cachedExe)) cachedExe = Path.Combine(cacheDir, "VideoKioskSync Remote.exe");
                string cachedMeta = Path.Combine(cacheDir, "remote_meta.json");
                if (File.Exists(cachedExe) && File.Exists(cachedMeta)) {
                    try {
                        var meta = new JavaScriptSerializer().Deserialize<RemoteCacheMetaDto>(File.ReadAllText(cachedMeta, Encoding.UTF8));
                        if (meta != null && !string.IsNullOrEmpty(meta.Sha256) && !string.IsNullOrEmpty(meta.Version)) {
                            string actualSha = ComputeFileSha256HexLower(cachedExe);
                            if (string.Equals(actualSha, meta.Sha256.Trim(), StringComparison.OrdinalIgnoreCase)) {
                                bool sigOk = string.IsNullOrEmpty(AppInfo.EffectiveOtaPublicKeyXml) ||
                                    AppInfo.VerifyOtaSignature(HexToBytes(actualSha), meta.Signature);
                                if (sigOk) {
                                    exePath = cachedExe;
                                    version = meta.Version.Trim();
                                    sha256 = actualSha;
                                    signature = meta.Signature ?? string.Empty;
                                }
                            }
                        }
                    } catch { }
                }

                // 2) Pasta local do Player (se VideoKioskSync Remote.exe + manifest.json estiverem ao lado)
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir)) {
                    string localExe = Path.Combine(baseDir, "VideoKioskSyncRemote.exe");
                    if (!File.Exists(localExe)) localExe = Path.Combine(baseDir, "VideoKioskSync Remote.exe");
                    string localManifest = Path.Combine(baseDir, "manifest.json");
                    if (File.Exists(localExe) && File.Exists(localManifest)) {
                        try {
                            var dto = new JavaScriptSerializer().Deserialize<RootManifestRemoteDto>(File.ReadAllText(localManifest, Encoding.UTF8));
                            if (dto != null && !string.IsNullOrEmpty(dto.remoteSha256) && !string.IsNullOrEmpty(dto.version)) {
                                string actualSha = ComputeFileSha256HexLower(localExe);
                                if (string.Equals(actualSha, dto.remoteSha256.Trim(), StringComparison.OrdinalIgnoreCase)) {
                                    bool sigOk = string.IsNullOrEmpty(AppInfo.EffectiveOtaPublicKeyXml) ||
                                        AppInfo.VerifyOtaSignature(HexToBytes(actualSha), dto.remoteSignature);
                                    if (sigOk) {
                                        if (exePath == null || AppInfo.CompareVersions(dto.version.Trim(), version) > 0) {
                                            exePath = localExe;
                                            version = dto.version.Trim();
                                            sha256 = actualSha;
                                            signature = dto.remoteSignature ?? string.Empty;
                                        }
                                    }
                                }
                            }
                        } catch { }
                    }
                }
            } catch { }

            return !string.IsNullOrEmpty(exePath);
        }

        private void HandleGetRemotePackage(SimpleHttpResponse res) {
            string pkgPath, pkgVer, pkgSha, pkgSig;
            if (!TryGetBestRemotePackage(out pkgPath, out pkgVer, out pkgSha, out pkgSig)) {
                SendJson(res, 404, new ApiResponse { Success = false, Error = "Pacote do VKS Remote não disponível neste Player." });
                return;
            }
            res.Headers.Add("X-Remote-Version", pkgVer ?? string.Empty);
            res.Headers.Add("X-Remote-Sha256", pkgSha ?? string.Empty);
            if (!string.IsNullOrEmpty(pkgSig)) {
                res.Headers.Add("X-Update-Signature", pkgSig);
            }
            res.Headers.Add("Cache-Control", "no-store");
            res.SendFile(pkgPath, "application/octet-stream");
        }

        private void HandleUploadRemoteCache(SimpleHttpRequest req, SimpleHttpResponse res, string sessionId, string tokenKey) {
            const long maxUpdateBytes = 64L * 1024L * 1024L;
            string expectedSha = (req.Headers["X-Update-Sha256"] ?? string.Empty).Trim().ToLowerInvariant();
            if (expectedSha.Length != 64 || !IsLowerHex(expectedSha)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Cabeçalho X-Update-Sha256 inválido ou ausente." });
                return;
            }
            string targetVersion = (req.Headers["X-Update-Version"] ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(targetVersion)) {
                targetVersion = AppInfo.Version;
            }

            long totalBytes = req.ContentLength64;
            if (totalBytes <= 64 || totalBytes > maxUpdateBytes) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Tamanho do executável inválido." });
                return;
            }

            string cacheDir = GetRemoteCacheDir();
            Directory.CreateDirectory(cacheDir);
            string stagedPath = Path.Combine(cacheDir, "remote_staged_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");

            try {
                long receivedBytes = 0;
                byte[] headerBytes = new byte[2];
                int headerRead = 0;
                string actualSha;
                var heartbeatSw = Stopwatch.StartNew();

                using (var sha = SHA256.Create())
                using (var fs = new FileStream(stagedPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    byte[] buf = new byte[65536];
                    int read;
                    while ((read = req.InputStream.Read(buf, 0, buf.Length)) > 0) {
                        if (headerRead < 2) {
                            int copy = Math.Min(2 - headerRead, read);
                            Buffer.BlockCopy(buf, 0, headerBytes, headerRead, copy);
                            headerRead += copy;
                        }
                        sha.TransformBlock(buf, 0, read, null, 0);
                        fs.Write(buf, 0, read);
                        receivedBytes += read;
                        if (receivedBytes > maxUpdateBytes) {
                            throw new PayloadTooLargeException("Executável excede o limite máximo permitido.");
                        }
                        if (heartbeatSw.ElapsedMilliseconds >= 4000) {
                            _sessionManager.HeartbeatIfOwner(sessionId, null, null, null, tokenKey);
                            heartbeatSw.Restart();
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    fs.Flush(true);

                    byte[] hashBytes = sha.Hash;
                    var sb = new StringBuilder(hashBytes.Length * 2);
                    for (int i = 0; i < hashBytes.Length; i++) {
                        sb.Append(hashBytes[i].ToString("x2"));
                    }
                    actualSha = sb.ToString();
                }

                if (receivedBytes != totalBytes) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    SendJson(res, 400, new ApiResponse { Success = false, Error = "Transferência incompleta." });
                    return;
                }
                if (headerRead < 2 || headerBytes[0] != 0x4D || headerBytes[1] != 0x5A) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    SendJson(res, 400, new ApiResponse { Success = false, Error = "Arquivo não é um executável Windows válido." });
                    return;
                }
                if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase)) {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    SendJson(res, 400, new ApiResponse { Success = false, Error = "SHA-256 divergente." });
                    return;
                }

                string sigHeader = (req.Headers["X-Update-Signature"] ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(AppInfo.EffectiveOtaPublicKeyXml)) {
                    if (!AppInfo.VerifyOtaSignature(HexToBytes(actualSha), sigHeader)) {
                        try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                        AuditLogger.Log("REMOTE_CACHE_REJECTED", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Assinatura RSA-SHA256 ausente ou inválida");
                        SendJson(res, 403, new ApiResponse { Success = false, Error = "Assinatura digital OTA ausente ou inválida." });
                        return;
                    }
                }

                string finalExe = Path.Combine(cacheDir, "VideoKioskSyncRemote.exe");
                if (File.Exists(finalExe)) {
                    try { File.Delete(finalExe); } catch { }
                }
                File.Move(stagedPath, finalExe);

                var meta = new RemoteCacheMetaDto {
                    Version = targetVersion,
                    Sha256 = actualSha,
                    Signature = sigHeader
                };
                string metaPath = Path.Combine(cacheDir, "remote_meta.json");
                File.WriteAllText(metaPath, new JavaScriptSerializer().Serialize(meta), Encoding.UTF8);

                AuditLogger.Log("REMOTE_CACHE_UPDATED", _sessionManager.ActiveClientName, req.RemoteIpAddress, "Remote cache v" + targetVersion);
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Pacote do VKS Remote armazenado em cache." });
            } catch (PayloadTooLargeException) {
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                throw;
            } catch (Exception ex) {
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Erro ao armazenar cache do Remote: " + ex.Message });
            }
        }

        private static bool IsLowerHex(string s) {
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!ok) return false;
            }
            return true;
        }

        private static byte[] HexToBytes(string hex) {
            if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0) return null;
            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++) {
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
            return bytes;
        }

        private void HandleUploadMedia(SimpleHttpRequest req, SimpleHttpResponse res, string sessionId, string tokenKey) {
            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Pasta do player não configurada ou inacessível." });
                return;
            }

            string rawFilename = req.QueryString["filename"];
            if (string.IsNullOrEmpty(rawFilename)) {
                rawFilename = req.Headers["X-File-Name"];
            }

            string filename;
            string targetPath;
            string validationError;
            if (!TryResolveMediaFilePath(folder, rawFilename, false, out filename, out targetPath, out validationError)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = validationError });
                return;
            }

            long totalBytes = req.ContentLength64;
            if (totalBytes <= 0) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Conteúdo do arquivo vazio ou Content-Length ausente." });
                return;
            }
            if (totalBytes > MaxUploadBytes) {
                SendJson(res, 413, new ApiResponse { Success = false, Error = "Arquivo excede o limite máximo permitido para envio." });
                return;
            }

            const long minFreeReserveBytes = 256L * 1024L * 1024L;
            try {
                string root = Path.GetPathRoot(Path.GetFullPath(folder));
                if (!string.IsNullOrEmpty(root) && !root.StartsWith(@"\\", StringComparison.Ordinal)) {
                    var di = new DriveInfo(root);
                    if (di.IsReady && di.AvailableFreeSpace < (totalBytes + minFreeReserveBytes)) {
                        SendJson(res, 507, new ApiResponse { Success = false, Error = "Espaço livre em disco insuficiente no Totem (reserva mínima de 256 MB)." });
                        return;
                    }
                }
            } catch { }

            bool overwrite = string.Equals(req.QueryString["overwrite"], "true", StringComparison.OrdinalIgnoreCase);
            bool playImmediately = string.Equals(req.QueryString["playImmediately"], "true", StringComparison.OrdinalIgnoreCase);

            if (File.Exists(targetPath) && !overwrite) {
                LogRemoteAudit(req, "ENVIO_FALHA", "REJECTED", filename, totalBytes,
                    "Arquivo já existe e sobrescrever=nao");
                SendJson(res, 409, new ApiResponse { Success = false, Error = "Arquivo já existe na pasta do totem. Ative 'Substituir' para sobrescrever." });
                return;
            }

            var uploadCts = new CancellationTokenSource();
            lock (_activeUploadLock) {
                if (_activeUploadCts != null) {
                    uploadCts.Dispose();
                    SendJson(res, 409, new ApiResponse { Success = false, Error = "Já existe um envio em andamento neste Totem." });
                    return;
                }
                _activeUploadCts = uploadCts;
                _activeUploadInputStream = req.InputStream;
            }

            string tempPath = targetPath + ".vks_tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try {
                NotifyMediaUploadProgress(filename, 0, false, null);

                long receivedBytes = 0;
                int lastPct = -1;
                var heartbeatSw = Stopwatch.StartNew();

                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    byte[] buf = new byte[65536];
                    int read;
                    while (!uploadCts.IsCancellationRequested && (read = req.InputStream.Read(buf, 0, buf.Length)) > 0) {
                        fs.Write(buf, 0, read);
                        receivedBytes += read;
                        if (receivedBytes > MaxUploadBytes) {
                            throw new PayloadTooLargeException("Arquivo excede o limite máximo permitido para envio.");
                        }

                        if (heartbeatSw.ElapsedMilliseconds >= 5000) {
                            _sessionManager.HeartbeatIfOwner(sessionId, null, null, null, tokenKey);
                            heartbeatSw.Restart();
                        }

                        if (totalBytes > 0) {
                            int pct = (int)Math.Min(100, (receivedBytes * 100L) / totalBytes);
                            if (pct != lastPct) {
                                lastPct = pct;
                                NotifyMediaUploadProgress(filename, pct, false, null);
                            }
                        }
                    }
                    fs.Flush(true);
                }

                if (uploadCts.IsCancellationRequested) {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                    NotifyMediaUploadProgress(filename, 0, true, "Transferência cancelada pelo Player.");
                    try { SendJson(res, 409, new ApiResponse { Success = false, Error = "Transferência cancelada pelo Player." }); } catch { }
                    return;
                }

                if (receivedBytes != totalBytes) {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                    string truncMsg = "Transferência incompleta ou interrompida. O arquivo original foi preservado.";
                    NotifyMediaUploadProgress(filename, 0, true, truncMsg);
                    SendJson(res, 400, new ApiResponse { Success = false, Error = truncMsg });
                    return;
                }

                if (File.Exists(targetPath)) {
                    try {
                        File.Replace(tempPath, targetPath, null, true);
                    } catch (IOException) {
                        // Se o destino está em uso, tenta sobrescrever via File.Copy sem deletar o original antes
                        try {
                            File.Copy(tempPath, targetPath, true);
                        } catch (Exception copyEx) {
                            throw new IOException("O arquivo de destino está em uso no player.", copyEx);
                        } finally {
                            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                        }
                    }
                } else {
                    File.Move(tempPath, targetPath);
                }

                // Renova o heartbeat da sessão após o término da transferência
                _sessionManager.HeartbeatIfOwner(sessionId, null, null, null, tokenKey);

                string imgDurRaw = req.QueryString["imageDuration"];
                int imgDurParsed;
                if (!string.IsNullOrEmpty(imgDurRaw) && int.TryParse(imgDurRaw, out imgDurParsed) &&
                    imgDurParsed >= AppInfo.MinImageDurationSeconds && imgDurParsed <= AppInfo.MaxImageDurationSeconds) {
                    _config.SetImageDurationSeconds(filename, imgDurParsed);
                    _config.Save();
                }

                if (playImmediately) {
                    _player.PlayFile(targetPath);
                }

                LogRemoteAudit(req, "ENVIO_MIDIA", "OK", filename, receivedBytes,
                    string.Format("Tamanho={0}, sobrescrever={1}, tocar_agora={2}",
                        FormatFileSize(receivedBytes), overwrite ? "sim" : "nao", playImmediately ? "sim" : "nao"));
                NotifyMediaUploadProgress(filename, 100, true, null);

                SendJson(res, 200, new ApiResponse {
                    Success = true,
                    Message = string.Format("Arquivo '{0}' enviado com sucesso.{1}",
                        filename, playImmediately ? " Reprodução iniciada imediatamente." : "")
                });
            } catch (PayloadTooLargeException ex) {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                LogRemoteAudit(req, "ENVIO_FALHA", "REJECTED", filename, totalBytes, ex.Message);
                NotifyMediaUploadProgress(filename, 0, true, ex.Message);
                SendJson(res, 413, new ApiResponse { Success = false, Error = ex.Message });
            } catch (Exception ex) {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                if (uploadCts.IsCancellationRequested) {
                    LogRemoteAudit(req, "ENVIO_FALHA", "FAIL", filename, totalBytes, "Transferência cancelada pelo Player.");
                    NotifyMediaUploadProgress(filename, 0, true, "Transferência cancelada pelo Player.");
                    try { SendJson(res, 409, new ApiResponse { Success = false, Error = "Transferência cancelada pelo Player." }); } catch { }
                } else {
                    string safeErr = ex is IOException ? ex.Message : "Erro ao gravar arquivo no totem.";
                    LogRemoteAudit(req, "ENVIO_FALHA", "FAIL", filename, totalBytes, safeErr);
                    NotifyMediaUploadProgress(filename, 0, true, safeErr);
                    SendJson(res, 500, new ApiResponse { Success = false, Error = safeErr });
                }
            } finally {
                lock (_activeUploadLock) {
                    if (object.ReferenceEquals(_activeUploadCts, uploadCts)) {
                        _activeUploadCts = null;
                        _activeUploadInputStream = null;
                    }
                }
                try { uploadCts.Dispose(); } catch { }
            }
        }

        private void NotifyMediaUploadProgress(string filename, int percent, bool isCompleted, string error) {
            var handler = MediaUploadProgress;
            if (handler != null) {
                try { handler(filename, percent, isCompleted, error); } catch { }
            }
        }

        private void HandleGetMediaFile(SimpleHttpRequest req, SimpleHttpResponse res) {
            // QueryString já foi decodificado em HttpServer.ParseQueryString (não chamar Uri.UnescapeDataString novamente)
            string rawFilename = req.QueryString != null ? req.QueryString["name"] : null;
            if (string.IsNullOrWhiteSpace(rawFilename)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo não informado." });
                return;
            }
            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Pasta do totem não configurada." });
                return;
            }

            string cleanName;
            string target;
            string validationError;
            if (!TryResolveMediaFilePath(folder, rawFilename, false, out cleanName, out target, out validationError)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = validationError });
                return;
            }

            if (!File.Exists(target)) {
                SendJson(res, 404, new ApiResponse { Success = false, Error = "Arquivo não encontrado." });
                return;
            }

            res.SendFile(target, GetMimeType(Path.GetExtension(target)));
        }

        private static string GetMimeType(string ext) {
            switch ((ext ?? string.Empty).ToLowerInvariant()) {
                case ".mp4": return "video/mp4";
                case ".m4v": return "video/x-m4v";
                case ".mov": return "video/quicktime";
                case ".wmv": return "video/x-ms-wmv";
                case ".avi": return "video/x-msvideo";
                case ".mkv": return "video/x-matroska";
                case ".webm": return "video/webm";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".png": return "image/png";
                case ".bmp": return "image/bmp";
                case ".gif": return "image/gif";
                case ".tif":
                case ".tiff": return "image/tiff";
                default: return "application/octet-stream";
            }
        }

        private void HandleDeleteMedia(SimpleHttpRequest req, string rawFilename, SimpleHttpResponse res) {
            string decoded;
            try {
                decoded = Uri.UnescapeDataString(rawFilename ?? string.Empty);
            } catch {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo malformado." });
                return;
            }

            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Pasta do totem não configurada." });
                return;
            }

            string cleanName;
            string target;
            string validationError;
            if (!TryResolveMediaFilePath(folder, decoded, false, out cleanName, out target, out validationError)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = validationError });
                return;
            }

            if (!File.Exists(target)) {
                SendJson(res, 404, new ApiResponse { Success = false, Error = "Arquivo não encontrado." });
                return;
            }

            try {
                long deletedSize = 0;
                try { deletedSize = new FileInfo(target).Length; } catch { }
                File.Delete(target);
                LogRemoteAudit(req, "EXCLUSAO_MIDIA", "OK", cleanName, deletedSize, "Arquivo excluído pelo Remote");
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Arquivo excluído com sucesso." });
            } catch {
                LogRemoteAudit(req, "EXCLUSAO_FALHA", "FAIL", cleanName, 0, "Não foi possível excluir o arquivo (pode estar em uso).");
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Não foi possível excluir o arquivo (pode estar em uso)." });
            }
        }

        private static bool ValidateSafeFolderPath(string rawPath, out string fullPath, out int errorStatus, out string error) {
            fullPath = null;
            errorStatus = 400;
            error = null;

            if (string.IsNullOrWhiteSpace(rawPath)) {
                error = "Caminho da pasta obrigatório.";
                return false;
            }

            string trimmed = rawPath.Trim();
            if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
                trimmed.StartsWith("//", StringComparison.Ordinal)) {
                errorStatus = 403;
                error = "Caminhos de rede (UNC) não são permitidos.";
                return false;
            }

            if (trimmed.IndexOf('%') >= 0) {
                errorStatus = 400;
                error = "Variáveis de ambiente não são permitidas no caminho remoto.";
                return false;
            }

            if (!Path.IsPathRooted(trimmed)) {
                errorStatus = 400;
                error = "Informe um caminho local absoluto válido.";
                return false;
            }

            try {
                fullPath = Path.GetFullPath(trimmed);
            } catch {
                errorStatus = 400;
                error = "Caminho de pasta inválido.";
                return false;
            }

            if (fullPath.StartsWith(@"\\", StringComparison.Ordinal)) {
                errorStatus = 403;
                error = "Caminhos de rede (UNC) não são permitidos.";
                return false;
            }

            if (IsBlockedSensitivePath(fullPath) || HasReparsePointInPath(fullPath)) {
                errorStatus = 403;
                error = "Acesso negado: diretório de sistema, configuração ou link simbólico protegido.";
                return false;
            }

            return true;
        }

        private static bool HasReparsePointInPath(string fullPath) {
            if (string.IsNullOrEmpty(fullPath)) return false;
            try {
                string cur = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string root = (Path.GetPathRoot(cur) ?? string.Empty).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                while (!string.IsNullOrEmpty(cur) && !string.Equals(cur, root, StringComparison.OrdinalIgnoreCase)) {
                    if (File.Exists(cur) || Directory.Exists(cur)) {
                        FileAttributes attrs = File.GetAttributes(cur);
                        if ((attrs & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint) {
                            return true;
                        }
                    }
                    string parent = Path.GetDirectoryName(cur);
                    if (string.IsNullOrEmpty(parent) || string.Equals(parent, cur, StringComparison.OrdinalIgnoreCase)) break;
                    cur = parent;
                }
            } catch {
                return true;
            }
            return false;
        }

        private static bool IsBlockedSensitivePath(string candidateFullPath) {
            if (string.IsNullOrEmpty(candidateFullPath)) return true;

            string normalized;
            try {
                normalized = NormalizeDirPath(Path.GetFullPath(candidateFullPath));
            } catch {
                return true;
            }

            var blockedRoots = new List<string>();
            TryAddBlockedRoot(blockedRoots, SyncConfig.GetConfigDirectory());
            TryAddBlockedRoot(blockedRoots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKioskSync"));
            TryAddBlockedRoot(blockedRoots, StartupEngine.GetDeploymentFolder());
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.System));
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.Startup));
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            TryAddBlockedRoot(blockedRoots, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

            try {
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrWhiteSpace(userProfile)) {
                    string normProfile = NormalizeDirPath(Path.GetFullPath(userProfile));
                    if (string.Equals(normalized, normProfile, StringComparison.OrdinalIgnoreCase)) {
                        return true;
                    }
                }
            } catch { }

            for (int i = 0; i < blockedRoots.Count; i++) {
                string root = blockedRoots[i];
                if (string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase) ||
                    normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }
            return false;
        }

        private static void TryAddBlockedRoot(List<string> roots, string path) {
            if (string.IsNullOrWhiteSpace(path)) return;
            try {
                string full = NormalizeDirPath(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(full)) roots.Add(full);
            } catch { }
        }

        private static string NormalizeDirPath(string fullPath) {
            if (string.IsNullOrEmpty(fullPath)) return string.Empty;
            string trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            // Mantém "C:\" como "C:" para comparação consistente com prefixo + "\"
            return trimmed;
        }

        private static bool TryResolveMediaFilePath(
            string folder,
            string rawFilename,
            bool allowStripDirectoryForUpload,
            out string cleanFileName,
            out string fullTargetPath,
            out string error)
        {
            cleanFileName = null;
            fullTargetPath = null;
            error = null;

            if (string.IsNullOrWhiteSpace(rawFilename)) {
                error = "Nome do arquivo não especificado na requisição.";
                return false;
            }

            string candidate = rawFilename.Trim();
            if (!allowStripDirectoryForUpload) {
                if (candidate.IndexOf('\\') >= 0 || candidate.IndexOf('/') >= 0 ||
                    candidate.IndexOf(':') >= 0 || candidate.Contains("..")) {
                    error = "Nome de arquivo inválido (caminho não permitido).";
                    return false;
                }
            }

            string nameOnly;
            try {
                nameOnly = Path.GetFileName(candidate);
            } catch {
                error = "Nome de arquivo inválido.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(nameOnly) || nameOnly == "." || nameOnly == ".." ||
                nameOnly.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) {
                error = "Nome de arquivo inválido.";
                return false;
            }

            string ext = Path.GetExtension(nameOnly);
            if (!IsSupportedMedia(ext)) {
                error = "Tipo de arquivo não suportado. Apenas vídeos e imagens compatíveis são permitidos.";
                return false;
            }

            try {
                string fullFolder = Path.GetFullPath(folder);
                string expectedPrefix = fullFolder.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    ? fullFolder
                    : fullFolder + Path.DirectorySeparatorChar;
                string combined = Path.GetFullPath(Path.Combine(expectedPrefix, nameOnly));
                if (!combined.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase)) {
                    error = "Caminho de arquivo fora da pasta de mídia configurada.";
                    return false;
                }
                if (HasReparsePointInPath(combined)) {
                    error = "Acesso negado: link simbólico não permitido.";
                    return false;
                }
                cleanFileName = nameOnly;
                fullTargetPath = combined;
                return true;
            } catch {
                error = "Caminho de arquivo inválido.";
                return false;
            }
        }

        private static string ExtractBearerToken(SimpleHttpRequest req) {
            if (req == null || req.Headers == null) return null;
            string auth = req.Headers["Authorization"];
            if (!string.IsNullOrEmpty(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) {
                return auth.Substring(7).Trim();
            }
            return null;
        }

        private static string ExtractSessionId(SimpleHttpRequest req) {
            if (req == null || req.Headers == null) return null;
            string sess = req.Headers["X-Session-Id"];
            if (!string.IsNullOrEmpty(sess)) return sess.Trim();
            return null;
        }

        private static string ReadBody(SimpleHttpRequest req) {
            if (req == null || !req.HasEntityBody || req.InputStream == null) return string.Empty;
            if (req.ContentLength64 > MaxJsonBodyBytes) {
                throw new PayloadTooLargeException("Corpo JSON excede o limite máximo de 64 KB.");
            }

            using (var ms = new MemoryStream()) {
                byte[] buffer = new byte[4096];
                int total = 0;
                int read;
                var sw = Stopwatch.StartNew();
                while ((read = req.InputStream.Read(buffer, 0, buffer.Length)) > 0) {
                    if (sw.ElapsedMilliseconds > 15000) {
                        throw new PayloadTooLargeException("Tempo limite excedido ao ler corpo da requisição.");
                    }
                    total += read;
                    if (total > MaxJsonBodyBytes) {
                        throw new PayloadTooLargeException("Corpo JSON excede o limite máximo de 64 KB.");
                    }
                    ms.Write(buffer, 0, read);
                }
                Encoding enc = req.ContentEncoding ?? Encoding.UTF8;
                return enc.GetString(ms.ToArray());
            }
        }

        private static bool TryDeserialize<T>(string json, out T value) {
            value = default(T);
            if (string.IsNullOrWhiteSpace(json)) return true;
            try {
                var serializer = new JavaScriptSerializer();
                value = serializer.Deserialize<T>(json);
                return true;
            } catch {
                value = default(T);
                return false;
            }
        }

        private void SendJson(SimpleHttpResponse res, int statusCode, object data) {
            res.StatusCode = statusCode;
            res.ContentType = "application/json; charset=utf-8";
            var serializer = new JavaScriptSerializer();
            byte[] bytes = Encoding.UTF8.GetBytes(serializer.Serialize(data));
            res.ContentLength64 = bytes.Length;
            try {
                res.OutputStream.Write(bytes, 0, bytes.Length);
                res.OutputStream.Flush();
            } catch { }
            finally {
                try { res.Close(); } catch { }
            }
        }

        private static bool IsSupportedMedia(string ext) {
            if (string.IsNullOrEmpty(ext)) return false;
            return PlaylistManager.VideoExtensions.Contains(ext) || PlaylistManager.ImageExtensions.Contains(ext);
        }

        private static bool IsImageFile(string ext) {
            if (string.IsNullOrEmpty(ext)) return false;
            return PlaylistManager.ImageExtensions.Contains(ext);
        }

        private void LogRemoteAudit(
            SimpleHttpRequest req,
            string eventType,
            string result,
            string target,
            long sizeBytes,
            string detail,
            string actorOverride = null,
            string windowsUserOverride = null,
            string hostnameOverride = null,
            string versionOverride = null,
            string authMethodOverride = null) {
            string hdrName = req != null ? req.Headers["X-Client-Name"] : null;
            if (!string.IsNullOrEmpty(hdrName)) {
                try { hdrName = Uri.UnescapeDataString(hdrName); } catch { }
            }
            string actor = !string.IsNullOrEmpty(actorOverride)
                ? actorOverride
                : (!string.IsNullOrEmpty(hdrName) ? hdrName : _sessionManager.ActiveClientName);

            string hostname = !string.IsNullOrEmpty(hostnameOverride)
                ? hostnameOverride
                : (req != null ? req.Headers["X-Client-Hostname"] : null);
            if (string.IsNullOrEmpty(hostname)) {
                hostname = _sessionManager.ActiveClientHostname;
            }

            string winUser = !string.IsNullOrEmpty(windowsUserOverride)
                ? windowsUserOverride
                : (req != null ? req.Headers["X-Client-Windows-User"] : null);

            string clientVer = !string.IsNullOrEmpty(versionOverride)
                ? versionOverride
                : (req != null ? req.Headers["X-Client-Version"] : null);

            string authMethod = authMethodOverride;
            if (string.IsNullOrEmpty(authMethod)) {
                string token = ExtractBearerToken(req);
                authMethod = !string.IsNullOrEmpty(token)
                    ? (_pairingService.IsPinPairedToken(token) ? "PIN" : "Senha Fixa")
                    : "-";
            }

            AuditLogger.Log(new AuditLogEntry {
                EventType = eventType,
                Result = result,
                Actor = actor,
                WindowsUser = winUser,
                Hostname = hostname,
                Ip = req != null ? req.RemoteIpAddress : null,
                ClientVersion = clientVer,
                AuthMethod = authMethod,
                Target = target,
                SizeBytes = sizeBytes,
                Detail = detail
            });
        }

        private static string FormatFileSize(long bytes) {
            if (bytes >= 1024 * 1024 * 1024)
                return string.Format("{0:0.0} GB", (double)bytes / (1024 * 1024 * 1024));
            if (bytes >= 1024 * 1024)
                return string.Format("{0:0.0} MB", (double)bytes / (1024 * 1024));
            if (bytes >= 1024)
                return string.Format("{0:0.0} KB", (double)bytes / 1024);
            return bytes + " B";
        }
    }
}
