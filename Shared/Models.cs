using System;
using System.Collections.Generic;

namespace VideoKioskSync {
    public class InfoResponse {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string Version { get; set; }
        public string Platform { get; set; }
        public int HttpPort { get; set; }
        public bool IsSessionActive { get; set; }
        public string ActiveClientName { get; set; }
        public string ActiveClientHostname { get; set; }
        public string ActiveClientIp { get; set; }
        public bool HasPairedClients { get; set; }
        public bool HasFixedPassword { get; set; }
        public string ProofHmac { get; set; }
        public string CertFingerprint { get; set; }
        public string ProcessInstanceId { get; set; }
        public string LastUpdateStatus { get; set; }
        public string LastUpdateVersion { get; set; }
        public string LastUpdateError { get; set; }
        public bool HasRemotePackage { get; set; }
        public string RemotePackageVersion { get; set; }
    }

    public class DiscoveryMessage {
        public string Type { get; set; }
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public int HttpPort { get; set; }
        public string Version { get; set; }
        public string CertFingerprint { get; set; }
    }

    public class PairRequest {
        public string Pin { get; set; }
        public string FixedPassword { get; set; }
        public string ClientName { get; set; }
        public string Hostname { get; set; }
        public string WindowsUser { get; set; }
        public string ClientVersion { get; set; }
    }

    public class SetFixedPasswordRequest {
        public string FixedPassword { get; set; }
    }

    public class PairResponse {
        public bool Success { get; set; }
        public string Token { get; set; }
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string ProofKey { get; set; }
        public string CertFingerprint { get; set; }
        public string Error { get; set; }
    }

    public class SessionRequest {
        public string Token { get; set; }
        public string ClientName { get; set; }
        public string Hostname { get; set; }
        public string WindowsUser { get; set; }
        public string ClientVersion { get; set; }
        public string SessionId { get; set; }
    }

    public class SessionResponse {
        public bool Success { get; set; }
        public string SessionId { get; set; }
        public int TimeoutSeconds { get; set; }
        public string ActiveClientName { get; set; }
        public string ActiveClientHostname { get; set; }
        public string ActiveClientIp { get; set; }
        public bool IsReadOnly { get; set; }
        public int SessionRemainingSeconds { get; set; }
        public int TokenRemainingDays { get; set; }
        public int TokenRemainingHours { get; set; }
        public string TokenExpiresAt { get; set; }
        public int QueuePosition { get; set; }
        public int ConnectedCount { get; set; }
        public int MaxConnections { get; set; }
        public int PriorityGraceRemainingSeconds { get; set; }
        public bool IsInPriorityGrace { get; set; }
        public string Message { get; set; }
        public string Error { get; set; }
    }

    public class StatusResponse {
        public bool IsPlaying { get; set; }
        public bool IsKioskOpen { get; set; }
        public string CurrentFile { get; set; }
        public string CurrentFileName { get; set; }
        public double PositionSeconds { get; set; }
        public double DurationSeconds { get; set; }
        public string PositionText { get; set; }
        public string DurationText { get; set; }
        public bool IsMuted { get; set; }
        public int MediaCount { get; set; }
        public string LoopMode { get; set; }
        public bool PlaylistMode { get; set; }
        public bool LoopSingle { get; set; }
        public int ImageDisplaySeconds { get; set; }
        public string StartupMode { get; set; }
        public string Platform { get; set; }
        public string FolderPath { get; set; }
        public string TotemName { get; set; }
        public string ActiveClientName { get; set; }
        public string ActiveClientHostname { get; set; }
        public string ActiveClientIp { get; set; }
        public bool HasActiveSession { get; set; }
        public bool IsSessionOwner { get; set; }
        public int SessionRemainingSeconds { get; set; }
        public int TokenRemainingDays { get; set; }
        public int TokenRemainingHours { get; set; }
        public string TokenExpiresAt { get; set; }
        public int QueuePosition { get; set; }
        public int ConnectedCount { get; set; }
        public int MaxConnections { get; set; }
        public int PriorityGraceRemainingSeconds { get; set; }
        public bool IsInPriorityGrace { get; set; }
        public bool HasFixedPassword { get; set; }
        public bool CanSetFixedPassword { get; set; }
        public string PromotedSessionId { get; set; }
        public long DiskFreeBytes { get; set; }
        public long DiskTotalBytes { get; set; }
        public long UptimeSeconds { get; set; }
        public int DisplayCount { get; set; }
        public int SelectedDisplayIndex { get; set; }
        public string DisplayResolution { get; set; }
        public bool FolderEmptyWarning { get; set; }
        public string ActiveAlertTitle { get; set; }
        public string ActiveAlertMode { get; set; }
        public int ScheduledAlertCount { get; set; }
        public string Error { get; set; }
    }

    public class MediaScheduleRule {
        public bool Enabled { get; set; }
        public string StartDate { get; set; }
        public string EndDate { get; set; }
        public string StartTime { get; set; }
        public string EndTime { get; set; }
        public List<int> DaysOfWeek { get; set; }

        public MediaScheduleRule() {
            DaysOfWeek = new List<int>();
        }
    }

    public class MediaItem {
        public string FileName { get; set; }
        public string FilePath { get; set; }
        public long SizeBytes { get; set; }
        public string SizeFormatted { get; set; }
        public string LastModified { get; set; }
        public bool IsImage { get; set; }
        public bool IsDisabled { get; set; }
        public int OrderIndex { get; set; }
        public MediaScheduleRule Schedule { get; set; }
        public bool IsCurrentlyScheduled { get; set; }

        public MediaItem() {
            IsCurrentlyScheduled = true;
        }
    }

    public class FolderResponse {
        public string FolderPath { get; set; }
        public List<MediaItem> Files { get; set; }
        public List<string> FolderHistory { get; set; }

        public FolderResponse() {
            Files = new List<MediaItem>();
            FolderHistory = new List<string>();
        }
    }

    public class RemoteBrowseResponse {
        public bool Success { get; set; }
        public string CurrentPath { get; set; }
        public string ParentPath { get; set; }
        public string DesktopPath { get; set; }
        public string VideosPath { get; set; }
        public List<string> Drives { get; set; }
        public List<string> Directories { get; set; }
        public List<MediaItem> Files { get; set; }
        public List<string> FolderHistory { get; set; }
        public string Error { get; set; }

        public RemoteBrowseResponse() {
            Drives = new List<string>();
            Directories = new List<string>();
            Files = new List<MediaItem>();
            FolderHistory = new List<string>();
        }
    }

    public class SetFolderRequest {
        public string FolderPath { get; set; }
    }

    public class RenameTotemRequest {
        public string NewName { get; set; }
    }

    public class SelectMediaRequest {
        public string FileName { get; set; }
    }

    public class MuteRequest {
        public bool Muted { get; set; }
    }

    public class SetLoopModeRequest {
        public bool PlaylistMode { get; set; }
        public string LoopMode { get; set; }
    }

    public class SetStartupModeRequest {
        public string StartupMode { get; set; }
    }

    public class SetImageDurationRequest {
        public int ImageDisplaySeconds { get; set; }
        public System.Collections.Generic.Dictionary<string, int> ImageDurations { get; set; }
    }

    public class TotemConfigResponse {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string StartupMode { get; set; }
        public bool PlaylistMode { get; set; }
        public bool LoopSingle { get; set; }
        public int ImageDisplaySeconds { get; set; }
        public System.Collections.Generic.Dictionary<string, int> ImageDurations { get; set; }
        public bool Muted { get; set; }
        public string FolderPath { get; set; }
        public string LastVideoPath { get; set; }
        public int TargetDisplayIndex { get; set; }
        public bool AutoCheckUpdates { get; set; }
        public bool AutoInstallOffHours { get; set; }
        public string AutoInstallTime { get; set; }
        public bool WeatherEnabled { get; set; }
        public bool WeatherShowCity { get; set; }
        public string WeatherMode { get; set; }
        public string WeatherCity { get; set; }
        public int WeatherRefreshMinutes { get; set; }
        public string TickerSpeed { get; set; }
        public bool RssEnabled { get; set; }
        public int RssRefreshMinutes { get; set; }
        public int RssMaxItemsPerFeed { get; set; }
        public int RssAlertPasses { get; set; }
        public int RssHeadlinesPerCycle { get; set; }
        public System.Collections.Generic.List<RssFeedItem> RssFeeds { get; set; }
        public string ScreenLayout { get; set; }
        public bool RssShowQrCode { get; set; }
        public string LayoutExtraText { get; set; }
        public bool LayoutAlwaysShowWeather { get; set; }

        public TotemConfigResponse() {
            TargetDisplayIndex = -1;
            AutoCheckUpdates = true;
            AutoInstallTime = "03:00";
            WeatherEnabled = true;
            WeatherMode = "ip";
            WeatherCity = string.Empty;
            WeatherRefreshMinutes = 30;
            TickerSpeed = "normal";
            RssEnabled = false;
            RssRefreshMinutes = 30;
            RssMaxItemsPerFeed = 8;
            RssAlertPasses = 1;
            RssHeadlinesPerCycle = 3;
            RssFeeds = new System.Collections.Generic.List<RssFeedItem>();
            ScreenLayout = "compact";
            RssShowQrCode = true;
            LayoutExtraText = string.Empty;
            LayoutAlwaysShowWeather = false;
        }
    }

    public static class ScreenLayoutHelper {
        public const string Compact = "compact";
        public const string LBarRight = "lbar_right";
        public const string LBarLeft = "lbar_left";
        public const string BottomExpanded = "bottom_expanded";
        public const string TopBottom = "top_bottom";

        public static string Normalize(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) return Compact;
            string s = raw.Trim().ToLowerInvariant();
            if (s == LBarRight || s == LBarLeft || s == BottomExpanded || s == TopBottom) {
                return s;
            }
            return Compact;
        }
    }

    public class LayoutConfigRequest {
        public string ScreenLayout { get; set; }
        public bool RssShowQrCode { get; set; }
        public string LayoutExtraText { get; set; }
        public bool LayoutAlwaysShowWeather { get; set; }

        public LayoutConfigRequest() {
            ScreenLayout = ScreenLayoutHelper.Compact;
            RssShowQrCode = true;
            LayoutExtraText = string.Empty;
            LayoutAlwaysShowWeather = false;
        }
    }

    public class RssConfigRequest {
        public bool RssEnabled { get; set; }
        public int RssRefreshMinutes { get; set; }
        public int RssMaxItemsPerFeed { get; set; }
        public int RssAlertPasses { get; set; }
        public int RssHeadlinesPerCycle { get; set; }
        public System.Collections.Generic.List<RssFeedItem> RssFeeds { get; set; }
    }

    public class WeatherConfigRequest {
        public bool WeatherEnabled { get; set; }
        public bool WeatherShowCity { get; set; }
        public string WeatherMode { get; set; }
        public string WeatherCity { get; set; }
        public int WeatherRefreshMinutes { get; set; }
        public string TickerSpeed { get; set; }
    }

    public class UpdateConfigRequest {
        public bool AutoCheckUpdates { get; set; }
        public bool AutoInstallOffHours { get; set; }
        public string AutoInstallTime { get; set; }
    }

    public class UpdateConfigResponse {
        public bool Success { get; set; }
        public bool AutoCheckUpdates { get; set; }
        public bool AutoInstallOffHours { get; set; }
        public string AutoInstallTime { get; set; }
        public string Error { get; set; }
    }

    public class DisplayInfoItem {
        public int Index { get; set; }
        public string DeviceName { get; set; }
        public string FriendlyName { get; set; }
        public bool IsPrimary { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
    }

    public class DisplaysResponse {
        public int SelectedDisplayIndex { get; set; }
        public List<DisplayInfoItem> Displays { get; set; }

        public DisplaysResponse() {
            SelectedDisplayIndex = -1;
            Displays = new List<DisplayInfoItem>();
        }
    }

    public class SetDisplayRequest {
        public int DisplayIndex { get; set; }
    }

    public class SetMediaOrderRequest {
        public List<string> Order { get; set; }

        public SetMediaOrderRequest() {
            Order = new List<string>();
        }
    }

    public class ToggleMediaRequest {
        public string FileName { get; set; }
        public bool Disabled { get; set; }
    }

    public class SetMediaScheduleRequest {
        public string FileName { get; set; }
        public MediaScheduleRule Schedule { get; set; }
    }

    public class EmergencyAlertRequest {
        public string AlertId { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }
        public string Mode { get; set; }
        public string Severity { get; set; }
        public int DurationSeconds { get; set; }
        public string ScheduledStartUtc { get; set; }
        public List<string> Tags { get; set; }
        public string QrUrl { get; set; }
        public int Priority { get; set; }
        public bool Enabled { get; set; }

        public EmergencyAlertRequest() {
            Mode = "ticker";
            Severity = "info";
            Tags = new List<string>();
            Enabled = true;
        }
    }

    public class ScheduledAlertsResponse {
        public EmergencyAlertRequest ActiveAlert { get; set; }
        public List<EmergencyAlertRequest> ScheduledAlerts { get; set; }
        public List<EmergencyAlertRequest> QueuedAlerts { get; set; }

        public ScheduledAlertsResponse() {
            ScheduledAlerts = new List<EmergencyAlertRequest>();
            QueuedAlerts = new List<EmergencyAlertRequest>();
        }
    }

    public class TrustedClientSummary {
        public string ClientId { get; set; }
        public string ClientName { get; set; }
        public string PairedAt { get; set; }
        public string ExpiresAt { get; set; }
        public string LastSeenAt { get; set; }
        public string LastIp { get; set; }
        public bool PairedViaPin { get; set; }
        public bool IsCurrent { get; set; }
    }

    public class TrustedClientsResponse {
        public List<TrustedClientSummary> Clients { get; set; }

        public TrustedClientsResponse() {
            Clients = new List<TrustedClientSummary>();
        }
    }

    public class AuditLogEntry {
        public string TimestampLocal { get; set; }
        public string TimestampUtc { get; set; }
        public string EventType { get; set; }
        public string Result { get; set; }
        public string Actor { get; set; }
        public string WindowsUser { get; set; }
        public string Hostname { get; set; }
        public string Ip { get; set; }
        public string ClientVersion { get; set; }
        public string AuthMethod { get; set; }
        public string Target { get; set; }
        public long SizeBytes { get; set; }
        public string Detail { get; set; }
    }

    public class AuditLogResponse {
        public List<AuditLogEntry> Entries { get; set; }

        public AuditLogResponse() {
            Entries = new List<AuditLogEntry>();
        }
    }

    public class ApiResponse {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string Error { get; set; }
    }
}
