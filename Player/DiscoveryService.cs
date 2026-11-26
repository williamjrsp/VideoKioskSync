using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class DiscoveryService : IDisposable {
        private readonly SyncConfig _config;
        private UdpClient _udpListener;
        private Thread _listenThread;
        private Timer _beaconTimer;
        private volatile bool _running;
        private int _boundPort;
        private readonly object _lock = new object();

        public bool IsRunning {
            get { return _running; }
        }

        public int BoundPort {
            get { return _boundPort; }
        }

        public DiscoveryService(SyncConfig config) {
            _config = config;
        }

        public void Start() {
            lock (_lock) {
                if (_running) return;

                try {
                    _udpListener = new UdpClient();
                    _udpListener.EnableBroadcast = true;
                    _udpListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    _udpListener.Client.Bind(new IPEndPoint(IPAddress.Any, _config.DiscoveryPort));

                    var ep = _udpListener.Client.LocalEndPoint as IPEndPoint;
                    _boundPort = ep != null ? ep.Port : _config.DiscoveryPort;
                    _running = true;

                    _listenThread = new Thread(ListenLoop) {
                        IsBackground = true,
                        Name = "DiscoveryService_ListenThread"
                    };
                    _listenThread.Start();

                    _beaconTimer = new Timer(SendBeacon, null, 1000, 4000);
                } catch {
                    _running = false;
                    _boundPort = 0;
                    if (_udpListener != null) {
                        try { _udpListener.Close(); } catch { }
                        _udpListener = null;
                    }
                }
            }
        }

        public void SendBeaconNow() {
            SendBeacon(null);
        }

        private void ListenLoop() {
            while (_running) {
                try {
                    IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _udpListener.Receive(ref remoteEp);
                    if (data == null || data.Length == 0) continue;

                    string message = Encoding.UTF8.GetString(data);
                    if (message.IndexOf("DISCOVER_VIDEOKIOSK", StringComparison.OrdinalIgnoreCase) >= 0) {
                        var response = new DiscoveryMessage {
                            Type = "DISCOVER_RESPONSE",
                            TotemId = _config.TotemId,
                            TotemName = _config.TotemName,
                            HttpPort = _config.EffectiveHttpPort,
                            Version = AppInfo.Version
                        };

                        var serializer = new JavaScriptSerializer();
                        string json = serializer.Serialize(response);
                        byte[] respBytes = Encoding.UTF8.GetBytes(json);
                        _udpListener.Send(respBytes, respBytes.Length, remoteEp);
                    }
                } catch {
                    if (!_running) break;
                    Thread.Sleep(200);
                }
            }
        }

        private void SendBeacon(object state) {
            if (!_running || _udpListener == null) return;
            try {
                var response = new DiscoveryMessage {
                    Type = "DISCOVER_BEACON",
                    TotemId = _config.TotemId,
                    TotemName = _config.TotemName,
                    HttpPort = _config.EffectiveHttpPort,
                    Version = AppInfo.Version
                };

                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(response);
                byte[] bytes = Encoding.UTF8.GetBytes(json);

                var targets = AppInfo.GetLanBroadcastAddresses(false);
                foreach (var targetIp in targets) {
                    try {
                        var broadcastEp = new IPEndPoint(targetIp, _config.DiscoveryPort);
                        _udpListener.Send(bytes, bytes.Length, broadcastEp);
                    } catch { }
                }
            } catch { }
        }

        public void Stop() {
            lock (_lock) {
                _running = false;
                _boundPort = 0;
                if (_beaconTimer != null) {
                    try { _beaconTimer.Dispose(); } catch { }
                    _beaconTimer = null;
                }
                if (_udpListener != null) {
                    try { _udpListener.Close(); } catch { }
                    _udpListener = null;
                }
            }
        }

        public void Dispose() {
            Stop();
        }
    }
}
