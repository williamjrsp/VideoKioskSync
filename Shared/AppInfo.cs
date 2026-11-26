using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace VideoKioskSync {
    public static class AppInfo {
        public const string ProductName = "VideoKioskSync";
        public const string AppTitle = "VideoKioskSync";
        public const string PlayerTitle = "VideoKioskSync Player";
        public const string ClientTitle = "VideoKioskSync Client";
        public const string Version = "1.0.0";
        public const string DisplayVersion = "v1.0";

        public const int DefaultHttpPort = 8899;
        public const int DefaultDiscoveryPort = 8898;
        public const int SessionTimeoutSeconds = 15;
        public const int HeartbeatIntervalSeconds = 2;

        public static List<IPAddress> GetLanBroadcastAddresses(bool includeLoopback = false) {
            var targets = new List<IPAddress>();
            var seen = new HashSet<string>();

            try {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    var ipProps = ni.GetIPProperties();
                    if (ipProps == null) continue;

                    foreach (var ua in ipProps.UnicastAddresses) {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;

                        byte[] ipBytes = ua.Address.GetAddressBytes();
                        byte[] maskBytes = ua.IPv4Mask != null ? ua.IPv4Mask.GetAddressBytes() : new byte[] { 255, 255, 255, 0 };
                        if (ipBytes.Length == 4 && maskBytes.Length == 4) {
                            byte[] bcast = new byte[4];
                            for (int i = 0; i < 4; i++) {
                                bcast[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
                            }
                            var bcastIp = new IPAddress(bcast);
                            string key = bcastIp.ToString();
                            if (seen.Add(key)) targets.Add(bcastIp);
                        }
                    }
                }
            } catch { }

            if (seen.Add(IPAddress.Broadcast.ToString())) {
                targets.Add(IPAddress.Broadcast);
            }
            if (includeLoopback && seen.Add(IPAddress.Loopback.ToString())) {
                targets.Add(IPAddress.Loopback);
            }
            return targets;
        }

        public static string GetLocalLanIpAddress() {
            try {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var ipProps = ni.GetIPProperties();
                    if (ipProps == null) continue;
                    foreach (var ua in ipProps.UnicastAddresses) {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address)) {
                            return ua.Address.ToString();
                        }
                    }
                }
            } catch { }
            return "127.0.0.1";
        }
    }
}
