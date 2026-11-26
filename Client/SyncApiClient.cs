using System;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class SyncApiClient {
        private readonly ClientConfig _config;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();
        private volatile string _sessionId;
        private volatile bool _isReadOnly;
        private volatile string _activeOperator;

        public event Action<string> SessionLost;

        public string SessionId {
            get { return _sessionId; }
        }

        public void ClearLocalSession(bool isReadOnly, string activeOperator) {
            _sessionId = null;
            _isReadOnly = isReadOnly;
            _activeOperator = activeOperator;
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
                string ip = string.IsNullOrEmpty(_config.LastKnownIp) ? "localhost" : _config.LastKnownIp;
                int port = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort;
                return string.Format("http://{0}:{1}", ip, port);
            }
        }

        static SyncApiClient() {
            ServicePointManager.DefaultConnectionLimit = 16;
            ServicePointManager.Expect100Continue = false;
        }

        public SyncApiClient(ClientConfig config) {
            _config = config;
        }

        public bool TestConnection(out InfoResponse info, out string error) {
            info = null;
            error = null;
            try {
                string json = SendHttp("GET", "/api/info", null, false, false, 2500);
                info = _serializer.Deserialize<InfoResponse>(json);
                return info != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool Pair(string pin, string clientName, out PairResponse resp, out string error) {
            resp = null;
            error = null;
            try {
                var req = new PairRequest { Pin = pin, ClientName = clientName };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/pair", body, false, false, 4000);
                resp = _serializer.Deserialize<PairResponse>(json);
                if (resp != null && resp.Success) {
                    _config.AuthToken = resp.Token;
                    _config.PairedTotemId = resp.TotemId;
                    if (!string.IsNullOrEmpty(resp.TotemName)) {
                        _config.PairedTotemName = resp.TotemName;
                    }
                    _config.Save();
                    return true;
                }
                error = resp != null ? resp.Error : "Falha no pareamento.";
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
                var req = new SessionRequest {
                    Token = _config.AuthToken,
                    ClientName = _config.ClientName,
                    Hostname = Environment.MachineName
                };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/session/acquire", body, true, false, 3000);
                var resp = _serializer.Deserialize<SessionResponse>(json);
                if (resp != null && resp.Success) {
                    _sessionId = resp.SessionId;
                    _isReadOnly = resp.IsReadOnly;
                    _activeOperator = resp.ActiveClientName;
                    isReadOnly = resp.IsReadOnly;
                    activeOperator = resp.ActiveClientName;
                    return true;
                }
                error = resp != null ? resp.Error : "Não foi possível adquirir a sessão.";
                return false;
            } catch (Exception ex) {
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
                var req = new RenameTotemRequest { NewName = newName };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/totem/rename", body, true, true, 3000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) {
                    _config.PairedTotemName = newName;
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
                _sessionId = null;
            }
        }

        public bool Unpair(out string error) {
            error = null;
            try {
                string json = SendHttp("POST", "/api/pair/unpair", null, true, true, 3000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
                _sessionId = null;
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao desparear.";
                return false;
            } catch (Exception ex) {
                _sessionId = null;
                error = ex.Message;
                return false;
            }
        }

        public bool ForceUnlock(out string error) {
            error = null;
            try {
                string json = SendHttp("POST", "/api/session/force-unlock", null, true, false, 3000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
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
                string json = SendHttp("GET", "/api/status", null, true, true, 4000);
                status = _serializer.Deserialize<StatusResponse>(json);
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
                folder = _serializer.Deserialize<FolderResponse>(json);
                return folder != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool SetFolder(string folderPath, out string error) {
            error = null;
            try {
                var req = new SetFolderRequest { FolderPath = folderPath };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/folder", body, true, true, 4000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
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
                var req = new SelectMediaRequest { FileName = fileName };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/control/select", body, true, true, 3000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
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
            try {
                string url = "/api/control/" + action.ToLowerInvariant();
                string json = SendHttp("POST", url, null, true, true, 3000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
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
                var req = new MuteRequest { Muted = muted };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/control/mute", body, true, true, 3000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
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
            try {
                string url = "/api/media/" + Uri.EscapeDataString(fileName);
                string json = SendHttp("DELETE", url, null, true, true, 4000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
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
                var req = new SetStartupModeRequest { StartupMode = mode };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/config/startup", body, true, true, 4000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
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
                var req = new SetLoopModeRequest { PlaylistMode = playlistMode, LoopMode = playlistMode ? "playlist" : "single" };
                string body = _serializer.Serialize(req);
                string json = SendHttp("POST", "/api/config/loop", body, true, true, 4000);
                var resp = _serializer.Deserialize<ApiResponse>(json);
                if (resp != null && resp.Success) return true;
                error = resp != null ? resp.Error : "Falha ao alterar modo de repetição.";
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
                config = _serializer.Deserialize<TotemConfigResponse>(json);
                return config != null;
            } catch (Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool UploadMedia(string filePath, bool playImmediately, bool overwrite, out string error, Action<int> onProgress = null) {
            error = null;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) {
                error = "Arquivo local não encontrado.";
                return false;
            }

            try {
                string filename = Path.GetFileName(filePath);
                string url = string.Format("{0}/api/media/upload?filename={1}&playImmediately={2}&overwrite={3}",
                    BaseUrl, Uri.EscapeDataString(filename), playImmediately ? "true" : "false", overwrite ? "true" : "false");

                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.Timeout = 300000; // 5 minutos para vídeos grandes
                req.ReadWriteTimeout = 60000;
                req.KeepAlive = false;
                req.AllowWriteStreamBuffering = false;
                req.Headers.Add("Authorization", "Bearer " + _config.AuthToken);
                if (!string.IsNullOrEmpty(_sessionId)) {
                    req.Headers.Add("X-Session-Id", _sessionId);
                }

                using (var fileStream = File.OpenRead(filePath)) {
                    long totalBytes = fileStream.Length;
                    req.ContentLength = totalBytes;
                    using (var reqStream = req.GetRequestStream()) {
                        byte[] buf = new byte[65536];
                        long sent = 0;
                        int lastPct = -1;
                        int read;
                        while ((read = fileStream.Read(buf, 0, buf.Length)) > 0) {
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
                        if (onProgress != null && lastPct < 100) onProgress(100);
                    }
                }

                using (var resp = (HttpWebResponse)req.GetResponse()) {
                    using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                        string json = reader.ReadToEnd();
                        var apiResp = _serializer.Deserialize<ApiResponse>(json);
                        if (apiResp != null && apiResp.Success) return true;
                        error = apiResp != null ? apiResp.Error : "Falha no upload.";
                        return false;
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

        private string SendHttp(string method, string relativePath, string body, bool auth, bool session, int timeoutMs) {
            string url = BaseUrl + relativePath;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.KeepAlive = false;

            if (auth && !string.IsNullOrEmpty(_config.AuthToken)) {
                req.Headers.Add("Authorization", "Bearer " + _config.AuthToken);
                if (!string.IsNullOrEmpty(_config.ClientName)) {
                    req.Headers.Add("X-Client-Name", Uri.EscapeDataString(_config.ClientName));
                }
                req.Headers.Add("X-Client-Hostname", Environment.MachineName);
            }
            if (session && !string.IsNullOrEmpty(_sessionId)) {
                req.Headers.Add("X-Session-Id", _sessionId);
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
                    using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                        return reader.ReadToEnd();
                    }
                }
            } catch (WebException wex) {
                throw new Exception(HandleWebException(wex), wex);
            }
        }

        private string HandleWebException(WebException wex) {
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

            string parsedError = null;
            if (!string.IsNullOrEmpty(rawBody)) {
                try {
                    var apiResp = _serializer.Deserialize<ApiResponse>(rawBody);
                    if (apiResp != null) {
                        parsedError = !string.IsNullOrEmpty(apiResp.Error) ? apiResp.Error : apiResp.Message;
                    }
                } catch { }
            }

            string message = !string.IsNullOrEmpty(parsedError) ? parsedError : wex.Message;
            if (statusCode == 423) {
                if (string.IsNullOrEmpty(parsedError)) {
                    message = "Sessão bloqueada ou expirada no Totem. Assuma o controle para continuar.";
                }
                _sessionId = null;
                _isReadOnly = true;
                Action<string> handler = SessionLost;
                if (handler != null) {
                    handler(message);
                }
            } else if (statusCode == 401) {
                _sessionId = null;
            }

            return message;
        }
    }
}
