using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace VideoKioskSync
{
    public class GitHubReleaseInfo
    {
        public string TagName { get; set; }
        public string Version { get; set; }
        public string HtmlUrl { get; set; }
        public string ManifestApiUrl { get; set; }
        public string RemoteExeApiUrl { get; set; }
        public string PlayerExeApiUrl { get; set; }
        public string RemoteSha256 { get; set; }
        public string RemoteSignature { get; set; }
        public string PlayerSha256 { get; set; }
        public string PlayerSignature { get; set; }
        public string ReleaseNotes { get; set; }
    }

    /// <summary>
    /// Consulta Releases públicas do GitHub, baixa executáveis com cache local verificado
    /// e valida obrigatoriamente SHA-256 e assinatura RSA-SHA256.
    /// Compartilhado entre VKS Player e VKS Remote (sem necessidade de token).
    /// </summary>
    public static class SharedGitHubUpdateService
    {
        public const string DefaultRepo = "williamjrsp/VideoKioskSync";
        private const int RequestTimeoutMs = 15000;
        private const int DownloadTimeoutMs = 90000;
        private const long MaxAssetBytes = 50L * 1024L * 1024L;

        private class GhAssetDto
        {
            public string name { get; set; }
            public string url { get; set; }
            public string browser_download_url { get; set; }
        }

        private class GhReleaseDto
        {
            public string tag_name { get; set; }
            public string html_url { get; set; }
            public string body { get; set; }
            public List<GhAssetDto> assets { get; set; }
        }

        private class ManifestDto
        {
            public string version { get; set; }
            public string playerFile { get; set; }
            public string playerSha256 { get; set; }
            public string playerSignature { get; set; }
            public string remoteFile { get; set; }
            public string remoteSha256 { get; set; }
            public string remoteSignature { get; set; }
        }

        public static bool CheckLatestRelease(
            string userAgent,
            out GitHubReleaseInfo info,
            out string error)
        {
            info = null;
            error = null;

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                string effectiveUa = !string.IsNullOrWhiteSpace(userAgent) ? userAgent : ("VideoKioskSync/" + AppInfo.Version);

                string apiUrl = "https://api.github.com/repos/" + DefaultRepo + "/releases/latest";
                string json = HttpGetString(apiUrl, "application/vnd.github+json", effectiveUa, RequestTimeoutMs);

                var js = new JavaScriptSerializer();
                var rel = js.Deserialize<GhReleaseDto>(json);
                if (rel == null || string.IsNullOrWhiteSpace(rel.tag_name))
                {
                    error = "Nenhuma versão publicada encontrada no servidor de atualizações.";
                    return false;
                }

                var result = new GitHubReleaseInfo
                {
                    TagName = rel.tag_name.Trim(),
                    Version = rel.tag_name.Trim().TrimStart('v', 'V'),
                    HtmlUrl = rel.html_url ?? string.Empty,
                    ReleaseNotes = rel.body ?? string.Empty
                };

                if (rel.assets != null)
                {
                    for (int i = 0; i < rel.assets.Count; i++)
                    {
                        var a = rel.assets[i];
                        if (a == null || string.IsNullOrWhiteSpace(a.name)) continue;
                        string assetUrl = !string.IsNullOrWhiteSpace(a.url) ? a.url : a.browser_download_url;
                        if (string.Equals(a.name, "manifest.json", StringComparison.OrdinalIgnoreCase))
                        {
                            result.ManifestApiUrl = assetUrl;
                        }
                        else if (IsRemoteAssetName(a.name))
                        {
                            result.RemoteExeApiUrl = assetUrl;
                        }
                        else if (IsPlayerAssetName(a.name))
                        {
                            result.PlayerExeApiUrl = assetUrl;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(result.ManifestApiUrl))
                {
                    error = "A release mais recente não contém o arquivo manifest.json assinado.";
                    return false;
                }

                string manifestJson = HttpGetString(result.ManifestApiUrl, "application/octet-stream", effectiveUa, RequestTimeoutMs);
                var manifest = js.Deserialize<ManifestDto>(manifestJson);
                if (manifest == null)
                {
                    error = "Não foi possível ler o manifest.json da atualização.";
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(manifest.version))
                {
                    result.Version = manifest.version.Trim().TrimStart('v', 'V');
                }
                result.RemoteSha256 = manifest.remoteSha256 ?? string.Empty;
                result.RemoteSignature = manifest.remoteSignature ?? string.Empty;
                result.PlayerSha256 = manifest.playerSha256 ?? string.Empty;
                result.PlayerSignature = manifest.playerSignature ?? string.Empty;

                if (rel.assets != null)
                {
                    if (!string.IsNullOrWhiteSpace(manifest.remoteFile))
                    {
                        string byManifest = FindAssetUrlByName(rel.assets, manifest.remoteFile);
                        if (!string.IsNullOrWhiteSpace(byManifest)) result.RemoteExeApiUrl = byManifest;
                    }
                    if (!string.IsNullOrWhiteSpace(manifest.playerFile))
                    {
                        string byManifest = FindAssetUrlByName(rel.assets, manifest.playerFile);
                        if (!string.IsNullOrWhiteSpace(byManifest)) result.PlayerExeApiUrl = byManifest;
                    }
                }

                info = result;
                return true;
            }
            catch (WebException wex)
            {
                var resp = wex.Response as HttpWebResponse;
                if (resp != null)
                {
                    if (resp.StatusCode == HttpStatusCode.Forbidden)
                    {
                        error = "Limite temporário do servidor de atualizações atingido. Tente novamente mais tarde.";
                        return false;
                    }
                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        error = "Nenhuma release publicada foi encontrada no servidor de atualizações.";
                        return false;
                    }
                }
                error = "Sem conexão com o servidor de atualizações: " + wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = "Erro ao verificar atualização: " + ex.Message;
                return false;
            }
        }

        public static bool IsNewerVersion(string candidateVersion, string currentVersion)
        {
            if (string.IsNullOrWhiteSpace(candidateVersion)) return false;
            return AppInfo.CompareVersions(candidateVersion, currentVersion) > 0;
        }

        public static bool VerifyCachedFile(string filePath, string expectedSha256Hex, string expectedSignatureBase64)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return false;
            try
            {
                var fi = new FileInfo(filePath);
                if (fi.Length <= 64 || fi.Length > MaxAssetBytes) return false;

                byte[] hashBytes;
                using (var sha = SHA256.Create())
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    hashBytes = sha.ComputeHash(fs);
                }

                string actualHex = BytesToHex(hashBytes);
                if (!string.IsNullOrWhiteSpace(expectedSha256Hex) &&
                    !string.Equals(actualHex, expectedSha256Hex.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return AppInfo.VerifyOtaSignature(hashBytes, expectedSignatureBase64);
            }
            catch
            {
                return false;
            }
        }

        public static bool DownloadAndVerifyAsset(
            string updatesDir,
            string userAgent,
            string assetApiUrl,
            string expectedSha256Hex,
            string expectedSignatureBase64,
            string targetFileName,
            out string stagedPath,
            out string error)
        {
            stagedPath = null;
            error = null;

            if (string.IsNullOrWhiteSpace(assetApiUrl))
            {
                error = "URL do arquivo de atualização não encontrada.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(updatesDir))
            {
                error = "Pasta local de atualização inválida.";
                return false;
            }

            string effectiveUa = !string.IsNullOrWhiteSpace(userAgent) ? userAgent : ("VideoKioskSync/" + AppInfo.Version);
            if (!Directory.Exists(updatesDir))
            {
                Directory.CreateDirectory(updatesDir);
            }

            string cleanName = string.IsNullOrWhiteSpace(targetFileName) ? "update.exe" : Path.GetFileName(targetFileName);
            string finalPath = Path.Combine(updatesDir, cleanName);

            // Reaproveita arquivo já baixado em cache se SHA-256 e assinatura conferirem
            if (VerifyCachedFile(finalPath, expectedSha256Hex, expectedSignatureBase64))
            {
                stagedPath = finalPath;
                return true;
            }

            string tempFile = Path.Combine(updatesDir, "dl_" + Guid.NewGuid().ToString("N").Substring(0, 12) + "_" + cleanName + ".tmp");

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(assetApiUrl);
                req.Method = "GET";
                req.Timeout = DownloadTimeoutMs;
                req.ReadWriteTimeout = DownloadTimeoutMs;
                req.AllowAutoRedirect = true;
                req.UserAgent = effectiveUa;
                req.Accept = "application/octet-stream";

                byte[] hashBytes;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.ContentLength > MaxAssetBytes)
                    {
                        error = "Arquivo de atualização excede o limite máximo permitido (50 MB).";
                        return false;
                    }

                    using (var stream = resp.GetResponseStream())
                    using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var sha = SHA256.Create())
                    {
                        byte[] buffer = new byte[81920];
                        long total = 0;
                        int read;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            total += read;
                            if (total > MaxAssetBytes)
                            {
                                error = "Arquivo de atualização excede o limite máximo permitido (50 MB).";
                                return false;
                            }
                            sha.TransformBlock(buffer, 0, read, null, 0);
                            fs.Write(buffer, 0, read);
                        }
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        hashBytes = sha.Hash;
                        fs.Flush(true);
                    }
                }

                string actualHex = BytesToHex(hashBytes);
                if (!string.IsNullOrWhiteSpace(expectedSha256Hex) &&
                    !string.Equals(actualHex, expectedSha256Hex.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    error = "SHA-256 do arquivo baixado não confere com o manifest.json.";
                    return false;
                }

                if (!AppInfo.VerifyOtaSignature(hashBytes, expectedSignatureBase64))
                {
                    error = "Assinatura digital RSA-SHA256 inválida. Atualização bloqueada por segurança.";
                    return false;
                }

                if (File.Exists(finalPath))
                {
                    try { File.Delete(finalPath); } catch { }
                }
                File.Move(tempFile, finalPath);
                stagedPath = finalPath;
                tempFile = null;
                return true;
            }
            catch (Exception ex)
            {
                error = "Falha ao baixar/validar arquivo de atualização: " + ex.Message;
                return false;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tempFile))
                {
                    try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                }
            }
        }

        public static bool IsValidInstallTime(string timeText, out int hour, out int minute)
        {
            hour = 3;
            minute = 0;
            if (string.IsNullOrWhiteSpace(timeText)) return false;
            string[] parts = timeText.Trim().Split(':');
            if (parts.Length != 2) return false;
            int h, m;
            if (!int.TryParse(parts[0], out h) || !int.TryParse(parts[1], out m)) return false;
            if (h < 0 || h > 23 || m < 0 || m > 59) return false;
            hour = h;
            minute = m;
            return true;
        }

        public static string NormalizeInstallTime(string timeText)
        {
            int h, m;
            if (!IsValidInstallTime(timeText, out h, out m)) return "03:00";
            return string.Format("{0:00}:{1:00}", h, m);
        }

        public static bool ShouldAutoInstallNow(bool enabled, string timeText, DateTime nowLocal, DateTime? lastAttemptDateLocal)
        {
            if (!enabled) return false;
            if (lastAttemptDateLocal.HasValue && lastAttemptDateLocal.Value.Date == nowLocal.Date) return false;
            int h, m;
            if (!IsValidInstallTime(timeText, out h, out m))
            {
                h = 3;
                m = 0;
            }
            DateTime scheduledToday = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, h, m, 0);
            TimeSpan diff = nowLocal - scheduledToday;
            return diff >= TimeSpan.Zero && diff < TimeSpan.FromMinutes(5);
        }

        private static string HttpGetString(string url, string acceptHeader, string userAgent, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.UserAgent = userAgent;
            req.Accept = acceptHeader;

            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        private static bool IsRemoteAssetName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            return string.Equals(name, "VideoKioskSyncRemote.exe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "VideoKioskSync Remote.exe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "VideoKioskSync.Remote.exe", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("VKSRemote", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPlayerAssetName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            return string.Equals(name, "VideoKioskSyncPlayer.exe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "VideoKioskSync Player.exe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "VideoKioskSync.Player.exe", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("VKSPlayer", StringComparison.OrdinalIgnoreCase);
        }

        private static string FindAssetUrlByName(List<GhAssetDto> assets, string expectedName)
        {
            if (assets == null || string.IsNullOrWhiteSpace(expectedName)) return null;
            string clean = Path.GetFileName(expectedName.Trim());
            string dotted = clean.Replace(' ', '.');
            for (int i = 0; i < assets.Count; i++)
            {
                var a = assets[i];
                if (a != null && (string.Equals(a.name, clean, StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(a.name, dotted, StringComparison.OrdinalIgnoreCase)))
                {
                    return !string.IsNullOrWhiteSpace(a.url) ? a.url : a.browser_download_url;
                }
            }
            return null;
        }

        private static string BytesToHex(byte[] bytes)
        {
            if (bytes == null) return string.Empty;
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2"));
            }
            return sb.ToString();
        }
    }
}
