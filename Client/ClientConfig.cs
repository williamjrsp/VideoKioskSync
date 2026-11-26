using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class SavedTotemEntry {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string LastKnownIp { get; set; }
        public int HttpPort { get; set; }
        public string AuthToken { get; set; }
        public string LastConnected { get; set; }
        public bool IsFavorite { get; set; }
    }

    public class ClientConfig {
        public string PairedTotemId { get; set; }
        public string PairedTotemName { get; set; }
        public string LastKnownIp { get; set; }
        public int HttpPort { get; set; }
        public string AuthToken { get; set; }
        public string ClientName { get; set; }
        public ThemeKind Theme { get; set; }
        public List<SavedTotemEntry> SavedTotems { get; set; }

        public ClientConfig() {
            PairedTotemId = string.Empty;
            PairedTotemName = string.Empty;
            LastKnownIp = string.Empty;
            HttpPort = AppInfo.DefaultHttpPort;
            AuthToken = string.Empty;
            ClientName = "Usuario1";
            Theme = ThemeKind.Dark;
            SavedTotems = new List<SavedTotemEntry>();
        }

        public static string GetConfigDirectory() {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKioskSync");
            if (!Directory.Exists(dir)) {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public static string GetConfigPath() {
            return Path.Combine(GetConfigDirectory(), "client_settings.json");
        }

        public static ClientConfig Load() {
            string path = GetConfigPath();
            try {
                if (File.Exists(path)) {
                    string json = File.ReadAllText(path);
                    var serializer = new JavaScriptSerializer();
                    var cfg = serializer.Deserialize<ClientConfig>(json);
                    if (cfg != null) {
                        cfg.NormalizeAfterLoad();
                        return cfg;
                    }
                } else {
                    // Fallback de migração caso existam configurações em locais anteriores
                    string[] fallbacks = new string[] {
                        Path.Combine(GetConfigDirectory(), "sync_client_settings.json"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKiosk", "sync_client_settings.json")
                    };
                    foreach (var legacyPath in fallbacks) {
                        if (File.Exists(legacyPath)) {
                            string json = File.ReadAllText(legacyPath);
                            var serializer = new JavaScriptSerializer();
                            var cfg = serializer.Deserialize<ClientConfig>(json);
                            if (cfg != null) {
                                cfg.NormalizeAfterLoad();
                                cfg.Save();
                                return cfg;
                            }
                        }
                    }
                }
            } catch { }

            var created = new ClientConfig();
            created.Save();
            return created;
        }

        private void NormalizeAfterLoad() {
            if (string.IsNullOrEmpty(ClientName)) ClientName = "Usuario1";
            if (HttpPort <= 0) HttpPort = AppInfo.DefaultHttpPort;
            if (SavedTotems == null) SavedTotems = new List<SavedTotemEntry>();

            // Migra pareamento único legado para a lista de histórico
            if (SavedTotems.Count == 0 && !string.IsNullOrEmpty(PairedTotemId) && !string.IsNullOrEmpty(AuthToken)) {
                SavedTotems.Add(new SavedTotemEntry {
                    TotemId = PairedTotemId,
                    TotemName = string.IsNullOrEmpty(PairedTotemName) ? (string.IsNullOrEmpty(LastKnownIp) ? "Totem" : LastKnownIp) : PairedTotemName,
                    LastKnownIp = LastKnownIp ?? string.Empty,
                    HttpPort = HttpPort > 0 ? HttpPort : AppInfo.DefaultHttpPort,
                    AuthToken = AuthToken,
                    LastConnected = DateTime.Now.ToString("dd/MM/yyyy HH:mm")
                });
            }
        }

        public void Save() {
            try {
                string path = GetConfigPath();
                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(this);
                File.WriteAllText(path, json);
            } catch { }
        }

        public bool IsPaired {
            get {
                return !string.IsNullOrEmpty(PairedTotemId) && !string.IsNullOrEmpty(AuthToken);
            }
        }

        public void ClearPairing() {
            string currentId = PairedTotemId;
            string currentIp = LastKnownIp;
            PairedTotemId = string.Empty;
            PairedTotemName = string.Empty;
            LastKnownIp = string.Empty;
            AuthToken = string.Empty;
            RemoveSavedTotem(currentId, currentIp);
        }

        public SavedTotemEntry FindSavedTotem(string totemId, string ip = null) {
            if (SavedTotems == null) return null;
            if (!string.IsNullOrEmpty(totemId)) {
                foreach (var entry in SavedTotems) {
                    if (entry != null && string.Equals(entry.TotemId, totemId, StringComparison.OrdinalIgnoreCase)) {
                        return entry;
                    }
                }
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

        public void UpsertSavedTotem(string totemId, string totemName, string ip, int port, string authToken) {
            if (SavedTotems == null) SavedTotems = new List<SavedTotemEntry>();

            var existing = FindSavedTotem(totemId, ip);
            bool wasFav = existing != null && existing.IsFavorite;
            if (existing != null) {
                SavedTotems.Remove(existing);
            }

            var entry = new SavedTotemEntry {
                TotemId = totemId ?? string.Empty,
                TotemName = string.IsNullOrEmpty(totemName) ? (string.IsNullOrEmpty(ip) ? "Totem" : ip) : totemName,
                LastKnownIp = ip ?? string.Empty,
                HttpPort = port > 0 ? port : AppInfo.DefaultHttpPort,
                AuthToken = authToken ?? string.Empty,
                LastConnected = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                IsFavorite = wasFav
            };

            SavedTotems.Insert(0, entry);
            SortSavedTotemsFavoritesFirst();
            if (SavedTotems.Count > 15) {
                SavedTotems.RemoveRange(15, SavedTotems.Count - 15);
            }

            PairedTotemId = entry.TotemId;
            PairedTotemName = entry.TotemName;
            LastKnownIp = entry.LastKnownIp;
            HttpPort = entry.HttpPort;
            AuthToken = entry.AuthToken;
            Save();
        }

        public void ToggleFavorite(string totemId, string ip = null) {
            var entry = FindSavedTotem(totemId, ip);
            if (entry == null) return;
            entry.IsFavorite = !entry.IsFavorite;
            SortSavedTotemsFavoritesFirst();
            Save();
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
            UpsertSavedTotem(entry.TotemId, entry.TotemName, entry.LastKnownIp, entry.HttpPort, entry.AuthToken);
        }

        public void RemoveSavedTotem(string totemId, string ip = null) {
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
                bool matchIp = string.IsNullOrEmpty(totemId) && !string.IsNullOrEmpty(ip) && string.Equals(e.LastKnownIp, ip, StringComparison.OrdinalIgnoreCase);
                if (matchId || matchIp) {
                    SavedTotems.RemoveAt(i);
                }
            }

            if (!string.IsNullOrEmpty(totemId) && string.Equals(PairedTotemId, totemId, StringComparison.OrdinalIgnoreCase)) {
                PairedTotemId = string.Empty;
                PairedTotemName = string.Empty;
                LastKnownIp = string.Empty;
                AuthToken = string.Empty;
            }
            Save();
        }
    }
}
