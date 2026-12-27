using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public static class ScheduledAlertStore {
        public const int MaxScheduleDays = 14;

        private static readonly object _lock = new object();
        private static string _storeFilePathOverride;
        private static List<EmergencyAlertRequest> _cache;
        private static string _cachePath;

        public static string StoreFilePathOverride {
            get {
                lock (_lock) {
                    return _storeFilePathOverride;
                }
            }
            set {
                lock (_lock) {
                    _storeFilePathOverride = value;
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

        public static string GetStoreFilePath() {
            lock (_lock) {
                if (!string.IsNullOrEmpty(_storeFilePathOverride)) {
                    return _storeFilePathOverride;
                }
            }
            return Path.Combine(SyncConfig.GetConfigDirectory(), "scheduled_alerts.json");
        }

        public static bool AddOrUpdate(EmergencyAlertRequest alert, out string error) {
            error = null;
            if (alert == null) {
                error = "Dados do aviso não informados.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(alert.Title) && string.IsNullOrWhiteSpace(alert.Message)) {
                error = "Informe o título ou a mensagem do aviso.";
                return false;
            }

            DateTime scheduledUtc;
            if (!TryParseUtc(alert.ScheduledStartUtc, out scheduledUtc)) {
                error = "Data e hora de agendamento inválidas. Informe uma data UTC válida (ISO-8601).";
                return false;
            }

            DateTime maxAllowedUtc = DateTime.UtcNow.AddDays(MaxScheduleDays);
            if (scheduledUtc > maxAllowedUtc) {
                error = string.Format("O agendamento de avisos permite no máximo {0} dias de antecedência.", MaxScheduleDays);
                return false;
            }

            if (string.IsNullOrWhiteSpace(alert.AlertId)) {
                alert.AlertId = Guid.NewGuid().ToString("N").Substring(0, 12);
            } else {
                alert.AlertId = alert.AlertId.Trim();
            }

            string normalizedMode = string.IsNullOrWhiteSpace(alert.Mode) ? "ticker" : alert.Mode.Trim().ToLowerInvariant();
            if (normalizedMode != "fullscreen" && normalizedMode != "ticker") {
                normalizedMode = "ticker";
            }

            string normalizedSeverity = string.IsNullOrWhiteSpace(alert.Severity) ? "info" : alert.Severity.Trim().ToLowerInvariant();
            if (normalizedSeverity != "info" && normalizedSeverity != "warning" && normalizedSeverity != "critical") {
                normalizedSeverity = "info";
            }

            string normalizedQr = alert.QrUrl != null ? alert.QrUrl.Trim() : string.Empty;
            int normalizedPriority = alert.Priority > 0
                ? alert.Priority
                : (string.Equals(normalizedSeverity, "critical", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            var normalizedTags = NormalizeTags(alert.Tags);

            var item = new EmergencyAlertRequest {
                AlertId = alert.AlertId,
                Title = alert.Title != null ? alert.Title.Trim() : string.Empty,
                Message = alert.Message != null ? alert.Message.Trim() : string.Empty,
                Mode = normalizedMode,
                Severity = normalizedSeverity,
                DurationSeconds = Math.Max(0, alert.DurationSeconds),
                ScheduledStartUtc = scheduledUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                Tags = normalizedTags,
                QrUrl = normalizedQr,
                Priority = normalizedPriority,
                Enabled = alert.Enabled
            };

            alert.Mode = item.Mode;
            alert.Severity = item.Severity;
            alert.DurationSeconds = item.DurationSeconds;
            alert.ScheduledStartUtc = item.ScheduledStartUtc;
            alert.Tags = NormalizeTags(item.Tags);
            alert.QrUrl = item.QrUrl;
            alert.Priority = item.Priority;

            lock (_lock) {
                var list = LoadLocked();
                bool updated = false;
                for (int i = 0; i < list.Count; i++) {
                    if (string.Equals(list[i].AlertId, item.AlertId, StringComparison.OrdinalIgnoreCase)) {
                        list[i] = item;
                        updated = true;
                        break;
                    }
                }
                if (!updated) {
                    list.Add(item);
                }
                SortByScheduledUtc(list);
                SaveLocked(list);
            }

            return true;
        }

        public static bool Remove(string alertId) {
            if (string.IsNullOrWhiteSpace(alertId)) return false;
            string id = alertId.Trim();

            lock (_lock) {
                var list = LoadLocked();
                bool removed = false;
                for (int i = list.Count - 1; i >= 0; i--) {
                    if (string.Equals(list[i].AlertId, id, StringComparison.OrdinalIgnoreCase)) {
                        list.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed) {
                    SaveLocked(list);
                }
                return removed;
            }
        }

        public static List<EmergencyAlertRequest> ListAll() {
            lock (_lock) {
                var list = LoadLocked();
                SortByScheduledUtc(list);
                var result = new List<EmergencyAlertRequest>(list.Count);
                for (int i = 0; i < list.Count; i++) {
                    result.Add(CloneAlert(list[i]));
                }
                return result;
            }
        }

        public static List<EmergencyAlertRequest> PopDueAlerts(DateTime utcNow) {
            DateTime effectiveNow = utcNow.Kind == DateTimeKind.Utc ? utcNow : utcNow.ToUniversalTime();
            var due = new List<EmergencyAlertRequest>();

            lock (_lock) {
                var list = LoadLocked();
                if (list.Count == 0) return due;

                var remaining = new List<EmergencyAlertRequest>(list.Count);
                for (int i = 0; i < list.Count; i++) {
                    var item = list[i];
                    DateTime schedUtc;
                    if (item.Enabled && TryParseUtc(item.ScheduledStartUtc, out schedUtc) && schedUtc <= effectiveNow) {
                        due.Add(CloneAlert(item));
                    } else {
                        remaining.Add(item);
                    }
                }

                if (due.Count > 0) {
                    SortByScheduledUtc(due);
                    SortByScheduledUtc(remaining);
                    SaveLocked(remaining);
                }
            }

            return due;
        }

        public static bool TryParseUtc(string raw, out DateTime utc) {
            utc = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return DateTime.TryParse(
                raw.Trim(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out utc);
        }

        private static void SortByScheduledUtc(List<EmergencyAlertRequest> list) {
            if (list == null || list.Count <= 1) return;
            list.Sort((a, b) => {
                DateTime da, db;
                bool okA = TryParseUtc(a != null ? a.ScheduledStartUtc : null, out da);
                bool okB = TryParseUtc(b != null ? b.ScheduledStartUtc : null, out db);
                if (!okA && !okB) return 0;
                if (!okA) return 1;
                if (!okB) return -1;
                return da.CompareTo(db);
            });
        }

        public static List<string> NormalizeTags(List<string> rawTags) {
            var result = new List<string>();
            if (rawTags == null) return result;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawTags.Count; i++) {
                string t = rawTags[i] != null ? rawTags[i].Trim() : string.Empty;
                if (t.Length == 0) continue;
                if (seen.Add(t)) {
                    result.Add(t);
                }
            }
            return result;
        }

        private static EmergencyAlertRequest CloneAlert(EmergencyAlertRequest src) {
            if (src == null) return null;
            return new EmergencyAlertRequest {
                AlertId = src.AlertId,
                Title = src.Title,
                Message = src.Message,
                Mode = src.Mode,
                Severity = src.Severity,
                DurationSeconds = src.DurationSeconds,
                ScheduledStartUtc = src.ScheduledStartUtc,
                Tags = NormalizeTags(src.Tags),
                QrUrl = src.QrUrl ?? string.Empty,
                Priority = src.Priority,
                Enabled = src.Enabled
            };
        }

        private static List<EmergencyAlertRequest> LoadLocked() {
            string path = !string.IsNullOrEmpty(_storeFilePathOverride)
                ? _storeFilePathOverride
                : Path.Combine(SyncConfig.GetConfigDirectory(), "scheduled_alerts.json");

            if (_cache != null && string.Equals(_cachePath, path, StringComparison.OrdinalIgnoreCase)) {
                return _cache;
            }

            var loaded = new List<EmergencyAlertRequest>();
            try {
                if (File.Exists(path)) {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(json)) {
                        var js = new JavaScriptSerializer();
                        var parsed = js.Deserialize<List<EmergencyAlertRequest>>(json);
                        if (parsed != null) {
                            for (int i = 0; i < parsed.Count; i++) {
                                if (parsed[i] != null) {
                                    if (string.IsNullOrWhiteSpace(parsed[i].AlertId)) {
                                        parsed[i].AlertId = Guid.NewGuid().ToString("N").Substring(0, 12);
                                    }
                                    loaded.Add(CloneAlert(parsed[i]));
                                }
                            }
                        }
                    }
                }
            } catch { }

            SortByScheduledUtc(loaded);
            _cache = loaded;
            _cachePath = path;
            return _cache;
        }

        private static void SaveLocked(List<EmergencyAlertRequest> list) {
            string path = !string.IsNullOrEmpty(_storeFilePathOverride)
                ? _storeFilePathOverride
                : Path.Combine(SyncConfig.GetConfigDirectory(), "scheduled_alerts.json");

            _cache = list ?? new List<EmergencyAlertRequest>();
            _cachePath = path;

            try {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                var js = new JavaScriptSerializer();
                string json = js.Serialize(_cache);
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
