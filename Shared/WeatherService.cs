using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync
{
    public enum WeatherIconKind
    {
        Sun,
        Moon,
        Cloud,
        Fog,
        Rain,
        Storm
    }

    public class WeatherForecastDay
    {
        public string DayLabel { get; set; }
        public int WeatherCode { get; set; }
        public int MaxTempC { get; set; }
        public int MinTempC { get; set; }

        public WeatherIconKind IconKind
        {
            get { return WeatherService.GetWeatherKind(WeatherCode, true); }
        }
    }

    public class WeatherData
    {
        public int TemperatureC { get; set; }
        public int WeatherCode { get; set; }
        public bool IsDay { get; set; }
        public string CityName { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public List<WeatherForecastDay> ForecastDays { get; set; }

        public WeatherData()
        {
            ForecastDays = new List<WeatherForecastDay>();
        }

        public WeatherIconKind IconKind
        {
            get { return WeatherService.GetWeatherKind(WeatherCode, IsDay); }
        }

        public string ConditionLabel
        {
            get { return WeatherService.GetConditionLabel(WeatherCode); }
        }
    }

    public static class WeatherService
    {
        public static readonly TimeSpan MaxStaleDuration = TimeSpan.FromHours(2);

        public static string GetConditionLabel(int code)
        {
            if (code == 0) return "Céu limpo";
            if (code == 1 || code == 2) return "Parc. nublado";
            if (code == 3) return "Nublado";
            if (code == 45 || code == 48) return "Neblina";
            if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82)) return "Chuva";
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return "Granizo/Neve";
            if (code >= 95 && code <= 99) return "Tempestade";
            return "Estável";
        }

        private static string GetDayShortPtBr(DateTime date)
        {
            switch (date.DayOfWeek)
            {
                case DayOfWeek.Sunday: return "DOM";
                case DayOfWeek.Monday: return "SEG";
                case DayOfWeek.Tuesday: return "TER";
                case DayOfWeek.Wednesday: return "QUA";
                case DayOfWeek.Thursday: return "QUI";
                case DayOfWeek.Friday: return "SEX";
                case DayOfWeek.Saturday: return "SÁB";
                default: return string.Empty;
            }
        }

        public static WeatherIconKind GetWeatherKind(int code, bool isDay)
        {
            if (code == 0) return isDay ? WeatherIconKind.Sun : WeatherIconKind.Moon;
            if (code >= 1 && code <= 3) return WeatherIconKind.Cloud;
            if (code == 45 || code == 48) return WeatherIconKind.Fog;
            if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82) || (code >= 71 && code <= 77) || code == 85 || code == 86)
                return WeatherIconKind.Rain;
            if (code >= 95 && code <= 99) return WeatherIconKind.Storm;
            return isDay ? WeatherIconKind.Sun : WeatherIconKind.Moon;
        }

        public static bool TryResolveCity(string cityName, out double lat, out double lon, out string resolvedName)
        {
            lat = 0;
            lon = 0;
            resolvedName = (cityName ?? string.Empty).Trim();
            if (resolvedName.Length == 0) return false;

            try
            {
                string encoded = Uri.EscapeDataString(resolvedName);
                string json = HttpGet("https://geocoding-api.open-meteo.com/v1/search?name=" + encoded + "&count=1&language=pt");
                if (string.IsNullOrEmpty(json)) return false;

                var js = new JavaScriptSerializer();
                var root = js.Deserialize<Dictionary<string, object>>(json);
                if (root == null || !root.ContainsKey("results")) return false;
                var list = root["results"] as System.Collections.ArrayList;
                if (list == null || list.Count == 0) return false;
                var first = list[0] as Dictionary<string, object>;
                if (first == null) return false;

                double parsedLat, parsedLon;
                if (!TryGetDouble(first, "latitude", out parsedLat) || !TryGetDouble(first, "longitude", out parsedLon))
                    return false;

                lat = parsedLat;
                lon = parsedLon;
                if (first.ContainsKey("name") && first["name"] != null)
                {
                    string n = first["name"].ToString().Trim();
                    if (n.Length > 0) resolvedName = n;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryResolveByIp(out double lat, out double lon, out string city)
        {
            lat = 0;
            lon = 0;
            city = string.Empty;
            try
            {
                string json = HttpGet("https://ipwho.is/");
                if (string.IsNullOrEmpty(json)) return false;

                var js = new JavaScriptSerializer();
                var root = js.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return false;
                if (root.ContainsKey("success") && root["success"] is bool && !(bool)root["success"]) return false;

                double parsedLat, parsedLon;
                if (!TryGetDouble(root, "latitude", out parsedLat) || !TryGetDouble(root, "longitude", out parsedLon))
                    return false;

                lat = parsedLat;
                lon = parsedLon;
                if (root.ContainsKey("city") && root["city"] != null) city = root["city"].ToString().Trim();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static WeatherData FetchCurrentWeather(double lat, double lon, string cityLabel)
        {
            try
            {
                string invLat = lat.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string invLon = lon.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string url = string.Format(
                    "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=4&timezone=auto",
                    invLat, invLon);
                string json = HttpGet(url);
                if (string.IsNullOrEmpty(json)) return null;

                var js = new JavaScriptSerializer();
                var root = js.Deserialize<Dictionary<string, object>>(json);
                if (root == null || !root.ContainsKey("current")) return null;
                var current = root["current"] as Dictionary<string, object>;
                if (current == null) return null;

                double temp;
                if (!TryGetDouble(current, "temperature_2m", out temp)) return null;
                double codeD = 0;
                TryGetDouble(current, "weather_code", out codeD);
                double isDayD = 1;
                TryGetDouble(current, "is_day", out isDayD);

                var forecast = new List<WeatherForecastDay>();
                try
                {
                    if (root.ContainsKey("daily") && root["daily"] is Dictionary<string, object>)
                    {
                        var daily = (Dictionary<string, object>)root["daily"];
                        var times = daily.ContainsKey("time") ? daily["time"] as System.Collections.ArrayList : null;
                        var codes = daily.ContainsKey("weather_code") ? daily["weather_code"] as System.Collections.ArrayList : null;
                        var maxs = daily.ContainsKey("temperature_2m_max") ? daily["temperature_2m_max"] as System.Collections.ArrayList : null;
                        var mins = daily.ContainsKey("temperature_2m_min") ? daily["temperature_2m_min"] as System.Collections.ArrayList : null;
                        if (times != null && codes != null && maxs != null && mins != null)
                        {
                            int n = Math.Min(Math.Min(times.Count, codes.Count), Math.Min(maxs.Count, mins.Count));
                            int startIdx = n >= 2 ? 1 : 0;
                            for (int i = startIdx; i < n && forecast.Count < 3; i++)
                            {
                                DateTime dt;
                                string dayLabel = (times[i] != null && DateTime.TryParseExact(times[i].ToString(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt))
                                    ? GetDayShortPtBr(dt)
                                    : string.Format("D+{0}", i);
                                double fCode = Convert.ToDouble(codes[i], System.Globalization.CultureInfo.InvariantCulture);
                                double fMax = Convert.ToDouble(maxs[i], System.Globalization.CultureInfo.InvariantCulture);
                                double fMin = Convert.ToDouble(mins[i], System.Globalization.CultureInfo.InvariantCulture);
                                forecast.Add(new WeatherForecastDay
                                {
                                    DayLabel = dayLabel,
                                    WeatherCode = (int)Math.Round(fCode),
                                    MaxTempC = (int)Math.Round(fMax),
                                    MinTempC = (int)Math.Round(fMin)
                                });
                            }
                        }
                    }
                }
                catch { }

                return new WeatherData
                {
                    TemperatureC = (int)Math.Round(temp),
                    WeatherCode = (int)Math.Round(codeD),
                    IsDay = Math.Round(isDayD) != 0,
                    CityName = (cityLabel ?? string.Empty).Trim(),
                    UpdatedAtUtc = DateTime.UtcNow,
                    ForecastDays = forecast
                };
            }
            catch
            {
                return null;
            }
        }

        public static string GetSvgIconPath(WeatherIconKind kind, out string strokeHex)
        {
            switch (kind)
            {
                case WeatherIconKind.Sun:
                    strokeHex = "#FBBF24";
                    return "M12,7 A5,5 0 1,1 11.99,7 M12,2 L12,4.5 M12,19.5 L12,22 M4.9,4.9 L6.7,6.7 M17.3,17.3 L19.1,19.1 M2,12 L4.5,12 M19.5,12 L22,12 M4.9,19.1 L6.7,17.3 M17.3,6.7 L19.1,4.9";
                case WeatherIconKind.Moon:
                    strokeHex = "#93C5FD";
                    return "M20.5,13.5 A8.5,8.5 0 1,1 10.5,3.5 A6.8,6.8 0 0,0 20.5,13.5 Z";
                case WeatherIconKind.Cloud:
                    strokeHex = "#CBD5E1";
                    return "M17.5,18 L7,18 A4,4 0 0,1 6.5,10.1 A5.5,5.5 0 0,1 17,11.5 A3.3,3.3 0 0,1 17.5,18 Z";
                case WeatherIconKind.Fog:
                    strokeHex = "#94A3B8";
                    return "M4,10 L20,10 M2,14 L22,14 M5,18 L19,18";
                case WeatherIconKind.Rain:
                    strokeHex = "#38BDF8";
                    return "M17.5,13 L7,13 A3.8,3.8 0 0,1 6.6,5.5 A5,5 0 0,1 16.5,6.8 A3.2,3.2 0 0,1 17.5,13 Z M8,16 L6.8,20 M12.5,16 L11.3,20 M17,16 L15.8,20";
                case WeatherIconKind.Storm:
                    strokeHex = "#FBBF24";
                    return "M17.5,13 L7,13 A3.8,3.8 0 0,1 6.6,5.5 A5,5 0 0,1 16.5,6.8 A3.2,3.2 0 0,1 17.5,13 Z M13,13 L9.5,18 L12.8,18 L10.8,22";
                default:
                    strokeHex = "#FBBF24";
                    return "M12,7 A5,5 0 1,1 11.99,7";
            }
        }

        private static bool TryGetDouble(Dictionary<string, object> dict, string key, out double val)
        {
            val = 0;
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return false;
            try
            {
                val = Convert.ToDouble(dict[key], System.Globalization.CultureInfo.InvariantCulture);
                return !double.IsNaN(val) && !double.IsInfinity(val);
            }
            catch
            {
                return false;
            }
        }

        private static string HttpGet(string url)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            }
            catch { }

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 10000;
            req.UserAgent = "VKS-Player/1.1.7";
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300) return null;
                using (var stream = resp.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
