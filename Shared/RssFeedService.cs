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
        public string Description { get; set; }
        public string Link { get; set; }
        public DateTime FetchedAtUtc { get; set; }

        public RssHeadline()
        {
            FeedName = string.Empty;
            Title = string.Empty;
            Description = string.Empty;
            Link = string.Empty;
        }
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
                    var entries = FetchFeedEntries(feed.Url.Trim(), limit, feedName);
                    for (int j = 0; j < entries.Count; j++)
                    {
                        var h = entries[j];
                        h.FeedName = feedName;
                        h.FetchedAtUtc = now;
                        result.Add(h);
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

        public static List<RssHeadline> FetchFeedEntries(string url, int maxItems, string feedName)
        {
            var items = new List<RssHeadline>();
            if (string.IsNullOrWhiteSpace(url)) return items;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return items;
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
            req.AllowAutoRedirect = true;
            req.UserAgent = "Mozilla/5.0 VKS-Player/1.1.8";
            req.Accept = "application/rss+xml, application/atom+xml, application/xml, text/xml, */*";

            string xml;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300) return items;
                using (var stream = resp.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    xml = reader.ReadToEnd();
                }
            }

            return ParseXmlEntries(xml, maxItems, feedName);
        }

        public static List<RssHeadline> ParseXmlEntries(string xml, int maxItems, string feedName)
        {
            var items = new List<RssHeadline>();
            if (string.IsNullOrWhiteSpace(xml)) return items;

            var doc = new XmlDocument();
            doc.XmlResolver = null;
            doc.LoadXml(xml.TrimStart('\uFEFF', ' ', '\t', '\r', '\n'));

            var nodes = doc.SelectNodes("//*[local-name()='item'] | //*[local-name()='entry']");
            if (nodes == null) return items;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XmlNode entry in nodes)
            {
                if (items.Count >= maxItems) break;
                string rawTitle = string.Empty;
                string rawDesc = string.Empty;
                string rawLink = string.Empty;
                string fallbackGuid = string.Empty;
                string altAtomLink = string.Empty;

                foreach (XmlNode child in entry.ChildNodes)
                {
                    string ln = child.LocalName != null ? child.LocalName.ToLowerInvariant() : string.Empty;
                    if (ln == "title" && rawTitle.Length == 0)
                    {
                        rawTitle = child.InnerText ?? string.Empty;
                    }
                    else if ((ln == "description" || ln == "summary") && rawDesc.Length == 0)
                    {
                        rawDesc = child.InnerText ?? string.Empty;
                    }
                    else if (ln == "link")
                    {
                        string href = child.Attributes != null && child.Attributes["href"] != null
                            ? child.Attributes["href"].Value
                            : string.Empty;
                        if (!string.IsNullOrWhiteSpace(href))
                        {
                            string rel = child.Attributes != null && child.Attributes["rel"] != null
                                ? child.Attributes["rel"].Value
                                : string.Empty;
                            if (string.IsNullOrWhiteSpace(rel) || string.Equals(rel, "alternate", StringComparison.OrdinalIgnoreCase))
                            {
                                altAtomLink = href.Trim();
                            }
                            else if (rawLink.Length == 0)
                            {
                                rawLink = href.Trim();
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(child.InnerText))
                        {
                            rawLink = child.InnerText.Trim();
                        }
                    }
                    else if (ln == "guid" && !string.IsNullOrWhiteSpace(child.InnerText))
                    {
                        string g = child.InnerText.Trim();
                        if (g.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || g.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            fallbackGuid = g;
                        }
                    }
                }

                string cleanTitle = CleanText(rawTitle, 210);
                if (cleanTitle.Length < 4 || !seen.Add(cleanTitle)) continue;

                string chosenLink = !string.IsNullOrWhiteSpace(altAtomLink) ? altAtomLink : (!string.IsNullOrWhiteSpace(rawLink) ? rawLink : fallbackGuid);
                if (!chosenLink.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !chosenLink.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    chosenLink = string.Empty;
                }

                string cleanDesc = CleanDescription(rawDesc, cleanTitle, feedName);

                items.Add(new RssHeadline
                {
                    FeedName = feedName ?? string.Empty,
                    Title = cleanTitle,
                    Description = cleanDesc,
                    Link = chosenLink
                });
            }
            return items;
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
            return CleanText(raw, 220);
        }

        private static string CleanText(string raw, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = WebUtility.HtmlDecode(raw);
            s = HtmlTagRegex.Replace(s, " ");
            s = MultiSpaceRegex.Replace(s, " ").Trim();
            if (s.Length > maxLen)
            {
                int cut = s.LastIndexOf(' ', Math.Max(0, maxLen - 3));
                if (cut < maxLen / 2) cut = maxLen - 3;
                s = s.Substring(0, cut).TrimEnd() + "...";
            }
            return s;
        }

        private static string CleanDescription(string rawDesc, string title, string feedName)
        {
            string s = CleanText(rawDesc, 400);
            if (s.Length == 0) return string.Empty;
            if (!string.IsNullOrEmpty(title) && s.StartsWith(title, StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(title.Length).TrimStart(' ', '-', '–', '—', '|', '·', ':', '\u00A0');
            }
            if (s.Length < 18) return string.Empty;
            if (string.Equals(s, title, StringComparison.OrdinalIgnoreCase)) return string.Empty;
            if (!string.IsNullOrWhiteSpace(feedName) && string.Equals(s, feedName.Trim(), StringComparison.OrdinalIgnoreCase)) return string.Empty;
            if (s.Length > 180)
            {
                int cut = s.LastIndexOf(' ', 177);
                if (cut < 90) cut = 177;
                s = s.Substring(0, cut).TrimEnd() + "...";
            }
            return s;
        }
    }
}
