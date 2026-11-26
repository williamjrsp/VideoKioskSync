using System;
using System.Collections.Generic;

namespace VideoKioskSync {
    public class InfoResponse {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string Version { get; set; }
        public int HttpPort { get; set; }
        public bool IsSessionActive { get; set; }
        public string ActiveClientName { get; set; }
        public string ActiveClientHostname { get; set; }
        public string ActiveClientIp { get; set; }
        public bool HasPairedClients { get; set; }
    }

    public class DiscoveryMessage {
        public string Type { get; set; }
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public int HttpPort { get; set; }
        public string Version { get; set; }
    }

    public class PairRequest {
        public string Pin { get; set; }
        public string ClientName { get; set; }
        public string Hostname { get; set; }
    }

    public class PairResponse {
        public bool Success { get; set; }
        public string Token { get; set; }
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string Error { get; set; }
    }

    public class SessionRequest {
        public string Token { get; set; }
        public string ClientName { get; set; }
        public string Hostname { get; set; }
    }

    public class SessionResponse {
        public bool Success { get; set; }
        public string SessionId { get; set; }
        public int TimeoutSeconds { get; set; }
        public string ActiveClientName { get; set; }
        public string ActiveClientHostname { get; set; }
        public string ActiveClientIp { get; set; }
        public bool IsReadOnly { get; set; }
        public string Message { get; set; }
        public string Error { get; set; }
    }

    public class StatusResponse {
        public bool IsPlaying { get; set; }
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
        public string StartupMode { get; set; }
        public string FolderPath { get; set; }
        public string TotemName { get; set; }
        public string ActiveClientName { get; set; }
        public string ActiveClientHostname { get; set; }
        public string ActiveClientIp { get; set; }
        public bool HasActiveSession { get; set; }
        public bool IsSessionOwner { get; set; }
        public string Error { get; set; }
    }

    public class MediaItem {
        public string FileName { get; set; }
        public string FilePath { get; set; }
        public long SizeBytes { get; set; }
        public string SizeFormatted { get; set; }
        public string LastModified { get; set; }
        public bool IsImage { get; set; }
    }

    public class FolderResponse {
        public string FolderPath { get; set; }
        public List<MediaItem> Files { get; set; }

        public FolderResponse() {
            Files = new List<MediaItem>();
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

    public class TotemConfigResponse {
        public string TotemId { get; set; }
        public string TotemName { get; set; }
        public string StartupMode { get; set; }
        public bool PlaylistMode { get; set; }
        public bool LoopSingle { get; set; }
        public bool Muted { get; set; }
        public string FolderPath { get; set; }
        public string LastVideoPath { get; set; }
    }

    public class ApiResponse {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string Error { get; set; }
    }
}
