using System;
using System.Collections.Generic;

namespace VideoKioskSync {
    public class RecentConnectionInfo {
        public string SessionId;
        public string Token;
        public string ClientName;
        public string Hostname;
        public string RemoteIp;
        public DateTime ConnectedAtLocal;
        public bool IsActive;
    }

    public sealed class SessionSnapshot {
        public bool IsSessionActive;
        public string ActiveClientName;
        public string ActiveClientHostname;
        public string ActiveClientIp;
        public string ActiveToken;
        public string ActiveSessionId;
        public int ConnectedCount;
        public int SessionRemainingSeconds;
        public int PriorityGraceRemainingSeconds;
        public bool IsInPriorityGrace {
            get { return PriorityGraceRemainingSeconds > 0; }
        }
    }

    public class SessionManager {
        private class ClientConnection {
            public string SessionId;
            public string Token;
            public string ClientName;
            public string Hostname;
            public string RemoteIp;
            public DateTime ConnectedAtUtc;
            public DateTime LastSeenUtc;
            public DateTime LastActivityUtc;
        }

        private readonly object _lock = new object();
        private readonly List<ClientConnection> _connections = new List<ClientConnection>();
        private readonly List<RecentConnectionInfo> _recentConnections = new List<RecentConnectionInfo>();
        private readonly TimeSpan _timeout;
        private readonly TimeSpan _livenessTimeout;
        private readonly TimeSpan _priorityGraceTimeout;

        public SessionManager()
            : this(
                TimeSpan.FromSeconds(AppInfo.SessionTimeoutSeconds),
                TimeSpan.FromSeconds(AppInfo.ConnectionLivenessTimeoutSeconds),
                TimeSpan.FromSeconds(AppInfo.OperatorPriorityGraceSeconds))
        { }

        public SessionManager(TimeSpan sessionTimeout, TimeSpan livenessTimeout, TimeSpan priorityGraceTimeout) {
            _timeout = sessionTimeout;
            _livenessTimeout = livenessTimeout;
            _priorityGraceTimeout = priorityGraceTimeout;
        }

        private string _priorityToken;
        private string _priorityClientName;
        private string _priorityHostname;
        private string _priorityRemoteIp;
        private DateTime _priorityExpiresAtUtc;

        public event Action<bool, string> SessionStateChanged;

        private bool HasActivePriorityGrace(DateTime nowUtc) {
            return !string.IsNullOrEmpty(_priorityToken) && nowUtc < _priorityExpiresAtUtc;
        }

        private void ClearPriorityGrace() {
            _priorityToken = null;
            _priorityClientName = null;
            _priorityHostname = null;
            _priorityRemoteIp = null;
            _priorityExpiresAtUtc = DateTime.MinValue;
        }

        private static bool IdentityFieldMatches(string stored, string incoming) {
            if (string.IsNullOrEmpty(stored)) return true;
            if (string.IsNullOrEmpty(incoming)) return false;
            return string.Equals(stored, incoming, StringComparison.OrdinalIgnoreCase);
        }

        private bool IsPriorityClient(string token, string hostname, string remoteIp) {
            if (string.IsNullOrEmpty(_priorityToken) || string.IsNullOrEmpty(token)) return false;
            if (!string.Equals(_priorityToken, token, StringComparison.OrdinalIgnoreCase)) return false;
            bool sameHost = IdentityFieldMatches(_priorityHostname, hostname);
            bool sameIp = IdentityFieldMatches(_priorityRemoteIp, remoteIp);
            return sameHost && sameIp;
        }

        public SessionSnapshot GetSnapshot() {
            List<KeyValuePair<bool, string>> pendingEvents = null;
            SessionSnapshot snap;
            lock (_lock) {
                CleanExpiredSessionLocked(ref pendingEvents);
                DateTime now = DateTime.UtcNow;
                bool inGrace = HasActivePriorityGrace(now);
                int graceSec = inGrace ? (int)Math.Max(0, Math.Ceiling((_priorityExpiresAtUtc - now).TotalSeconds)) : 0;
                bool active = _connections.Count > 0 && !inGrace;
                int remSec = 0;
                if (active) {
                    double rem = (_timeout - (now - _connections[0].LastActivityUtc)).TotalSeconds;
                    remSec = (int)Math.Max(0, rem);
                }

                snap = new SessionSnapshot {
                    IsSessionActive = active,
                    ActiveClientName = active ? _connections[0].ClientName : null,
                    ActiveClientHostname = active ? _connections[0].Hostname : null,
                    ActiveClientIp = active ? _connections[0].RemoteIp : null,
                    ActiveToken = active ? _connections[0].Token : null,
                    ActiveSessionId = active ? _connections[0].SessionId : null,
                    ConnectedCount = _connections.Count,
                    SessionRemainingSeconds = remSec,
                    PriorityGraceRemainingSeconds = graceSec
                };
            }
            DispatchEvents(pendingEvents);
            return snap;
        }

        public int PriorityGraceRemainingSeconds {
            get { return GetSnapshot().PriorityGraceRemainingSeconds; }
        }

        public bool IsSessionActive {
            get { return GetSnapshot().IsSessionActive; }
        }

        public int ConnectedCount {
            get { return GetSnapshot().ConnectedCount; }
        }

        public int SessionRemainingSeconds {
            get { return GetSnapshot().SessionRemainingSeconds; }
        }

        public string ActiveClientName {
            get { return GetSnapshot().ActiveClientName; }
        }

        public string ActiveClientHostname {
            get { return GetSnapshot().ActiveClientHostname; }
        }

        public string ActiveClientIp {
            get { return GetSnapshot().ActiveClientIp; }
        }

        public string ActiveToken {
            get { return GetSnapshot().ActiveToken; }
        }

        public string ActiveSessionId {
            get { return GetSnapshot().ActiveSessionId; }
        }

        private static void EnqueueEvent(ref List<KeyValuePair<bool, string>> pendingEvents, bool active, string clientName) {
            if (pendingEvents == null) pendingEvents = new List<KeyValuePair<bool, string>>(2);
            pendingEvents.Add(new KeyValuePair<bool, string>(active, clientName));
        }

        private void DispatchEvents(List<KeyValuePair<bool, string>> pendingEvents) {
            if (pendingEvents == null || pendingEvents.Count == 0) return;
            Action<bool, string> handler = SessionStateChanged;
            if (handler == null) return;
            for (int i = 0; i < pendingEvents.Count; i++) {
                try {
                    handler(pendingEvents[i].Key, pendingEvents[i].Value);
                } catch { }
            }
        }

        private void CleanExpiredSessionLocked(ref List<KeyValuePair<bool, string>> pendingEvents) {
            DateTime now = DateTime.UtcNow;

            // Verifica se a janela de prioridade de 1 minuto acabou
            if (!string.IsNullOrEmpty(_priorityToken) && now >= _priorityExpiresAtUtc) {
                ClearPriorityGrace();
                if (_connections.Count > 0) {
                    _connections[0].LastActivityUtc = now;
                    _connections[0].LastSeenUtc = now;
                    EnqueueEvent(ref pendingEvents, true, _connections[0].ClientName);
                }
            }

            if (_connections.Count == 0) return;

            bool inGrace = HasActivePriorityGrace(now);
            ClientConnection expiredOperator = null;

            // 1. Remove conexões que perderam liveness de rede (30s sem heartbeat)
            for (int i = _connections.Count - 1; i >= 0; i--) {
                if ((now - _connections[i].LastSeenUtc) > _livenessTimeout) {
                    if (i == 0 && !inGrace) {
                        expiredOperator = _connections[0];
                    }
                    _connections.RemoveAt(i);
                }
            }

            // 2. Verifica expiração de inatividade (15 minutos) do operador atual
            if (!inGrace && expiredOperator == null && _connections.Count > 0 && (now - _connections[0].LastActivityUtc) > _timeout) {
                expiredOperator = _connections[0];
                _connections.RemoveAt(0);
            }

            if (expiredOperator != null) {
                if (_connections.Count > 0) {
                    _priorityToken = expiredOperator.Token;
                    _priorityClientName = expiredOperator.ClientName;
                    _priorityHostname = expiredOperator.Hostname;
                    _priorityRemoteIp = expiredOperator.RemoteIp;
                    _priorityExpiresAtUtc = now.Add(_priorityGraceTimeout);
                } else {
                    ClearPriorityGrace();
                }
                EnqueueEvent(ref pendingEvents, false, expiredOperator.ClientName);
            }
        }

        public bool TryAcquireSession(string token, string clientName, out string sessionId, out string error) {
            bool isReadOnly;
            int queuePos;
            return TryAcquireQueuedSession(token, clientName, null, null, null, out sessionId, out isReadOnly, out queuePos, out error) && !isReadOnly;
        }

        public bool TryAcquireSession(string token, string clientName, string hostname, string remoteIp, out string sessionId, out string error) {
            bool isReadOnly;
            int queuePos;
            return TryAcquireQueuedSession(token, clientName, hostname, remoteIp, null, out sessionId, out isReadOnly, out queuePos, out error) && !isReadOnly;
        }

        public bool TryAcquireQueuedSession(
            string token,
            string clientName,
            string hostname,
            string remoteIp,
            string existingSessionId,
            out string sessionId,
            out bool isReadOnly,
            out int queuePosition,
            out string error)
        {
            sessionId = null;
            isReadOnly = false;
            queuePosition = 0;
            error = null;

            if (string.IsNullOrEmpty(token)) {
                error = "Token não fornecido.";
                return false;
            }

            string cleanName = string.IsNullOrEmpty(clientName) ? "Usuario1" : clientName.Trim();
            string cleanHost = string.IsNullOrEmpty(hostname) ? string.Empty : hostname.Trim();
            string cleanIp = string.IsNullOrEmpty(remoteIp) ? string.Empty : remoteIp.Trim();

            List<KeyValuePair<bool, string>> pendingEvents = null;
            bool result = false;

            lock (_lock) {
                CleanExpiredSessionLocked(ref pendingEvents);
                DateTime now = DateTime.UtcNow;

                bool inGrace = HasActivePriorityGrace(now);
                if (inGrace && _connections.Count == 0) {
                    ClearPriorityGrace();
                    inGrace = false;
                }
                if (inGrace && IsPriorityClient(token, cleanHost, cleanIp)) {
                    ClearPriorityGrace();
                    for (int i = _connections.Count - 1; i >= 0; i--) {
                        var c = _connections[i];
                        bool sameToken = string.Equals(c.Token, token, StringComparison.OrdinalIgnoreCase);
                        bool matchId = sameToken && !string.IsNullOrEmpty(existingSessionId) && string.Equals(c.SessionId, existingSessionId, StringComparison.OrdinalIgnoreCase);
                        bool matchToken = sameToken &&
                                          IdentityFieldMatches(c.Hostname, cleanHost) &&
                                          IdentityFieldMatches(c.RemoteIp, cleanIp);
                        if (matchId || matchToken) {
                            _connections.RemoveAt(i);
                        }
                    }
                    if (_connections.Count >= AppInfo.MaxConcurrentConnections) {
                        _connections.RemoveAt(_connections.Count - 1);
                    }
                    var priorityConn = new ClientConnection {
                        SessionId = Guid.NewGuid().ToString("N"),
                        Token = token,
                        ClientName = cleanName,
                        Hostname = cleanHost,
                        RemoteIp = cleanIp,
                        ConnectedAtUtc = now,
                        LastSeenUtc = now,
                        LastActivityUtc = now
                    };
                    _connections.Insert(0, priorityConn);
                    RecordRecentConnectionLocked(priorityConn);
                    queuePosition = 1;
                    isReadOnly = false;
                    sessionId = priorityConn.SessionId;
                    EnqueueEvent(ref pendingEvents, true, priorityConn.ClientName);
                    result = true;
                } else {
                    // 1. Verifica se já existe conexão ativa DESTE MESMO TOKEN (por SessionId ou Token+Host/IP)
                    int existingIndex = -1;
                    if (!string.IsNullOrEmpty(existingSessionId)) {
                        for (int i = 0; i < _connections.Count; i++) {
                            if (string.Equals(_connections[i].SessionId, existingSessionId, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(_connections[i].Token, token, StringComparison.OrdinalIgnoreCase)) {
                                existingIndex = i;
                                break;
                            }
                        }
                    }

                    if (existingIndex < 0) {
                        for (int i = 0; i < _connections.Count; i++) {
                            var c = _connections[i];
                            bool sameToken = string.Equals(c.Token, token, StringComparison.OrdinalIgnoreCase);
                            bool sameHost = IdentityFieldMatches(c.Hostname, cleanHost);
                            bool sameIp = IdentityFieldMatches(c.RemoteIp, cleanIp);
                            if (sameToken && sameHost && sameIp) {
                                existingIndex = i;
                                break;
                            }
                        }
                    }

                    if (existingIndex >= 0) {
                        var conn = _connections[existingIndex];
                        conn.LastSeenUtc = now;
                        bool changed = UpdateConnectionMetadata(conn, cleanName, cleanHost, cleanIp);
                        if (existingIndex == 0 && !inGrace) {
                            conn.LastActivityUtc = now;
                            isReadOnly = false;
                            if (changed) EnqueueEvent(ref pendingEvents, true, conn.ClientName);
                        } else {
                            isReadOnly = true;
                        }
                        sessionId = conn.SessionId;
                        RecordRecentConnectionLocked(conn);
                        queuePosition = existingIndex + 1;
                        result = true;
                    } else {
                        // 2. Verifica limite máximo de 3 conexões simultâneas (reservando 1 vaga se em janela de prioridade)
                        int effectiveMax = inGrace ? Math.Max(1, AppInfo.MaxConcurrentConnections - 1) : AppInfo.MaxConcurrentConnections;
                        if (_connections.Count >= effectiveMax) {
                            error = string.Format("Limite de {0} conexões simultâneas atingido no Totem. Aguarde outro usuário desconectar.",
                                AppInfo.MaxConcurrentConnections);
                            result = false;
                        } else {
                            // 3. Adiciona ao final da fila FIFO
                            var newConn = new ClientConnection {
                                SessionId = Guid.NewGuid().ToString("N"),
                                Token = token,
                                ClientName = cleanName,
                                Hostname = cleanHost,
                                RemoteIp = cleanIp,
                                ConnectedAtUtc = now,
                                LastSeenUtc = now,
                                LastActivityUtc = now
                            };
                            _connections.Add(newConn);
                            RecordRecentConnectionLocked(newConn);

                            queuePosition = _connections.Count;
                            isReadOnly = inGrace || queuePosition > 1;
                            sessionId = newConn.SessionId;

                            if (!inGrace && queuePosition == 1) {
                                EnqueueEvent(ref pendingEvents, true, newConn.ClientName);
                            }
                            result = true;
                        }
                    }
                }
            }

            DispatchEvents(pendingEvents);
            return result;
        }

        private static bool UpdateConnectionMetadata(ClientConnection conn, string name, string host, string ip) {
            bool changed = false;
            if (!string.IsNullOrEmpty(name) && !string.Equals(conn.ClientName, name, StringComparison.Ordinal)) {
                conn.ClientName = name;
                changed = true;
            }
            if (!string.IsNullOrEmpty(host) && !string.Equals(conn.Hostname, host, StringComparison.Ordinal)) {
                conn.Hostname = host;
                changed = true;
            }
            if (!string.IsNullOrEmpty(ip) && !string.Equals(conn.RemoteIp, ip, StringComparison.Ordinal)) {
                conn.RemoteIp = ip;
                changed = true;
            }
            return changed;
        }

        public bool ValidateSession(string sessionId, out string error) {
            return ValidateSession(sessionId, null, out error);
        }

        public bool ValidateSession(string sessionId, string token, out string error) {
            error = null;
            if (string.IsNullOrEmpty(sessionId)) {
                error = "ID de sessão ausente.";
                return false;
            }

            List<KeyValuePair<bool, string>> pendingEvents = null;
            bool valid = false;

            lock (_lock) {
                CleanExpiredSessionLocked(ref pendingEvents);

                if (_connections.Count == 0 || HasActivePriorityGrace(DateTime.UtcNow)) {
                    error = "Nenhuma sessão ativa no totem.";
                } else if (!string.Equals(_connections[0].SessionId, sessionId, StringComparison.OrdinalIgnoreCase)) {
                    error = "Sessão inválida, expirada ou em modo observador.";
                } else if (!string.IsNullOrEmpty(token) && !string.Equals(_connections[0].Token, token, StringComparison.OrdinalIgnoreCase)) {
                    error = "Sessão não pertence ao token autenticado.";
                } else {
                    DateTime now = DateTime.UtcNow;
                    _connections[0].LastSeenUtc = now;
                    _connections[0].LastActivityUtc = now;
                    valid = true;
                }
            }

            DispatchEvents(pendingEvents);
            return valid;
        }

        public bool HeartbeatIfOwner(string sessionId, string clientName = null, string hostname = null, string remoteIp = null, string token = null) {
            int queuePos;
            int remaining;
            int count;
            string promotedId;
            return HeartbeatConnection(sessionId, token, clientName, hostname, remoteIp, out queuePos, out remaining, out count, out promotedId);
        }

        public bool HeartbeatConnection(
            string sessionId,
            string clientName,
            string hostname,
            string remoteIp,
            out int queuePosition,
            out int sessionRemainingSeconds,
            out int connectedCount,
            out string promotedSessionId)
        {
            return HeartbeatConnection(sessionId, null, clientName, hostname, remoteIp,
                out queuePosition, out sessionRemainingSeconds, out connectedCount, out promotedSessionId);
        }

        public bool HeartbeatConnection(
            string sessionId,
            string token,
            string clientName,
            string hostname,
            string remoteIp,
            out int queuePosition,
            out int sessionRemainingSeconds,
            out int connectedCount,
            out string promotedSessionId)
        {
            queuePosition = 0;
            sessionRemainingSeconds = 0;
            connectedCount = 0;
            promotedSessionId = null;

            List<KeyValuePair<bool, string>> pendingEvents = null;
            bool isOwner = false;

            lock (_lock) {
                CleanExpiredSessionLocked(ref pendingEvents);

                DateTime now = DateTime.UtcNow;
                bool inGrace = HasActivePriorityGrace(now);
                if (inGrace && _connections.Count == 0) {
                    ClearPriorityGrace();
                    inGrace = false;
                }
                connectedCount = _connections.Count;
                if (_connections.Count > 0 && !inGrace) {
                    double rem = (_timeout - (now - _connections[0].LastActivityUtc)).TotalSeconds;
                    sessionRemainingSeconds = (int)Math.Max(0, rem);
                }

                if (!string.IsNullOrEmpty(sessionId)) {
                    for (int i = 0; i < _connections.Count; i++) {
                        if (string.Equals(_connections[i].SessionId, sessionId, StringComparison.OrdinalIgnoreCase)) {
                            if (!string.IsNullOrEmpty(token) && !string.Equals(_connections[i].Token, token, StringComparison.OrdinalIgnoreCase)) {
                                break;
                            }
                            var conn = _connections[i];
                            conn.LastSeenUtc = now;
                            bool changed = UpdateConnectionMetadata(
                                conn,
                                string.IsNullOrEmpty(clientName) ? null : clientName.Trim(),
                                string.IsNullOrEmpty(hostname) ? null : hostname.Trim(),
                                string.IsNullOrEmpty(remoteIp) ? null : remoteIp.Trim());

                            queuePosition = i + 1;
                            if (i == 0 && !inGrace) {
                                promotedSessionId = conn.SessionId;
                                if (changed) EnqueueEvent(ref pendingEvents, true, conn.ClientName);
                                isOwner = true;
                            }
                            break;
                        }
                    }
                }
            }

            DispatchEvents(pendingEvents);
            return isOwner;
        }

        public bool ReleaseSession(string sessionId) {
            return ReleaseSession(sessionId, null);
        }

        public bool ReleaseSession(string sessionId, string token) {
            if (string.IsNullOrEmpty(sessionId)) return false;

            List<KeyValuePair<bool, string>> pendingEvents = null;
            bool released = false;

            lock (_lock) {
                CleanExpiredSessionLocked(ref pendingEvents);

                for (int i = 0; i < _connections.Count; i++) {
                    if (string.Equals(_connections[i].SessionId, sessionId, StringComparison.OrdinalIgnoreCase)) {
                        if (!string.IsNullOrEmpty(token) && !string.Equals(_connections[i].Token, token, StringComparison.OrdinalIgnoreCase)) {
                            break;
                        }
                        string removedName = _connections[i].ClientName;
                        bool wasOperator = (i == 0 && !HasActivePriorityGrace(DateTime.UtcNow));
                        _connections.RemoveAt(i);

                        if (wasOperator) {
                            ClearPriorityGrace();
                            if (_connections.Count > 0) {
                                DateTime now = DateTime.UtcNow;
                                _connections[0].LastActivityUtc = now;
                                _connections[0].LastSeenUtc = now;
                                EnqueueEvent(ref pendingEvents, true, _connections[0].ClientName);
                            } else {
                                EnqueueEvent(ref pendingEvents, false, removedName);
                            }
                        }
                        released = true;
                        break;
                    }
                }
            }

            DispatchEvents(pendingEvents);
            return released;
        }

        public void ForceUnlock() {
            List<KeyValuePair<bool, string>> pendingEvents = null;

            lock (_lock) {
                ClearPriorityGrace();
                if (_connections.Count == 0) {
                    EnqueueEvent(ref pendingEvents, false, null);
                } else {
                    string removedName = _connections[0].ClientName;
                    _connections.RemoveAt(0);

                    if (_connections.Count > 0) {
                        DateTime now = DateTime.UtcNow;
                        _connections[0].LastActivityUtc = now;
                        _connections[0].LastSeenUtc = now;
                        EnqueueEvent(ref pendingEvents, true, _connections[0].ClientName);
                    } else {
                        EnqueueEvent(ref pendingEvents, false, removedName);
                    }
                }
            }

            DispatchEvents(pendingEvents);
        }

        private void RecordRecentConnectionLocked(ClientConnection conn) {
            if (conn == null) return;
            for (int i = _recentConnections.Count - 1; i >= 0; i--) {
                var r = _recentConnections[i];
                bool sameSession = !string.IsNullOrEmpty(conn.SessionId) && string.Equals(r.SessionId, conn.SessionId, StringComparison.OrdinalIgnoreCase);
                bool sameClient = !string.IsNullOrEmpty(conn.Token) &&
                                  string.Equals(r.Token, conn.Token, StringComparison.OrdinalIgnoreCase) &&
                                  string.Equals(r.RemoteIp ?? string.Empty, conn.RemoteIp ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                if (sameSession || sameClient) {
                    _recentConnections.RemoveAt(i);
                }
            }
            _recentConnections.Insert(0, new RecentConnectionInfo {
                SessionId = conn.SessionId,
                Token = conn.Token,
                ClientName = conn.ClientName,
                Hostname = conn.Hostname,
                RemoteIp = conn.RemoteIp,
                ConnectedAtLocal = conn.ConnectedAtUtc.ToLocalTime(),
                IsActive = true
            });
            while (_recentConnections.Count > 20) {
                _recentConnections.RemoveAt(_recentConnections.Count - 1);
            }
        }

        public List<RecentConnectionInfo> GetRecentConnections() {
            List<KeyValuePair<bool, string>> pendingEvents = null;
            List<RecentConnectionInfo> result;

            lock (_lock) {
                CleanExpiredSessionLocked(ref pendingEvents);
                result = new List<RecentConnectionInfo>(_recentConnections.Count);
                for (int i = 0; i < _recentConnections.Count; i++) {
                    var r = _recentConnections[i];
                    bool active = false;
                    for (int j = 0; j < _connections.Count; j++) {
                        if (string.Equals(_connections[j].SessionId, r.SessionId, StringComparison.OrdinalIgnoreCase)) {
                            active = true;
                            break;
                        }
                    }
                    result.Add(new RecentConnectionInfo {
                        SessionId = r.SessionId,
                        Token = r.Token,
                        ClientName = r.ClientName,
                        Hostname = r.Hostname,
                        RemoteIp = r.RemoteIp,
                        ConnectedAtLocal = r.ConnectedAtLocal,
                        IsActive = active
                    });
                }
            }

            DispatchEvents(pendingEvents);
            return result;
        }

        public void RemoveRecentByToken(string token) {
            if (string.IsNullOrEmpty(token)) return;
            lock (_lock) {
                for (int i = _recentConnections.Count - 1; i >= 0; i--) {
                    if (string.Equals(_recentConnections[i].Token, token, StringComparison.OrdinalIgnoreCase)) {
                        _recentConnections.RemoveAt(i);
                    }
                }
            }
        }

        public void ClearRecentConnections() {
            lock (_lock) {
                _recentConnections.Clear();
            }
        }

        public void DisconnectByTokenOrSession(string sessionId, string token) {
            List<KeyValuePair<bool, string>> pendingEvents = null;

            lock (_lock) {
                bool removedAny = false;
                bool wasOperator = false;
                bool clearedPriority = false;
                string removedName = null;

                if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(_priorityToken) &&
                    string.Equals(_priorityToken, token, StringComparison.OrdinalIgnoreCase)) {
                    removedName = _priorityClientName;
                    ClearPriorityGrace();
                    clearedPriority = true;
                }

                for (int i = _connections.Count - 1; i >= 0; i--) {
                    var c = _connections[i];
                    bool matchSession = !string.IsNullOrEmpty(sessionId) && string.Equals(c.SessionId, sessionId, StringComparison.OrdinalIgnoreCase);
                    bool matchToken = !string.IsNullOrEmpty(token) && string.Equals(c.Token, token, StringComparison.OrdinalIgnoreCase);
                    if (matchSession || matchToken) {
                        if (i == 0 && !HasActivePriorityGrace(DateTime.UtcNow)) wasOperator = true;
                        removedName = c.ClientName;
                        _connections.RemoveAt(i);
                        removedAny = true;
                    }
                }

                if ((removedAny && wasOperator) || clearedPriority) {
                    ClearPriorityGrace();
                    if (_connections.Count > 0) {
                        DateTime now = DateTime.UtcNow;
                        _connections[0].LastActivityUtc = now;
                        _connections[0].LastSeenUtc = now;
                        EnqueueEvent(ref pendingEvents, true, _connections[0].ClientName);
                    } else {
                        EnqueueEvent(ref pendingEvents, false, removedName);
                    }
                }
            }

            DispatchEvents(pendingEvents);
        }
    }
}
