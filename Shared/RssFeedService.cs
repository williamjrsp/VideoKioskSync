using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace VideoKioskSync
{
    public class RssFeedItem
    {
        public string Name { get; set; }
        public string Url { get; set; }
        public bool Enabled { get; set; }

        public RssFeedItem()
        {
            Name = string.Empty;
            Url = string.Empty;
            Enabled = true;
        }
    }

    public class RssHeadline
    {
        public string FeedName { get; set; }
        public string Title { get; set; }
        public DateTime FetchedAtUtc { get; set; }
    }

    public static class RssFeedService
    {
        public static readonly TimeSpan MaxStaleDuration = TimeSpan.FromHours(2);
        private static readonly Regex HtmlTagRegex = new Regex("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex MultiSpaceRegex = new Regex(@"\s+", RegexOptions.Compiled);

        public static List<RssHeadline> FetchAll(List<RssFeedItem> feeds, int maxPerFeed)
        {
            var result = new List<RssHeadline>();
            if (feeds == null || feeds.Count == 0) return result;
            int limit = Math.Max(1, Math.Min(20, maxPerFeed > 0 ? maxPerFeed : 8));
            DateTime now = DateTime.UtcNow;

            for (int i = 0; i < feeds.Count; i++)
            {
                var feed = feeds[i];
                if (feed == null || !feed.Enabled || string.IsNullOrWhiteSpace(feed.Url)) continue;
                string feedName = string.IsNullOrWhiteSpace(feed.Name) ? "NOTÍCIAS" : feed.Name.Trim().ToUpperInvariant();
                try
                {
                    var titles = FetchFeedTitles(feed.Url.Trim(), limit);
                    for (int j = 0; j < titles.Count; j++)
                    {
                        result.Add(new RssHeadline
                        {
                            FeedName = feedName,
                            Title = titles[j],
                            FetchedAtUtc = now
                        });
                    }
                }
                catch
                {
                    // Ignora feed indisponível individualmente para manter os demais funcionando
                }
            }
            return result;
        }

        public static string BuildGoogleNewsSearchUrl(string topic)
        {
            string q = Uri.EscapeDataString((topic ?? string.Empty).Trim());
            return "https://news.google.com/rss/search?q=" + q + "&hl=pt-BR&gl=BR&ceid=BR:pt-419";
        }

        public static string NormalizeFeedUrl(string rawUrl, out bool convertedGoogleNews)
        {
            convertedGoogleNews = false;
            string trimmed = (rawUrl ?? string.Empty).Trim();
            if (trimmed.Length == 0) return string.Empty;

            Uri uri;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out uri)) return trimmed;
            if (!string.Equals(uri.Host, "news.google.com", StringComparison.OrdinalIgnoreCase)) return trimmed;

            string path = uri.AbsolutePath ?? string.Empty;
            if (path.StartsWith("/rss", StringComparison.OrdinalIgnoreCase)) return trimmed;

            string query = uri.Query ?? string.Empty;
            string qNoMark = query.StartsWith("?") ? query.Substring(1) : query;
            bool hasHl = qNoMark.IndexOf("hl=", StringComparison.OrdinalIgnoreCase) >= 0;
            string localeSuffix = hasHl ? string.Empty : "hl=pt-BR&gl=BR&ceid=BR:pt-419";

            string rssPath;
            if (path.StartsWith("/search", StringComparison.OrdinalIgnoreCase))
            {
                rssPath = "/rss/search";
            }
            else if (path.StartsWith("/topics/", StringComparison.OrdinalIgnoreCase))
            {
                rssPath = "/rss" + path;
            }
            else if (path.Length == 0 || path == "/" || path.StartsWith("/home", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/topstories", StringComparison.OrdinalIgnoreCase))
            {
                rssPath = "/rss";
            }
            else
            {
                return trimmed;
            }

            string finalQuery = qNoMark;
            if (localeSuffix.Length > 0)
            {
                finalQuery = finalQuery.Length > 0 ? (finalQuery + "&" + localeSuffix) : localeSuffix;
            }
            convertedGoogleNews = true;
            return "https://news.google.com" + rssPath + (finalQuery.Length > 0 ? ("?" + finalQuery) : string.Empty);
        }

        public static bool ValidateFeedUrl(
            string rawUrl,
            out string normalizedUrl,
            out bool convertedGoogleNews,
            out int headlineCount,
            out string sampleTitle,
            out string error)
        {
            normalizedUrl = string.Empty;
            convertedGoogleNews = false;
            headlineCount = 0;
            sampleTitle = string.Empty;
            error = string.Empty;

            string trimmed = (rawUrl ?? string.Empty).Trim();
            if (trimmed.Length == 0 ||
                (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                 !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                error = "Informe uma URL RSS/Atom válida (http:// ou https://).";
                return false;
            }

            normalizedUrl = NormalizeFeedUrl(trimmed, out convertedGoogleNews);

            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            }
            catch { }

            string xml;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(normalizedUrl);
                req.Method = "GET";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 10000;
                req.AllowAutoRedirect = true;
                req.UserAgent = "Mozilla/5.0 VKS-Player/1.1.8";
                req.Accept = "application/rss+xml, application/atom+xml, application/xml, text/xml, */*";

                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300)
                    {
                        error = string.Format("Servidor respondeu HTTP {0}.", (int)resp.StatusCode);
                        return false;
                    }
                    using (var stream = resp.GetResponseStream())
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        xml = reader.ReadToEnd();
                    }
                }
            }
            catch (WebException wex)
            {
                var hresp = wex.Response as HttpWebResponse;
                if (hresp != null)
                {
                    error = string.Format("Não foi possível acessar o feed (HTTP {0}).", (int)hresp.StatusCode);
                }
                else
                {
                    error = "Falha ao conectar na URL: " + wex.Message;
                }
                return false;
            }
            catch (Exception ex)
            {
                error = "URL inválida ou inacessível: " + ex.Message;
                return false;
            }

            string trimmedXml = (xml ?? string.Empty).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            if (trimmedXml.Length == 0)
            {
                error = "A URL retornou uma resposta vazia.";
                return false;
            }
            if (trimmedXml.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) ||
                trimmedXml.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
            {
                error = "A URL retornou uma página HTML, não um feed RSS/Atom válido.";
                return false;
            }

            try
            {
                var doc = new XmlDocument();
                doc.XmlResolver = null;
                doc.LoadXml(trimmedXml);
                string rootName = doc.DocumentElement != null ? doc.DocumentElement.LocalName : string.Empty;
                if (!string.Equals(rootName, "rss", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(rootName, "feed", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(rootName, "RDF", StringComparison.OrdinalIgnoreCase))
                {
                    error = "O XML retornado não é um feed RSS ou Atom válido.";
                    return false;
                }
            }
            catch
            {
                error = "O conteúdo retornado não é um XML RSS/Atom válido.";
                return false;
            }

            var titles = ParseXmlTitles(trimmedXml, 20);
            headlineCount = titles.Count;
            if (headlineCount == 0)
            {
                error = "O feed RSS/Atom é válido, mas não contém nenhuma manchete no momento.";
                return false;
            }

            sampleTitle = titles[0];
            return true;
        }

        public static List<string> FetchFeedTitles(string url, int maxItems)
        {
            var titles = new List<string>();
            if (string.IsNullOrWhiteSpace(url)) return titles;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return titles;
            }

            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            }
            catch { }

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 10000;
            req.UserAgent = "VKS-Player/1.1.8";
            req.Accept = "application/rss+xml, application/atom+xml, application/xml, text/xml, */*";

            string xml;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300) return titles;
                using (var stream = resp.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    xml = reader.ReadToEnd();
                }
            }

            return ParseXmlTitles(xml, maxItems);
        }

        public static List<string> ParseXmlTitles(string xml, int maxItems)
        {
            var titles = new List<string>();
            if (string.IsNullOrWhiteSpace(xml)) return titles;

            var doc = new XmlDocument();
            doc.XmlResolver = null;
            doc.LoadXml(xml.TrimStart('\uFEFF', ' ', '\t', '\r', '\n'));

            var nodes = doc.SelectNodes("//*[local-name()='item']/*[local-name()='title'] | //*[local-name()='entry']/*[local-name()='title']");
            if (nodes == null) return titles;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XmlNode n in nodes)
            {
                if (titles.Count >= maxItems) break;
                string clean = CleanText(n.InnerText);
                if (clean.Length >= 4 && seen.Add(clean))
                {
                    titles.Add(clean);
                }
            }
            return titles;
        }

        private static string CleanText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = WebUtility.HtmlDecode(raw);
            s = HtmlTagRegex.Replace(s, " ");
            s = MultiSpaceRegex.Replace(s, " ").Trim();
            if (s.Length > 220) s = s.Substring(0, 217).TrimEnd() + "...";
            return s;
        }
    }
}
