using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace VideoKioskSync
{
    public class SavedAlertTemplate
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }
        public string Mode { get; set; }
        public string Severity { get; set; }
        public int DurationSeconds { get; set; }
        public string QrUrl { get; set; }
        public List<string> Tags { get; set; }

        public SavedAlertTemplate()
        {
            Mode = "ticker";
            Severity = "info";
            DurationSeconds = 180;
            Tags = new List<string>();
        }
    }

    public class DefaultAlertSettings
    {
        public string DefaultMode { get; set; }
        public string DefaultSeverity { get; set; }
        public int DefaultDurationSeconds { get; set; }
        public string DefaultTitlePrefix { get; set; }
        public string DefaultSignature { get; set; }

        public DefaultAlertSettings()
        {
            DefaultMode = "ticker";
            DefaultSeverity = "info";
            DefaultDurationSeconds = 180;
            DefaultTitlePrefix = string.Empty;
            DefaultSignature = string.Empty;
        }
    }

    public class SentAlertHistoryEntry
    {
        public string Id { get; set; }
        public string SentAtUtc { get; set; }
        public string TargetSummary { get; set; }
        public EmergencyAlertRequest Request { get; set; }
    }

    public class AlertLibraryData
    {
        public List<SavedAlertTemplate> Templates { get; set; }
        public List<string> Tags { get; set; }
        public DefaultAlertSettings Defaults { get; set; }
        public List<SentAlertHistoryEntry> History { get; set; }
        public bool DefaultsSeeded { get; set; }

        public AlertLibraryData()
        {
            Templates = new List<SavedAlertTemplate>();
            Tags = new List<string>();
            Defaults = new DefaultAlertSettings();
            History = new List<SentAlertHistoryEntry>();
        }
    }

    public static class AlertLibraryStore
    {
        public const int MaxHistoryEntries = 20;
        private static readonly object _lock = new object();
        private static readonly Regex PlaceholderRegex = new Regex(@"\{([^{}\r\n]{1,40})\}", RegexOptions.Compiled);

        private static string _storeFilePathOverride;
        private static AlertLibraryData _cache;
        private static string _cachePath;

        public static Func<string> ConfigDirectoryProvider { get; set; }

        private static string GetDefaultConfigDirectory()
        {
            Func<string> provider = ConfigDirectoryProvider;
            if (provider != null)
            {
                string provided = provider();
                if (!string.IsNullOrEmpty(provided)) return provided;
            }
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoKioskSync");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        public static string StoreFilePathOverride
        {
            get
            {
                lock (_lock)
                {
                    return _storeFilePathOverride;
                }
            }
            set
            {
                lock (_lock)
                {
                    _storeFilePathOverride = value;
                    _cache = null;
                    _cachePath = null;
                }
            }
        }

        public static void ClearCache()
        {
            lock (_lock)
            {
                _cache = null;
                _cachePath = null;
            }
        }

        public static string GetStoreFilePath()
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(_storeFilePathOverride))
                {
                    return _storeFilePathOverride;
                }
            }
            return Path.Combine(GetDefaultConfigDirectory(), "alert_library.json");
        }

        public static DefaultAlertSettings GetDefaults()
        {
            lock (_lock)
            {
                var data = LoadLocked();
                return CloneDefaults(data.Defaults);
            }
        }

        public static void SaveDefaults(DefaultAlertSettings settings)
        {
            lock (_lock)
            {
                var data = LoadLocked();
                data.Defaults = NormalizeDefaults(settings);
                SaveLocked(data);
            }
        }

        public static List<string> ListTags()
        {
            lock (_lock)
            {
                var data = LoadLocked();
                return new List<string>(data.Tags);
            }
        }

        public static bool AddTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return false;
            string clean = tag.Trim();
            lock (_lock)
            {
                var data = LoadLocked();
                for (int i = 0; i < data.Tags.Count; i++)
                {
                    if (string.Equals(data.Tags[i], clean, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                data.Tags.Add(clean);
                data.Tags.Sort(StringComparer.CurrentCultureIgnoreCase);
                SaveLocked(data);
                return true;
            }
        }

        public static bool RenameTag(string oldTag, string newTag)
        {
            if (string.IsNullOrWhiteSpace(oldTag) || string.IsNullOrWhiteSpace(newTag)) return false;
            string oldClean = oldTag.Trim();
            string newClean = newTag.Trim();
            if (string.Equals(oldClean, newClean, StringComparison.Ordinal)) return false;

            lock (_lock)
            {
                var data = LoadLocked();
                bool found = false;
                bool targetExists = false;
                for (int i = 0; i < data.Tags.Count; i++)
                {
                    if (string.Equals(data.Tags[i], newClean, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(data.Tags[i], oldClean, StringComparison.OrdinalIgnoreCase))
                    {
                        targetExists = true;
                    }
                }
                if (targetExists) return false;

                for (int i = 0; i < data.Tags.Count; i++)
                {
                    if (string.Equals(data.Tags[i], oldClean, StringComparison.OrdinalIgnoreCase))
                    {
                        data.Tags[i] = newClean;
                        found = true;
                    }
                }
                if (!found) return false;

                for (int i = 0; i < data.Templates.Count; i++)
                {
                    var tpl = data.Templates[i];
                    if (tpl.Tags == null) continue;
                    for (int j = 0; j < tpl.Tags.Count; j++)
                    {
                        if (string.Equals(tpl.Tags[j], oldClean, StringComparison.OrdinalIgnoreCase))
                        {
                            tpl.Tags[j] = newClean;
                        }
                    }
                    tpl.Tags = NormalizeTags(tpl.Tags);
                }

                data.Tags.Sort(StringComparer.CurrentCultureIgnoreCase);
                SaveLocked(data);
                return true;
            }
        }

        public static bool RemoveTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return false;
            string clean = tag.Trim();
            lock (_lock)
            {
                var data = LoadLocked();
                bool removed = false;
                for (int i = data.Tags.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(data.Tags[i], clean, StringComparison.OrdinalIgnoreCase))
                    {
                        data.Tags.RemoveAt(i);
                        removed = true;
                    }
                }
                if (!removed) return false;

                for (int i = 0; i < data.Templates.Count; i++)
                {
                    var tpl = data.Templates[i];
                    if (tpl.Tags == null) continue;
                    for (int j = tpl.Tags.Count - 1; j >= 0; j--)
                    {
                        if (string.Equals(tpl.Tags[j], clean, StringComparison.OrdinalIgnoreCase))
                        {
                            tpl.Tags.RemoveAt(j);
                        }
                    }
                }
                SaveLocked(data);
                return true;
            }
        }

        public static List<SavedAlertTemplate> ListTemplates()
        {
            lock (_lock)
            {
                var data = LoadLocked();
                var list = new List<SavedAlertTemplate>(data.Templates.Count);
                for (int i = 0; i < data.Templates.Count; i++)
                {
                    list.Add(CloneTemplate(data.Templates[i]));
                }
                return list;
            }
        }

        public static SavedAlertTemplate UpsertTemplate(SavedAlertTemplate template)
        {
            if (template == null) return null;
            lock (_lock)
            {
                var data = LoadLocked();
                var item = CloneTemplate(template);
                if (string.IsNullOrWhiteSpace(item.Id))
                {
                    item.Id = Guid.NewGuid().ToString("N").Substring(0, 10);
                }
                if (string.IsNullOrWhiteSpace(item.Name))
                {
                    item.Name = !string.IsNullOrWhiteSpace(item.Title) ? item.Title : "Modelo sem nome";
                }
                item.Name = item.Name.Trim();
                item.Title = item.Title != null ? item.Title.Trim() : string.Empty;
                item.Message = item.Message != null ? item.Message.Trim() : string.Empty;
                item.QrUrl = item.QrUrl != null ? item.QrUrl.Trim() : string.Empty;
                item.Mode = NormalizeMode(item.Mode);
                item.Severity = NormalizeSeverity(item.Severity);
                item.DurationSeconds = Math.Max(0, item.DurationSeconds);
                item.Tags = NormalizeTags(item.Tags);

                for (int i = 0; i < item.Tags.Count; i++)
                {
                    EnsureTagLocked(data, item.Tags[i]);
                }

                bool updated = false;
                for (int i = 0; i < data.Templates.Count; i++)
                {
                    if (string.Equals(data.Templates[i].Id, item.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        data.Templates[i] = item;
                        updated = true;
                        break;
                    }
                }
                if (!updated)
                {
                    data.Templates.Add(item);
                }

                SaveLocked(data);
                return CloneTemplate(item);
            }
        }

        public static bool RemoveTemplate(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            string cleanId = id.Trim();
            lock (_lock)
            {
                var data = LoadLocked();
                bool removed = false;
                for (int i = data.Templates.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(data.Templates[i].Id, cleanId, StringComparison.OrdinalIgnoreCase))
                    {
                        data.Templates.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed)
                {
                    SaveLocked(data);
                }
                return removed;
            }
        }

        public static List<SentAlertHistoryEntry> ListHistory()
        {
            lock (_lock)
            {
                var data = LoadLocked();
                var list = new List<SentAlertHistoryEntry>(data.History.Count);
                for (int i = 0; i < data.History.Count; i++)
                {
                    list.Add(CloneHistoryEntry(data.History[i]));
                }
                return list;
            }
        }

        public static void RecordSent(EmergencyAlertRequest req, string targetSummary)
        {
            if (req == null) return;
            lock (_lock)
            {
                var data = LoadLocked();
                var entry = new SentAlertHistoryEntry
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    SentAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    TargetSummary = string.IsNullOrWhiteSpace(targetSummary) ? "Player" : targetSummary.Trim(),
                    Request = CloneRequest(req)
                };

                if (entry.Request.Tags != null)
                {
                    for (int i = 0; i < entry.Request.Tags.Count; i++)
                    {
                        EnsureTagLocked(data, entry.Request.Tags[i]);
                    }
                }

                data.History.Insert(0, entry);
                if (data.History.Count > MaxHistoryEntries)
                {
                    data.History.RemoveRange(MaxHistoryEntries, data.History.Count - MaxHistoryEntries);
                }
                SaveLocked(data);
            }
        }

        public static bool RemoveHistoryEntry(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            lock (_lock)
            {
                var data = LoadLocked();
                bool removed = false;
                for (int i = data.History.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(data.History[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        data.History.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed)
                {
                    SaveLocked(data);
                }
                return removed;
            }
        }

        public static int ClearHistory()
        {
            lock (_lock)
            {
                var data = LoadLocked();
                int count = data.History.Count;
                if (count > 0)
                {
                    data.History.Clear();
                    SaveLocked(data);
                }
                return count;
            }
        }

        public static List<string> ExtractPlaceholders(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var matches = PlaceholderRegex.Matches(text);
            for (int i = 0; i < matches.Count; i++)
            {
                string key = matches[i].Groups[1].Value.Trim();
                if (key.Length == 0) continue;
                if (seen.Add(key))
                {
                    result.Add(key);
                }
            }
            return result;
        }

        public static string ApplyPlaceholders(string text, IDictionary<string, string> values)
        {
            if (string.IsNullOrEmpty(text) || values == null || values.Count == 0)
            {
                return text ?? string.Empty;
            }
            return PlaceholderRegex.Replace(text, m =>
            {
                string key = m.Groups[1].Value.Trim();
                foreach (var kv in values)
                {
                    if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                    {
                        return kv.Value ?? string.Empty;
                    }
                }
                return m.Value;
            });
        }

        private static void EnsureTagLocked(AlertLibraryData data, string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return;
            string clean = tag.Trim();
            for (int i = 0; i < data.Tags.Count; i++)
            {
                if (string.Equals(data.Tags[i], clean, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            data.Tags.Add(clean);
            data.Tags.Sort(StringComparer.CurrentCultureIgnoreCase);
        }

        private static string NormalizeMode(string mode)
        {
            string m = string.IsNullOrWhiteSpace(mode) ? "ticker" : mode.Trim().ToLowerInvariant();
            return (m == "fullscreen") ? "fullscreen" : "ticker";
        }

        private static string NormalizeSeverity(string sev)
        {
            string s = string.IsNullOrWhiteSpace(sev) ? "info" : sev.Trim().ToLowerInvariant();
            if (s == "warning" || s == "critical") return s;
            return "info";
        }

        private static List<string> NormalizeTags(List<string> raw)
        {
            var result = new List<string>();
            if (raw == null) return result;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < raw.Count; i++)
            {
                string t = raw[i] != null ? raw[i].Trim() : string.Empty;
                if (t.Length == 0) continue;
                if (seen.Add(t))
                {
                    result.Add(t);
                }
            }
            return result;
        }

        private static DefaultAlertSettings NormalizeDefaults(DefaultAlertSettings src)
        {
            if (src == null) return new DefaultAlertSettings();
            return new DefaultAlertSettings
            {
                DefaultMode = NormalizeMode(src.DefaultMode),
                DefaultSeverity = NormalizeSeverity(src.DefaultSeverity),
                DefaultDurationSeconds = Math.Max(0, src.DefaultDurationSeconds),
                DefaultTitlePrefix = src.DefaultTitlePrefix != null ? src.DefaultTitlePrefix.Trim() : string.Empty,
                DefaultSignature = src.DefaultSignature != null ? src.DefaultSignature.Trim() : string.Empty
            };
        }

        private static DefaultAlertSettings CloneDefaults(DefaultAlertSettings src)
        {
            return NormalizeDefaults(src);
        }

        private static SavedAlertTemplate CloneTemplate(SavedAlertTemplate src)
        {
            if (src == null) return null;
            return new SavedAlertTemplate
            {
                Id = src.Id,
                Name = src.Name,
                Title = src.Title,
                Message = src.Message,
                Mode = NormalizeMode(src.Mode),
                Severity = NormalizeSeverity(src.Severity),
                DurationSeconds = Math.Max(0, src.DurationSeconds),
                QrUrl = src.QrUrl ?? string.Empty,
                Tags = NormalizeTags(src.Tags)
            };
        }

        private static EmergencyAlertRequest CloneRequest(EmergencyAlertRequest src)
        {
            if (src == null) return null;
            return new EmergencyAlertRequest
            {
                AlertId = src.AlertId,
                Title = src.Title,
                Message = src.Message,
                Mode = NormalizeMode(src.Mode),
                Severity = NormalizeSeverity(src.Severity),
                DurationSeconds = Math.Max(0, src.DurationSeconds),
                ScheduledStartUtc = src.ScheduledStartUtc,
                Tags = NormalizeTags(src.Tags),
                QrUrl = src.QrUrl ?? string.Empty,
                Priority = src.Priority,
                Enabled = src.Enabled
            };
        }

        private static SentAlertHistoryEntry CloneHistoryEntry(SentAlertHistoryEntry src)
        {
            if (src == null) return null;
            return new SentAlertHistoryEntry
            {
                Id = src.Id,
                SentAtUtc = src.SentAtUtc,
                TargetSummary = src.TargetSummary,
                Request = CloneRequest(src.Request)
            };
        }

        private static AlertLibraryData LoadLocked()
        {
            string path = !string.IsNullOrEmpty(_storeFilePathOverride)
                ? _storeFilePathOverride
                : Path.Combine(GetDefaultConfigDirectory(), "alert_library.json");

            if (_cache != null && string.Equals(_cachePath, path, StringComparison.OrdinalIgnoreCase))
            {
                return _cache;
            }

            var loaded = new AlertLibraryData();
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var js = new JavaScriptSerializer();
                        var parsed = js.Deserialize<AlertLibraryData>(json);
                        if (parsed != null)
                        {
                            loaded.Defaults = NormalizeDefaults(parsed.Defaults);
                            loaded.DefaultsSeeded = parsed.DefaultsSeeded;
                            loaded.Tags = NormalizeTags(parsed.Tags);
                            loaded.Tags.Sort(StringComparer.CurrentCultureIgnoreCase);
                            if (parsed.Templates != null)
                            {
                                for (int i = 0; i < parsed.Templates.Count; i++)
                                {
                                    if (parsed.Templates[i] != null)
                                    {
                                        loaded.Templates.Add(CloneTemplate(parsed.Templates[i]));
                                    }
                                }
                            }
                            if (parsed.History != null)
                            {
                                for (int i = 0; i < parsed.History.Count && i < MaxHistoryEntries; i++)
                                {
                                    if (parsed.History[i] != null && parsed.History[i].Request != null)
                                    {
                                        loaded.History.Add(CloneHistoryEntry(parsed.History[i]));
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(path))
                    {
                        string corruptPath = path + ".corrupt." + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                        File.Copy(path, corruptPath, true);
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(_storeFilePathOverride) && !loaded.DefaultsSeeded)
            {
                bool changed = SeedExamplesIfEmpty(loaded);
                loaded.DefaultsSeeded = true;
                if (changed || !File.Exists(path))
                {
                    try { SaveLocked(loaded); } catch { }
                }
            }

            _cache = loaded;
            _cachePath = path;
            return _cache;
        }

        private static bool SeedExamplesIfEmpty(AlertLibraryData data)
        {
            bool changed = false;
            if (data.Tags == null) data.Tags = new List<string>();
            if (data.Templates == null) data.Templates = new List<SavedAlertTemplate>();

            if (data.Tags.Count == 0)
            {
                data.Tags.AddRange(new[]
                {
                    "Comunicado",
                    "Geral",
                    "Manutenção",
                    "Operação",
                    "QR Code",
                    "Recepção",
                    "Segurança",
                    "Urgente"
                });
                data.Tags.Sort(StringComparer.CurrentCultureIgnoreCase);
                changed = true;
            }

            if (data.Templates.Count == 0)
            {
                data.Templates.Add(new SavedAlertTemplate
                {
                    Id = "tpl-ex-info-ticker",
                    Name = "Informativo (Faixa)",
                    Title = "Bem-vindo",
                    Message = "Bem-vindo! Procure a recepção ou consulte a programação na tela para mais informações.",
                    Mode = "ticker",
                    Severity = "info",
                    DurationSeconds = 180,
                    Tags = new List<string> { "Geral", "Recepção" }
                });
                data.Templates.Add(new SavedAlertTemplate
                {
                    Id = "tpl-ex-warn-ticker",
                    Name = "Aviso (Faixa)",
                    Title = "Aviso de Manutenção",
                    Message = "Atenção: manutenção programada hoje entre 22h e 23h. O serviço retornará automaticamente.",
                    Mode = "ticker",
                    Severity = "warning",
                    DurationSeconds = 300,
                    Tags = new List<string> { "Operação", "Manutenção" }
                });
                data.Templates.Add(new SavedAlertTemplate
                {
                    Id = "tpl-ex-crit-full",
                    Name = "Crítico (Tela Cheia)",
                    Title = "Alerta de Emergência",
                    Message = "Atenção imediata: siga as orientações da brigada e dirija-se calmamente à saída mais próxima.",
                    Mode = "fullscreen",
                    Severity = "critical",
                    DurationSeconds = 180,
                    Tags = new List<string> { "Urgente", "Segurança" }
                });
                data.Templates.Add(new SavedAlertTemplate
                {
                    Id = "tpl-ex-qr-full",
                    Name = "Comunicado QR Code",
                    Title = "Comunicado Importante",
                    Message = "Aponte a câmera do celular para o QR Code ao lado e acesse o comunicado completo.",
                    Mode = "fullscreen",
                    Severity = "info",
                    DurationSeconds = 300,
                    QrUrl = "https://example.com",
                    Tags = new List<string> { "Comunicado", "QR Code" }
                });
                changed = true;
            }
            return changed;
        }

        private static void SaveLocked(AlertLibraryData data)
        {
            string path = !string.IsNullOrEmpty(_storeFilePathOverride)
                ? _storeFilePathOverride
                : Path.Combine(GetDefaultConfigDirectory(), "alert_library.json");

            _cache = data ?? new AlertLibraryData();
            _cachePath = path;

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var js = new JavaScriptSerializer();
                string json = js.Serialize(_cache);
                string tmpPath = path + ".tmp." + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Replace(tmpPath, path, null, true);
                        }
                        catch
                        {
                            File.Copy(tmpPath, path, true);
                            try { File.Delete(tmpPath); } catch { }
                        }
                    }
                    else
                    {
                        File.Move(tmpPath, path);
                    }
                }
                finally
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                }
            }
            catch { }
        }
    }
}
