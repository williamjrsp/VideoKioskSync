using System;

namespace VideoKioskSync {
    public class SessionManager {
        private readonly object _lock = new object();
        private string _activeSessionId;
        private string _activeToken;
        private string _activeClientName;
        private string _activeClientHostname;
        private string _activeClientIp;
        private DateTime _lastHeartbeat;
        private readonly TimeSpan _timeout = TimeSpan.FromSeconds(AppInfo.SessionTimeoutSeconds);

        public event Action<bool, string> SessionStateChanged;

        public bool IsSessionActive {
            get {
                lock (_lock) {
                    CleanExpiredSession();
                    return !string.IsNullOrEmpty(_activeSessionId);
                }
            }
        }

        public string ActiveClientName {
            get {
                lock (_lock) {
                    CleanExpiredSession();
                    return _activeClientName;
                }
            }
        }

        public string ActiveClientHostname {
            get {
                lock (_lock) {
                    CleanExpiredSession();
                    return _activeClientHostname;
                }
            }
        }

        public string ActiveClientIp {
            get {
                lock (_lock) {
                    CleanExpiredSession();
                    return _activeClientIp;
                }
            }
        }

        public string ActiveToken {
            get {
                lock (_lock) {
                    CleanExpiredSession();
                    return _activeToken;
                }
            }
        }

        public string ActiveSessionId {
            get {
                lock (_lock) {
                    CleanExpiredSession();
                    return _activeSessionId;
                }
            }
        }

        private void CleanExpiredSession() {
            if (!string.IsNullOrEmpty(_activeSessionId)) {
                if ((DateTime.UtcNow - _lastHeartbeat) > _timeout) {
                    string expiredClient = _activeClientName;
                    _activeSessionId = null;
                    _activeToken = null;
                    _activeClientName = null;
                    _activeClientHostname = null;
                    _activeClientIp = null;

                    Action<bool, string> handler = SessionStateChanged;
                    if (handler != null) {
                        handler(false, expiredClient);
                    }
                }
            }
        }

        public bool TryAcquireSession(string token, string clientName, out string sessionId, out string error) {
            return TryAcquireSession(token, clientName, null, null, out sessionId, out error);
        }

        public bool TryAcquireSession(string token, string clientName, string hostname, string remoteIp, out string sessionId, out string error) {
            sessionId = null;
            error = null;

            if (string.IsNullOrEmpty(token)) {
                error = "Token não fornecido.";
                return false;
            }

            lock (_lock) {
                CleanExpiredSession();

                // Caso 1: Nenhuma sessão ativa -> Adquire
                if (string.IsNullOrEmpty(_activeSessionId)) {
                    _activeSessionId = Guid.NewGuid().ToString("N");
                    _activeToken = token;
                    _activeClientName = string.IsNullOrEmpty(clientName) ? "Usuario1" : clientName.Trim();
                    _activeClientHostname = string.IsNullOrEmpty(hostname) ? string.Empty : hostname.Trim();
                    _activeClientIp = string.IsNullOrEmpty(remoteIp) ? string.Empty : remoteIp.Trim();
                    _lastHeartbeat = DateTime.UtcNow;

                    sessionId = _activeSessionId;

                    Action<bool, string> handler = SessionStateChanged;
                    if (handler != null) {
                        handler(true, _activeClientName);
                    }
                    return true;
                }

                // Caso 2: O mesmo cliente com o mesmo token reconectando -> Renova
                if (string.Equals(_activeToken, token, StringComparison.OrdinalIgnoreCase)) {
                    _lastHeartbeat = DateTime.UtcNow;
                    bool changed = false;
                    if (!string.IsNullOrEmpty(clientName) && !string.Equals(_activeClientName, clientName.Trim(), StringComparison.Ordinal)) {
                        _activeClientName = clientName.Trim();
                        changed = true;
                    }
                    if (!string.IsNullOrEmpty(hostname) && !string.Equals(_activeClientHostname, hostname.Trim(), StringComparison.Ordinal)) {
                        _activeClientHostname = hostname.Trim();
                        changed = true;
                    }
                    if (!string.IsNullOrEmpty(remoteIp) && !string.Equals(_activeClientIp, remoteIp.Trim(), StringComparison.Ordinal)) {
                        _activeClientIp = remoteIp.Trim();
                        changed = true;
                    }
                    if (changed) {
                        Action<bool, string> handler = SessionStateChanged;
                        if (handler != null) handler(true, _activeClientName);
                    }
                    sessionId = _activeSessionId;
                    return true;
                }

                // Caso 3: Outro cliente tentando conectar com sessão ativa dentro da janela
                int remainingSeconds = (int)Math.Max(1, (_timeout - (DateTime.UtcNow - _lastHeartbeat)).TotalSeconds);
                error = string.Format("O totem está em uso no momento por '{0}'. Tente novamente em {1} segundos.",
                    _activeClientName, remainingSeconds);
                return false;
            }
        }

        public bool ValidateSession(string sessionId, out string error) {
            error = null;
            if (string.IsNullOrEmpty(sessionId)) {
                error = "ID de sessão ausente.";
                return false;
            }

            lock (_lock) {
                CleanExpiredSession();

                if (string.IsNullOrEmpty(_activeSessionId)) {
                    error = "Nenhuma sessão ativa no totem.";
                    return false;
                }

                if (!string.Equals(_activeSessionId, sessionId, StringComparison.OrdinalIgnoreCase)) {
                    error = "Sessão inválida ou substituída por outro operador.";
                    return false;
                }

                _lastHeartbeat = DateTime.UtcNow;
                return true;
            }
        }

        public bool HeartbeatIfOwner(string sessionId, string clientName = null, string hostname = null, string remoteIp = null) {
            lock (_lock) {
                CleanExpiredSession();
                if (!string.IsNullOrEmpty(_activeSessionId) &&
                    !string.IsNullOrEmpty(sessionId) &&
                    string.Equals(_activeSessionId, sessionId, StringComparison.OrdinalIgnoreCase)) {
                    _lastHeartbeat = DateTime.UtcNow;
                    bool changed = false;
                    if (!string.IsNullOrEmpty(clientName) && !string.Equals(_activeClientName, clientName.Trim(), StringComparison.Ordinal)) {
                        _activeClientName = clientName.Trim();
                        changed = true;
                    }
                    if (!string.IsNullOrEmpty(hostname) && !string.Equals(_activeClientHostname, hostname.Trim(), StringComparison.Ordinal)) {
                        _activeClientHostname = hostname.Trim();
                        changed = true;
                    }
                    if (!string.IsNullOrEmpty(remoteIp) && !string.Equals(_activeClientIp, remoteIp.Trim(), StringComparison.Ordinal)) {
                        _activeClientIp = remoteIp.Trim();
                        changed = true;
                    }
                    if (changed) {
                        Action<bool, string> handler = SessionStateChanged;
                        if (handler != null) handler(true, _activeClientName);
                    }
                    return true;
                }
                return false;
            }
        }

        public bool ReleaseSession(string sessionId) {
            lock (_lock) {
                if (!string.IsNullOrEmpty(_activeSessionId) &&
                    string.Equals(_activeSessionId, sessionId, StringComparison.OrdinalIgnoreCase)) {

                    string client = _activeClientName;
                    _activeSessionId = null;
                    _activeToken = null;
                    _activeClientName = null;
                    _activeClientHostname = null;
                    _activeClientIp = null;

                    Action<bool, string> handler = SessionStateChanged;
                    if (handler != null) {
                        handler(false, client);
                    }
                    return true;
                }
                return false;
            }
        }

        public void ForceUnlock() {
            lock (_lock) {
                string client = _activeClientName;
                _activeSessionId = null;
                _activeToken = null;
                _activeClientName = null;

                Action<bool, string> handler = SessionStateChanged;
                if (handler != null) {
                    handler(false, client);
                }
            }
        }
    }
}
