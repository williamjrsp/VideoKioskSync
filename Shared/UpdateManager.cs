using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace VideoKioskSync
{
    public enum UpdateState
    {
        Idle = 0,
        Checking = 1,
        UpToDate = 2,
        Downloading = 3,
        Ready = 4,
        Error = 5
    }

    public delegate bool CheckReleaseDelegate(out GitHubReleaseInfo info, out string error);
    public delegate bool DownloadAssetDelegate(
        string assetApiUrl,
        string expectedSha256Hex,
        string expectedSignatureBase64,
        string targetFileName,
        out string stagedPath,
        out string error);

    /// <summary>
    /// Gerenciador compartilhado de Software Update (padrão VS Code / Discord / Chrome).
    /// Verifica e baixa em segundo plano com validação SHA-256 + RSA-SHA256,
    /// sem interromper o usuário até que ele clique em "Reiniciar e atualizar".
    /// </summary>
    public sealed class UpdateManager : IDisposable
    {
        public static readonly TimeSpan InitialCheckDelay = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan PeriodicCheckInterval = TimeSpan.FromHours(6);
        public const int MaxManualChecksPerHour = 3;
        public static readonly TimeSpan ManualCheckWindow = TimeSpan.FromHours(1);

        private readonly bool _isPlayer;
        private readonly string _updatesDir;
        private readonly string _userAgent;
        private readonly Func<bool> _getAutoCheckEnabled;
        private readonly Action<Action> _dispatchToUi;
        private readonly object _rateLimitLock = new object();
        private readonly List<DateTime> _manualCheckHistoryUtc = new List<DateTime>();

        private DispatcherTimer _initialTimer;
        private DispatcherTimer _periodicTimer;
        private bool _isDisposed;
        private bool _isBusy;

        public CheckReleaseDelegate CheckReleaseOverride { get; set; }
        public DownloadAssetDelegate DownloadAssetOverride { get; set; }
        public string CurrentVersionOverride { get; set; }
        public Func<DateTime> UtcNowOverride { get; set; }

        public UpdateState State { get; private set; }
        public GitHubReleaseInfo LatestRelease { get; private set; }
        public string StagedExePath { get; private set; }
        public string StagedCompanionExePath { get; private set; }
        public DateTime? LastCheckedLocal { get; private set; }
        public string StatusMessage { get; private set; }
        public string ErrorMessage { get; private set; }

        public event Action StateChanged;

        public string CurrentVersion
        {
            get { return !string.IsNullOrEmpty(CurrentVersionOverride) ? CurrentVersionOverride : AppInfo.Version; }
        }

        public string LastCheckedText
        {
            get { return LastCheckedLocal.HasValue ? LastCheckedLocal.Value.ToString("HH:mm") : string.Empty; }
        }

        public bool IsUpdateReady
        {
            get
            {
                return State == UpdateState.Ready &&
                       LatestRelease != null &&
                       !string.IsNullOrEmpty(StagedExePath) &&
                       File.Exists(StagedExePath);
            }
        }

        public bool HasNewerRelease
        {
            get
            {
                return LatestRelease != null &&
                       SharedGitHubUpdateService.IsNewerVersion(LatestRelease.Version, CurrentVersion);
            }
        }

        public string StagedCompanionVersion
        {
            get
            {
                if (LatestRelease == null || string.IsNullOrEmpty(StagedCompanionExePath) || !File.Exists(StagedCompanionExePath))
                    return string.Empty;
                return LatestRelease.Version ?? string.Empty;
            }
        }

        public UpdateManager(
            bool isPlayer,
            string updatesDir,
            Func<bool> getAutoCheckEnabled,
            Action<Action> dispatchToUi,
            Func<DateTime> utcNowOverride = null)
        {
            _isPlayer = isPlayer;
            _updatesDir = updatesDir;
            _userAgent = (isPlayer ? "VideoKioskSync-Player/" : "VideoKioskSync-Remote/") + AppInfo.Version;
            _getAutoCheckEnabled = getAutoCheckEnabled;
            _dispatchToUi = dispatchToUi;
            UtcNowOverride = utcNowOverride;
            State = UpdateState.Idle;
            StatusMessage = "Ainda não verificado.";
            ErrorMessage = string.Empty;
            LoadManualCheckHistory();
            CleanupUpdatesDirectory(_updatesDir, null);
        }

        private DateTime GetUtcNow()
        {
            return UtcNowOverride != null ? UtcNowOverride() : DateTime.UtcNow;
        }

        private string GetCheckHistoryPath()
        {
            return string.IsNullOrEmpty(_updatesDir) ? null : Path.Combine(_updatesDir, "check_history.json");
        }

        private void LoadManualCheckHistory()
        {
            lock (_rateLimitLock)
            {
                _manualCheckHistoryUtc.Clear();
                string path = GetCheckHistoryPath();
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                try
                {
                    var js = new JavaScriptSerializer();
                    var raw = js.Deserialize<List<long>>(File.ReadAllText(path));
                    if (raw == null) return;
                    DateTime now = GetUtcNow();
                    for (int i = 0; i < raw.Count; i++)
                    {
                        try
                        {
                            var dt = new DateTime(raw[i], DateTimeKind.Utc);
                            if ((now - dt) < ManualCheckWindow && dt <= now.AddMinutes(1))
                            {
                                _manualCheckHistoryUtc.Add(dt);
                            }
                        }
                        catch { }
                    }
                    _manualCheckHistoryUtc.Sort();
                }
                catch { }
            }
        }

        private void SaveManualCheckHistoryLocked()
        {
            string path = GetCheckHistoryPath();
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var ticks = new List<long>(_manualCheckHistoryUtc.Count);
                for (int i = 0; i < _manualCheckHistoryUtc.Count; i++)
                {
                    ticks.Add(_manualCheckHistoryUtc[i].ToUniversalTime().Ticks);
                }
                var js = new JavaScriptSerializer();
                File.WriteAllText(path, js.Serialize(ticks));
            }
            catch { }
        }

        public bool TryConsumeManualCheckSlot(out int retryAfterMinutes)
        {
            retryAfterMinutes = 0;
            lock (_rateLimitLock)
            {
                DateTime now = GetUtcNow();
                _manualCheckHistoryUtc.RemoveAll(dt => (now - dt) >= ManualCheckWindow);
                if (_manualCheckHistoryUtc.Count >= MaxManualChecksPerHour)
                {
                    _manualCheckHistoryUtc.Sort();
                    TimeSpan remaining = ManualCheckWindow - (now - _manualCheckHistoryUtc[0]);
                    int mins = (int)Math.Ceiling(remaining.TotalMinutes);
                    retryAfterMinutes = mins < 1 ? 1 : mins;
                    return false;
                }
                _manualCheckHistoryUtc.Add(now);
                SaveManualCheckHistoryLocked();
                return true;
            }
        }

        public int RemainingManualChecksThisHour
        {
            get
            {
                lock (_rateLimitLock)
                {
                    DateTime now = GetUtcNow();
                    _manualCheckHistoryUtc.RemoveAll(dt => (now - dt) >= ManualCheckWindow);
                    int left = MaxManualChecksPerHour - _manualCheckHistoryUtc.Count;
                    return left < 0 ? 0 : left;
                }
            }
        }

        /// <summary>
        /// Garante que a pasta de updates nunca acumule arquivos: remove temporários,
        /// scripts/updaters antigos e mantém apenas 1 versão anterior/staged por pasta.
        /// </summary>
        public static void CleanupUpdatesDirectory(string updatesDir, string keepFilePath)
        {
            if (string.IsNullOrEmpty(updatesDir) || !Directory.Exists(updatesDir)) return;
            try
            {
                string keepFull = !string.IsNullOrEmpty(keepFilePath) ? Path.GetFullPath(keepFilePath) : null;

                // Remove arquivos temporários e resíduos conhecidos
                string[] tempPatterns = new string[] {
                    "dl_*.tmp",
                    "*.tmp",
                    "gh_*",
                    "vks_updater_*.exe",
                    "vks_*update_*.ps1",
                    "vks_player_staged_*.exe",
                    "vks_remote_staged_*.exe"
                };
                for (int p = 0; p < tempPatterns.Length; p++)
                {
                    string[] tempFiles = Directory.GetFiles(updatesDir, tempPatterns[p]);
                    for (int i = 0; i < tempFiles.Length; i++)
                    {
                        try
                        {
                            string f = tempFiles[i];
                            if (keepFull != null && string.Equals(Path.GetFullPath(f), keepFull, StringComparison.OrdinalIgnoreCase))
                                continue;
                            File.Delete(f);
                        }
                        catch { }
                    }
                }

                // Na pasta principal, mantém no máximo 1 executável (.exe) - o mais recente ou keepFilePath
                KeepAtMostOneExeInFolder(updatesDir, keepFull);

                // Em subpastas de cache (player_cache / remote_cache), mantém no máximo 1 executável (.exe)
                string[] cacheDirs = new string[] {
                    Path.Combine(updatesDir, "player_cache"),
                    Path.Combine(updatesDir, "remote_cache")
                };
                for (int c = 0; c < cacheDirs.Length; c++)
                {
                    if (Directory.Exists(cacheDirs[c]))
                    {
                        string[] subTmp = Directory.GetFiles(cacheDirs[c], "*.tmp");
                        for (int i = 0; i < subTmp.Length; i++)
                        {
                            try { File.Delete(subTmp[i]); } catch { }
                        }
                        KeepAtMostOneExeInFolder(cacheDirs[c], null);
                    }
                }
            }
            catch { }
        }

        private static void KeepAtMostOneExeInFolder(string folder, string keepFullPath)
        {
            try
            {
                string[] exes = Directory.GetFiles(folder, "*.exe");
                if (exes.Length <= 1) return;

                Array.Sort(exes, (a, b) =>
                {
                    try { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); }
                    catch { return 0; }
                });

                string retained = keepFullPath;
                if (string.IsNullOrEmpty(retained) ||
                    !string.Equals(Path.GetDirectoryName(retained), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase))
                {
                    retained = Path.GetFullPath(exes[0]);
                }

                for (int i = 0; i < exes.Length; i++)
                {
                    try
                    {
                        string full = Path.GetFullPath(exes[i]);
                        if (!string.Equals(full, retained, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Delete(full);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public void Start()
        {
            if (_isDisposed) return;

            if (_periodicTimer == null)
            {
                _periodicTimer = new DispatcherTimer { Interval = PeriodicCheckInterval };
                _periodicTimer.Tick += async (s, e) =>
                {
                    if (_isDisposed || !IsAutoCheckEnabled()) return;
                    await CheckAndDownloadAsync(false);
                };
            }

            UpdateScheduleState();

            if (IsAutoCheckEnabled() && _initialTimer == null)
            {
                _initialTimer = new DispatcherTimer { Interval = InitialCheckDelay };
                _initialTimer.Tick += async (s, e) =>
                {
                    _initialTimer.Stop();
                    if (_isDisposed || !IsAutoCheckEnabled()) return;
                    await CheckAndDownloadAsync(false);
                };
                _initialTimer.Start();
            }
        }

        public void UpdateScheduleState()
        {
            if (_isDisposed) return;
            bool enabled = IsAutoCheckEnabled();
            if (_periodicTimer != null)
            {
                if (enabled && !_periodicTimer.IsEnabled) _periodicTimer.Start();
                else if (!enabled && _periodicTimer.IsEnabled) _periodicTimer.Stop();
            }
            if (!enabled && _initialTimer != null && _initialTimer.IsEnabled)
            {
                _initialTimer.Stop();
            }
        }

        public bool IsAutoCheckEnabled()
        {
            if (_getAutoCheckEnabled == null) return true;
            try { return _getAutoCheckEnabled(); }
            catch { return true; }
        }

        public async Task CheckAndDownloadAsync(bool forceDownload, bool isManualCheck = false)
        {
            if (_isDisposed || _isBusy) return;

            if (isManualCheck)
            {
                int retryMin;
                if (!TryConsumeManualCheckSlot(out retryMin))
                {
                    // Limite atingido: não consulta o GitHub e não exibe aviso de limite ao usuário.
                    return;
                }
            }

            _isBusy = true;

            try
            {
                SetState(UpdateState.Checking, "Verificando atualizações...", string.Empty);

                GitHubReleaseInfo rel = null;
                string err = null;
                bool ok = await Task.Run(() =>
                {
                    if (CheckReleaseOverride != null) return CheckReleaseOverride(out rel, out err);
                    return SharedGitHubUpdateService.CheckLatestRelease(_userAgent, out rel, out err);
                });

                if (_isDisposed) return;
                LastCheckedLocal = DateTime.Now;

                if (!ok || rel == null)
                {
                    string msg = !string.IsNullOrWhiteSpace(err) ? err : "Falha ao verificar atualizações.";
                    SetState(UpdateState.Error, msg, msg);
                    return;
                }

                LatestRelease = rel;
                bool isNewer = SharedGitHubUpdateService.IsNewerVersion(rel.Version, CurrentVersion);

                // Se Remote, aproveita para manter o cache do Player atualizado em segundo plano
                if (!_isPlayer && !string.IsNullOrWhiteSpace(rel.PlayerExeApiUrl) && (isNewer || forceDownload))
                {
                    // Baixado junto abaixo após validar/baixar o próprio Remote
                }

                if (!isNewer && !forceDownload)
                {
                    StagedExePath = null;
                    CleanupUpdatesDirectory(_updatesDir, null);
                    // Se o cache local do Player já existe sem manifest.json (ex.: baixado por versão anterior), grava o manifesto com a assinatura
                    if (!_isPlayer && !string.IsNullOrWhiteSpace(rel.PlayerSha256) && !string.IsNullOrWhiteSpace(rel.PlayerSignature))
                    {
                        EnsureCompanionManifestIfMatching(Path.Combine(_updatesDir, "player_cache"), rel);
                    }
                    string upToDateMsg = string.Format("Você está atualizado • verificado às {0}", LastCheckedText);
                    SetState(UpdateState.UpToDate, upToDateMsg, string.Empty);
                    return;
                }

                string targetUrl = _isPlayer ? rel.PlayerExeApiUrl : rel.RemoteExeApiUrl;
                string targetSha = _isPlayer ? rel.PlayerSha256 : rel.RemoteSha256;
                string targetSig = _isPlayer ? rel.PlayerSignature : rel.RemoteSignature;
                string targetName = _isPlayer ? "staged_VideoKioskSyncPlayer.exe" : "staged_VideoKioskSyncRemote.exe";

                if (string.IsNullOrWhiteSpace(targetUrl))
                {
                    string missingMsg = string.Format("A release v{0} não contém o executável necessário.", rel.Version);
                    SetState(UpdateState.Error, missingMsg, missingMsg);
                    return;
                }

                SetState(UpdateState.Downloading, string.Format("Baixando atualização v{0}...", rel.Version), string.Empty);

                string staged = null;
                string dlErr = null;
                bool dlOk = await Task.Run(() =>
                {
                    if (DownloadAssetOverride != null)
                        return DownloadAssetOverride(targetUrl, targetSha, targetSig, targetName, out staged, out dlErr);
                    return SharedGitHubUpdateService.DownloadAndVerifyAsset(
                        _updatesDir,
                        _userAgent,
                        targetUrl,
                        targetSha,
                        targetSig,
                        targetName,
                        out staged,
                        out dlErr);
                });

                if (_isDisposed) return;

                if (!dlOk || string.IsNullOrEmpty(staged))
                {
                    string failMsg = !string.IsNullOrWhiteSpace(dlErr) ? dlErr : "Falha ao baixar ou validar atualização.";
                    SetState(UpdateState.Error, failMsg, failMsg);
                    return;
                }

                StagedExePath = staged;
                CleanupUpdatesDirectory(_updatesDir, staged);

                // Para o Remote: baixa também o Player assinado para distribuir aos totens pela rede local (best-effort)
                if (!_isPlayer && !string.IsNullOrWhiteSpace(rel.PlayerExeApiUrl))
                {
                    string playerCacheDir = Path.Combine(_updatesDir, "player_cache");
                    string companionStaged = null;
                    string companionErr = null;
                    bool compOk = await Task.Run(() =>
                    {
                        if (DownloadAssetOverride != null)
                            return DownloadAssetOverride(rel.PlayerExeApiUrl, rel.PlayerSha256, rel.PlayerSignature, "VideoKioskSyncPlayer.exe", out companionStaged, out companionErr);
                        return SharedGitHubUpdateService.DownloadAndVerifyAsset(
                            playerCacheDir,
                            _userAgent,
                            rel.PlayerExeApiUrl,
                            rel.PlayerSha256,
                            rel.PlayerSignature,
                            "VideoKioskSyncPlayer.exe",
                            out companionStaged,
                            out companionErr);
                    });
                    if (!_isDisposed && compOk && !string.IsNullOrEmpty(companionStaged))
                    {
                        SaveCompanionManifest(playerCacheDir, rel);
                        StagedCompanionExePath = companionStaged;
                    }
                }

                string readyMsg = isNewer
                    ? string.Format("v{0} pronta para instalar", rel.Version)
                    : string.Format("v{0} baixada (reinstalação pronta)", rel.Version);
                SetState(UpdateState.Ready, readyMsg, string.Empty);
            }
            catch (Exception ex)
            {
                if (!_isDisposed)
                {
                    string exMsg = "Erro ao verificar atualização: " + ex.Message;
                    SetState(UpdateState.Error, exMsg, exMsg);
                }
            }
            finally
            {
                _isBusy = false;
            }
        }

        private static void SaveCompanionManifest(string playerCacheDir, GitHubReleaseInfo rel)
        {
            if (string.IsNullOrEmpty(playerCacheDir) || rel == null) return;
            if (string.IsNullOrWhiteSpace(rel.PlayerSha256) || string.IsNullOrWhiteSpace(rel.PlayerSignature)) return;
            try
            {
                if (!Directory.Exists(playerCacheDir)) Directory.CreateDirectory(playerCacheDir);
                var payload = new Dictionary<string, object>
                {
                    { "version", rel.Version ?? string.Empty },
                    { "playerFile", "VideoKioskSyncPlayer.exe" },
                    { "playerSha256", rel.PlayerSha256.Trim() },
                    { "playerSignature", rel.PlayerSignature.Trim() }
                };
                string json = new JavaScriptSerializer().Serialize(payload);
                File.WriteAllText(Path.Combine(playerCacheDir, "manifest.json"), json, System.Text.Encoding.UTF8);
            }
            catch { }
        }

        private static void EnsureCompanionManifestIfMatching(string playerCacheDir, GitHubReleaseInfo rel)
        {
            if (string.IsNullOrEmpty(playerCacheDir) || rel == null) return;
            try
            {
                string cachedExe = Path.Combine(playerCacheDir, "VideoKioskSyncPlayer.exe");
                if (!File.Exists(cachedExe)) return;
                string manifestPath = Path.Combine(playerCacheDir, "manifest.json");
                if (File.Exists(manifestPath)) return;

                string actualSha = ComputeSha256Hex(cachedExe);
                if (!string.IsNullOrEmpty(actualSha) &&
                    string.Equals(actualSha.Trim(), rel.PlayerSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    SaveCompanionManifest(playerCacheDir, rel);
                }
            }
            catch { }
        }

        private static string ComputeSha256Hex(string filePath)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new System.Text.StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private void SetState(UpdateState state, string statusMessage, string errorMessage)
        {
            State = state;
            StatusMessage = statusMessage ?? string.Empty;
            ErrorMessage = errorMessage ?? string.Empty;
            RaiseStateChanged();
        }

        private void RaiseStateChanged()
        {
            Action handler = StateChanged;
            if (handler == null) return;
            if (_dispatchToUi != null)
            {
                try { _dispatchToUi(handler); }
                catch { }
            }
            else
            {
                handler();
            }
        }

        public void Dispose()
        {
            _isDisposed = true;
            if (_initialTimer != null)
            {
                try { _initialTimer.Stop(); } catch { }
                _initialTimer = null;
            }
            if (_periodicTimer != null)
            {
                try { _periodicTimer.Stop(); } catch { }
                _periodicTimer = null;
            }
        }
    }
}
