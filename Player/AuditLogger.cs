using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync {
    public static class AuditLogger {
        public const int DefaultRetentionDays = 15;
        private const string CsvHeader = "DataHoraLocal;Evento;Resultado;Operador;UsuarioWindows;Hostname;IP;VersaoRemote;MetodoAuth;ArquivoOuAlvo;TamanhoBytes;Detalhes";
        private static readonly object _lock = new object();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly UTF8Encoding Utf8WithBom = new UTF8Encoding(true);
        private static DateTime _lastCleanupDate = DateTime.MinValue;

        public static string GetLogsDirectory() {
            return Path.Combine(SyncConfig.GetConfigDirectory(), "logs");
        }

        public static string GetDailyCsvPath(DateTime localDate) {
            return Path.Combine(GetLogsDirectory(), "vks-audit-" + localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv");
        }

        public static string GetDailyJsonlPath(DateTime localDate) {
            return Path.Combine(GetLogsDirectory(), "vks-audit-" + localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jsonl");
        }

        public static string GetLogPath() {
            return GetDailyJsonlPath(DateTime.Now);
        }

        public static void Log(string eventType, string actor, string ip, string detail) {
            Log(new AuditLogEntry {
                EventType = eventType,
                Result = "OK",
                Actor = actor,
                Ip = ip,
                Detail = detail
            });
        }

        public static void Log(AuditLogEntry entry) {
            if (entry == null) return;
            try {
                DateTime nowLocal = DateTime.Now;
                DateTime nowUtc = nowLocal.ToUniversalTime();

                var normalized = new AuditLogEntry {
                    TimestampLocal = string.IsNullOrEmpty(entry.TimestampLocal)
                        ? nowLocal.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                        : entry.TimestampLocal,
                    TimestampUtc = string.IsNullOrEmpty(entry.TimestampUtc)
                        ? nowUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                        : entry.TimestampUtc,
                    EventType = CleanField(entry.EventType, "INFO"),
                    Result = CleanField(entry.Result, "OK"),
                    Actor = CleanField(entry.Actor, "-"),
                    WindowsUser = CleanField(entry.WindowsUser, "-"),
                    Hostname = CleanField(entry.Hostname, "-"),
                    Ip = CleanField(entry.Ip, "-"),
                    ClientVersion = CleanField(entry.ClientVersion, "-"),
                    AuthMethod = CleanField(entry.AuthMethod, "-"),
                    Target = CleanField(entry.Target, "-"),
                    SizeBytes = entry.SizeBytes > 0 ? entry.SizeBytes : 0,
                    Detail = entry.Detail ?? string.Empty
                };

                var js = new JavaScriptSerializer();
                string jsonLine = js.Serialize(normalized) + Environment.NewLine;
                string csvLine = BuildCsvLine(normalized) + Environment.NewLine;

                lock (_lock) {
                    string dir = GetLogsDirectory();
                    if (!Directory.Exists(dir)) {
                        Directory.CreateDirectory(dir);
                    }

                    if (_lastCleanupDate != nowLocal.Date) {
                        CleanupOldLogsLocked(nowLocal.Date, DefaultRetentionDays);
                        _lastCleanupDate = nowLocal.Date;
                    }

                    string jsonlPath = GetDailyJsonlPath(nowLocal);
                    File.AppendAllText(jsonlPath, jsonLine, Utf8NoBom);

                    string csvPath = GetDailyCsvPath(nowLocal);
                    bool needHeader = !File.Exists(csvPath) || new FileInfo(csvPath).Length == 0;
                    if (needHeader) {
                        File.WriteAllText(csvPath, CsvHeader + Environment.NewLine + csvLine, Utf8WithBom);
                    } else {
                        File.AppendAllText(csvPath, csvLine, Utf8NoBom);
                    }
                }
            } catch { }
        }

        public static List<AuditLogEntry> ReadRecent(int limit = 100) {
            var result = new List<AuditLogEntry>();
            if (limit <= 0) limit = 50;
            if (limit > 500) limit = 500;

            lock (_lock) {
                var js = new JavaScriptSerializer();
                string dir = GetLogsDirectory();
                if (Directory.Exists(dir)) {
                    try {
                        string[] files = Directory.GetFiles(dir, "vks-audit-*.jsonl");
                        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                        for (int f = files.Length - 1; f >= 0 && result.Count < limit; f--) {
                            AppendLinesFromFileReversed(files[f], js, result, limit);
                        }
                    } catch { }
                }

                if (result.Count < limit) {
                    string legacyPath = Path.Combine(SyncConfig.GetConfigDirectory(), "audit.log");
                    if (File.Exists(legacyPath)) {
                        AppendLinesFromFileReversed(legacyPath, js, result, limit);
                    }
                }
            }
            return result;
        }

        public static int CleanupOldLogs(int retentionDays = DefaultRetentionDays, DateTime? referenceLocalDate = null) {
            lock (_lock) {
                DateTime refDate = (referenceLocalDate ?? DateTime.Now).Date;
                return CleanupOldLogsLocked(refDate, retentionDays);
            }
        }

        public static string ExportRecentToCsv(string destPath, int limit = 500) {
            if (string.IsNullOrEmpty(destPath)) return null;
            var entries = ReadRecent(limit);
            var sb = new StringBuilder();
            sb.AppendLine(CsvHeader);
            for (int i = 0; i < entries.Count; i++) {
                sb.AppendLine(BuildCsvLine(entries[i]));
            }
            File.WriteAllText(destPath, sb.ToString(), Utf8WithBom);
            return destPath;
        }

        private static void AppendLinesFromFileReversed(string path, JavaScriptSerializer js, List<AuditLogEntry> result, int limit) {
            try {
                var lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = lines.Length - 1; i >= 0 && result.Count < limit; i--) {
                    string line = lines[i];
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try {
                        var entry = js.Deserialize<AuditLogEntry>(line);
                        if (entry != null) {
                            result.Add(entry);
                        }
                    } catch { }
                }
            } catch { }
        }

        private static int CleanupOldLogsLocked(DateTime referenceLocalDate, int retentionDays) {
            int removed = 0;
            try {
                if (retentionDays < 1) retentionDays = 1;
                string dir = GetLogsDirectory();
                if (!Directory.Exists(dir)) return 0;

                DateTime cutoffDate = referenceLocalDate.Date.AddDays(-retentionDays);
                string[] files = Directory.GetFiles(dir, "vks-audit-*.*");
                for (int i = 0; i < files.Length; i++) {
                    string file = files[i];
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (string.IsNullOrEmpty(name) || !name.StartsWith("vks-audit-", StringComparison.OrdinalIgnoreCase)) continue;
                    string datePart = name.Substring("vks-audit-".Length);
                    DateTime fileDate;
                    if (DateTime.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out fileDate)) {
                        if (fileDate.Date < cutoffDate) {
                            try {
                                File.Delete(file);
                                removed++;
                            } catch { }
                        }
                    }
                }
            } catch { }
            return removed;
        }

        private static string CleanField(string value, string fallback) {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            return value.Trim();
        }

        private static string BuildCsvLine(AuditLogEntry e) {
            string localTs = !string.IsNullOrEmpty(e.TimestampLocal) ? e.TimestampLocal : (e.TimestampUtc ?? "-");
            string sizeStr = e.SizeBytes > 0 ? e.SizeBytes.ToString(CultureInfo.InvariantCulture) : "-";
            return string.Join(";", new string[] {
                CsvEscape(localTs),
                CsvEscape(e.EventType),
                CsvEscape(e.Result),
                CsvEscape(e.Actor),
                CsvEscape(e.WindowsUser),
                CsvEscape(e.Hostname),
                CsvEscape(e.Ip),
                CsvEscape(e.ClientVersion),
                CsvEscape(e.AuthMethod),
                CsvEscape(e.Target),
                CsvEscape(sizeStr),
                CsvEscape(e.Detail)
            });
        }

        private static string CsvEscape(string raw) {
            string s = (raw ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t')) {
                s = "'" + s;
            }
            bool mustQuote = s.IndexOf(';') >= 0 || s.IndexOf('"') >= 0 || s.IndexOf(',') >= 0;
            if (!mustQuote) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
