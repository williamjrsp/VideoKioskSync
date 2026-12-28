using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class SavedTotemEntry {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string LastKnownIp { get; set; }
        public int HttpPort { get; set; }
        public string AuthToken { get; set; }
        public string ServerProofKey { get; set; }
        public string CertFingerprint { get; set; }
        public string LastConnected { get; set; }
        public bool IsFavorite { get; set; }
        public string GroupName { get; set; }
        public string CityName { get; set; }

        public SavedTotemEntry() {
            GroupName = "Geral";
            CityName = string.Empty;
        }
    }

    public class ClientConfig {
        private const string DpapiPrefix = "dpapi:";
        private static readonly object _syncLock = new object();

        public static string ConfigDirectoryOverride { get; set; }

        public string PairedTotemId { get; set; }
        public string PairedTotemName { get; set; }
        public string LastKnownIp { get; set; }
        public int HttpPort { get; set; }
        public string AuthToken { get; set; }
        public string ServerProofKey { get; set; }
        public string CertFingerprint { get; set; }
        public string ClientName { get; set; }
        public ThemeKind Theme { get; set; }
        public bool NotifyConnectionLost { get; set; }
        public bool NotifyUploadComplete { get; set; }
        public bool NotifySessionExpiring { get; set; }
        public bool NotifySound { get; set; }
        public string ExtraScanSubnets { get; set; }
        public string NetworkInterfaceId { get; set; }
        public bool? AutoCheckUpdates { get; set; }
        public string GitHubRepo { get; set; }
        public string GitHubUpdateToken { get; set; }
        public List<SavedTotemEntry> SavedTotems { get; set; }

        public ClientConfig() {
            PairedTotemId = string.Empty;
            PairedTotemName = string.Empty;
            LastKnownIp = string.Empty;
            HttpPort = AppInfo.DefaultHttpPort;
            AuthToken = string.Empty;
            ServerProofKey = string.Empty;
            CertFingerprint = string.Empty;
            ClientName = "Usuario";
            Theme = ThemeKind.Dark;
            NotifyConnectionLost = true;
            NotifyUploadComplete = true;
            NotifySessionExpiring = true;
            NotifySound = true;
            ExtraScanSubnets = string.Empty;
            NetworkInterfaceId = string.Empty;
            AutoCheckUpdates = true;
            GitHubRepo = "williamjrsp/VideoKioskSync";
            GitHubUpdateToken = string.Empty;
            SavedTotems = new List<SavedTotemEntry>();
        }

        public static string GetConfigDirectory() {
            string dir = !string.IsNullOrEmpty(ConfigDirectoryOverride)
                ? ConfigDirectoryOverride
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKioskSync");
            if (!Directory.Exists(dir)) {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public static string GetConfigPath() {
            return Path.Combine(GetConfigDirectory(), "client_settings.json");
        }

        private static string ProtectToken(string plainToken) {
            if (string.IsNullOrEmpty(plainToken)) return string.Empty;
            if (plainToken.StartsWith(DpapiPrefix, StringComparison.Ordinal)) return plainToken;
            try {
                byte[] plainBytes = Encoding.UTF8.GetBytes(plainToken);
                byte[] protectedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
                return DpapiPrefix + Convert.ToBase64String(protectedBytes);
            } catch {
                // Nunca gravar segredo em texto claro se DPAPI falhar
                return string.Empty;
            }
        }

        private static string UnprotectToken(string storedToken, out bool wasPlaintext) {
            wasPlaintext = false;
            if (string.IsNullOrEmpty(storedToken)) return string.Empty;
            if (storedToken.StartsWith(DpapiPrefix, StringComparison.Ordinal)) {
                try {
                    byte[] protectedBytes = Convert.FromBase64String(storedToken.Substring(DpapiPrefix.Length));
                    byte[] plainBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(plainBytes);
                } catch {
                    return string.Empty;
                }
            }
            wasPlaintext = true;
            return storedToken;
        }

        private bool UnprotectTokensInPlace() {
            bool hadPlaintext = false;
            bool tokenPlain;
            AuthToken = UnprotectToken(AuthToken, out tokenPlain);
            if (tokenPlain) hadPlaintext = true;

            bool keyPlain;
            ServerProofKey = UnprotectToken(ServerProofKey, out keyPlain);
            if (keyPlain) hadPlaintext = true;

            bool ghPlain;
            GitHubUpdateToken = UnprotectToken(GitHubUpdateToken, out ghPlain);
            if (ghPlain) hadPlaintext = true;

            if (SavedTotems != null) {
                for (int i = 0; i < SavedTotems.Count; i++) {
                    var entry = SavedTotems[i];
                    if (entry == null) continue;
                    bool entryPlain;
                    entry.AuthToken = UnprotectToken(entry.AuthToken, out entryPlain);
                    if (entryPlain) hadPlaintext = true;
                    bool entryKeyPlain;
                    entry.ServerProofKey = UnprotectToken(entry.ServerProofKey, out entryKeyPlain);
                    if (entryKeyPlain) hadPlaintext = true;
                }
            }
            return hadPlaintext;
        }

        private ClientConfig CreateProtectedSnapshot() {
            var copy = new ClientConfig {
                PairedTotemId = PairedTotemId ?? string.Empty,
                PairedTotemName = PairedTotemName ?? string.Empty,
                LastKnownIp = LastKnownIp ?? string.Empty,
                HttpPort = HttpPort > 0 ? HttpPort : AppInfo.DefaultHttpPort,
                AuthToken = ProtectToken(AuthToken),
                ServerProofKey = ProtectToken(ServerProofKey),
                CertFingerprint = CertFingerprint ?? string.Empty,
                ClientName = ClientName ?? "Usuario",
                Theme = Theme,
                NotifyConnectionLost = NotifyConnectionLost,
                NotifyUploadComplete = NotifyUploadComplete,
                NotifySessionExpiring = NotifySessionExpiring,
                NotifySound = NotifySound,
                ExtraScanSubnets = ExtraScanSubnets ?? string.Empty,
                NetworkInterfaceId = NetworkInterfaceId ?? string.Empty,
                AutoCheckUpdates = AutoCheckUpdates != false,
                GitHubRepo = string.IsNullOrWhiteSpace(GitHubRepo) ? "williamjrsp/VideoKioskSync" : GitHubRepo.Trim(),
                GitHubUpdateToken = ProtectToken(GitHubUpdateToken),
                SavedTotems = new List<SavedTotemEntry>()
            };
            if (SavedTotems != null) {
                for (int i = 0; i < SavedTotems.Count; i++) {
                    var e = SavedTotems[i];
                    if (e == null) continue;
                    copy.SavedTotems.Add(new SavedTotemEntry {
                        TotemId = e.TotemId ?? string.Empty,
                        TotemName = e.TotemName ?? string.Empty,
                        LastKnownIp = e.LastKnownIp ?? string.Empty,
                        HttpPort = e.HttpPort > 0 ? e.HttpPort : AppInfo.DefaultHttpPort,
                        AuthToken = ProtectToken(e.AuthToken),
                        ServerProofKey = ProtectToken(e.ServerProofKey),
                        CertFingerprint = e.CertFingerprint ?? string.Empty,
                        LastConnected = e.LastConnected ?? string.Empty,
                        IsFavorite = e.IsFavorite,
                        GroupName = NormalizeGroupName(e.GroupName),
                        CityName = (e.CityName ?? string.Empty).Trim()
                    });
                }
            }
            return copy;
        }

        private static bool TryLoadFromFile(string filePath, out ClientConfig config, out bool hadPlaintext, out bool isCorrupt) {
            config = null;
            hadPlaintext = false;
            isCorrupt = false;

            string json = null;
            for (int attempt = 0; attempt < 3; attempt++) {
                try {
                    json = File.ReadAllText(filePath, Encoding.UTF8);
                    break;
                } catch (IOException) {
                    if (attempt < 2) Thread.Sleep(40);
                } catch (UnauthorizedAccessException) {
                    if (attempt < 2) Thread.Sleep(40);
                } catch {
                    return false;
                }
            }
            if (json == null) return false;

            try {
                var serializer = new JavaScriptSerializer();
                var cfg = serializer.Deserialize<ClientConfig>(json);
                if (cfg != null) {
                    hadPlaintext = cfg.UnprotectTokensInPlace();
                    cfg.NormalizeAfterLoad();
                    config = cfg;
                    return true;
                }
                isCorrupt = true;
                return false;
            } catch {
                isCorrupt = true;
                return false;
            }
        }

        public static ClientConfig Load() {
            lock (_syncLock) {
                string path = GetConfigPath();
                string bakPath = path + ".bak";
                bool fileExists = File.Exists(path);

                if (fileExists) {
                    ClientConfig cfg;
                    bool hadPlaintext;
                    bool isCorrupt;
                    if (TryLoadFromFile(path, out cfg, out hadPlaintext, out isCorrupt) && cfg != null) {
                        if (hadPlaintext) {
                            cfg.Save();
                        }
                        return cfg;
                    }

                    if (isCorrupt) {
                        try {
                            string corruptPath = path + ".corrupt." + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                            File.Copy(path, corruptPath, true);
                        } catch { }

                        if (File.Exists(bakPath)) {
                            ClientConfig bakCfg;
                            bool bakPlain;
                            bool bakCorrupt;
                            if (TryLoadFromFile(bakPath, out bakCfg, out bakPlain, out bakCorrupt) && bakCfg != null) {
                                bakCfg.Save();
                                return bakCfg;
                            }
                        }
                    } else {
                        // Arquivo existente mas temporariamente bloqueado: não sobrescrever dados do usuário
                        return new ClientConfig();
                    }
                } else if (string.IsNullOrEmpty(ConfigDirectoryOverride)) {
                    // Fallback de migração caso existam configurações em locais anteriores
                    string[] fallbacks = new string[] {
                        Path.Combine(GetConfigDirectory(), "sync_client_settings.json"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKiosk", "sync_client_settings.json")
                    };
                    foreach (var legacyPath in fallbacks) {
                        if (!File.Exists(legacyPath)) continue;
                        ClientConfig legacyCfg;
                        bool legacyPlain;
                        bool legacyCorrupt;
                        if (TryLoadFromFile(legacyPath, out legacyCfg, out legacyPlain, out legacyCorrupt) && legacyCfg != null) {
                            legacyCfg.Save();
                            try { File.Delete(legacyPath); } catch { }
                            return legacyCfg;
                        }
                    }
                }

                var created = new ClientConfig();
                created.Save();
                return created;
            }
        }

        public const int MaxTotemTags = 5;

        public static List<string> ParseGroupTags(string rawGroupName) {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(rawGroupName)) {
                result.Add("Geral");
                return result;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] parts = rawGroupName.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length && result.Count < MaxTotemTags; i++) {
                string clean = parts[i].Trim();
                if (!string.IsNullOrEmpty(clean) && seen.Add(clean)) {
                    result.Add(clean);
                }
            }
            if (result.Count == 0) result.Add("Geral");
            return result;
        }

        public static string FormatGroupTags(IEnumerable<string> tags) {
            var result = new List<string>();
            if (tags != null) {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in tags) {
                    if (result.Count >= MaxTotemTags) break;
                    string clean = (t ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(clean) && seen.Add(clean)) {
                        result.Add(clean);
                    }
                }
            }
            return result.Count == 0 ? "Geral" : string.Join(", ", result.ToArray());
        }

        private static string NormalizeGroupName(string groupName) {
            return FormatGroupTags(ParseGroupTags(groupName));
        }

        private void NormalizeAfterLoad() {
            if (string.IsNullOrEmpty(ClientName) || string.Equals(ClientName, "Usuario1", StringComparison.OrdinalIgnoreCase)) ClientName = "Usuario";
            if (HttpPort <= 0) HttpPort = AppInfo.DefaultHttpPort;
            if (!AutoCheckUpdates.HasValue) AutoCheckUpdates = true;
            if (SavedTotems == null) SavedTotems = new List<SavedTotemEntry>();

            for (int i = 0; i < SavedTotems.Count; i++) {
                var entry = SavedTotems[i];
                if (entry == null) continue;
                entry.GroupName = NormalizeGroupName(entry.GroupName);
            }

            // Migra pareamento único legado para a lista de histórico
            if (SavedTotems.Count == 0 && !string.IsNullOrEmpty(PairedTotemId) && !string.IsNullOrEmpty(AuthToken)) {
                SavedTotems.Add(new SavedTotemEntry {
                    TotemId = PairedTotemId,
                    TotemName = string.IsNullOrEmpty(PairedTotemName) ? (string.IsNullOrEmpty(LastKnownIp) ? "Totem" : LastKnownIp) : PairedTotemName,
                    LastKnownIp = LastKnownIp ?? string.Empty,
                    HttpPort = HttpPort > 0 ? HttpPort : AppInfo.DefaultHttpPort,
                    AuthToken = AuthToken,
                    LastConnected = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                    GroupName = "Geral"
                });
            }
        }

        public void Save() {
            lock (_syncLock) {
                string tmpPath = null;
                try {
                    string path = GetConfigPath();
                    string bakPath = path + ".bak";
                    tmpPath = path + ".tmp." + Guid.NewGuid().ToString("N").Substring(0, 8);

                    var protectedCopy = CreateProtectedSnapshot();
                    var serializer = new JavaScriptSerializer();
                    string json = serializer.Serialize(protectedCopy);
                    File.WriteAllText(tmpPath, json, new UTF8Encoding(false));

                    if (File.Exists(path)) {
                        try {
                            File.Replace(tmpPath, path, bakPath, true);
                            tmpPath = null;
                        } catch {
                            try { File.Copy(path, bakPath, true); } catch { }
                            File.Copy(tmpPath, path, true);
                        }
                    } else {
                        File.Move(tmpPath, path);
                        tmpPath = null;
                    }
                } catch {
                } finally {
                    if (!string.IsNullOrEmpty(tmpPath)) {
                        try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    }
                }
            }
        }

        public bool IsPaired {
            get {
                return !string.IsNullOrEmpty(PairedTotemId) && !string.IsNullOrEmpty(AuthToken);
            }
        }

        public void ClearPairing() {
            lock (_syncLock) {
                string currentId = PairedTotemId;
                string currentIp = LastKnownIp;
                PairedTotemId = string.Empty;
                PairedTotemName = string.Empty;
                LastKnownIp = string.Empty;
                AuthToken = string.Empty;
                ServerProofKey = string.Empty;
                CertFingerprint = string.Empty;
                RemoveSavedTotem(currentId, currentIp);
            }
        }

        public SavedTotemEntry FindSavedTotem(string totemId, string ip = null) {
            lock (_syncLock) {
                return FindSavedTotemUnsafe(totemId, ip);
            }
        }

        private SavedTotemEntry FindSavedTotemUnsafe(string totemId, string ip) {
            if (SavedTotems == null) return null;
            if (!string.IsNullOrEmpty(totemId)) {
                foreach (var entry in SavedTotems) {
                    if (entry != null && string.Equals(entry.TotemId, totemId, StringComparison.OrdinalIgnoreCase)) {
                        return entry;
                    }
                }
                if (!string.IsNullOrEmpty(ip)) {
                    foreach (var entry in SavedTotems) {
                        if (entry != null && string.IsNullOrEmpty(entry.TotemId) &&
                            string.Equals(entry.LastKnownIp, ip, StringComparison.OrdinalIgnoreCase)) {
                            return entry;
                        }
                    }
                }
                return null;
            }
            if (!string.IsNullOrEmpty(ip)) {
                foreach (var entry in SavedTotems) {
                    if (entry != null && string.Equals(entry.LastKnownIp, ip, StringComparison.OrdinalIgnoreCase)) {
                        return entry;
                    }
                }
            }
            return null;
        }

        public bool IsTotemPaired(string totemId, string ip = null) {
            lock (_syncLock) {
                var entry = FindSavedTotemUnsafe(totemId, ip);
                return entry != null && !string.IsNullOrEmpty(entry.AuthToken);
            }
        }

        public List<DiscoveredTotem> FilterUnpairedTotems(IEnumerable<DiscoveredTotem> discovered) {
            var result = new List<DiscoveredTotem>();
            if (discovered == null) return result;
            lock (_syncLock) {
                foreach (var item in discovered) {
                    if (item == null) continue;
                    var entry = FindSavedTotemUnsafe(item.TotemId, item.IpAddress);
                    if (entry == null || string.IsNullOrEmpty(entry.AuthToken)) {
                        result.Add(item);
                    }
                }
            }
            return result;
        }

        public void UpsertSavedTotem(string totemId, string totemName, string ip, int port, string authToken, string serverProofKey = null, string certFingerprint = null) {
            lock (_syncLock) {
                if (SavedTotems == null) SavedTotems = new List<SavedTotemEntry>();

                var existing = FindSavedTotemUnsafe(totemId, ip);
                bool wasFav = existing != null && existing.IsFavorite;
                string effectiveGroup = existing != null ? NormalizeGroupName(existing.GroupName) : "Geral";
                string effectiveCity = existing != null ? (existing.CityName ?? string.Empty).Trim() : string.Empty;
                string effectiveProofKey = !string.IsNullOrEmpty(serverProofKey)
                    ? serverProofKey
                    : (existing != null ? existing.ServerProofKey : string.Empty);
                string effectiveCertFp = !string.IsNullOrEmpty(certFingerprint)
                    ? certFingerprint
                    : (existing != null ? existing.CertFingerprint : string.Empty);
                if (existing != null) {
                    SavedTotems.Remove(existing);
                }

                var entry = new SavedTotemEntry {
                    TotemId = totemId ?? string.Empty,
                    TotemName = string.IsNullOrEmpty(totemName) ? (string.IsNullOrEmpty(ip) ? "Totem" : ip) : totemName,
                    LastKnownIp = ip ?? string.Empty,
                    HttpPort = port > 0 ? port : AppInfo.DefaultHttpPort,
                    AuthToken = authToken ?? string.Empty,
                    ServerProofKey = effectiveProofKey ?? string.Empty,
                    CertFingerprint = effectiveCertFp ?? string.Empty,
                    LastConnected = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                    IsFavorite = wasFav,
                    GroupName = effectiveGroup,
                    CityName = effectiveCity
                };

                SavedTotems.Insert(0, entry);
                SortSavedTotemsFavoritesFirst();
                while (SavedTotems.Count > 15) {
                    int idxToRemove = SavedTotems.Count - 1;
                    if (object.ReferenceEquals(SavedTotems[idxToRemove], entry) && idxToRemove > 0) {
                        idxToRemove--;
                    }
                    SavedTotems.RemoveAt(idxToRemove);
                }

                PairedTotemId = entry.TotemId;
                PairedTotemName = entry.TotemName;
                LastKnownIp = entry.LastKnownIp;
                HttpPort = entry.HttpPort;
                AuthToken = entry.AuthToken;
                ServerProofKey = entry.ServerProofKey;
                CertFingerprint = entry.CertFingerprint;
                Save();
            }
        }

        public void ToggleFavorite(string totemId, string ip = null) {
            lock (_syncLock) {
                var entry = FindSavedTotemUnsafe(totemId, ip);
                if (entry == null) return;
                entry.IsFavorite = !entry.IsFavorite;
                SortSavedTotemsFavoritesFirst();
                Save();
            }
        }

        public void SetTotemGroup(string totemId, string ip, int port, string groupName, string cityName = null) {
            lock (_syncLock) {
                var entry = FindTotemForGroupUpdateUnsafe(totemId, ip, port);
                if (entry == null) return;
                entry.GroupName = NormalizeGroupName(groupName);
                if (cityName != null) {
                    entry.CityName = cityName.Trim();
                }
                Save();
            }
        }

        public void SetTotemCityTag(string totemId, string ip, int port, string newCityName) {
            lock (_syncLock) {
                var entry = FindTotemForGroupUpdateUnsafe(totemId, ip, port);
                if (entry == null) return;

                var tags = ParseGroupTags(entry.GroupName);
                string oldCity = (entry.CityName ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(oldCity)) {
                    for (int i = tags.Count - 1; i >= 0; i--) {
                        if (string.Equals(tags[i], oldCity, StringComparison.OrdinalIgnoreCase)) {
                            tags.RemoveAt(i);
                        }
                    }
                }

                string cleanCity = (newCityName ?? string.Empty).Trim();
                if (cleanCity.Length > 0) {
                    if (tags.Count == 1 && string.Equals(tags[0], "Geral", StringComparison.OrdinalIgnoreCase)) {
                        tags.Clear();
                    }
                    bool alreadyExists = false;
                    for (int i = 0; i < tags.Count; i++) {
                        if (string.Equals(tags[i], cleanCity, StringComparison.OrdinalIgnoreCase)) {
                            alreadyExists = true;
                            break;
                        }
                    }
                    if (!alreadyExists) {
                        if (tags.Count >= MaxTotemTags) {
                            int geralIdx = -1;
                            for (int i = 0; i < tags.Count; i++) {
                                if (string.Equals(tags[i], "Geral", StringComparison.OrdinalIgnoreCase)) {
                                    geralIdx = i;
                                    break;
                                }
                            }
                            if (geralIdx >= 0) tags.RemoveAt(geralIdx);
                            else tags.RemoveAt(tags.Count - 1);
                        }
                        tags.Insert(0, cleanCity);
                    }
                }

                entry.CityName = cleanCity;
                entry.GroupName = FormatGroupTags(tags);
                Save();
            }
        }

        private SavedTotemEntry FindTotemForGroupUpdateUnsafe(string totemId, string ip, int port) {
            if (SavedTotems == null) return null;
            SavedTotemEntry entry = null;
            if (string.IsNullOrEmpty(totemId) && !string.IsNullOrEmpty(ip) && port > 0) {
                for (int i = 0; i < SavedTotems.Count; i++) {
                    var candidate = SavedTotems[i];
                    if (candidate == null) continue;
                    if (string.Equals(candidate.LastKnownIp, ip, StringComparison.OrdinalIgnoreCase) &&
                        candidate.HttpPort == port) {
                        entry = candidate;
                        break;
                    }
                }
            }
            if (entry == null) {
                entry = FindSavedTotemUnsafe(totemId, ip);
            }
            if (entry == null && !string.IsNullOrEmpty(ip)) {
                for (int i = 0; i < SavedTotems.Count; i++) {
                    var candidate = SavedTotems[i];
                    if (candidate == null) continue;
                    if (string.Equals(candidate.LastKnownIp, ip, StringComparison.OrdinalIgnoreCase) &&
                        (port <= 0 || candidate.HttpPort == port)) {
                        entry = candidate;
                        break;
                    }
                }
            }
            return entry;
        }

        public List<string> GetDistinctGroups() {
            lock (_syncLock) {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var result = new List<string>();
                if (SavedTotems != null) {
                    for (int i = 0; i < SavedTotems.Count; i++) {
                        var entry = SavedTotems[i];
                        if (entry == null) continue;
                        var tags = ParseGroupTags(entry.GroupName);
                        for (int j = 0; j < tags.Count; j++) {
                            if (seen.Add(tags[j])) {
                                result.Add(tags[j]);
                            }
                        }
                    }
                }
                result.Sort(StringComparer.OrdinalIgnoreCase);
                return result;
            }
        }

        private void SortSavedTotemsFavoritesFirst() {
            if (SavedTotems == null || SavedTotems.Count <= 1) return;
            var favs = new List<SavedTotemEntry>();
            var others = new List<SavedTotemEntry>();
            foreach (var item in SavedTotems) {
                if (item == null) continue;
                if (item.IsFavorite) favs.Add(item);
                else others.Add(item);
            }
            SavedTotems.Clear();
            SavedTotems.AddRange(favs);
            SavedTotems.AddRange(others);
        }

        public void SelectSavedTotem(SavedTotemEntry entry) {
            if (entry == null) return;
            UpsertSavedTotem(entry.TotemId, entry.TotemName, entry.LastKnownIp, entry.HttpPort, entry.AuthToken, entry.ServerProofKey, entry.CertFingerprint);
        }

        public bool UpdateSavedTotemEndpoint(string totemId, string newIp, int newPort, string newName = null) {
            if (string.IsNullOrEmpty(totemId) || string.IsNullOrEmpty(newIp)) return false;
            lock (_syncLock) {
                var entry = FindSavedTotemUnsafe(totemId, null);
                if (entry == null) return false;

                int effectivePort = newPort > 0 ? newPort : (entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort);
                bool changed = !string.Equals(entry.LastKnownIp, newIp, StringComparison.OrdinalIgnoreCase) ||
                               entry.HttpPort != effectivePort ||
                               (!string.IsNullOrEmpty(newName) && !string.Equals(entry.TotemName, newName, StringComparison.Ordinal));
                if (!changed) return false;

                entry.LastKnownIp = newIp;
                entry.HttpPort = effectivePort;
                if (!string.IsNullOrEmpty(newName)) {
                    entry.TotemName = newName;
                }

                if (string.Equals(PairedTotemId, totemId, StringComparison.OrdinalIgnoreCase)) {
                    LastKnownIp = entry.LastKnownIp;
                    HttpPort = entry.HttpPort;
                    if (!string.IsNullOrEmpty(newName)) {
                        PairedTotemName = entry.TotemName;
                    }
                }
                Save();
                return true;
            }
        }

        public void RemoveSavedTotem(string totemId, string ip = null) {
            lock (_syncLock) {
                if (SavedTotems == null) {
                    Save();
                    return;
                }

                for (int i = SavedTotems.Count - 1; i >= 0; i--) {
                    var e = SavedTotems[i];
                    if (e == null) {
                        SavedTotems.RemoveAt(i);
                        continue;
                    }
                    bool matchId = !string.IsNullOrEmpty(totemId) && string.Equals(e.TotemId, totemId, StringComparison.OrdinalIgnoreCase);
                    bool matchLegacyIp = !string.IsNullOrEmpty(totemId) && string.IsNullOrEmpty(e.TotemId) && !string.IsNullOrEmpty(ip) &&
                                         string.Equals(e.LastKnownIp, ip, StringComparison.OrdinalIgnoreCase);
                    bool matchIp = string.IsNullOrEmpty(totemId) && !string.IsNullOrEmpty(ip) &&
                                   string.Equals(e.LastKnownIp, ip, StringComparison.OrdinalIgnoreCase);
                    if (matchId || matchLegacyIp || matchIp) {
                        SavedTotems.RemoveAt(i);
                    }
                }

                bool activeMatchesId = !string.IsNullOrEmpty(totemId) && string.Equals(PairedTotemId, totemId, StringComparison.OrdinalIgnoreCase);
                bool activeMatchesLegacyIp = !string.IsNullOrEmpty(totemId) && string.IsNullOrEmpty(PairedTotemId) && !string.IsNullOrEmpty(ip) &&
                                             string.Equals(LastKnownIp, ip, StringComparison.OrdinalIgnoreCase);
                bool activeMatchesIp = string.IsNullOrEmpty(totemId) && !string.IsNullOrEmpty(ip) &&
                                       string.Equals(LastKnownIp, ip, StringComparison.OrdinalIgnoreCase);
                if (activeMatchesId || activeMatchesLegacyIp || activeMatchesIp) {
                    PairedTotemId = string.Empty;
                    PairedTotemName = string.Empty;
                    LastKnownIp = string.Empty;
                    AuthToken = string.Empty;
                    ServerProofKey = string.Empty;
                    CertFingerprint = string.Empty;
                }
                Save();
            }
        }
    }
}
