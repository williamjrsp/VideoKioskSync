using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class DiscoveredTotem {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string IpAddress { get; set; }
        public int HttpPort { get; set; }
        public string Version { get; set; }
    }

    public static class DiscoveryClient {
        public static List<DiscoveredTotem> DiscoverTotems(int timeoutMs = 2500, int discoveryPort = AppInfo.DefaultDiscoveryPort) {
            var list = new List<DiscoveredTotem>();
            var byId = new Dictionary<string, DiscoveredTotem>(StringComparer.OrdinalIgnoreCase);
            int targetPort = discoveryPort > 0 ? discoveryPort : AppInfo.DefaultDiscoveryPort;

            try {
                using (var udp = new UdpClient()) {
                    udp.EnableBroadcast = true;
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

                    DateTime start = DateTime.UtcNow;
                    var serializer = new JavaScriptSerializer();

                    while ((DateTime.UtcNow - start).TotalMilliseconds < timeoutMs) {
                        if (!resent && (DateTime.UtcNow - start).TotalMilliseconds >= 700) {
                            resent = true;
                            sendProbes();
                        }

                        try {
                            IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                            byte[] resp = udp.Receive(ref remoteEp);
                            if (resp == null || resp.Length == 0) continue;

                            string json = Encoding.UTF8.GetString(resp);
                            var msg = serializer.Deserialize<DiscoveryMessage>(json);
                            if (msg != null && !string.IsNullOrEmpty(msg.TotemId)) {
                                string remoteIp = remoteEp.Address.ToString();
                                DiscoveredTotem existing;
                                if (!byId.TryGetValue(msg.TotemId, out existing)) {
                                    var item = new DiscoveredTotem {
                                        TotemId = msg.TotemId,
                                        TotemName = msg.TotemName,
                                        IpAddress = remoteIp,
                                        HttpPort = msg.HttpPort > 0 ? msg.HttpPort : AppInfo.DefaultHttpPort,
                                        Version = msg.Version
                                    };
                                    byId[msg.TotemId] = item;
                                    list.Add(item);
                                } else if (existing.IpAddress == "127.0.0.1" && remoteIp != "127.0.0.1") {
                                    // Prefere o IP real de rede local sobre loopback quando ambos respondem
                                    existing.IpAddress = remoteIp;
                                }
                            }
                        } catch (SocketException) {
                            // Timeout individual de socket
                        }
                    }
                }
            } catch { }

            return list;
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
