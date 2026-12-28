using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

namespace VideoKioskSync.Client
{
    public static class RemoteUpdateCoordinator
    {
        private class ReleaseManifestDto
        {
            public string version { get; set; }
            public string playerSha256 { get; set; }
            public string playerSignature { get; set; }
            public string remoteSha256 { get; set; }
            public string remoteSignature { get; set; }
            public string androidTvVersion { get; set; }
            public string androidTvFile { get; set; }
            public string androidTvSha256 { get; set; }
            public string androidTvSignature { get; set; }
        }

        public static string TryGetLatestAndroidTvVersion()
        {
            string ignored;
            return TryGetLatestAndroidTvPackage(out ignored);
        }

        public static string TryGetLatestAndroidTvApkPath()
        {
            string apkPath;
            TryGetLatestAndroidTvPackage(out apkPath);
            return apkPath;
        }

        private static string TryGetLatestAndroidTvPackage(out string apkFullPath)
        {
            apkFullPath = null;
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                var candidateManifests = new List<string>();
                if (!string.IsNullOrEmpty(baseDir))
                {
                    string m = Path.Combine(baseDir, "manifest.json");
                    if (File.Exists(m)) candidateManifests.Add(m);
                }
                string cwdManifest = Path.Combine(Environment.CurrentDirectory, "manifest.json");
                if (File.Exists(cwdManifest) && !candidateManifests.Contains(cwdManifest))
                {
                    candidateManifests.Add(cwdManifest);
                }

                var js = new JavaScriptSerializer();
                for (int i = 0; i < candidateManifests.Count; i++)
                {
                    try
                    {
                        string manifestPath = candidateManifests[i];
                        string json = File.ReadAllText(manifestPath, Encoding.UTF8);
                        var dto = js.Deserialize<ReleaseManifestDto>(json);
                        if (dto != null && !string.IsNullOrWhiteSpace(dto.androidTvVersion))
                        {
                            if (!string.IsNullOrWhiteSpace(dto.androidTvFile))
                            {
                                string dir = Path.GetDirectoryName(manifestPath) ?? Environment.CurrentDirectory;
                                string rel = dto.androidTvFile.Trim().Replace('/', Path.DirectorySeparatorChar);
                                string combined = Path.IsPathRooted(rel) ? rel : Path.Combine(dir, rel);
                                if (File.Exists(combined))
                                {
                                    apkFullPath = combined;
                                }
                            }
                            return dto.androidTvVersion.Trim();
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        public static string TryFindSignatureForExe(string exePath, string expectedShaHex)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath)) return null;
                string dir = Path.GetDirectoryName(exePath);
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;

                var candidateManifests = new List<string>();
                if (!string.IsNullOrEmpty(dir))
                {
                    string directManifest = Path.Combine(dir, "manifest.json");
                    if (File.Exists(directManifest)) candidateManifests.Add(directManifest);

                    string releasesRoot = Path.Combine(dir, "releases");
                    if (Directory.Exists(releasesRoot))
                    {
                        string[] subDirs = Directory.GetDirectories(releasesRoot);
                        for (int i = subDirs.Length - 1; i >= 0; i--)
                        {
                            string m = Path.Combine(subDirs[i], "manifest.json");
                            if (File.Exists(m)) candidateManifests.Add(m);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(baseDir))
                {
                    string baseManifest = Path.Combine(baseDir, "manifest.json");
                    if (File.Exists(baseManifest) && !candidateManifests.Contains(baseManifest))
                    {
                        candidateManifests.Add(baseManifest);
                    }
                    string baseReleases = Path.Combine(baseDir, "releases");
                    if (Directory.Exists(baseReleases))
                    {
                        string[] subDirs = Directory.GetDirectories(baseReleases);
                        for (int i = subDirs.Length - 1; i >= 0; i--)
                        {
                            string m = Path.Combine(subDirs[i], "manifest.json");
                            if (File.Exists(m) && !candidateManifests.Contains(m)) candidateManifests.Add(m);
                        }
                    }
                }

                var js = new JavaScriptSerializer();
                for (int i = 0; i < candidateManifests.Count; i++)
                {
                    try
                    {
                        string json = File.ReadAllText(candidateManifests[i], Encoding.UTF8);
                        var dto = js.Deserialize<ReleaseManifestDto>(json);
                        if (dto != null &&
                            !string.IsNullOrEmpty(dto.playerSignature) &&
                            !string.IsNullOrEmpty(dto.playerSha256) &&
                            string.Equals(dto.playerSha256.Trim(), expectedShaHex, StringComparison.OrdinalIgnoreCase))
                        {
                            return dto.playerSignature.Trim();
                        }
                        if (dto != null &&
                            !string.IsNullOrEmpty(dto.androidTvSignature) &&
                            !string.IsNullOrEmpty(dto.androidTvSha256) &&
                            string.Equals(dto.androidTvSha256.Trim(), expectedShaHex, StringComparison.OrdinalIgnoreCase))
                        {
                            return dto.androidTvSignature.Trim();
                        }
                    }
                    catch { }
                }

                // Fallback em ambiente de build local quando keys\ota_signing_private.xml estiver presente
                string privKeyPath = FindLocalSigningPrivateKey(dir, baseDir);
                if (!string.IsNullOrEmpty(privKeyPath) && File.Exists(exePath))
                {
                    byte[] rawHash;
                    using (var sha = SHA256.Create())
                    using (var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        rawHash = sha.ComputeHash(fs);
                    }
                    string privXml = File.ReadAllText(privKeyPath, Encoding.UTF8);
                    string sig = AppInfo.SignSha256Hash(rawHash, privXml);
                    if (!string.IsNullOrEmpty(sig) && AppInfo.VerifyOtaSignature(rawHash, sig))
                    {
                        return sig;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string TryFindSignatureForRemoteExe(string remoteExePath, string expectedShaHex)
        {
            try
            {
                if (string.IsNullOrEmpty(remoteExePath)) return null;
                string dir = Path.GetDirectoryName(remoteExePath);
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;

                var candidateManifests = new List<string>();
                if (!string.IsNullOrEmpty(dir))
                {
                    string m = Path.Combine(dir, "manifest.json");
                    if (File.Exists(m)) candidateManifests.Add(m);
                }
                if (!string.IsNullOrEmpty(baseDir))
                {
                    string m = Path.Combine(baseDir, "manifest.json");
                    if (File.Exists(m) && !candidateManifests.Contains(m)) candidateManifests.Add(m);
                }

                var js = new JavaScriptSerializer();
                for (int i = 0; i < candidateManifests.Count; i++)
                {
                    try
                    {
                        string json = File.ReadAllText(candidateManifests[i], Encoding.UTF8);
                        var dto = js.Deserialize<ReleaseManifestDto>(json);
                        if (dto != null &&
                            !string.IsNullOrEmpty(dto.remoteSignature) &&
                            !string.IsNullOrEmpty(dto.remoteSha256) &&
                            string.Equals(dto.remoteSha256.Trim(), expectedShaHex, StringComparison.OrdinalIgnoreCase))
                        {
                            return dto.remoteSignature.Trim();
                        }
                    }
                    catch { }
                }

                string privKeyPath = FindLocalSigningPrivateKey(dir, baseDir);
                if (!string.IsNullOrEmpty(privKeyPath) && File.Exists(remoteExePath))
                {
                    byte[] rawHash;
                    using (var sha = SHA256.Create())
                    using (var fs = new FileStream(remoteExePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        rawHash = sha.ComputeHash(fs);
                    }
                    string privXml = File.ReadAllText(privKeyPath, Encoding.UTF8);
                    string sig = AppInfo.SignSha256Hash(rawHash, privXml);
                    if (!string.IsNullOrEmpty(sig) && AppInfo.VerifyOtaSignature(rawHash, sig))
                    {
                        return sig;
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool BeginRemoteSelfUpdate(Window owner, string stagedExePath, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(stagedExePath) || !File.Exists(stagedExePath))
                {
                    error = "Executável baixado não encontrado.";
                    return false;
                }
                string currentExePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(currentExePath) || !File.Exists(currentExePath))
                {
                    error = "Executável atual não localizado.";
                    return false;
                }

                string configDir = ClientConfig.GetConfigDirectory();
                string updatesDir = Path.Combine(configDir, "updates");
                if (!Directory.Exists(updatesDir))
                {
                    Directory.CreateDirectory(updatesDir);
                }
                string resultPath = Path.Combine(configDir, "remote_update_result.json");
                string logPath = Path.Combine(updatesDir, "last_remote_update.log");
                try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { }

                if (!SelfUpdater.LaunchNativeUpdater(
                    configDir,
                    currentExePath,
                    stagedExePath,
                    resultPath,
                    logPath,
                    null,
                    out error))
                {
                    return false;
                }

                if (Application.Current != null)
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { Application.Current.Shutdown(); } catch { }
                    }));
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static string FindLocalSigningPrivateKey(string exeDir, string baseDir)
        {
            var roots = new List<string>();
            if (!string.IsNullOrEmpty(exeDir)) roots.Add(exeDir);
            if (!string.IsNullOrEmpty(baseDir)) roots.Add(baseDir);
            for (int r = 0; r < roots.Count; r++)
            {
                string cur = roots[r];
                for (int depth = 0; depth < 3 && !string.IsNullOrEmpty(cur); depth++)
                {
                    string candidate = Path.Combine(Path.Combine(cur, "keys"), "ota_signing_private.xml");
                    if (File.Exists(candidate)) return candidate;
                    try
                    {
                        var parent = Directory.GetParent(cur);
                        cur = parent != null ? parent.FullName : null;
                    }
                    catch
                    {
                        cur = null;
                    }
                }
            }
            return null;
        }

        public static async Task RunAsync(
            Window owner,
            List<SavedTotemEntry> targets,
            SyncApiClient activeApiSnapshot,
            bool isObserverSnapshot,
            ClientConfig configSnapshot,
            Func<SavedTotemEntry, bool> isActiveTotemFn,
            Func<SavedTotemEntry, string> getStatusKeyFn,
            Action clearUploadStatesFn,
            Action<string, string, bool, bool> setStatusBadgeFn,
            Action refreshTotemsUiFn,
            Action<string, bool, bool> showAlertFn,
            Action onActiveUpdatedFn,
            Func<bool> isClosingFn,
            string preselectedExePath = null)
        {
            if (targets == null || targets.Count == 0)
            {
                showAlertFn("Conecte ou marque pelo menos um VKS Player para atualizar.", true, false);
                return;
            }

            bool allAndroidTv = !string.IsNullOrEmpty(preselectedExePath) &&
                preselectedExePath.EndsWith(".apk", StringComparison.OrdinalIgnoreCase);

            string localExePath = (!string.IsNullOrEmpty(preselectedExePath) && File.Exists(preselectedExePath))
                ? preselectedExePath
                : null;
            if (string.IsNullOrEmpty(localExePath))
            {
                string cachedPlayerPath = Path.Combine(Path.Combine(ClientConfig.GetConfigDirectory(), "updates"), Path.Combine("player_cache", "VideoKioskSyncPlayer.exe"));
                if (File.Exists(cachedPlayerPath)) localExePath = cachedPlayerPath;
            }
            if (string.IsNullOrEmpty(localExePath))
            {
                string defaultExePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VideoKioskSyncPlayer.exe");
                if (!File.Exists(defaultExePath)) defaultExePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VideoKioskSync Player.exe");
                if (File.Exists(defaultExePath)) localExePath = defaultExePath;
            }

            string localVersion = DetectPackageVersion(localExePath);
            string chosenSource;   // "local" | "github"
            string chosenDelivery; // "lan" | "direct"
            string selectedLocalPath;
            GitHubReleaseInfo selectedGithubInfo;
            if (!ShowUpdateSourceModal(
                owner,
                targets.Count,
                allAndroidTv,
                localExePath,
                localVersion,
                out chosenSource,
                out chosenDelivery,
                out selectedLocalPath,
                out selectedGithubInfo))
            {
                return;
            }

            // Modo: cada player baixa direto do GitHub
            if (chosenSource == "github" && chosenDelivery == "direct")
            {
                await RunDirectGithubCheckAsync(
                    owner,
                    targets,
                    activeApiSnapshot,
                    isObserverSnapshot,
                    configSnapshot,
                    isActiveTotemFn,
                    getStatusKeyFn,
                    clearUploadStatesFn,
                    setStatusBadgeFn,
                    refreshTotemsUiFn,
                    showAlertFn,
                    isClosingFn);
                return;
            }

            string exePath = selectedLocalPath;
            string pkgVersion = DetectPackageVersion(exePath);
            string sha256Hex = null;
            string signatureBase64 = null;

            if (chosenSource == "github")
            {
                if (selectedGithubInfo == null)
                {
                    showAlertFn("Nenhuma release do GitHub carregada.", true, false);
                    return;
                }
                string assetUrl = allAndroidTv ? selectedGithubInfo.AndroidTvApkApiUrl : selectedGithubInfo.PlayerExeApiUrl;
                string assetSha = allAndroidTv ? selectedGithubInfo.AndroidTvSha256 : selectedGithubInfo.PlayerSha256;
                string assetSig = allAndroidTv ? selectedGithubInfo.AndroidTvSignature : selectedGithubInfo.PlayerSignature;
                string assetVer = allAndroidTv ? selectedGithubInfo.AndroidTvVersion : selectedGithubInfo.Version;
                string assetName = allAndroidTv
                    ? (!string.IsNullOrWhiteSpace(selectedGithubInfo.AndroidTvFile) ? Path.GetFileName(selectedGithubInfo.AndroidTvFile) : ("VKS-TV-v" + assetVer + ".apk"))
                    : "VideoKioskSyncPlayer.exe";

                if (string.IsNullOrWhiteSpace(assetUrl))
                {
                    showAlertFn("A release mais recente no GitHub não contém pacote compatível para este tipo de player.", true, false);
                    return;
                }

                string cacheDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Path.Combine("VideoKioskSync", "ota-cache"));
                showAlertFn(string.Format("Baixando v{0} do GitHub para cache local...", assetVer), false, true);

                string stagedPath = null;
                string dlErr = null;
                bool dlOk = await Task.Run(() => SharedGitHubUpdateService.DownloadAndVerifyAsset(
                    cacheDir,
                    "VKS-Remote/" + AppInfo.Version,
                    assetUrl,
                    assetSha,
                    assetSig,
                    assetName,
                    out stagedPath,
                    out dlErr));
                if (!dlOk || string.IsNullOrEmpty(stagedPath))
                {
                    showAlertFn(dlErr ?? "Falha ao baixar atualização do GitHub.", true, false);
                    return;
                }

                exePath = stagedPath;
                pkgVersion = !string.IsNullOrWhiteSpace(assetVer) ? assetVer : DetectPackageVersion(stagedPath);
                sha256Hex = (assetSha ?? string.Empty).Trim().ToLowerInvariant();
                signatureBase64 = (assetSig ?? string.Empty).Trim();
            }
            else
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                {
                    showAlertFn("Nenhum arquivo local de atualização selecionado.", true, false);
                    return;
                }
                try
                {
                    sha256Hex = await Task.Run(() => ComputeFileSha256Hex(exePath));
                }
                catch (Exception ex)
                {
                    showAlertFn("Erro ao ler arquivo de atualização: " + ex.Message, true, false);
                    return;
                }
                signatureBase64 = await Task.Run(() => TryFindSignatureForExe(exePath, sha256Hex));
                if (string.IsNullOrEmpty(signatureBase64) && !string.IsNullOrEmpty(AppInfo.EffectiveOtaPublicKeyXml))
                {
                    var warnRes = UiStyles.ShowThemedMessage(
                        owner,
                        "Não foi encontrada a assinatura digital OTA (manifest.json) correspondente a este arquivo.\n\nPlayers atualizados exigem assinatura digital válida e podem rejeitar o pacote (HTTP 403). Deseja tentar enviar mesmo assim?",
                        "Assinatura Digital OTA Ausente",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (warnRes != MessageBoxResult.Yes)
                    {
                        return;
                    }
                }
            }

            showAlertFn(string.Format("Enviando atualização ({0}) para {1} player(s)...", pkgVersion, targets.Count), false, true);
            clearUploadStatesFn();
            refreshTotemsUiFn();

            string clientNameSnapshot = configSnapshot != null ? configSnapshot.ClientName : "Usuario";
            bool[] successes = new bool[targets.Count];
            string[] lines = new string[targets.Count];
            bool activeUpdated = false;

            var tasks = new List<Task>();
            for (int i = 0; i < targets.Count; i++)
            {
                int idx = i;
                var entry = targets[i];
                bool isActive = isActiveTotemFn(entry);
                if (isActive) activeUpdated = true;

                tasks.Add(Task.Run(() =>
                {
                    string targetName = !string.IsNullOrEmpty(entry.TotemName) ? entry.TotemName : entry.LastKnownIp;
                    string statusKey = getStatusKeyFn(entry);
                    SyncApiClient clientToUse = null;
                    bool createdTemp = false;

                    try
                    {
                        if (isActive && activeApiSnapshot != null && !isObserverSnapshot)
                        {
                            clientToUse = activeApiSnapshot;
                        }
                        else
                        {
                            var tempCfg = new ClientConfig
                            {
                                PairedTotemId = entry.TotemId,
                                PairedTotemName = entry.TotemName,
                                LastKnownIp = entry.LastKnownIp,
                                HttpPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort,
                                AuthToken = entry.AuthToken,
                                ServerProofKey = entry.ServerProofKey,
                                CertFingerprint = entry.CertFingerprint,
                                ClientName = clientNameSnapshot
                            };
                            clientToUse = new SyncApiClient(tempCfg);
                            createdTemp = true;
                        }

                        if (!clientToUse.HasValidSession || createdTemp)
                        {
                            bool isReadOnly;
                            string activeOp;
                            string sErr;
                            if (!clientToUse.AcquireSession(out isReadOnly, out activeOp, out sErr))
                            {
                                setStatusBadgeFn(statusKey, "Falhou", true, false);
                                lines[idx] = string.Format("• {0}: Falhou ({1})", targetName, sErr ?? "Offline ou sem sessão.");
                                return;
                            }
                            if (isReadOnly)
                            {
                                try { clientToUse.ReleaseSession(); } catch { }
                                setStatusBadgeFn(statusKey, "Ocupado", true, false);
                                lines[idx] = string.Format("• {0}: Bloqueado (em uso por {1}).", targetName, activeOp ?? "outro operador");
                                return;
                            }
                        }

                        InfoResponse beforeInfo;
                        string infoErr;
                        bool gotBeforeInfo = clientToUse.TestConnection(out beforeInfo, out infoErr, 2000);
                        string prevInstanceId = beforeInfo != null ? (beforeInfo.ProcessInstanceId ?? string.Empty) : string.Empty;
                        string prevVersion = beforeInfo != null ? (beforeInfo.Version ?? string.Empty) : string.Empty;
                        if (gotBeforeInfo && beforeInfo != null && string.IsNullOrEmpty(prevInstanceId))
                        {
                            string legacyMsg = string.Format(
                                "Versão antiga ({0}) sem suporte a atualização remota. Atualize manualmente uma vez.",
                                string.IsNullOrEmpty(prevVersion) ? "legada" : prevVersion);
                            setStatusBadgeFn(statusKey, "Incompatível", true, false);
                            lines[idx] = string.Format("• {0}: {1}", targetName, legacyMsg);
                            return;
                        }

                        setStatusBadgeFn(statusKey, "Enviando...", false, false);

                        string uploadErr;
                        bool uploaded = clientToUse.UploadPlayerUpdate(exePath, sha256Hex, pkgVersion, signatureBase64, out uploadErr, pct =>
                        {
                            setStatusBadgeFn(statusKey, string.Format("{0}%", pct), false, false);
                        });

                        if (!uploaded)
                        {
                            setStatusBadgeFn(statusKey, "Falhou", true, false);
                            lines[idx] = string.Format("• {0}: Falhou no envio ({1})", targetName, uploadErr ?? "Erro desconhecido.");
                            return;
                        }

                        setStatusBadgeFn(statusKey, "Reiniciando...", false, false);

                        InfoResponse afterInfo = null;
                        bool restarted = false;
                        var deadline = DateTime.UtcNow.AddSeconds(120);
                        int pollAttempt = 0;
                        Thread.Sleep(1200);
                        while (DateTime.UtcNow < deadline && !isClosingFn())
                        {
                            pollAttempt++;
                            string pollErr;
                            InfoResponse cand;
                            if (clientToUse.TestConnection(out cand, out pollErr, 3000) && cand != null)
                            {
                                bool hasPrevInstance = !string.IsNullOrEmpty(prevInstanceId);
                                bool instanceChanged = !string.IsNullOrEmpty(cand.ProcessInstanceId) &&
                                    !string.Equals(cand.ProcessInstanceId, prevInstanceId, StringComparison.Ordinal);
                                bool hasResult = !string.IsNullOrEmpty(cand.LastUpdateStatus);
                                bool isRestarted = hasPrevInstance ? instanceChanged : (instanceChanged || hasResult);
                                if (isRestarted)
                                {
                                    afterInfo = cand;
                                    restarted = true;
                                    break;
                                }
                            }
                            else if (pollAttempt % 3 == 2)
                            {
                                // Fallback: se o Player reiniciou em porta padrão ou adjacente (ex.: 48900..48902), sonda
                                int baseP = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort;
                                var candidatePorts = new List<int>();
                                if (baseP != AppInfo.DefaultHttpPort) candidatePorts.Add(AppInfo.DefaultHttpPort);
                                for (int delta = 1; delta <= 3; delta++)
                                {
                                    int p = baseP + delta;
                                    if (p <= 65535 && !candidatePorts.Contains(p)) candidatePorts.Add(p);
                                }
                                for (int ci = 0; ci < candidatePorts.Count; ci++)
                                {
                                    int probePort = candidatePorts[ci];
                                    var probeCfg = new ClientConfig
                                    {
                                        PairedTotemId = entry.TotemId,
                                        PairedTotemName = entry.TotemName,
                                        LastKnownIp = entry.LastKnownIp,
                                        HttpPort = probePort,
                                        AuthToken = entry.AuthToken,
                                        ServerProofKey = entry.ServerProofKey,
                                        CertFingerprint = entry.CertFingerprint,
                                        ClientName = clientNameSnapshot
                                    };
                                    var probeClient = new SyncApiClient(probeCfg);
                                    InfoResponse probeCand;
                                    string probeErr;
                                    if (probeClient.TestConnection(out probeCand, out probeErr, 1200) && probeCand != null)
                                    {
                                        bool sameTotem = string.IsNullOrEmpty(entry.TotemId) ||
                                            string.Equals(probeCand.TotemId, entry.TotemId, StringComparison.OrdinalIgnoreCase);
                                        bool hasPrevInstance = !string.IsNullOrEmpty(prevInstanceId);
                                        bool instChanged = !string.IsNullOrEmpty(probeCand.ProcessInstanceId) &&
                                            !string.Equals(probeCand.ProcessInstanceId, prevInstanceId, StringComparison.Ordinal);
                                        bool probeRestarted = hasPrevInstance ? instChanged : (instChanged || !string.IsNullOrEmpty(probeCand.LastUpdateStatus));
                                        if (sameTotem && probeRestarted)
                                        {
                                            entry.HttpPort = probePort;
                                            if (isActive && configSnapshot != null)
                                            {
                                                configSnapshot.HttpPort = probePort;
                                            }
                                            if (configSnapshot != null && configSnapshot.SavedTotems != null) configSnapshot.Save();
                                            clientToUse = probeClient;
                                            createdTemp = true;
                                            afterInfo = probeCand;
                                            restarted = true;
                                            break;
                                        }
                                    }
                                }
                                if (restarted) break;
                            }
                            Thread.Sleep(600);
                        }

                        if (!restarted || afterInfo == null)
                        {
                            setStatusBadgeFn(statusKey, "Sem resposta", true, false);
                            lines[idx] = string.Format("• {0}: Sem resposta após reinício (120s).", targetName);
                            return;
                        }

                        if (string.Equals(afterInfo.LastUpdateStatus, "failed", StringComparison.OrdinalIgnoreCase))
                        {
                            string failReason = !string.IsNullOrEmpty(afterInfo.LastUpdateError)
                                ? afterInfo.LastUpdateError
                                : "Falha ao iniciar nova versão (rollback aplicado).";
                            setStatusBadgeFn(statusKey, "Falhou", true, false);
                            lines[idx] = string.Format("• {0}: Falhou e manteve v{1} ({2})", targetName, afterInfo.Version ?? prevVersion, failReason);
                            return;
                        }

                        string newVer = !string.IsNullOrEmpty(afterInfo.Version) ? afterInfo.Version : prevVersion;
                        if (!string.IsNullOrEmpty(pkgVersion) && !string.IsNullOrEmpty(newVer) &&
                            AppInfo.CompareVersions(pkgVersion, newVer) > 0)
                        {
                            bool isTvTarget = !string.IsNullOrEmpty(exePath) && exePath.EndsWith(".apk", StringComparison.OrdinalIgnoreCase);
                            setStatusBadgeFn(statusKey, "Não atualizou", true, false);
                            lines[idx] = isTvTarget
                                ? string.Format("• {0}: A versão permaneceu {1} (esperava {2}). Confirme a instalação na tela da TV e verifique a permissão \"Instalar apps desconhecidos\".", targetName, newVer, pkgVersion)
                                : string.Format("• {0}: A versão permaneceu {1} (esperava {2}).", targetName, newVer, pkgVersion);
                            return;
                        }

                        successes[idx] = true;
                        setStatusBadgeFn(statusKey, "Atualizado", false, true);
                        lines[idx] = string.Format("• {0}: Atualizado com sucesso ({1} → {2})", targetName, string.IsNullOrEmpty(prevVersion) ? "?" : prevVersion, newVer);

                        // Envia também cópia assinada do VKS Remote atual para o cache do Player (best-effort)
                        try
                        {
                            string remoteExe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                            if (!string.IsNullOrEmpty(remoteExe) && File.Exists(remoteExe))
                            {
                                string remoteSha = ComputeFileSha256Hex(remoteExe);
                                string remoteSig = TryFindSignatureForRemoteExe(remoteExe, remoteSha);
                                if (!string.IsNullOrEmpty(remoteSig) || string.IsNullOrEmpty(AppInfo.EffectiveOtaPublicKeyXml))
                                {
                                    bool rRo;
                                    string rOp, rErr;
                                    if (clientToUse.AcquireSession(out rRo, out rOp, out rErr) && !rRo)
                                    {
                                        string cacheErr;
                                        clientToUse.UploadRemotePackageCache(remoteExe, remoteSha, AppInfo.Version, remoteSig, out cacheErr);
                                        if (createdTemp)
                                        {
                                            try { clientToUse.ReleaseSession(); } catch { }
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    catch (Exception ex)
                    {
                        setStatusBadgeFn(statusKey, "Falhou", true, false);
                        lines[idx] = string.Format("• {0}: Erro ({1})", targetName, ex.Message);
                    }
                    finally
                    {
                        if (createdTemp && clientToUse != null)
                        {
                            try { clientToUse.ReleaseSession(); } catch { }
                        }
                    }
                }));
            }

            await Task.WhenAll(tasks.ToArray());
            if (isClosingFn()) return;

            int okCount = 0;
            int failCount = 0;
            for (int i = 0; i < successes.Length; i++)
            {
                if (successes[i]) okCount++;
                else failCount++;
            }

            if (activeUpdated && onActiveUpdatedFn != null)
            {
                onActiveUpdatedFn();
            }

            string summary = string.Join("\n", lines);
            if (failCount == 0)
            {
                showAlertFn(string.Format("{0} VKS Player(s) atualizado(s) com sucesso!", okCount), false, true);
                UiStyles.ShowThemedMessage(owner, summary, "Atualização Concluída com Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                showAlertFn(string.Format("Atualização finalizada: {0} sucesso(s), {1} falha(s).", okCount, failCount), true, false);
                UiStyles.ShowThemedMessage(owner, summary, "Resultado da Atualização Remota", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static string DetectPackageVersion(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return string.Empty;
            if (filePath.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
            {
                string fileName = Path.GetFileNameWithoutExtension(filePath);
                var m = System.Text.RegularExpressions.Regex.Match(fileName, @"v?(\d+\.\d+(?:\.\d+)*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return m.Success ? m.Groups[1].Value : "update";
            }
            try
            {
                var fvi = FileVersionInfo.GetVersionInfo(filePath);
                if (!string.IsNullOrEmpty(fvi.ProductVersion)) return fvi.ProductVersion.Trim();
                if (!string.IsNullOrEmpty(fvi.FileVersion)) return fvi.FileVersion.Trim();
            }
            catch { }
            return AppInfo.Version;
        }

        private static bool ShowUpdateSourceModal(
            Window owner,
            int targetCount,
            bool allAndroidTv,
            string initialLocalPath,
            string initialLocalVersion,
            out string chosenSource,
            out string chosenDelivery,
            out string selectedLocalPath,
            out GitHubReleaseInfo selectedGithubInfo)
        {
            chosenSource = "local";
            chosenDelivery = "lan";
            selectedLocalPath = initialLocalPath;
            selectedGithubInfo = null;

            string currentLocalPath = initialLocalPath;
            string currentLocalVer = initialLocalVersion;
            GitHubReleaseInfo loadedGithub = null;
            bool accepted = false;
            bool closed = false;

            var dlg = new Window
            {
                Title = allAndroidTv ? "Atualizar VKS TV" : "Atualizar VKS Player",
                Width = 490,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            dlg.Closed += (s, e) => { closed = true; };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            root.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = string.Format("Escolha a origem e o modo de entrega para atualizar {0} player(s):", targetCount),
                FontSize = 12.5,
                Foreground = Theme.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });

            // Origem
            root.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "ORIGEM DO PACOTE",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var radLocal = new System.Windows.Controls.RadioButton
            {
                GroupName = "Ota_Source",
                Content = "Usar arquivo local (offline / pasta do Remote)",
                IsChecked = !string.IsNullOrEmpty(currentLocalPath),
                Foreground = Theme.TextPrimary,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4)
            };
            root.Children.Add(radLocal);

            var localInfoRow = new System.Windows.Controls.DockPanel { Margin = new Thickness(20, 0, 0, 8) };
            var btnBrowse = UiStyles.CreateGhostButton("Procurar...", 24);
            btnBrowse.FontSize = 10.5;
            btnBrowse.Padding = new Thickness(8, 0, 8, 0);
            System.Windows.Controls.DockPanel.SetDock(btnBrowse, System.Windows.Controls.Dock.Right);
            localInfoRow.Children.Add(btnBrowse);

            var lblLocalInfo = new System.Windows.Controls.TextBlock
            {
                Text = !string.IsNullOrEmpty(currentLocalPath)
                    ? string.Format("{0}  (v{1})", Path.GetFileName(currentLocalPath), currentLocalVer)
                    : "Nenhum arquivo local encontrado.",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            localInfoRow.Children.Add(lblLocalInfo);
            root.Children.Add(localInfoRow);

            var radGithub = new System.Windows.Controls.RadioButton
            {
                GroupName = "Ota_Source",
                Content = "Buscar no GitHub (Internet — release mais recente)",
                IsChecked = string.IsNullOrEmpty(currentLocalPath),
                Foreground = Theme.TextPrimary,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 4)
            };
            root.Children.Add(radGithub);

            var lblGithubInfo = new System.Windows.Controls.TextBlock
            {
                Text = "Selecione esta opção para consultar a release mais recente no GitHub.",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(20, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap
            };
            root.Children.Add(lblGithubInfo);

            // Modo de entrega (quando GitHub)
            var deliveryBox = new System.Windows.Controls.Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 14)
            };
            var delStack = new System.Windows.Controls.StackPanel();
            delStack.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "COMO ENTREGAR AOS PLAYERS (QUANDO GITHUB)",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 5)
            });
            var radLan = new System.Windows.Controls.RadioButton
            {
                GroupName = "Ota_Delivery",
                Content = "Remote baixa uma vez e envia pela rede LAN (recomendado)",
                IsChecked = true,
                Foreground = Theme.TextPrimary,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 4)
            };
            var radDirect = new System.Windows.Controls.RadioButton
            {
                GroupName = "Ota_Delivery",
                Content = "Cada player baixa direto da internet (GitHub)",
                Foreground = Theme.TextPrimary,
                FontSize = 11.5
            };
            delStack.Children.Add(radLan);
            delStack.Children.Add(radDirect);
            deliveryBox.Child = delStack;
            root.Children.Add(deliveryBox);

            // Footer buttons
            var btnRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.MinWidth = 84;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };
            btnRow.Children.Add(btnCancel);

            var btnConfirm = UiStyles.CreatePrimaryButton("Atualizar Agora", 28, UiStyles.IconUpload);
            btnConfirm.MinWidth = 130;
            btnConfirm.IsDefault = true;
            btnRow.Children.Add(btnConfirm);
            root.Children.Add(btnRow);

            bool checkingGithub = false;
            Action updateUiState = () =>
            {
                bool useGh = radGithub.IsChecked == true;
                deliveryBox.IsEnabled = useGh;
                deliveryBox.Opacity = useGh ? 1.0 : 0.45;
                btnBrowse.IsEnabled = !useGh;
                if (!useGh)
                {
                    btnConfirm.IsEnabled = !string.IsNullOrEmpty(currentLocalPath) && File.Exists(currentLocalPath);
                }
                else
                {
                    bool direct = radDirect.IsChecked == true;
                    btnConfirm.IsEnabled = direct || (!checkingGithub && loadedGithub != null);
                }
            };

            Action queryGithub = () =>
            {
                if (checkingGithub || loadedGithub != null) return;
                checkingGithub = true;
                lblGithubInfo.Text = "Consultando GitHub Releases...";
                lblGithubInfo.Foreground = Theme.TextMutedBrush;
                updateUiState();
                Task.Run(() =>
                {
                    GitHubReleaseInfo info;
                    string err;
                    bool ok = SharedGitHubUpdateService.CheckLatestRelease("VKS-Remote/" + AppInfo.Version, out info, out err);
                    dlg.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        checkingGithub = false;
                        if (closed) return;
                        if (ok && info != null)
                        {
                            loadedGithub = info;
                            string ver = allAndroidTv ? info.AndroidTvVersion : info.Version;
                            bool hasAsset = allAndroidTv ? !string.IsNullOrWhiteSpace(info.AndroidTvApkApiUrl) : !string.IsNullOrWhiteSpace(info.PlayerExeApiUrl);
                            if (hasAsset && !string.IsNullOrWhiteSpace(ver))
                            {
                                lblGithubInfo.Text = string.Format("Release encontrada: {0}  (versão {1})", info.TagName, ver);
                                lblGithubInfo.Foreground = Theme.SuccessBrush;
                            }
                            else
                            {
                                lblGithubInfo.Text = string.Format("Release {0} encontrada, mas sem pacote {1}.", info.TagName, allAndroidTv ? "APK VKS TV" : "Windows Player");
                                lblGithubInfo.Foreground = Theme.WarningBrush;
                            }
                        }
                        else
                        {
                            lblGithubInfo.Text = err ?? "Falha ao consultar GitHub.";
                            lblGithubInfo.Foreground = Theme.DangerBrush;
                        }
                        updateUiState();
                    }));
                });
            };

            radLocal.Checked += (s, e) => updateUiState();
            radGithub.Checked += (s, e) => { updateUiState(); queryGithub(); };
            radLan.Checked += (s, e) => updateUiState();
            radDirect.Checked += (s, e) => updateUiState();

            btnBrowse.Click += (s, e) =>
            {
                var ofd = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Selecionar pacote de atualização (EXE ou APK)",
                    Filter = "Pacotes VKS Player (*.exe;*.apk)|*.exe;*.apk|Executável Windows (*.exe)|*.exe|Pacote Android TV (*.apk)|*.apk",
                    Multiselect = false
                };
                if (ofd.ShowDialog(dlg) == true && !string.IsNullOrEmpty(ofd.FileName) && File.Exists(ofd.FileName))
                {
                    currentLocalPath = ofd.FileName;
                    currentLocalVer = DetectPackageVersion(currentLocalPath);
                    lblLocalInfo.Text = string.Format("{0}  (v{1})", Path.GetFileName(currentLocalPath), currentLocalVer);
                    radLocal.IsChecked = true;
                    updateUiState();
                }
            };

            btnConfirm.Click += (s, e) =>
            {
                accepted = true;
                dlg.DialogResult = true;
                dlg.Close();
            };

            updateUiState();
            if (radGithub.IsChecked == true) queryGithub();

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();

            if (!accepted) return false;
            chosenSource = radGithub.IsChecked == true ? "github" : "local";
            chosenDelivery = radDirect.IsChecked == true ? "direct" : "lan";
            selectedLocalPath = currentLocalPath;
            selectedGithubInfo = loadedGithub;
            return true;
        }

        private static async Task RunDirectGithubCheckAsync(
            Window owner,
            List<SavedTotemEntry> targets,
            SyncApiClient activeApi,
            bool isObserverMode,
            ClientConfig configSnapshot,
            Func<SavedTotemEntry, bool> isActiveTotemFn,
            Func<SavedTotemEntry, string> getStatusKeyFn,
            Action clearUploadStatesFn,
            Action<string, string, bool, bool> setStatusBadgeFn,
            Action refreshTotemsUiFn,
            Action<string, bool, bool> showAlertFn,
            Func<bool> isClosingFn)
        {
            showAlertFn(string.Format("Solicitando atualização direta via GitHub em {0} player(s)...", targets.Count), false, true);
            clearUploadStatesFn();
            refreshTotemsUiFn();

            string clientNameSnapshot = configSnapshot != null ? configSnapshot.ClientName : "Usuario";
            bool[] successes = new bool[targets.Count];
            string[] lines = new string[targets.Count];

            var tasks = new List<Task>();
            for (int i = 0; i < targets.Count; i++)
            {
                int idx = i;
                var entry = targets[i];
                bool isActive = isActiveTotemFn(entry);
                string statusKey = getStatusKeyFn(entry);
                string targetName = !string.IsNullOrEmpty(entry.TotemName) ? entry.TotemName : entry.LastKnownIp;

                tasks.Add(Task.Run(() =>
                {
                    SyncApiClient clientToUse = null;
                    bool createdTemp = false;
                    try
                    {
                        if (isActive && activeApi != null && !isObserverMode)
                        {
                            clientToUse = activeApi;
                        }
                        else
                        {
                            var tempCfg = new ClientConfig
                            {
                                PairedTotemId = entry.TotemId,
                                PairedTotemName = entry.TotemName,
                                LastKnownIp = entry.LastKnownIp,
                                HttpPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort,
                                AuthToken = entry.AuthToken,
                                ServerProofKey = entry.ServerProofKey,
                                CertFingerprint = entry.CertFingerprint,
                                ClientName = clientNameSnapshot
                            };
                            clientToUse = new SyncApiClient(tempCfg);
                            createdTemp = true;
                        }

                        if (!clientToUse.HasValidSession || createdTemp)
                        {
                            bool isRo;
                            string activeOp, sErr;
                            if (!clientToUse.AcquireSession(out isRo, out activeOp, out sErr) || isRo)
                            {
                                setStatusBadgeFn(statusKey, "Falhou", true, false);
                                lines[idx] = string.Format("• {0}: {1}", targetName, isRo ? "Em uso por " + (activeOp ?? "outro operador") : (sErr ?? "Offline"));
                                return;
                            }
                        }

                        string msg, err;
                        if (clientToUse.TriggerGithubUpdateCheck(out msg, out err))
                        {
                            successes[idx] = true;
                            setStatusBadgeFn(statusKey, "GitHub...", false, true);
                            lines[idx] = string.Format("• {0}: {1}", targetName, msg);
                        }
                        else
                        {
                            setStatusBadgeFn(statusKey, "Falhou", true, false);
                            lines[idx] = string.Format("• {0}: {1}", targetName, err ?? "Falha ao solicitar verificação no GitHub.");
                        }
                    }
                    catch (Exception ex)
                    {
                        setStatusBadgeFn(statusKey, "Falhou", true, false);
                        lines[idx] = string.Format("• {0}: Erro ({1})", targetName, ex.Message);
                    }
                    finally
                    {
                        if (createdTemp && clientToUse != null)
                        {
                            try { clientToUse.ReleaseSession(); } catch { }
                        }
                    }
                }));
            }

            await Task.WhenAll(tasks.ToArray());
            if (isClosingFn()) return;

            int okCount = 0;
            for (int i = 0; i < successes.Length; i++) if (successes[i]) okCount++;
            string summary = string.Join("\n", lines);
            UiStyles.ShowThemedMessage(
                owner,
                summary,
                okCount == targets.Count ? "Verificação no GitHub Iniciada" : "Resultado da Solicitação",
                MessageBoxButton.OK,
                okCount == targets.Count ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
    }
}
