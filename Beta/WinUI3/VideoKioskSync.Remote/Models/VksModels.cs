using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace VideoKioskSync_Remote.Models;

public sealed class SavedPlayerEntry
{
    public string? TotemId { get; set; }
    public string? TotemName { get; set; }
    public string? LastKnownIp { get; set; }
    public int HttpPort { get; set; } = 48899;
    public string? AuthToken { get; set; }
    public string? GroupName { get; set; } = "Geral";
}

public sealed class ClientConfigDisk
{
    public string? ClientName { get; set; } = "WJR";
    public int Theme { get; set; } = 1; // 1 = Light
    public List<SavedPlayerEntry>? SavedTotems { get; set; }
}

public sealed class PlayerStatusDto
{
    public bool IsPlaying { get; set; }
    public string? CurrentFileName { get; set; }
    public string? PositionText { get; set; }
    public string? DurationText { get; set; }
    public bool IsMuted { get; set; }
    public string? FolderPath { get; set; }
    public string? StartupMode { get; set; }
    public bool LoopSingle { get; set; }
    public List<MediaFileDto>? Files { get; set; }
}

public sealed class MediaFileDto
{
    public string? Name { get; set; }
    public string? Type { get; set; }
    public long SizeBytes { get; set; }
}

public sealed class VksRemoteService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;

    public VksRemoteService()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        };
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(4)
        };
    }

    public List<SavedPlayerEntry> LoadSavedPlayers(out string operatorName)
    {
        operatorName = Environment.UserName;
        var list = new List<SavedPlayerEntry>();
        try
        {
            string cfgPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VideoKioskSync",
                "client_config.json");
            if (File.Exists(cfgPath))
            {
                string json = File.ReadAllText(cfgPath, Encoding.UTF8);
                var cfg = JsonSerializer.Deserialize<ClientConfigDisk>(json, JsonOpts);
                if (cfg != null)
                {
                    if (!string.IsNullOrWhiteSpace(cfg.ClientName))
                        operatorName = cfg.ClientName!;
                    if (cfg.SavedTotems != null)
                        list.AddRange(cfg.SavedTotems);
                }
            }
        }
        catch { }
        return list;
    }

    public async Task<List<SavedPlayerEntry>> DiscoverPlayersAsync()
    {
        var found = new List<SavedPlayerEntry>();
        try
        {
            using var udp = new UdpClient();
            udp.EnableBroadcast = true;
            byte[] payload = Encoding.UTF8.GetBytes("{\"Type\":\"VKS_DISCOVER\"}");
            await udp.SendAsync(payload, payload.Length, new IPEndPoint(IPAddress.Broadcast, 48898));

            var deadline = DateTime.UtcNow.AddMilliseconds(900);
            while (DateTime.UtcNow < deadline)
            {
                var receiveTask = udp.ReceiveAsync();
                var completed = await Task.WhenAny(receiveTask, Task.Delay(250));
                if (completed != receiveTask) continue;
                var res = await receiveTask;
                string txt = Encoding.UTF8.GetString(res.Buffer);
                using var doc = JsonDocument.Parse(txt);
                var root = doc.RootElement;
                string? name = root.TryGetProperty("TotemName", out var tn) ? tn.GetString() : res.RemoteEndPoint.Address.ToString();
                string? id = root.TryGetProperty("TotemId", out var tid) ? tid.GetString() : res.RemoteEndPoint.Address.ToString();
                int port = root.TryGetProperty("HttpPort", out var hp) && hp.TryGetInt32(out var p) ? p : 48899;
                found.Add(new SavedPlayerEntry
                {
                    TotemId = id,
                    TotemName = name,
                    LastKnownIp = res.RemoteEndPoint.Address.ToString(),
                    HttpPort = port,
                    GroupName = "Geral"
                });
            }
        }
        catch { }
        return found;
    }

    public async Task<bool> PingPlayerAsync(string ip, int port)
    {
        foreach (string scheme in new[] { "https", "http" })
        {
            try
            {
                var resp = await _http.GetAsync($"{scheme}://{ip}:{port}/api/info");
                if (resp.IsSuccessStatusCode) return true;
            }
            catch { }
        }
        return false;
    }

    public async Task<PlayerStatusDto?> GetStatusAsync(string ip, int port, string? token)
    {
        foreach (string scheme in new[] { "https", "http" })
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{scheme}://{ip}:{port}/api/status");
                if (!string.IsNullOrEmpty(token)) req.Headers.Add("Authorization", "Bearer " + token);
                var resp = await _http.SendAsync(req);
                if (!resp.IsSuccessStatusCode) continue;
                string json = await resp.Content.ReadAsStringAsync();
                return JsonSerializer.Deserialize<PlayerStatusDto>(json, JsonOpts);
            }
            catch { }
        }
        return null;
    }

    public async Task<bool> SendCommandAsync(string ip, int port, string? token, string endpoint, object? body = null)
    {
        foreach (string scheme in new[] { "https", "http" })
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{scheme}://{ip}:{port}{endpoint}");
                if (!string.IsNullOrEmpty(token)) req.Headers.Add("Authorization", "Bearer " + token);
                if (body != null)
                {
                    string json = JsonSerializer.Serialize(body);
                    req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                }
                var resp = await _http.SendAsync(req);
                if (resp.IsSuccessStatusCode) return true;
            }
            catch { }
        }
        return false;
    }
}
