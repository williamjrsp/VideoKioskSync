using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class DiscoveredTotem {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string IpAddress { get; set; }
        public int HttpPort { get; set; }
        public string Version { get; set; }
        public List<string> CandidateIps { get; private set; }

        public DiscoveredTotem() {
            CandidateIps = new List<string>();
        }
    }

    public static class DiscoveryClient {
        private const int SIO_UDP_CONNRESET = -1744830452;

        public static List<DiscoveredTotem> DiscoverTotems(int timeoutMs = 2500, int discoveryPort = AppInfo.DefaultDiscoveryPort) {
            var list = new List<DiscoveredTotem>();
            var byId = new Dictionary<string, DiscoveredTotem>(StringComparer.OrdinalIgnoreCase);
            int targetPort = (discoveryPort > 0 && discoveryPort <= 65535) ? discoveryPort : AppInfo.DefaultDiscoveryPort;
            int effectiveTimeout = timeoutMs > 0 ? timeoutMs : 2500;

            try {
                using (var udp = new UdpClient()) {
                    udp.EnableBroadcast = true;
                    try {
                        udp.Client.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0 }, null);
                    } catch { }
                    udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
                    udp.Client.ReceiveTimeout = 350;

                    byte[] req = Encoding.UTF8.GetBytes("DISCOVER_VIDEOKIOSK");
                    var targets = AppInfo.GetLanBroadcastAddresses(true);
                    Action sendProbes = () => {
                        foreach (var targetIp in targets) {
                            try {
                                udp.Send(req, req.Length, new IPEndPoint(targetIp, targetPort));
                            } catch { }
                        }
                    };

                    sendProbes();
                    bool resent = false;

                    var sw = Stopwatch.StartNew();
                    var serializer = new JavaScriptSerializer();

                    while (sw.ElapsedMilliseconds < effectiveTimeout) {
                        if (!resent && sw.ElapsedMilliseconds >= 700) {
                            resent = true;
                            sendProbes();
                        }

                        try {
                            IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                            byte[] resp = udp.Receive(ref remoteEp);
                            if (resp == null || resp.Length == 0) continue;

                            string json = Encoding.UTF8.GetString(resp);
                            DiscoveryMessage msg;
                            try {
                                msg = serializer.Deserialize<DiscoveryMessage>(json);
                            } catch {
                                continue;
                            }

                            if (msg == null || string.IsNullOrEmpty(msg.TotemId)) continue;
                            if (!string.IsNullOrEmpty(msg.Type) &&
                                !msg.Type.StartsWith("DISCOVER_", StringComparison.OrdinalIgnoreCase)) {
                                continue;
                            }

                            int resolvedPort = (msg.HttpPort >= 1 && msg.HttpPort <= 65535)
                                ? msg.HttpPort
                                : AppInfo.DefaultHttpPort;
                            string remoteIp = remoteEp.Address.ToString();
                            DiscoveredTotem existing;
                            if (!byId.TryGetValue(msg.TotemId, out existing)) {
                                var item = new DiscoveredTotem {
                                    TotemId = msg.TotemId,
                                    TotemName = msg.TotemName,
                                    IpAddress = remoteIp,
                                    HttpPort = resolvedPort,
                                    Version = msg.Version
                                };
                                item.CandidateIps.Add(remoteIp);
                                byId[msg.TotemId] = item;
                                list.Add(item);
                            } else {
                                if (!existing.CandidateIps.Contains(remoteIp)) {
                                    existing.CandidateIps.Add(remoteIp);
                                }
                                if (string.IsNullOrEmpty(existing.TotemName) && !string.IsNullOrEmpty(msg.TotemName)) {
                                    existing.TotemName = msg.TotemName;
                                }
                                if (existing.IpAddress == "127.0.0.1" && remoteIp != "127.0.0.1") {
                                    // Prefere o IP real de rede local sobre loopback quando ambos respondem
                                    existing.IpAddress = remoteIp;
                                }
                            }
                        } catch (SocketException) {
                            // Timeout individual de socket
                        } catch (ObjectDisposedException) {
                            break;
                        } catch {
                            // Ignora pacote corrompido ou erro transitório sem abortar a descoberta
                        }
                    }
                }
            } catch { }

            foreach (var item in list) {
                if (item.CandidateIps.Count > 1) {
                    string bestIp = SelectBestReachableIp(item.CandidateIps, item.HttpPort);
                    if (!string.IsNullOrEmpty(bestIp)) {
                        item.IpAddress = bestIp;
                    }
                }
            }

            return list;
        }

        private static string SelectBestReachableIp(List<string> candidates, int port) {
            if (candidates == null || candidates.Count == 0) return null;
            if (port <= 0 || port > 65535) return candidates[0];

            var ordered = new List<string>();
            for (int i = 0; i < candidates.Count; i++) {
                string ip = candidates[i];
                if (!string.IsNullOrEmpty(ip) && ip != "127.0.0.1" && !ordered.Contains(ip)) ordered.Add(ip);
            }
            for (int i = 0; i < candidates.Count; i++) {
                if (candidates[i] == "127.0.0.1" && !ordered.Contains("127.0.0.1")) {
                    ordered.Add("127.0.0.1");
                }
            }
            if (ordered.Count == 0) return candidates[0];

            // Sonda candidatos em paralelo para limitar a latência total a ~350ms preservando prioridade
            var tasks = new Task<bool>[ordered.Count];
            for (int i = 0; i < ordered.Count; i++) {
                string candidateIp = ordered[i];
                tasks[i] = Task.Run(() => CanTcpConnect(candidateIp, port, 350));
            }
            try {
                Task.WaitAll(tasks, 500);
            } catch { }

            for (int i = 0; i < ordered.Count; i++) {
                if (tasks[i].IsCompleted && !tasks[i].IsFaulted && tasks[i].Result) {
                    return ordered[i];
                }
            }
            return ordered[0];
        }

        private static bool CanTcpConnect(string ip, int port, int timeoutMs) {
            try {
                using (var client = new TcpClient()) {
                    IAsyncResult ar = client.BeginConnect(ip, port, null, null);
                    WaitHandle wh = ar.AsyncWaitHandle;
                    try {
                        if (!wh.WaitOne(timeoutMs, false)) {
                            try { client.Close(); } catch { }
                            return false;
                        }
                        client.EndConnect(ar);
                        return true;
                    } finally {
                        try { wh.Close(); } catch { }
                    }
                }
            } catch {
                return false;
            }
        }

        public static bool TryFindTotemByUuid(string targetTotemId, int timeoutMs, out string discoveredIp, out int port, out string totemName, int discoveryPort = AppInfo.DefaultDiscoveryPort) {
            discoveredIp = null;
            port = AppInfo.DefaultHttpPort;
            totemName = null;

            if (string.IsNullOrEmpty(targetTotemId)) return false;

            var found = DiscoverTotems(timeoutMs, discoveryPort);
            foreach (var t in found) {
                if (string.Equals(t.TotemId, targetTotemId, StringComparison.OrdinalIgnoreCase)) {
                    discoveredIp = t.IpAddress;
                    port = t.HttpPort;
                    totemName = t.TotemName;
                    return true;
                }
            }
            return false;
        }
    }
}
