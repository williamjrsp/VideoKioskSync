using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public enum StartupModeKind {
        Normal = 0,
        Kiosk = 1,
        Task = 2
    }

    public class PairedClientInfo {
        public string ClientId { get; set; }
        public string Token { get; set; }
        public string ClientName { get; set; }
        public string PairedAt { get; set; }
        public string ExpiresAt { get; set; }
        public string LastSeenAt { get; set; }
        public string LastIp { get; set; }
        public bool PairedViaPin { get; set; }

        public PairedClientInfo() {
            ClientId = Guid.NewGuid().ToString("N").Substring(0, 12);
            PairedViaPin = true;
        }

        public PairedClientInfo Clone() {
            return new PairedClientInfo {
                ClientId = this.ClientId,
                Token = this.Token,
                ClientName = this.ClientName,
                PairedAt = this.PairedAt,
                ExpiresAt = this.ExpiresAt,
                LastSeenAt = this.LastSeenAt,
                LastIp = this.LastIp,
                PairedViaPin = this.PairedViaPin
            };
        }
    }

    public class SyncConfig {
        private static readonly object _fileLock = new object();
        private static string _configDirectoryOverride;
        private static List<PairedClientInfo> _pairedClientsCache;
        private static string _pairedClientsCachePath;

        private readonly object _instanceLock = new object();

        public static string ConfigDirectoryOverride {
            get {
                lock (_fileLock) {
                    return _configDirectoryOverride;
                }
            }
            set {
                lock (_fileLock) {
                    _configDirectoryOverride = value;
                    _pairedClientsCache = null;
                    _pairedClientsCachePath = null;
                }
            }
        }

        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public int HttpPort { get; set; }
        public int DiscoveryPort { get; set; }
        public string FolderPath { get; set; }
        public string LastVideoPath { get; set; }
        public bool Muted { get; set; }
        public bool PlaylistMode { get; set; }
        public int ImageDisplaySeconds { get; set; }
        public Dictionary<string, int> ImageDurations { get; set; }
        public StartupModeKind StartupMode { get; set; }
        public int TargetDisplayIndex { get; set; }
        public int TaskDelaySeconds { get; set; }
        public ThemeKind Theme { get; set; }
        public string FixedPasswordHash { get; set; }
        public string DiscoveryProofKey { get; set; }
        public bool FirewallPrompted { get; set; }
        public bool? AutoCheckUpdates { get; set; }
        public bool AutoInstallOffHours { get; set; }
        public string AutoInstallTime { get; set; }
        public bool? WeatherEnabled { get; set; }
        public bool WeatherShowCity { get; set; }
        public string WeatherMode { get; set; }
        public string WeatherCity { get; set; }
        public double WeatherLat { get; set; }
        public double WeatherLon { get; set; }
        public int WeatherRefreshMinutes { get; set; }
        public string TickerSpeed { get; set; }
        public bool RssEnabled { get; set; }
        public int RssRefreshMinutes { get; set; }
        public int RssMaxItemsPerFeed { get; set; }
        public int RssAlertPasses { get; set; }
        public int RssHeadlinesPerCycle { get; set; }
        public List<RssFeedItem> RssFeeds { get; set; }
        public string ScreenLayout { get; set; }
        public bool RssShowQrCode { get; set; }
        public string LayoutExtraText { get; set; }
        public bool LayoutAlwaysShowWeather { get; set; }
        public List<string> FolderHistory { get; set; }

        [ScriptIgnore]
        public bool HasFixedPassword {
            get { return !string.IsNullOrEmpty(FixedPasswordHash); }
        }

        [ScriptIgnore]
        public int RuntimeHttpPort { get; set; }

        [ScriptIgnore]
        public string RuntimeCertFingerprint { get; set; }

        [ScriptIgnore]
        public int EffectiveHttpPort {
            get { return RuntimeHttpPort > 0 ? RuntimeHttpPort : (HttpPort > 0 ? HttpPort : AppInfo.DefaultHttpPort); }
        }

        [ScriptIgnore]
        public bool LoopSingle {
            get { return !PlaylistMode; }
            set { PlaylistMode = !value; }
        }

        [ScriptIgnore]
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
            ImageDisplaySeconds = 8;
            ImageDurations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            StartupMode = StartupModeKind.Normal;
            TargetDisplayIndex = -1;
            TaskDelaySeconds = 5;
            Theme = ThemeKind.Dark;
            DiscoveryProofKey = GenerateProofKey();
            AutoCheckUpdates = true;
            AutoInstallOffHours = false;
            AutoInstallTime = "03:00";
            WeatherEnabled = true;
            WeatherShowCity = false;
            WeatherMode = "ip";
            WeatherCity = string.Empty;
            WeatherRefreshMinutes = 30;
            TickerSpeed = "normal";
            RssEnabled = false;
            RssRefreshMinutes = 30;
            RssMaxItemsPerFeed = 8;
            RssAlertPasses = 1;
            RssHeadlinesPerCycle = 3;
            RssFeeds = new List<RssFeedItem>();
            ScreenLayout = ScreenLayoutHelper.Compact;
            RssShowQrCode = true;
            LayoutExtraText = string.Empty;
            LayoutAlwaysShowWeather = false;
            FolderHistory = new List<string>();
        }

        private static string GenerateProofKey() {
            byte[] buf = new byte[32];
            using (var rng = new RNGCryptoServiceProvider()) {
                rng.GetBytes(buf);
            }
            var sb = new StringBuilder(64);
            for (int i = 0; i < buf.Length; i++) {
                sb.Append(buf[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public void AddFolderToHistory(string path) {
            if (string.IsNullOrEmpty(path)) return;
            string clean = path.Trim();
            if (string.IsNullOrEmpty(clean)) return;
            lock (_instanceLock) {
                if (FolderHistory == null) FolderHistory = new List<string>();
                for (int i = FolderHistory.Count - 1; i >= 0; i--) {
                    if (string.Equals(FolderHistory[i], clean, StringComparison.OrdinalIgnoreCase)) {
                        FolderHistory.RemoveAt(i);
                    }
                }
                FolderHistory.Insert(0, clean);
                while (FolderHistory.Count > 8) {
                    FolderHistory.RemoveAt(FolderHistory.Count - 1);
                }
            }
        }

        public List<string> GetFolderHistorySnapshot() {
            lock (_instanceLock) {
                return FolderHistory != null ? new List<string>(FolderHistory) : new List<string>();
            }
        }

        public Dictionary<string, int> GetImageDurationsSnapshot() {
            lock (_instanceLock) {
                return ImageDurations != null
                    ? new Dictionary<string, int>(ImageDurations, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public void UpdateImageDurations(IDictionary<string, int> updates) {
            if (updates == null) return;
            lock (_instanceLock) {
                if (ImageDurations == null) {
                    ImageDurations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                }
                foreach (var kv in updates) {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    string fname = Path.GetFileName(kv.Key);
                    if (string.IsNullOrEmpty(fname)) continue;
                    if (kv.Value <= 0) {
                        ImageDurations.Remove(fname);
                    } else {
                        ImageDurations[fname] = Math.Max(AppInfo.MinImageDurationSeconds, Math.Min(AppInfo.MaxImageDurationSeconds, kv.Value));
                    }
                }
            }
        }

        public static string GetConfigDirectory() {
            string dir;
            lock (_fileLock) {
                dir = !string.IsNullOrEmpty(_configDirectoryOverride)
                    ? _configDirectoryOverride
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKioskSync");
            }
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
            string bakPath = path + ".bak";
            bool hasOverride;
            lock (_fileLock) {
                hasOverride = !string.IsNullOrEmpty(_configDirectoryOverride);

                SyncConfig loaded;
                if (File.Exists(path)) {
                    if (TryReadConfigFile(path, out loaded)) {
                        if (NormalizeLoadedConfig(loaded)) {
                            WriteAtomicLocked(path, SerializeConfig(loaded));
                        }
                        return loaded;
                    }
                    PreserveCorruptFile(path);
                    if (File.Exists(bakPath) && TryReadConfigFile(bakPath, out loaded)) {
                        NormalizeLoadedConfig(loaded);
                        WriteAtomicLocked(path, SerializeConfig(loaded));
                        return loaded;
                    }
                } else if (File.Exists(bakPath)) {
                    if (TryReadConfigFile(bakPath, out loaded)) {
                        NormalizeLoadedConfig(loaded);
                        WriteAtomicLocked(path, SerializeConfig(loaded));
                        return loaded;
                    }
                } else if (!hasOverride) {
                    // Fallback de migração caso existam arquivos de configurações anteriores
                    string[] fallbacks = new string[] {
                        Path.Combine(GetConfigDirectory(), "sync_player_settings.json"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKiosk", "sync_player_settings.json"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKiosk", "settings.json")
                    };
                    foreach (var legacyPath in fallbacks) {
                        if (File.Exists(legacyPath) && TryReadConfigFile(legacyPath, out loaded)) {
                            NormalizeLoadedConfig(loaded);
                            WriteAtomicLocked(path, SerializeConfig(loaded));
                            return loaded;
                        }
                    }
                }

                var created = new SyncConfig();
                WriteAtomicLocked(path, SerializeConfig(created));
                return created;
            }
        }

        private static bool TryReadConfigFile(string filePath, out SyncConfig cfg) {
            cfg = null;
            try {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return false;
                var serializer = new JavaScriptSerializer();
                cfg = serializer.Deserialize<SyncConfig>(json);
                return cfg != null;
            } catch {
                cfg = null;
                return false;
            }
        }

        private static bool NormalizeLoadedConfig(SyncConfig cfg) {
            bool changed = false;
            if (string.IsNullOrEmpty(cfg.TotemId)) {
                cfg.TotemId = Guid.NewGuid().ToString();
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.DiscoveryProofKey)) {
                cfg.DiscoveryProofKey = GenerateProofKey();
                changed = true;
            }
            if (cfg.HttpPort <= 0 || cfg.HttpPort == 8899) {
                cfg.HttpPort = AppInfo.DefaultHttpPort;
                changed = true;
            }
            if (cfg.DiscoveryPort <= 0 || cfg.DiscoveryPort == 8898) {
                cfg.DiscoveryPort = AppInfo.DefaultDiscoveryPort;
                changed = true;
            }
            if (string.IsNullOrEmpty(cfg.TotemName)) {
                cfg.TotemName = "KIOSK TELA1";
                changed = true;
            }
            if (cfg.ImageDisplaySeconds <= 0) {
                cfg.ImageDisplaySeconds = 8;
                changed = true;
            } else if (cfg.ImageDisplaySeconds < AppInfo.MinImageDurationSeconds) {
                cfg.ImageDisplaySeconds = AppInfo.MinImageDurationSeconds;
                changed = true;
            } else if (cfg.ImageDisplaySeconds > AppInfo.MaxImageDurationSeconds) {
                cfg.ImageDisplaySeconds = AppInfo.MaxImageDurationSeconds;
                changed = true;
            }
            if (cfg.FolderHistory == null) {
                cfg.FolderHistory = new List<string>();
                changed = true;
            }
            var normalizedDurations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (cfg.ImageDurations != null) {
                foreach (var kv in cfg.ImageDurations) {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    string fname = Path.GetFileName(kv.Key);
                    if (string.IsNullOrEmpty(fname)) continue;
                    int clamped = Math.Max(AppInfo.MinImageDurationSeconds, Math.Min(AppInfo.MaxImageDurationSeconds, kv.Value));
                    normalizedDurations[fname] = clamped;
                }
            }
            cfg.ImageDurations = normalizedDurations;

            if (!string.IsNullOrEmpty(cfg.FolderPath) && cfg.FolderHistory.Count == 0) {
                cfg.AddFolderToHistory(cfg.FolderPath);
                changed = true;
            }
            if (!cfg.AutoCheckUpdates.HasValue) {
                cfg.AutoCheckUpdates = true;
                changed = true;
            }
            string normalizedTime = SharedGitHubUpdateService.NormalizeInstallTime(cfg.AutoInstallTime);
            if (!string.Equals(cfg.AutoInstallTime, normalizedTime, StringComparison.Ordinal)) {
                cfg.AutoInstallTime = normalizedTime;
                changed = true;
            }
            if (!cfg.WeatherEnabled.HasValue) {
                cfg.WeatherEnabled = true;
                changed = true;
            }
            string normalizedWeatherMode = string.Equals((cfg.WeatherMode ?? string.Empty).Trim(), "manual", StringComparison.OrdinalIgnoreCase)
                ? "manual"
                : "ip";
            if (!string.Equals(cfg.WeatherMode, normalizedWeatherMode, StringComparison.Ordinal)) {
                cfg.WeatherMode = normalizedWeatherMode;
                changed = true;
            }
            if (cfg.WeatherCity == null) {
                cfg.WeatherCity = string.Empty;
                changed = true;
            }
            int clampedRefresh = cfg.WeatherRefreshMinutes;
            if (clampedRefresh < 15) clampedRefresh = 30;
            if (clampedRefresh > 180) clampedRefresh = 180;
            if (cfg.WeatherRefreshMinutes != clampedRefresh) {
                cfg.WeatherRefreshMinutes = clampedRefresh;
                changed = true;
            }
            return changed;
        }

        public int GetImageDurationSeconds(string filePathOrName) {
            lock (_instanceLock) {
                if (!string.IsNullOrEmpty(filePathOrName) && ImageDurations != null) {
                    string key = Path.GetFileName(filePathOrName);
                    int customSec;
                    if (!string.IsNullOrEmpty(key) && ImageDurations.TryGetValue(key, out customSec)) {
                        if (customSec >= AppInfo.MinImageDurationSeconds && customSec <= AppInfo.MaxImageDurationSeconds) {
                            return customSec;
                        }
                    }
                }
                int defSec = ImageDisplaySeconds > 0 ? ImageDisplaySeconds : 8;
                if (defSec < AppInfo.MinImageDurationSeconds) defSec = AppInfo.MinImageDurationSeconds;
                if (defSec > AppInfo.MaxImageDurationSeconds) defSec = AppInfo.MaxImageDurationSeconds;
                return defSec;
            }
        }

        public void SetImageDurationSeconds(string filePathOrName, int seconds) {
            if (string.IsNullOrEmpty(filePathOrName)) return;
            string key = Path.GetFileName(filePathOrName);
            if (string.IsNullOrEmpty(key)) return;
            int clamped = Math.Max(AppInfo.MinImageDurationSeconds, Math.Min(AppInfo.MaxImageDurationSeconds, seconds));
            lock (_instanceLock) {
                if (ImageDurations == null) {
                    ImageDurations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                }
                ImageDurations[key] = clamped;
            }
        }

        private static string SerializeConfig(SyncConfig cfg) {
            var serializer = new JavaScriptSerializer();
            return serializer.Serialize(cfg);
        }

        public void Save() {
            string json;
            lock (_instanceLock) {
                try {
                    json = SerializeConfig(this);
                } catch {
                    return;
                }
            }

            lock (_fileLock) {
                try {
                    string path = GetSettingsPath();
                    WriteAtomicLocked(path, json);
                } catch { }
            }
        }

        public static List<PairedClientInfo> LoadPairedClients() {
            lock (_fileLock) {
                string path = GetPairedClientsPath();
                if (_pairedClientsCache != null && string.Equals(_pairedClientsCachePath, path, StringComparison.OrdinalIgnoreCase)) {
                    return ClonePairedClients(_pairedClientsCache);
                }

                List<PairedClientInfo> list;
                if (File.Exists(path)) {
                    if (TryReadPairedClientsFile(path, out list)) {
                        _pairedClientsCache = ClonePairedClients(list);
                        _pairedClientsCachePath = path;
                        return list;
                    }
                    PreserveCorruptFile(path);
                    string bakPath = path + ".bak";
                    if (File.Exists(bakPath) && TryReadPairedClientsFile(bakPath, out list)) {
                        WriteAtomicLocked(path, SerializePairedClients(list));
                        _pairedClientsCache = ClonePairedClients(list);
                        _pairedClientsCachePath = path;
                        return list;
                    }
                } else {
                    string bakPath = path + ".bak";
                    if (File.Exists(bakPath) && TryReadPairedClientsFile(bakPath, out list)) {
                        WriteAtomicLocked(path, SerializePairedClients(list));
                        _pairedClientsCache = ClonePairedClients(list);
                        _pairedClientsCachePath = path;
                        return list;
                    }
                }

                var empty = new List<PairedClientInfo>();
                _pairedClientsCache = new List<PairedClientInfo>();
                _pairedClientsCachePath = path;
                return empty;
            }
        }

        public static void SavePairedClients(List<PairedClientInfo> clients) {
            var safeList = clients != null ? ClonePairedClients(clients) : new List<PairedClientInfo>();
            string json = SerializePairedClients(safeList);
            lock (_fileLock) {
                try {
                    string path = GetPairedClientsPath();
                    WriteAtomicLocked(path, json);
                    _pairedClientsCache = safeList;
                    _pairedClientsCachePath = path;
                } catch { }
            }
        }

        private static bool TryReadPairedClientsFile(string filePath, out List<PairedClientInfo> list) {
            list = null;
            try {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return false;
                var serializer = new JavaScriptSerializer();
                var parsed = serializer.Deserialize<List<PairedClientInfo>>(json);
                if (parsed == null) return false;
                for (int i = 0; i < parsed.Count; i++) {
                    if (parsed[i] != null && string.IsNullOrEmpty(parsed[i].ClientId)) {
                        parsed[i].ClientId = Guid.NewGuid().ToString("N").Substring(0, 12);
                    }
                }
                list = parsed;
                return true;
            } catch {
                list = null;
                return false;
            }
        }

        private static string SerializePairedClients(List<PairedClientInfo> clients) {
            var serializer = new JavaScriptSerializer();
            return serializer.Serialize(clients ?? new List<PairedClientInfo>());
        }

        private static List<PairedClientInfo> ClonePairedClients(List<PairedClientInfo> source) {
            var result = new List<PairedClientInfo>(source != null ? source.Count : 0);
            if (source == null) return result;
            for (int i = 0; i < source.Count; i++) {
                if (source[i] != null) {
                    result.Add(source[i].Clone());
                }
            }
            return result;
        }

        private static void PreserveCorruptFile(string path) {
            try {
                if (!File.Exists(path)) return;
                string corruptPath = path + ".corrupt";
                File.Copy(path, corruptPath, true);
            } catch { }
        }

        private static void WriteAtomicLocked(string targetPath, string content) {
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) {
                Directory.CreateDirectory(dir);
            }

            string tmpPath = targetPath + ".tmp." + Guid.NewGuid().ToString("N").Substring(0, 8);
            string bakPath = targetPath + ".bak";
            try {
                byte[] bytes = Encoding.UTF8.GetBytes(content ?? string.Empty);
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(targetPath)) {
                    try {
                        File.Replace(tmpPath, targetPath, bakPath, true);
                    } catch {
                        try { File.Copy(targetPath, bakPath, true); } catch { }
                        File.Copy(tmpPath, targetPath, true);
                        try { File.Delete(tmpPath); } catch { }
                    }
                } else {
                    File.Move(tmpPath, targetPath);
                }
            } finally {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            }
        }
    }
}
