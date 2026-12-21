using System.IO;

namespace VideoKioskSync.Client
{
    /// <summary>
    /// Facade do Remote sobre SharedGitHubUpdateService (repositório público, sem token).
    /// </summary>
    public static class GitHubUpdateService
    {
        public const string DefaultRepo = SharedGitHubUpdateService.DefaultRepo;

        public static bool CheckLatestRelease(out GitHubReleaseInfo info, out string error)
        {
            return SharedGitHubUpdateService.CheckLatestRelease(
                "VideoKioskSync-Remote/" + AppInfo.Version,
                out info,
                out error);
        }

        public static bool IsNewerVersion(string candidateVersion, string currentVersion)
        {
            return SharedGitHubUpdateService.IsNewerVersion(candidateVersion, currentVersion);
        }

        public static bool DownloadAndVerifyAsset(
            string assetApiUrl,
            string expectedSha256Hex,
            string expectedSignatureBase64,
            string targetFileName,
            out string stagedPath,
            out string error)
        {
            string updatesDir = Path.Combine(ClientConfig.GetConfigDirectory(), "updates");
            return SharedGitHubUpdateService.DownloadAndVerifyAsset(
                updatesDir,
                "VideoKioskSync-Remote/" + AppInfo.Version,
                assetApiUrl,
                expectedSha256Hex,
                expectedSignatureBase64,
                targetFileName,
                out stagedPath,
                out error);
        }
    }
}
