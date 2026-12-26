using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class DiscoveryService : IDisposable {
        private const int ProbeResponseMinIntervalMs = 400;
        private const int BeaconIntervalMs = 15000;

        private readonly SyncConfig _config;
        private UdpClient _udpListener;
        private Thread _listenThread;
        private Timer _beaconTimer;
        private volatile bool _running;
        private bool _networkChangedHooked;
        private int _boundPort;
        private int _sendingBeacon;
        private readonly object _lock = new object();
        private readonly object _sendLock = new object();
        private readonly Dictionary<string, DateTime> _lastProbeReplyUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public bool IsRunning {
            get { return _running; }
        }

        public int BoundPort {
            get { return _boundPort; }
        }

        public string LastError { get; private set; }

        public DiscoveryService(SyncConfig config) {
            _config = config;
        }

        private UdpClient CreateAndBindListener() {
            var client = new UdpClient();
            client.EnableBroadcast = true;
            client.Client.Bind(new IPEndPoint(IPAddress.Any, _config.DiscoveryPort));
            return client;
        }

        private void RebindListener() {
            lock (_lock) {
                if (!_running) return;
                UdpClient oldListener = _udpListener;
                try {
                    UdpClient newListener = CreateAndBindListener();
                    lock (_sendLock) {
                        _udpListener = newListener;
                    }
                    var ep = newListener.Client.LocalEndPoint as IPEndPoint;
                    _boundPort = ep != null ? ep.Port : _config.DiscoveryPort;
                    LastError = null;
                    if (oldListener != null) {
                        try { oldListener.Close(); } catch { }
                    }
                } catch (Exception ex) {
                    LastError = ex.Message;
                }
            }
        }

        private void OnNetworkAddressChanged(object sender, EventArgs e) {
            if (!_running) return;
            RebindListener();
            SendBeaconNow();
        }

        public void Start() {
            StartWithRetry(1, 0);
        }

        public bool StartWithRetry(int maxAttempts, int delayMs) {
            int attempts = maxAttempts > 0 ? maxAttempts : 1;
            int waitMs = delayMs > 0 ? delayMs : 0;

            for (int attempt = 1; attempt <= attempts; attempt++) {
                lock (_lock) {
                    if (_running) return true;
                    LastError = null;

                    try {
                        _udpListener = CreateAndBindListener();

                        var ep = _udpListener.Client.LocalEndPoint as IPEndPoint;
                        _boundPort = ep != null ? ep.Port : _config.DiscoveryPort;
                        _running = true;

                        if (!_networkChangedHooked) {
                            NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
                            _networkChangedHooked = true;
                        }

                        _listenThread = new Thread(ListenLoop) {
                            IsBackground = true,
                            Name = "DiscoveryService_ListenThread"
                        };
                        _listenThread.Start();

                        _beaconTimer = new Timer(SendBeacon, null, 1000, BeaconIntervalMs);
                        return true;
                    } catch (Exception ex) {
                        LastError = ex.Message;
                        _running = false;
                        _boundPort = 0;
                        if (_networkChangedHooked) {
                            try { NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged; } catch { }
                            _networkChangedHooked = false;
                        }
                        if (_udpListener != null) {
                            try { _udpListener.Close(); } catch { }
                            _udpListener = null;
                        }
                    }
                }

                if (attempt < attempts && waitMs > 0) {
                    Thread.Sleep(waitMs);
                }
            }

            return false;
        }

        public void SendBeaconNow() {
            SendBeacon(null);
        }

        private bool AllowProbeReply(IPEndPoint remoteEp) {
            if (remoteEp == null || remoteEp.Address == null) return false;
            string key = remoteEp.Address.ToString();
            DateTime now = DateTime.UtcNow;

            lock (_lastProbeReplyUtc) {
                if (_lastProbeReplyUtc.Count > 256) {
                    var stale = new List<string>();
                    foreach (var kv in _lastProbeReplyUtc) {
                        if ((now - kv.Value).TotalSeconds > 30) stale.Add(kv.Key);
                    }
                    for (int i = 0; i < stale.Count; i++) _lastProbeReplyUtc.Remove(stale[i]);
                }

                DateTime last;
                if (_lastProbeReplyUtc.TryGetValue(key, out last) &&
                    (now - last).TotalMilliseconds < ProbeResponseMinIntervalMs) {
                    return false;
                }
                _lastProbeReplyUtc[key] = now;
                return true;
            }
        }

        private void ListenLoop() {
            int consecutiveSocketErrors = 0;
            while (_running) {
                UdpClient listener;
                lock (_lock) {
                    listener = _udpListener;
                }
                if (listener == null) break;

                try {
                    IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = listener.Receive(ref remoteEp);
                    consecutiveSocketErrors = 0;
                    if (data == null || data.Length == 0) continue;

                    string message = Encoding.UTF8.GetString(data);
                    if (message.IndexOf("DISCOVER_VIDEOKIOSK", StringComparison.OrdinalIgnoreCase) >= 0) {
                        if (!AllowProbeReply(remoteEp)) continue;

                        var response = new DiscoveryMessage {
                            Type = "DISCOVER_RESPONSE",
                            TotemId = _config.TotemId,
                            TotemName = _config.TotemName,
                            HttpPort = _config.EffectiveHttpPort,
                            Version = AppInfo.Version,
                            CertFingerprint = _config.RuntimeCertFingerprint
                        };

                        var serializer = new JavaScriptSerializer();
                        string json = serializer.Serialize(response);
                        byte[] respBytes = Encoding.UTF8.GetBytes(json);

                        lock (_sendLock) {
                            if (_running && _udpListener != null) {
                                _udpListener.Send(respBytes, respBytes.Length, remoteEp);
                            }
                        }
                    }
                } catch (SocketException) {
                    if (!_running) break;
                    consecutiveSocketErrors++;
                    if (consecutiveSocketErrors >= 3) {
                        consecutiveSocketErrors = 0;
                        RebindListener();
                    }
                    Thread.Sleep(200);
                } catch (ObjectDisposedException) {
                    if (!_running) break;
                    Thread.Sleep(200);
                } catch {
                    if (!_running) break;
                    Thread.Sleep(200);
                }
            }
        }

        private void SendBeacon(object state) {
            if (!_running) return;
            if (Interlocked.CompareExchange(ref _sendingBeacon, 1, 0) != 0) return;

            try {
                UdpClient listener;
                lock (_lock) {
                    listener = _udpListener;
                }
                if (!_running || listener == null) return;

                var response = new DiscoveryMessage {
                    Type = "DISCOVER_BEACON",
                    TotemId = _config.TotemId,
                    TotemName = _config.TotemName,
                    HttpPort = _config.EffectiveHttpPort,
                    Version = AppInfo.Version,
                    CertFingerprint = _config.RuntimeCertFingerprint
                };

                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(response);
                byte[] bytes = Encoding.UTF8.GetBytes(json);

                var targets = AppInfo.GetLanBroadcastAddresses(false);
                foreach (var targetIp in targets) {
                    if (!_running) break;
                    try {
                        var broadcastEp = new IPEndPoint(targetIp, _config.DiscoveryPort);
                        lock (_sendLock) {
                            if (_running && _udpListener != null) {
                                _udpListener.Send(bytes, bytes.Length, broadcastEp);
                            }
                        }
                    } catch { }
                }
            } catch {
            } finally {
                Interlocked.Exchange(ref _sendingBeacon, 0);
            }
        }

        public void Stop() {
            Thread listenThread;
            lock (_lock) {
                _running = false;
                _boundPort = 0;
                if (_networkChangedHooked) {
                    try { NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged; } catch { }
                    _networkChangedHooked = false;
                }
                if (_beaconTimer != null) {
                    try { _beaconTimer.Dispose(); } catch { }
                    _beaconTimer = null;
                }
                lock (_sendLock) {
                    if (_udpListener != null) {
                        try { _udpListener.Close(); } catch { }
                        _udpListener = null;
                    }
                }
                listenThread = _listenThread;
                _listenThread = null;
            }

            if (listenThread != null && listenThread.IsAlive && listenThread != Thread.CurrentThread) {
                try { listenThread.Join(1000); } catch { }
            }
        }

        public void Dispose() {
            Stop();
        }
    }
}
