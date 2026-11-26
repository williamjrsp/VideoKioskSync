using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public enum StartupModeKind {
        Normal = 0,
        Kiosk = 1,
        Task = 2
    }

    public class PairedClientInfo {
        public string Token { get; set; }
        public string ClientName { get; set; }
        public string PairedAt { get; set; }
    }

    public class SyncConfig {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public int HttpPort { get; set; }
        public int DiscoveryPort { get; set; }
        public string FolderPath { get; set; }
        public string LastVideoPath { get; set; }
        public bool Muted { get; set; }
        public bool PlaylistMode { get; set; }
        public StartupModeKind StartupMode { get; set; }
        public int TaskDelaySeconds { get; set; }
        public ThemeKind Theme { get; set; }

        [ScriptIgnore]
        public int RuntimeHttpPort { get; set; }

        [ScriptIgnore]
        public int EffectiveHttpPort {
            get { return RuntimeHttpPort > 0 ? RuntimeHttpPort : (HttpPort > 0 ? HttpPort : AppInfo.DefaultHttpPort); }
        }

        public bool LoopSingle {
            get { return !PlaylistMode; }
            set { PlaylistMode = !value; }
        }

        public bool CustomShellMode {
            get { return StartupMode == StartupModeKind.Kiosk; }
            set { if (value) StartupMode = StartupModeKind.Kiosk; else if (StartupMode == StartupModeKind.Kiosk) StartupMode = StartupModeKind.Normal; }
        }

        public SyncConfig() {
            TotemId = Guid.NewGuid().ToString();
            TotemName = "KIOSK TELA1";
            HttpPort = AppInfo.DefaultHttpPort;
            DiscoveryPort = AppInfo.DefaultDiscoveryPort;
            FolderPath = string.Empty;
            LastVideoPath = string.Empty;
            Muted = true;
            PlaylistMode = false;
            StartupMode = StartupModeKind.Normal;
            TaskDelaySeconds = 5;
            Theme = ThemeKind.Dark;
        }

        public static string GetConfigDirectory() {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKioskSync");
            if (!Directory.Exists(dir)) {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public static string GetSettingsPath() {
            return Path.Combine(GetConfigDirectory(), "player_settings.json");
        }

        public static string GetPairedClientsPath() {
            return Path.Combine(GetConfigDirectory(), "paired_clients.json");
        }

        public static SyncConfig Load() {
            string path = GetSettingsPath();
            try {
                if (File.Exists(path)) {
                    string json = File.ReadAllText(path);
                    var serializer = new JavaScriptSerializer();
                    var cfg = serializer.Deserialize<SyncConfig>(json);
                    if (cfg != null) {
                        if (string.IsNullOrEmpty(cfg.TotemId)) {
                            cfg.TotemId = Guid.NewGuid().ToString();
                            cfg.Save();
                        }
                        if (cfg.HttpPort <= 0) cfg.HttpPort = AppInfo.DefaultHttpPort;
                        if (cfg.DiscoveryPort <= 0) cfg.DiscoveryPort = AppInfo.DefaultDiscoveryPort;
                        if (string.IsNullOrEmpty(cfg.TotemName)) cfg.TotemName = "KIOSK TELA1";
                        return cfg;
                    }
                } else {
                    // Fallback de migração caso existam arquivos de configurações anteriores
                    string[] fallbacks = new string[] {
                        Path.Combine(GetConfigDirectory(), "sync_player_settings.json"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKiosk", "sync_player_settings.json"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKiosk", "settings.json")
                    };
                    foreach (var legacyPath in fallbacks) {
                        if (File.Exists(legacyPath)) {
                            string json = File.ReadAllText(legacyPath);
                            var serializer = new JavaScriptSerializer();
                            var cfg = serializer.Deserialize<SyncConfig>(json);
                            if (cfg != null) {
                                if (string.IsNullOrEmpty(cfg.TotemId)) cfg.TotemId = Guid.NewGuid().ToString();
                                if (cfg.HttpPort <= 0) cfg.HttpPort = AppInfo.DefaultHttpPort;
                                if (cfg.DiscoveryPort <= 0) cfg.DiscoveryPort = AppInfo.DefaultDiscoveryPort;
                                if (string.IsNullOrEmpty(cfg.TotemName)) cfg.TotemName = "KIOSK TELA1";
                                cfg.Save();
                                return cfg;
                            }
                        }
                    }
                }
            } catch { }

            var created = new SyncConfig();
            created.Save();
            return created;
        }

        public void Save() {
            try {
                string path = GetSettingsPath();
                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(this);
                File.WriteAllText(path, json);
            } catch { }
        }

        public static List<PairedClientInfo> LoadPairedClients() {
            string path = GetPairedClientsPath();
            try {
                if (File.Exists(path)) {
                    string json = File.ReadAllText(path);
                    var serializer = new JavaScriptSerializer();
                    var list = serializer.Deserialize<List<PairedClientInfo>>(json);
                    if (list != null) return list;
                }
            } catch { }
            return new List<PairedClientInfo>();
        }

        public static void SavePairedClients(List<PairedClientInfo> clients) {
            try {
                string path = GetPairedClientsPath();
                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(clients != null ? clients : new List<PairedClientInfo>());
                File.WriteAllText(path, json);
            } catch { }
        }
    }
}
