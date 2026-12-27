using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace VideoKioskSync {
    public static class AppInfo {
        public const string ProductName = "VideoKioskSync";
        public const string AppTitle = "VideoKioskSync";
        public const string PlayerTitle = "VideoKioskSync Player";
        public const string ClientTitle = "VideoKioskSync Remote";
        public const string Version = "1.1.6.271226";
        public const string DisplayVersion = "v1.1.6.1226";

        public const int DefaultHttpPort = 48899;
        public const int DefaultDiscoveryPort = 48898;
        public const int SessionTimeoutSeconds = 900;
        public const int OperatorPriorityGraceSeconds = 60;
        public const int ConnectionLivenessTimeoutSeconds = 30;
        public const int HeartbeatIntervalSeconds = 1;
        public const int PinLength = 4;
        public const int FixedPasswordMinLength = 6;
        public const int FixedPasswordMaxLength = 12;
        public const int FixedPasswordLength = FixedPasswordMaxLength;
        public const int MinImageDurationSeconds = 5;
        public const int MaxImageDurationSeconds = 45;
        public const int PinTokenValidityDays = 30;
        public const int FixedPasswordTokenValidityDays = 90;
        public const int FixedPasswordRenewalWindowHours = 45 * 24;
        public const int TokenExpiryWarningHours = 24;
        public const int TokenValidityDays = FixedPasswordTokenValidityDays;
        public const int MaxConcurrentConnections = 3;

        public static readonly string ProcessInstanceId = Guid.NewGuid().ToString("N");
        private static readonly Stopwatch _processUptime = Stopwatch.StartNew();
        public const string OtaPublicKeyXml = "<RSAKeyValue><Modulus>5VNLiXiMqIWhTP+3PCyS9CDgFEOoK+HQtBeZVdDpIBPJLMNURDk+kGMb0gtD3LJaImTnAXlCXuhrsJP1e8YF4P2zaxJpIZfnkNQ49qTzJl6zEPZwr1uzkF9qqw52s1ennIwy9iXbNmLq1GMJxgTKjU+dH9odrqdn8ccLxvPZUaTvZONw6goiRvaV0T7ElKBq3cawy/ml3dqTi9cyAuSL1fdjYOFIb42Mt7ydXelkud7zcQ6QaV9K66qtzac9d0lm0pN3LqEYm3akg2sMFvOUFQF/YMlIxMeTM51oD1AT4Q4fsPOl/vPXDtNdfk/JZRjb6d+ddSOLBoJhuImGvjX35Q==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        public static string OtaPublicKeyXmlOverride = null;
        public static string LastUpdateStatus = string.Empty;
        public static string LastUpdateVersion = string.Empty;
        public static string LastUpdateError = string.Empty;

        public static long ProcessUptimeSeconds {
            get { return (long)_processUptime.Elapsed.TotalSeconds; }
        }

        public static string EffectiveOtaPublicKeyXml {
            get { return OtaPublicKeyXmlOverride != null ? OtaPublicKeyXmlOverride : OtaPublicKeyXml; }
        }

        public static bool VerifyOtaSignature(byte[] sha256Hash, string signatureBase64) {
            string pubXml = EffectiveOtaPublicKeyXml;
            if (string.IsNullOrEmpty(pubXml)) return true;
            if (sha256Hash == null || sha256Hash.Length != 32 || string.IsNullOrEmpty(signatureBase64)) return false;
            try {
                byte[] sigBytes = Convert.FromBase64String(signatureBase64.Trim());
                using (var rsa = new RSACryptoServiceProvider()) {
                    rsa.FromXmlString(pubXml);
                    return rsa.VerifyHash(sha256Hash, CryptoConfig.MapNameToOID("SHA256"), sigBytes);
                }
            } catch {
                return false;
            }
        }

        public static string SignSha256Hash(byte[] sha256Hash, string privateKeyXml) {
            if (sha256Hash == null || sha256Hash.Length != 32 || string.IsNullOrEmpty(privateKeyXml)) return string.Empty;
            using (var rsa = new RSACryptoServiceProvider()) {
                rsa.FromXmlString(privateKeyXml);
                byte[] sig = rsa.SignHash(sha256Hash, CryptoConfig.MapNameToOID("SHA256"));
                return Convert.ToBase64String(sig);
            }
        }

        public static int CompareVersions(string versionA, string versionB) {
            int[] a = ParseVersionParts(versionA);
            int[] b = ParseVersionParts(versionB);
            for (int i = 0; i < 6; i++) {
                if (a[i] != b[i]) return a[i] > b[i] ? 1 : -1;
            }
            return 0;
        }

        public static string FormatShortVersion(string version) {
            if (string.IsNullOrWhiteSpace(version)) return string.Empty;
            string clean = version.Trim().TrimStart('v', 'V');
            string[] segs = clean.Split('.');
            if (segs.Length >= 3) {
                return segs[0].Trim() + "." + segs[1].Trim() + "." + segs[2].Trim();
            }
            return clean;
        }

        private static int[] ParseVersionParts(string version) {
            int[] parts = new int[6]; // major, minor, patch, yy, mm, dd
            if (string.IsNullOrEmpty(version)) return parts;
            string clean = version.Trim().TrimStart('v', 'V');
            string[] segs = clean.Split('.');
            for (int i = 0; i < 3 && i < segs.Length; i++) {
                int v;
                if (int.TryParse(segs[i], out v)) parts[i] = v;
            }
            if (segs.Length >= 4) {
                string d = segs[3].Trim();
                if (d.Length == 6) {
                    int dd, mm, yy;
                    if (int.TryParse(d.Substring(0, 2), out dd) &&
                        int.TryParse(d.Substring(2, 2), out mm) &&
                        int.TryParse(d.Substring(4, 2), out yy)) {
                        parts[3] = yy;
                        parts[4] = mm;
                        parts[5] = dd;
                    }
                } else if (d.Length == 4) {
                    int mm, yy;
                    if (int.TryParse(d.Substring(0, 2), out mm) &&
                        int.TryParse(d.Substring(2, 2), out yy)) {
                        parts[3] = yy;
                        parts[4] = mm;
                    }
                }
            }
            return parts;
        }

        public static bool IsValidFourDigitPin(string pin) {
            if (string.IsNullOrEmpty(pin) || pin.Length != PinLength) return false;
            for (int i = 0; i < pin.Length; i++) {
                if (!char.IsDigit(pin[i])) return false;
            }
            bool allSame = true;
            for (int i = 1; i < pin.Length; i++) {
                if (pin[i] != pin[0]) { allSame = false; break; }
            }
            if (allSame) return false;

            bool asc = true;
            bool desc = true;
            for (int i = 1; i < pin.Length; i++) {
                if (pin[i] - pin[i - 1] != 1) asc = false;
                if (pin[i - 1] - pin[i] != 1) desc = false;
            }
            return !asc && !desc;
        }

        public static bool IsValidFixedPassword(string password, out string error) {
            error = null;
            if (string.IsNullOrEmpty(password)) {
                error = "Informe uma senha fixa de 6 a 12 caracteres.";
                return false;
            }
            string p = password.Trim();
            if (p.Length < FixedPasswordMinLength || p.Length > FixedPasswordMaxLength) {
                error = "A senha deve ter entre 6 e 12 caracteres.";
                return false;
            }
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                bool isAsciiLetter = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
                bool isDigit = (c >= '0' && c <= '9');
                bool isAllowedSymbol = "@#$%_-=!.*+?&".IndexOf(c) >= 0;
                if (!isAsciiLetter && !isDigit && !isAllowedSymbol) {
                    error = "Use apenas letras, números e caracteres especiais permitidos (@#$%_-=!.*+?&).";
                    return false;
                }
            }

            // Bloqueia todos os caracteres iguais (ex: 111111, aaaaaa)
            bool allSame = true;
            for (int i = 1; i < p.Length; i++) {
                if (char.ToLowerInvariant(p[i]) != char.ToLowerInvariant(p[0])) { allSame = false; break; }
            }
            if (allSame) {
                error = "Senha muito frágil: não use todos os caracteres iguais.";
                return false;
            }

            // Bloqueia mais de 2 números ou letras sequenciais (ex: 123, 321, abc, cba)
            for (int i = 0; i <= p.Length - 3; i++) {
                char c0 = char.ToLowerInvariant(p[i]);
                char c1 = char.ToLowerInvariant(p[i + 1]);
                char c2 = char.ToLowerInvariant(p[i + 2]);
                bool allDigits = char.IsDigit(c0) && char.IsDigit(c1) && char.IsDigit(c2);
                bool allLetters = (c0 >= 'a' && c0 <= 'z') && (c1 >= 'a' && c1 <= 'z') && (c2 >= 'a' && c2 <= 'z');
                if (allDigits || allLetters) {
                    if ((c1 == c0 + 1 && c2 == c1 + 1) || (c1 == c0 - 1 && c2 == c1 - 1)) {
                        error = "A senha não pode conter mais de 2 números ou letras sequenciais (ex.: 123, abc).";
                        return false;
                    }
                }
            }

            // Bloqueia blocos repetidos (ex: 12121212, ababab, 123123)
            for (int period = 1; period <= p.Length / 2; period++) {
                if (p.Length % period != 0) continue;
                bool isRepeatingBlock = true;
                for (int i = period; i < p.Length; i++) {
                    if (char.ToLowerInvariant(p[i]) != char.ToLowerInvariant(p[i % period])) {
                        isRepeatingBlock = false;
                        break;
                    }
                }
                if (isRepeatingBlock) {
                    error = "Senha muito frágil: não use padrões ou blocos repetidos (ex.: 12121212).";
                    return false;
                }
            }

            // Bloqueia sequências compostas apenas por pares repetidos (ex: 11223344, aabbcc)
            if (p.Length % 2 == 0) {
                bool allPairsRepeated = true;
                for (int i = 0; i < p.Length; i += 2) {
                    if (char.ToLowerInvariant(p[i]) != char.ToLowerInvariant(p[i + 1])) {
                        allPairsRepeated = false;
                        break;
                    }
                }
                if (allPairsRepeated) {
                    error = "Senha muito frágil: não use apenas pares de caracteres repetidos (ex.: 11223344).";
                    return false;
                }
            }

            return true;
        }

        private static bool IsVirtualOrTunnelInterface(NetworkInterface ni) {
            if (ni == null) return true;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) {
                return true;
            }
            string desc = ((ni.Description ?? string.Empty) + " " + (ni.Name ?? string.Empty)).ToLowerInvariant();
            string[] virtualMarkers = new string[] {
                "vethernet", "hyper-v", "wsl", "docker", "virtualbox", "vbox",
                "vmware", "virtual", "tap-windows", "wintun", "wireguard",
                "tailscale", "zerotier", "hamachi", "npcap", "bluetooth", "teredo", "isatap"
            };
            for (int i = 0; i < virtualMarkers.Length; i++) {
                if (desc.IndexOf(virtualMarkers[i], StringComparison.Ordinal) >= 0) {
                    return true;
                }
            }
            return false;
        }

        private static bool IsApipaAddress(byte[] ipBytes) {
            return ipBytes != null && ipBytes.Length == 4 && ipBytes[0] == 169 && ipBytes[1] == 254;
        }

        private static bool HasIpv4Gateway(IPInterfaceProperties ipProps) {
            if (ipProps == null || ipProps.GatewayAddresses == null) return false;
            foreach (var gw in ipProps.GatewayAddresses) {
                if (gw == null || gw.Address == null) continue;
                if (gw.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.Any.Equals(gw.Address)) {
                    return true;
                }
            }
            return false;
        }

        public class NetworkInterfaceOption {
            public string Id { get; set; }
            public string Name { get; set; }
            public string IpAddress { get; set; }
            public string BroadcastAddress { get; set; }
            public bool IsVirtual { get; set; }
            public string DisplayText {
                get {
                    if (string.IsNullOrEmpty(IpAddress)) return Name ?? string.Empty;
                    return string.Format("{0} — {1}{2}", Name, IpAddress, IsVirtual ? " (VPN/Virtual)" : string.Empty);
                }
            }
            public override string ToString() { return DisplayText; }
        }

        public static List<NetworkInterfaceOption> GetAvailableIpv4Interfaces() {
            var result = new List<NetworkInterfaceOption>();
            try {
                var allNics = NetworkInterface.GetAllNetworkInterfaces();
                foreach (var ni in allNics) {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    if (!ni.Supports(NetworkInterfaceComponent.IPv4)) continue;

                    var ipProps = ni.GetIPProperties();
                    if (ipProps == null) continue;
                    bool isVirtual = IsVirtualOrTunnelInterface(ni);

                    foreach (var ua in ipProps.UnicastAddresses) {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;

                        byte[] ipBytes = ua.Address.GetAddressBytes();
                        if (IsApipaAddress(ipBytes)) continue;

                        byte[] maskBytes = ua.IPv4Mask != null ? ua.IPv4Mask.GetAddressBytes() : new byte[] { 255, 255, 255, 0 };
                        string bcastStr = IPAddress.Broadcast.ToString();
                        if (ipBytes.Length == 4 && maskBytes.Length == 4) {
                            bool allZeroMask = maskBytes[0] == 0 && maskBytes[1] == 0 && maskBytes[2] == 0 && maskBytes[3] == 0;
                            bool allOneMask = maskBytes[0] == 255 && maskBytes[1] == 255 && maskBytes[2] == 255 && maskBytes[3] == 255;
                            if (!allZeroMask && !allOneMask) {
                                byte[] bcast = new byte[4];
                                for (int i = 0; i < 4; i++) {
                                    bcast[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
                                }
                                bcastStr = new IPAddress(bcast).ToString();
                            }
                        }

                        result.Add(new NetworkInterfaceOption {
                            Id = ni.Id ?? ua.Address.ToString(),
                            Name = string.IsNullOrWhiteSpace(ni.Name) ? (ni.Description ?? "Interface") : ni.Name,
                            IpAddress = ua.Address.ToString(),
                            BroadcastAddress = bcastStr,
                            IsVirtual = isVirtual
                        });
                    }
                }
            } catch { }
            return result;
        }

        public static IPAddress GetBindAddressForInterface(string networkInterfaceId) {
            if (string.IsNullOrWhiteSpace(networkInterfaceId) ||
                string.Equals(networkInterfaceId, "auto", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(networkInterfaceId, "all", StringComparison.OrdinalIgnoreCase)) {
                return IPAddress.Any;
            }
            var ifaces = GetAvailableIpv4Interfaces();
            for (int i = 0; i < ifaces.Count; i++) {
                if (string.Equals(ifaces[i].Id, networkInterfaceId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ifaces[i].IpAddress, networkInterfaceId, StringComparison.OrdinalIgnoreCase)) {
                    IPAddress parsed;
                    if (IPAddress.TryParse(ifaces[i].IpAddress, out parsed)) return parsed;
                }
            }
            return IPAddress.Any;
        }

        public static List<IPAddress> GetLanBroadcastAddresses(bool includeLoopback = false) {
            return GetLanBroadcastAddresses(includeLoopback, null);
        }

        public static List<IPAddress> GetLanBroadcastAddresses(bool includeLoopback, string networkInterfaceId) {
            var targets = new List<IPAddress>();
            var seen = new HashSet<string>();

            try {
                var allIfaces = GetAvailableIpv4Interfaces();
                bool wantAll = string.Equals(networkInterfaceId, "all", StringComparison.OrdinalIgnoreCase);
                bool wantSpecific = !string.IsNullOrWhiteSpace(networkInterfaceId) &&
                    !string.Equals(networkInterfaceId, "auto", StringComparison.OrdinalIgnoreCase) &&
                    !wantAll;

                if (wantSpecific) {
                    for (int i = 0; i < allIfaces.Count; i++) {
                        var iface = allIfaces[i];
                        if (string.Equals(iface.Id, networkInterfaceId, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(iface.IpAddress, networkInterfaceId, StringComparison.OrdinalIgnoreCase)) {
                            IPAddress bcastIp;
                            if (IPAddress.TryParse(iface.BroadcastAddress, out bcastIp) && seen.Add(bcastIp.ToString())) {
                                targets.Add(bcastIp);
                            }
                        }
                    }
                    // Se a placa salva sumiu/desconectou, faz fallback automático para físicas abaixo
                }

                if (targets.Count == 0) {
                    for (int pass = 0; pass < 2; pass++) {
                        bool skipVirtual = !wantAll && (pass == 0);
                        for (int i = 0; i < allIfaces.Count; i++) {
                            var iface = allIfaces[i];
                            if (skipVirtual && iface.IsVirtual) continue;
                            IPAddress bcastIp;
                            if (IPAddress.TryParse(iface.BroadcastAddress, out bcastIp) && seen.Add(bcastIp.ToString())) {
                                targets.Add(bcastIp);
                            }
                        }
                        if (wantAll || targets.Count > 0) break;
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
            string fallbackPhysical = null;
            string fallbackAny = null;
            try {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    if (!ni.Supports(NetworkInterfaceComponent.IPv4)) continue;

                    var ipProps = ni.GetIPProperties();
                    if (ipProps == null) continue;

                    bool isVirtual = IsVirtualOrTunnelInterface(ni);
                    bool hasGw = HasIpv4Gateway(ipProps);

                    foreach (var ua in ipProps.UnicastAddresses) {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;
                        byte[] ipBytes = ua.Address.GetAddressBytes();
                        if (IsApipaAddress(ipBytes)) continue;

                        string ipStr = ua.Address.ToString();
                        if (!isVirtual && hasGw) {
                            return ipStr;
                        }
                        if (!isVirtual && fallbackPhysical == null) {
                            fallbackPhysical = ipStr;
                        }
                        if (fallbackAny == null) {
                            fallbackAny = ipStr;
                        }
                    }
                }
            } catch { }
            if (!string.IsNullOrEmpty(fallbackPhysical)) return fallbackPhysical;
            if (!string.IsNullOrEmpty(fallbackAny)) return fallbackAny;
            return "127.0.0.1";
        }
    }
}
