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

        public static List<DiscoveredTotem> DiscoverTotems(int timeoutMs = 2500, int discoveryPort = AppInfo.DefaultDiscoveryPort, string networkInterfaceId = null) {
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
                    IPAddress bindIp = AppInfo.GetBindAddressForInterface(networkInterfaceId);
                    try {
                        udp.Client.Bind(new IPEndPoint(bindIp, 0));
                    } catch {
                        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
                    }
                    udp.Client.ReceiveTimeout = 350;

                    byte[] req = Encoding.UTF8.GetBytes("DISCOVER_VIDEOKIOSK");
                    var targets = AppInfo.GetLanBroadcastAddresses(true, networkInterfaceId);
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

        public static List<DiscoveredTotem> ScanSubnets(string spec, int perHostTimeoutMs = 350) {
            var found = new List<DiscoveredTotem>();
            if (string.IsNullOrWhiteSpace(spec)) return found;

            var targets = ParseSubnetTargets(spec);
            if (targets.Count == 0) return found;

            var lockObj = new object();
            var byId = new Dictionary<string, DiscoveredTotem>(StringComparer.OrdinalIgnoreCase);
            var options = new ParallelOptions { MaxDegreeOfParallelism = 48 };

            Parallel.ForEach(targets, options, target => {
                if (!CanTcpConnect(target.Key, target.Value, perHostTimeoutMs)) return;
                try {
                    var cfg = new ClientConfig {
                        LastKnownIp = target.Key,
                        HttpPort = target.Value
                    };
                    var api = new SyncApiClient(cfg);
                    InfoResponse info;
                    string err;
                    if (api.TestConnection(out info, out err, 900) && info != null && !string.IsNullOrEmpty(info.TotemId)) {
                        lock (lockObj) {
                            if (!byId.ContainsKey(info.TotemId)) {
                                var item = new DiscoveredTotem {
                                    TotemId = info.TotemId,
                                    TotemName = string.IsNullOrEmpty(info.TotemName) ? target.Key : info.TotemName,
                                    IpAddress = target.Key,
                                    HttpPort = target.Value,
                                    Version = info.Version ?? string.Empty
                                };
                                item.CandidateIps.Add(target.Key);
                                byId[info.TotemId] = item;
                                found.Add(item);
                            }
                        }
                    }
                } catch { }
            });

            return found;
        }

        public static List<KeyValuePair<string, int>> ParseSubnetTargets(string spec) {
            var results = new List<KeyValuePair<string, int>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(spec)) return results;

            const int MaxTotalHosts = 1024;
            string[] tokens = spec.Split(new char[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int t = 0; t < tokens.Length && results.Count < MaxTotalHosts; t++) {
                string raw = tokens[t].Trim();
                if (raw.Length == 0) continue;

                int port = AppInfo.DefaultHttpPort;
                int colonIdx = raw.LastIndexOf(':');
                if (colonIdx > 0 && colonIdx < raw.Length - 1) {
                    int parsedPort;
                    if (int.TryParse(raw.Substring(colonIdx + 1).Trim(), out parsedPort) && parsedPort >= 1 && parsedPort <= 65535) {
                        port = parsedPort;
                        raw = raw.Substring(0, colonIdx).Trim();
                    }
                }

                // Formato CIDR: 192.168.1.0/24 (suporta /22..32 para evitar travamentos)
                int slashIdx = raw.IndexOf('/');
                if (slashIdx > 0 && slashIdx < raw.Length - 1) {
                    IPAddress baseIp;
                    int prefix;
                    if (IPAddress.TryParse(raw.Substring(0, slashIdx).Trim(), out baseIp) &&
                        baseIp.AddressFamily == AddressFamily.InterNetwork &&
                        int.TryParse(raw.Substring(slashIdx + 1).Trim(), out prefix) &&
                        prefix >= 22 && prefix <= 32) {
                        byte[] bytes = baseIp.GetAddressBytes();
                        uint ipVal = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
                        uint mask = prefix == 0 ? 0 : (0xFFFFFFFFu << (32 - prefix));
                        uint net = ipVal & mask;
                        uint bcast = net | ~mask;
                        uint start = prefix >= 31 ? net : net + 1;
                        uint end = prefix >= 31 ? bcast : bcast - 1;
                        for (uint cur = start; cur <= end && results.Count < MaxTotalHosts; cur++) {
                            string ipStr = string.Format("{0}.{1}.{2}.{3}", (cur >> 24) & 0xFF, (cur >> 16) & 0xFF, (cur >> 8) & 0xFF, cur & 0xFF);
                            string key = ipStr + ":" + port;
                            if (seen.Add(key)) results.Add(new KeyValuePair<string, int>(ipStr, port));
                        }
                    }
                    continue;
                }

                // Formato faixa último octeto: 10.10.20.1-50
                int dashIdx = raw.IndexOf('-');
                if (dashIdx > 0 && dashIdx < raw.Length - 1) {
                    string left = raw.Substring(0, dashIdx).Trim();
                    string right = raw.Substring(dashIdx + 1).Trim();
                    int lastDot = left.LastIndexOf('.');
                    int startOct, endOct;
                    IPAddress startIp;
                    if (lastDot > 0 && IPAddress.TryParse(left, out startIp) &&
                        startIp.AddressFamily == AddressFamily.InterNetwork &&
                        int.TryParse(left.Substring(lastDot + 1), out startOct) &&
                        int.TryParse(right, out endOct) &&
                        startOct >= 1 && endOct <= 254 && endOct >= startOct) {
                        string prefixStr = left.Substring(0, lastDot + 1);
                        for (int oct = startOct; oct <= endOct && results.Count < MaxTotalHosts; oct++) {
                            string ipStr = prefixStr + oct;
                            string key = ipStr + ":" + port;
                            if (seen.Add(key)) results.Add(new KeyValuePair<string, int>(ipStr, port));
                        }
                    }
                    continue;
                }

                // IP único
                IPAddress singleIp;
                if (IPAddress.TryParse(raw, out singleIp) && singleIp.AddressFamily == AddressFamily.InterNetwork) {
                    string ipStr = singleIp.ToString();
                    string key = ipStr + ":" + port;
                    if (seen.Add(key)) results.Add(new KeyValuePair<string, int>(ipStr, port));
                }
            }
            return results;
        }

        public static bool TryFindTotemByUuid(string targetTotemId, int timeoutMs, out string discoveredIp, out int port, out string totemName, int discoveryPort = AppInfo.DefaultDiscoveryPort, string networkInterfaceId = null) {
            discoveredIp = null;
            port = AppInfo.DefaultHttpPort;
            totemName = null;

            if (string.IsNullOrEmpty(targetTotemId)) return false;

            var found = DiscoverTotems(timeoutMs, discoveryPort, networkInterfaceId);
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
