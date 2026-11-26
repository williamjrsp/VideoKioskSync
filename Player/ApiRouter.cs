using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class ApiRouter {
        public delegate bool StartupModeHandler(StartupModeKind mode, out string error);

        private readonly SyncConfig _config;
        private readonly PairingService _pairingService;
        private readonly SessionManager _sessionManager;
        private readonly IPlayerController _player;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();

        public event Action<string> TotemRenamed;
        public StartupModeHandler ApplyStartupModeOverride { get; set; }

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

            // CORS
            res.Headers.Add("Access-Control-Allow-Origin", "*");
            res.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Authorization, X-Session-Id");
            res.Headers.Add("Access-Control-Allow-Methods", "GET, POST, DELETE, OPTIONS");

            if (string.Equals(req.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase)) {
                res.StatusCode = 200;
                res.Close();
                return;
            }

            try {
                string path = req.Url.AbsolutePath.ToLowerInvariant().TrimEnd('/');

                // 1. Endpoints Abertos
                if (string.Equals(path, "/api/info", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetInfo(res);
                    return;
                }

                if (string.Equals(path, "/api/pair", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandlePair(req, res);
                    return;
                }

                // 2. Autenticação por Token (Bearer)
                string token = ExtractBearerToken(req);
                string clientName;
                if (!_pairingService.IsTokenValid(token, out clientName)) {
                    SendJson(res, 401, new ApiResponse { Success = false, Error = "Acesso não autorizado. Token inválido ou não pareado." });
                    return;
                }

                // 3. Gerenciamento de Sessão Exclusiva
                if (string.Equals(path, "/api/session/acquire", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleAcquireSession(req, res, token, clientName);
                    return;
                }

                if (string.Equals(path, "/api/session/release", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleReleaseSession(req, res);
                    return;
                }

                if (string.Equals(path, "/api/session/force-unlock", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    _sessionManager.ForceUnlock();
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Sessão desbloqueada com sucesso." });
                    return;
                }

                if (string.Equals(path, "/api/pair/unpair", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    if (string.Equals(_sessionManager.ActiveToken, token, StringComparison.OrdinalIgnoreCase)) {
                        _sessionManager.ForceUnlock();
                    }
                    _pairingService.RevokeToken(token);
                    SendJson(res, 200, new ApiResponse { Success = true, Message = "Dispositivo despareado e confiança removida." });
                    return;
                }

                // 4. Endpoints de Consulta e Telemetria (Acessíveis pelo Operador Ativo e por Clientes Observadores)
                if (string.Equals(path, "/api/status", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleStatus(req, res);
                    return;
                }

                if (string.Equals(path, "/api/config", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET") {
                    HandleGetConfig(res);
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

                // 5. Validação de Sessão EXCLUSIVA para Endpoints de Controle e Modificação
                string sessionId = ExtractSessionId(req);
                string sessionError;
                if (!_sessionManager.ValidateSession(sessionId, out sessionError)) {
                    SendJson(res, 423, new ApiResponse { Success = false, Error = sessionError });
                    return;
                }

                // 6. Roteamento de Ações de Controle e Modificação (Operador Exclusivo)
                if (string.Equals(path, "/api/totem/rename", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleRenameTotem(req, res);
                } else if (string.Equals(path, "/api/config/startup", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetStartupMode(req, res);
                } else if (string.Equals(path, "/api/config/loop", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetLoopMode(req, res);
                } else if (string.Equals(path, "/api/folder", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleSetFolder(req, res);
                } else if (string.Equals(path, "/api/media/upload", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "POST") {
                    HandleUploadMedia(req, res);
                } else if (path.StartsWith("/api/media/") && req.HttpMethod == "DELETE") {
                    string filename = req.Url.AbsolutePath.Substring("/api/media/".Length);
                    HandleDeleteMedia(filename, res);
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
                } else {
                    SendJson(res, 404, new ApiResponse { Success = false, Error = "Rota não encontrada." });
                }
            } catch (Exception ex) {
                SendJson(res, 500, new ApiResponse { Success = false, Error = ex.Message });
            }
        }

        private void HandleGetInfo(SimpleHttpResponse res) {
            var info = new InfoResponse {
                TotemId = _config.TotemId,
                TotemName = _config.TotemName,
                Version = AppInfo.Version,
                HttpPort = _config.EffectiveHttpPort,
                IsSessionActive = _sessionManager.IsSessionActive,
                ActiveClientName = _sessionManager.ActiveClientName,
                ActiveClientHostname = _sessionManager.ActiveClientHostname,
                ActiveClientIp = _sessionManager.ActiveClientIp,
                HasPairedClients = SyncConfig.LoadPairedClients().Count > 0
            };
            SendJson(res, 200, info);
        }

        private void HandlePair(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            PairRequest pairReq = _serializer.Deserialize<PairRequest>(body);
            if (pairReq == null || string.IsNullOrEmpty(pairReq.Pin)) {
                SendJson(res, 400, new PairResponse { Success = false, Error = "PIN obrigatório." });
                return;
            }

            string token, error;
            if (_pairingService.ValidatePinAndPair(pairReq.Pin, pairReq.ClientName, out token, out error)) {
                SendJson(res, 200, new PairResponse {
                    Success = true,
                    Token = token,
                    TotemId = _config.TotemId,
                    TotemName = _config.TotemName
                });
            } else {
                SendJson(res, 400, new PairResponse { Success = false, Error = error });
            }
        }

        private void HandleAcquireSession(SimpleHttpRequest req, SimpleHttpResponse res, string token, string clientName) {
            string body = ReadBody(req);
            SessionRequest sessReq = null;
            try { if (!string.IsNullOrEmpty(body)) sessReq = _serializer.Deserialize<SessionRequest>(body); } catch { }

            string effectiveName = (sessReq != null && !string.IsNullOrEmpty(sessReq.ClientName)) ? sessReq.ClientName.Trim() : clientName;
            string hostname = sessReq != null ? sessReq.Hostname : null;
            string remoteIp = req.RemoteIpAddress;

            string sessionId, error;
            if (_sessionManager.TryAcquireSession(token, effectiveName, hostname, remoteIp, out sessionId, out error)) {
                SendJson(res, 200, new SessionResponse {
                    Success = true,
                    SessionId = sessionId,
                    IsReadOnly = false,
                    TimeoutSeconds = AppInfo.SessionTimeoutSeconds,
                    ActiveClientName = _sessionManager.ActiveClientName,
                    ActiveClientHostname = _sessionManager.ActiveClientHostname,
                    ActiveClientIp = _sessionManager.ActiveClientIp,
                    Message = "Sessão de controle exclusiva adquirida com sucesso."
                });
            } else {
                // Outro operador já está conectado: entra em MODO OBSERVADOR (Somente Leitura)
                SendJson(res, 200, new SessionResponse {
                    Success = true,
                    SessionId = null,
                    IsReadOnly = true,
                    TimeoutSeconds = AppInfo.SessionTimeoutSeconds,
                    ActiveClientName = _sessionManager.ActiveClientName,
                    ActiveClientHostname = _sessionManager.ActiveClientHostname,
                    ActiveClientIp = _sessionManager.ActiveClientIp,
                    Message = string.Format("Modo Observador ativado. O operador '{0}' está controlando o Totem.", _sessionManager.ActiveClientName)
                });
            }
        }

        private void HandleReleaseSession(SimpleHttpRequest req, SimpleHttpResponse res) {
            string sessionId = ExtractSessionId(req);
            _sessionManager.ReleaseSession(sessionId);
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Sessão liberada." });
        }

        private void HandleRenameTotem(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            var renameReq = _serializer.Deserialize<RenameTotemRequest>(body);
            if (renameReq == null || string.IsNullOrEmpty(renameReq.NewName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nova identificação não informada." });
                return;
            }
            string cleanName = renameReq.NewName.Trim();
            _config.TotemName = cleanName;
            _config.Save();
            var renamedHandler = TotemRenamed;
            if (renamedHandler != null) renamedHandler(cleanName);
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Identificação do Totem atualizada para: " + cleanName });
        }

        private void HandleStatus(SimpleHttpRequest req, SimpleHttpResponse res) {
            string sessionId = ExtractSessionId(req);
            string hdrName = req.Headers["X-Client-Name"];
            string hdrHost = req.Headers["X-Client-Hostname"];
            if (!string.IsNullOrEmpty(hdrName)) {
                try { hdrName = Uri.UnescapeDataString(hdrName); } catch { }
            }
            bool isSessionOwner = _sessionManager.HeartbeatIfOwner(sessionId, hdrName, hdrHost, req.RemoteIpAddress);

            StatusResponse status = _player.GetStatus();
            if (status == null) status = new StatusResponse();
            status.TotemName = _config.TotemName;
            status.ActiveClientName = _sessionManager.ActiveClientName;
            status.ActiveClientHostname = _sessionManager.ActiveClientHostname;
            status.ActiveClientIp = _sessionManager.ActiveClientIp;
            status.HasActiveSession = _sessionManager.IsSessionActive;
            status.IsSessionOwner = isSessionOwner;
            status.StartupMode = _config.StartupMode.ToString();
            status.PlaylistMode = _config.PlaylistMode;
            status.LoopSingle = _config.LoopSingle;
            status.LoopMode = _config.PlaylistMode ? "playlist" : "single";
            status.IsMuted = _config.Muted;
            SendJson(res, 200, status);
        }

        private void HandleGetConfig(SimpleHttpResponse res) {
            var cfg = new TotemConfigResponse {
                TotemId = _config.TotemId,
                TotemName = _config.TotemName,
                StartupMode = _config.StartupMode.ToString(),
                PlaylistMode = _config.PlaylistMode,
                LoopSingle = _config.LoopSingle,
                Muted = _config.Muted,
                FolderPath = _config.FolderPath,
                LastVideoPath = _config.LastVideoPath
            };
            SendJson(res, 200, cfg);
        }

        private void HandleSetLoopMode(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            var loopReq = _serializer.Deserialize<SetLoopModeRequest>(body);
            if (loopReq == null) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Parâmetros de repetição inválidos." });
                return;
            }
            bool playlistMode = loopReq.PlaylistMode;
            if (!string.IsNullOrEmpty(loopReq.LoopMode)) {
                playlistMode = string.Equals(loopReq.LoopMode, "playlist", StringComparison.OrdinalIgnoreCase);
            }
            _config.PlaylistMode = playlistMode;
            _config.Save();
            SendJson(res, 200, new ApiResponse {
                Success = true,
                Message = playlistMode ? "Modo de Repetição: Conteúdo da Pasta." : "Modo de Repetição: Arquivo Selecionado."
            });
        }

        private void HandleSetStartupMode(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            var startupReq = _serializer.Deserialize<SetStartupModeRequest>(body);
            if (startupReq == null || string.IsNullOrEmpty(startupReq.StartupMode)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Modo de inicialização não informado." });
                return;
            }

            StartupModeKind targetMode;
            string m = startupReq.StartupMode.Trim();
            if (string.Equals(m, "Kiosk", StringComparison.OrdinalIgnoreCase)) {
                targetMode = StartupModeKind.Kiosk;
            } else if (string.Equals(m, "Task", StringComparison.OrdinalIgnoreCase) || string.Equals(m, "Desktop", StringComparison.OrdinalIgnoreCase) || string.Equals(m, "AreaDeTrabalho", StringComparison.OrdinalIgnoreCase)) {
                targetMode = StartupModeKind.Task;
            } else {
                targetMode = StartupModeKind.Normal;
            }

            string err;
            StartupModeHandler handler = ApplyStartupModeOverride != null ? ApplyStartupModeOverride : new StartupModeHandler(StartupEngine.ApplyStartupMode);
            if (handler(targetMode, out err)) {
                _config.StartupMode = targetMode;
                _config.Save();
                SendJson(res, 200, new ApiResponse {
                    Success = true,
                    Message = string.Format("Modo de inicialização do Totem alterado para: {0}", targetMode)
                });
            } else {
                SendJson(res, 500, new ApiResponse {
                    Success = false,
                    Error = "Falha ao aplicar inicialização no Totem: " + err
                });
            }
        }

        private void HandleGetFolder(SimpleHttpResponse res) {
            string folder = _player.GetCurrentFolder();
            SendJson(res, 200, new FolderResponse { FolderPath = folder ?? string.Empty });
        }

        private void HandleSetFolder(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            var reqDto = _serializer.Deserialize<SetFolderRequest>(body);
            if (reqDto == null || string.IsNullOrEmpty(reqDto.FolderPath)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Caminho da pasta obrigatório." });
                return;
            }

            string folder = reqDto.FolderPath.Trim();
            if (!Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "A pasta informada não existe no totem." });
                return;
            }

            if (_player.ChangeFolder(folder)) {
                _config.FolderPath = folder;
                _config.Save();
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Pasta do totem alterada com sucesso." });
            } else {
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Falha ao definir nova pasta no player." });
            }
        }

        private void HandleGetMedia(SimpleHttpResponse res) {
            string folder = _player.GetCurrentFolder();
            var response = new FolderResponse { FolderPath = folder ?? string.Empty };

            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) {
                try {
                    var dir = new DirectoryInfo(folder);
                    foreach (var f in dir.GetFiles("*.*", SearchOption.TopDirectoryOnly)) {
                        string ext = f.Extension;
                        if (IsSupportedMedia(ext)) {
                            response.Files.Add(new MediaItem {
                                FileName = f.Name,
                                FilePath = f.FullName,
                                SizeBytes = f.Length,
                                SizeFormatted = FormatFileSize(f.Length),
                                LastModified = f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                                IsImage = IsImageFile(ext)
                            });
                        }
                    }
                } catch { }
            }

            SendJson(res, 200, response);
        }

        private void HandleSelectMedia(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            var reqDto = _serializer.Deserialize<SelectMediaRequest>(body);
            if (reqDto == null || string.IsNullOrEmpty(reqDto.FileName)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo obrigatório." });
                return;
            }

            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nenhuma pasta configurada no totem." });
                return;
            }

            string targetPath = Path.Combine(folder, reqDto.FileName.Trim());
            if (!File.Exists(targetPath)) {
                SendJson(res, 404, new ApiResponse { Success = false, Error = "Arquivo não encontrado na pasta do totem." });
                return;
            }

            _player.PlayFile(targetPath);
            SendJson(res, 200, new ApiResponse { Success = true, Message = "Mídia selecionada e em reprodução." });
        }

        private void HandleMute(SimpleHttpRequest req, SimpleHttpResponse res) {
            string body = ReadBody(req);
            var reqDto = _serializer.Deserialize<MuteRequest>(body);
            if (reqDto != null) {
                _player.SetMuted(reqDto.Muted);
                _config.Muted = reqDto.Muted;
                _config.Save();
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Estado de áudio alterado." });
            } else {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Parâmetro muted obrigatório." });
            }
        }

        private void HandleUploadMedia(SimpleHttpRequest req, SimpleHttpResponse res) {
            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Pasta do player não configurada ou inacessível." });
                return;
            }

            string filename = req.QueryString["filename"];
            if (string.IsNullOrEmpty(filename)) {
                filename = req.Headers["X-File-Name"];
            }

            if (string.IsNullOrEmpty(filename)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Nome do arquivo não especificado na requisição." });
                return;
            }

            filename = Path.GetFileName(filename);
            bool overwrite = string.Equals(req.QueryString["overwrite"], "true", StringComparison.OrdinalIgnoreCase);
            bool playImmediately = string.Equals(req.QueryString["playImmediately"], "true", StringComparison.OrdinalIgnoreCase);

            string targetPath = Path.Combine(folder, filename);
            if (File.Exists(targetPath) && !overwrite) {
                SendJson(res, 409, new ApiResponse { Success = false, Error = "Arquivo já existe na pasta do totem. Ative 'Substituir' para sobrescrever." });
                return;
            }

            try {
                using (var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    req.InputStream.CopyTo(fs);
                }

                // Renova o heartbeat da sessão após uploads longos para evitar expiração durante a transferência
                _sessionManager.HeartbeatIfOwner(ExtractSessionId(req));

                if (playImmediately) {
                    _player.PlayFile(targetPath);
                }

                SendJson(res, 200, new ApiResponse {
                    Success = true,
                    Message = string.Format("Arquivo '{0}' enviado com sucesso.{1}",
                        filename, playImmediately ? " Reprodução iniciada imediatamente." : "")
                });
            } catch (Exception ex) {
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Erro ao gravar arquivo no totem: " + ex.Message });
            }
        }

        private void HandleDeleteMedia(string filename, SimpleHttpResponse res) {
            filename = Uri.UnescapeDataString(filename ?? string.Empty);
            string folder = _player.GetCurrentFolder();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                SendJson(res, 400, new ApiResponse { Success = false, Error = "Pasta do totem não configurada." });
                return;
            }

            string target = Path.Combine(folder, Path.GetFileName(filename));
            if (!File.Exists(target)) {
                SendJson(res, 404, new ApiResponse { Success = false, Error = "Arquivo não encontrado." });
                return;
            }

            try {
                File.Delete(target);
                SendJson(res, 200, new ApiResponse { Success = true, Message = "Arquivo excluído com sucesso." });
            } catch (Exception ex) {
                SendJson(res, 500, new ApiResponse { Success = false, Error = "Erro ao excluir arquivo: " + ex.Message });
            }
        }

        private static string ExtractBearerToken(SimpleHttpRequest req) {
            string auth = req.Headers["Authorization"];
            if (!string.IsNullOrEmpty(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) {
                return auth.Substring(7).Trim();
            }
            return req.QueryString["token"];
        }

        private static string ExtractSessionId(SimpleHttpRequest req) {
            string sess = req.Headers["X-Session-Id"];
            if (!string.IsNullOrEmpty(sess)) return sess.Trim();
            return req.QueryString["sessionId"];
        }

        private static string ReadBody(SimpleHttpRequest req) {
            if (!req.HasEntityBody) return string.Empty;
            using (var reader = new StreamReader(req.InputStream, req.ContentEncoding)) {
                return reader.ReadToEnd();
            }
        }

        private void SendJson(SimpleHttpResponse res, int statusCode, object data) {
            res.StatusCode = statusCode;
            res.ContentType = "application/json; charset=utf-8";
            byte[] bytes = Encoding.UTF8.GetBytes(_serializer.Serialize(data));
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
            string lower = ext.ToLowerInvariant();
            return lower == ".mp4" || lower == ".mkv" || lower == ".avi" || lower == ".webm" ||
                   lower == ".mov" || lower == ".wmv" || lower == ".m4v" || lower == ".jpg" ||
                   lower == ".jpeg" || lower == ".png" || lower == ".bmp" || lower == ".gif";
        }

        private static bool IsImageFile(string ext) {
            if (string.IsNullOrEmpty(ext)) return false;
            string lower = ext.ToLowerInvariant();
            return lower == ".jpg" || lower == ".jpeg" || lower == ".png" || lower == ".bmp" || lower == ".gif";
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
