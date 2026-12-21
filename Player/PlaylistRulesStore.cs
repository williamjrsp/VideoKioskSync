using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public class FolderPlaylistRules {
        public List<string> Order { get; set; }
        public List<string> Disabled { get; set; }
        public Dictionary<string, MediaScheduleRule> Schedules { get; set; }

        public FolderPlaylistRules() {
            Order = new List<string>();
            Disabled = new List<string>();
            Schedules = new Dictionary<string, MediaScheduleRule>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static class PlaylistRulesStore {
        private static readonly object _lock = new object();
        private static string _rulesFilePathOverride;
        private static Dictionary<string, FolderPlaylistRules> _cache;
        private static string _cachePath;

        public static string RulesFilePathOverride {
            get {
                lock (_lock) {
                    return _rulesFilePathOverride;
                }
            }
            set {
                lock (_lock) {
                    _rulesFilePathOverride = value;
                    _cache = null;
                    _cachePath = null;
                }
            }
        }

        public static void ClearCache() {
            lock (_lock) {
                _cache = null;
                _cachePath = null;
            }
        }

        public static string GetRulesFilePath() {
            lock (_lock) {
                if (!string.IsNullOrEmpty(_rulesFilePathOverride)) {
                    return _rulesFilePathOverride;
                }
            }
            return Path.Combine(SyncConfig.GetConfigDirectory(), "playlist_rules.json");
        }

        public static string NormalizeFolderKey(string folderPath) {
            if (string.IsNullOrWhiteSpace(folderPath)) return string.Empty;
            string trimmed = folderPath.Trim();
            try {
                trimmed = Path.GetFullPath(trimmed);
            } catch { }
            trimmed = trimmed.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return trimmed.ToLowerInvariant();
        }

        private static string NormalizeFileName(string fileName) {
            if (string.IsNullOrWhiteSpace(fileName)) return string.Empty;
            string trimmed = fileName.Trim();
            try {
                string nameOnly = Path.GetFileName(trimmed);
                if (!string.IsNullOrEmpty(nameOnly)) return nameOnly;
            } catch { }
            return trimmed;
        }

        public static void SetOrder(string folderPath, List<string> orderedFileNames) {
            string key = NormalizeFolderKey(folderPath);
            if (string.IsNullOrEmpty(key)) return;

            var cleaned = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (orderedFileNames != null) {
                for (int i = 0; i < orderedFileNames.Count; i++) {
                    string name = NormalizeFileName(orderedFileNames[i]);
                    if (!string.IsNullOrEmpty(name) && seen.Add(name)) {
                        cleaned.Add(name);
                    }
                }
            }

            lock (_lock) {
                var store = LoadLocked();
                var rules = GetOrCreateFolderRulesLocked(store, key);
                rules.Order = cleaned;
                SaveLocked(store);
            }
        }

        public static List<string> GetOrder(string folderPath) {
            string key = NormalizeFolderKey(folderPath);
            if (string.IsNullOrEmpty(key)) return new List<string>();

            lock (_lock) {
                var store = LoadLocked();
                FolderPlaylistRules rules;
                if (store.TryGetValue(key, out rules) && rules != null && rules.Order != null) {
                    return new List<string>(rules.Order);
                }
                return new List<string>();
            }
        }

        public static void SetDisabled(string folderPath, string fileName, bool disabled) {
            string key = NormalizeFolderKey(folderPath);
            string name = NormalizeFileName(fileName);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(name)) return;

            lock (_lock) {
                var store = LoadLocked();
                var rules = GetOrCreateFolderRulesLocked(store, key);
                if (rules.Disabled == null) rules.Disabled = new List<string>();

                for (int i = rules.Disabled.Count - 1; i >= 0; i--) {
                    if (string.Equals(rules.Disabled[i], name, StringComparison.OrdinalIgnoreCase)) {
                        rules.Disabled.RemoveAt(i);
                    }
                }
                if (disabled) {
                    rules.Disabled.Add(name);
                }
                SaveLocked(store);
            }
        }

        public static bool IsDisabled(string folderPath, string fileName) {
            string key = NormalizeFolderKey(folderPath);
            string name = NormalizeFileName(fileName);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(name)) return false;

            lock (_lock) {
                var store = LoadLocked();
                FolderPlaylistRules rules;
                if (store.TryGetValue(key, out rules) && rules != null && rules.Disabled != null) {
                    for (int i = 0; i < rules.Disabled.Count; i++) {
                        if (string.Equals(rules.Disabled[i], name, StringComparison.OrdinalIgnoreCase)) {
                            return true;
                        }
                    }
                }
                return false;
            }
        }

        public static void SetSchedule(string folderPath, string fileName, MediaScheduleRule rule) {
            string key = NormalizeFolderKey(folderPath);
            string name = NormalizeFileName(fileName);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(name)) return;

            lock (_lock) {
                var store = LoadLocked();
                var rules = GetOrCreateFolderRulesLocked(store, key);
                if (rules.Schedules == null) {
                    rules.Schedules = new Dictionary<string, MediaScheduleRule>(StringComparer.OrdinalIgnoreCase);
                }

                if (rule == null) {
                    rules.Schedules.Remove(name);
                } else {
                    rules.Schedules[name] = CloneRule(rule);
                }
                SaveLocked(store);
            }
        }

        public static MediaScheduleRule GetSchedule(string folderPath, string fileName) {
            string key = NormalizeFolderKey(folderPath);
            string name = NormalizeFileName(fileName);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(name)) return null;

            lock (_lock) {
                var store = LoadLocked();
                FolderPlaylistRules rules;
                if (store.TryGetValue(key, out rules) && rules != null && rules.Schedules != null) {
                    MediaScheduleRule found;
                    if (rules.Schedules.TryGetValue(name, out found) && found != null) {
                        return CloneRule(found);
                    }
                }
                return null;
            }
        }

        public static bool IsScheduleActiveAt(MediaScheduleRule rule, DateTime localNow) {
            if (rule == null || !rule.Enabled) return true;

            if (!string.IsNullOrWhiteSpace(rule.StartDate)) {
                DateTime startDate;
                if (DateTime.TryParseExact(rule.StartDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out startDate)) {
                    if (localNow.Date < startDate.Date) return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(rule.EndDate)) {
                DateTime endDate;
                if (DateTime.TryParseExact(rule.EndDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out endDate)) {
                    if (localNow.Date > endDate.Date) return false;
                }
            }

            if (rule.DaysOfWeek != null && rule.DaysOfWeek.Count > 0) {
                int currentDow = (int)localNow.DayOfWeek;
                if (!rule.DaysOfWeek.Contains(currentDow)) return false;
            }

            TimeSpan startTs;
            TimeSpan endTs;
            bool hasStart = TryParseHourMinute(rule.StartTime, out startTs);
            bool hasEnd = TryParseHourMinute(rule.EndTime, out endTs);

            if (hasStart || hasEnd) {
                TimeSpan nowTime = localNow.TimeOfDay;
                if (hasStart && hasEnd) {
                    if (startTs <= endTs) {
                        if (nowTime < startTs || nowTime > endTs) return false;
                    } else {
                        // Midnight-wrap range (e.g. 22:00 - 06:00)
                        if (nowTime < startTs && nowTime > endTs) return false;
                    }
                } else if (hasStart) {
                    if (nowTime < startTs) return false;
                } else {
                    if (nowTime > endTs) return false;
                }
            }

            return true;
        }

        public static bool IsMediaActiveAt(string folderPath, string fileName, DateTime localNow) {
            if (IsDisabled(folderPath, fileName)) return false;
            MediaScheduleRule rule = GetSchedule(folderPath, fileName);
            return IsScheduleActiveAt(rule, localNow);
        }

        public static List<string> ApplyOrder(string folderPath, List<string> fullPaths) {
            var result = new List<string>();
            if (fullPaths == null || fullPaths.Count == 0) return result;

            List<string> customOrder = GetOrder(folderPath);
            if (customOrder == null || customOrder.Count == 0) {
                result.AddRange(fullPaths);
                result.Sort(CompareByFileName);
                return result;
            }

            var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var remaining = new List<string>();
            for (int i = 0; i < fullPaths.Count; i++) {
                string p = fullPaths[i];
                if (string.IsNullOrEmpty(p)) continue;
                string name = NormalizeFileName(p);
                if (!string.IsNullOrEmpty(name) && !byName.ContainsKey(name)) {
                    byName[name] = p;
                } else {
                    remaining.Add(p);
                }
            }

            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < customOrder.Count; i++) {
                string orderedName = customOrder[i];
                string matchedPath;
                if (byName.TryGetValue(orderedName, out matchedPath) && added.Add(orderedName)) {
                    result.Add(matchedPath);
                }
            }

            foreach (var kv in byName) {
                if (!added.Contains(kv.Key)) {
                    remaining.Add(kv.Value);
                }
            }

            remaining.Sort(CompareByFileName);
            result.AddRange(remaining);
            return result;
        }

        private static int CompareByFileName(string a, string b) {
            string na = NormalizeFileName(a);
            string nb = NormalizeFileName(b);
            int cmp = StringComparer.OrdinalIgnoreCase.Compare(na, nb);
            if (cmp != 0) return cmp;
            return StringComparer.OrdinalIgnoreCase.Compare(a ?? string.Empty, b ?? string.Empty);
        }

        private static bool TryParseHourMinute(string raw, out TimeSpan result) {
            result = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            string[] parts = s.Split(':');
            if (parts.Length < 2 || parts.Length > 3) return false;
            int h, m;
            int sec = 0;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out h)) return false;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out m)) return false;
            if (parts.Length == 3 && !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out sec)) return false;
            if (h < 0 || h > 23 || m < 0 || m > 59 || sec < 0 || sec > 59) return false;
            result = new TimeSpan(h, m, sec);
            return true;
        }

        private static MediaScheduleRule CloneRule(MediaScheduleRule source) {
            if (source == null) return null;
            var clone = new MediaScheduleRule {
                Enabled = source.Enabled,
                StartDate = source.StartDate != null ? source.StartDate.Trim() : string.Empty,
                EndDate = source.EndDate != null ? source.EndDate.Trim() : string.Empty,
                StartTime = source.StartTime != null ? source.StartTime.Trim() : string.Empty,
                EndTime = source.EndTime != null ? source.EndTime.Trim() : string.Empty,
                DaysOfWeek = new List<int>()
            };
            if (source.DaysOfWeek != null) {
                for (int i = 0; i < source.DaysOfWeek.Count; i++) {
                    int d = source.DaysOfWeek[i];
                    if (d >= 0 && d <= 6 && !clone.DaysOfWeek.Contains(d)) {
                        clone.DaysOfWeek.Add(d);
                    }
                }
                clone.DaysOfWeek.Sort();
            }
            return clone;
        }

        private static FolderPlaylistRules GetOrCreateFolderRulesLocked(Dictionary<string, FolderPlaylistRules> store, string key) {
            FolderPlaylistRules rules;
            if (!store.TryGetValue(key, out rules) || rules == null) {
                rules = new FolderPlaylistRules();
                store[key] = rules;
            }
            return rules;
        }

        private static Dictionary<string, FolderPlaylistRules> LoadLocked() {
            string path = !string.IsNullOrEmpty(_rulesFilePathOverride)
                ? _rulesFilePathOverride
                : Path.Combine(SyncConfig.GetConfigDirectory(), "playlist_rules.json");

            if (_cache != null && string.Equals(_cachePath, path, StringComparison.OrdinalIgnoreCase)) {
                return _cache;
            }

            var normalized = new Dictionary<string, FolderPlaylistRules>(StringComparer.OrdinalIgnoreCase);
            try {
                if (File.Exists(path)) {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(json)) {
                        var js = new JavaScriptSerializer();
                        var raw = js.Deserialize<Dictionary<string, FolderPlaylistRules>>(json);
                        if (raw != null) {
                            foreach (var kv in raw) {
                                string normKey = NormalizeFolderKey(kv.Key);
                                if (string.IsNullOrEmpty(normKey) || kv.Value == null) continue;
                                var fr = new FolderPlaylistRules {
                                    Order = kv.Value.Order != null ? new List<string>(kv.Value.Order) : new List<string>(),
                                    Disabled = kv.Value.Disabled != null ? new List<string>(kv.Value.Disabled) : new List<string>(),
                                    Schedules = new Dictionary<string, MediaScheduleRule>(StringComparer.OrdinalIgnoreCase)
                                };
                                if (kv.Value.Schedules != null) {
                                    foreach (var skv in kv.Value.Schedules) {
                                        string fname = NormalizeFileName(skv.Key);
                                        if (!string.IsNullOrEmpty(fname) && skv.Value != null) {
                                            fr.Schedules[fname] = CloneRule(skv.Value);
                                        }
                                    }
                                }
                                normalized[normKey] = fr;
                            }
                        }
                    }
                }
            } catch { }

            _cache = normalized;
            _cachePath = path;
            return _cache;
        }

        private static void SaveLocked(Dictionary<string, FolderPlaylistRules> store) {
            string path = !string.IsNullOrEmpty(_rulesFilePathOverride)
                ? _rulesFilePathOverride
                : Path.Combine(SyncConfig.GetConfigDirectory(), "playlist_rules.json");

            _cache = store;
            _cachePath = path;

            try {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                var js = new JavaScriptSerializer();
                string json = js.Serialize(store ?? new Dictionary<string, FolderPlaylistRules>());
                string tmpPath = path + ".tmp." + Guid.NewGuid().ToString("N").Substring(0, 8);
                try {
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                    if (File.Exists(path)) {
                        try {
                            File.Replace(tmpPath, path, null, true);
                        } catch {
                            File.Copy(tmpPath, path, true);
                            try { File.Delete(tmpPath); } catch { }
                        }
                    } else {
                        File.Move(tmpPath, path);
                    }
                } finally {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                }
            } catch { }
        }
    }
}
