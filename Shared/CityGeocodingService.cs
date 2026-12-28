using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync
{
    public class CitySuggestion
    {
        public string Name { get; set; }
        public string Admin1 { get; set; }
        public string Country { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public string DisplayLabel { get; set; }
    }

    public static class CityGeocodingService
    {
        private const int RequestTimeoutMs = 6000;

        public static List<CitySuggestion> SearchCities(string query, int maxResults = 6)
        {
            var results = new List<CitySuggestion>();
            string clean = (query ?? string.Empty).Trim();
            if (clean.Length < 2) return results;

            int count = maxResults < 1 ? 1 : (maxResults > 10 ? 10 : maxResults);

            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2 on .NET 4.x
                string url = string.Format(
                    "https://geocoding-api.open-meteo.com/v1/search?name={0}&count={1}&language=pt&format=json",
                    Uri.EscapeDataString(clean),
                    count);

                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = RequestTimeoutMs;
                req.ReadWriteTimeout = RequestTimeoutMs;
                req.UserAgent = "VKS-Remote/1.1.7";

                string json;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                {
                    if (stream == null) return results;
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        json = reader.ReadToEnd();
                    }
                }

                if (string.IsNullOrWhiteSpace(json)) return results;

                var js = new JavaScriptSerializer();
                var root = js.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("results")) return results;

                var items = root["results"] as object[];
                if (items == null) return results;

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < items.Length; i++)
                {
                    var dict = items[i] as Dictionary<string, object>;
                    if (dict == null) continue;

                    string name = GetString(dict, "name");
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    string admin1 = GetString(dict, "admin1");
                    string country = GetString(dict, "country");
                    double lat = GetDouble(dict, "latitude");
                    double lon = GetDouble(dict, "longitude");

                    string region;
                    if (!string.IsNullOrWhiteSpace(admin1) && !string.IsNullOrWhiteSpace(country))
                    {
                        region = admin1 + ", " + country;
                    }
                    else if (!string.IsNullOrWhiteSpace(admin1))
                    {
                        region = admin1;
                    }
                    else
                    {
                        region = country;
                    }

                    string label = string.IsNullOrWhiteSpace(region)
                        ? name
                        : string.Format("{0} — {1}", name, region);

                    if (!seen.Add(label)) continue;

                    results.Add(new CitySuggestion
                    {
                        Name = name,
                        Admin1 = admin1,
                        Country = country,
                        Latitude = lat,
                        Longitude = lon,
                        DisplayLabel = label
                    });
                }
            }
            catch
            {
                // Falha de rede ou parsing: retorna lista vazia silenciosamente
            }

            return results;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                return val.ToString().Trim();
            }
            return string.Empty;
        }

        private static double GetDouble(Dictionary<string, object> dict, string key)
        {
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return 0.0;
            try
            {
                return Convert.ToDouble(val, CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0.0;
            }
        }
    }
}
