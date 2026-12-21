package com.wjr.videokiosksync.client.model

import com.wjr.videokiosksync.client.AppInfo

data class SavedTotemEntry(
    val totemId: String,
    val totemName: String,
    val lastKnownIp: String,
    val httpPort: Int = AppInfo.DEFAULT_HTTP_PORT,
    val authToken: String,
    val lastConnected: String = "",
    val isFavorite: Boolean = false,
    val certFingerprint: String = ""
)

data class DiscoveredTotem(
    val totemId: String,
    val totemName: String,
    val ipAddress: String,
    val httpPort: Int = AppInfo.DEFAULT_HTTP_PORT,
    val version: String = "",
    val candidateIps: List<String> = emptyList()
)

data class InfoResponse(
    val totemId: String = "",
    val totemName: String = "",
    val version: String = "",
    val httpPort: Int = AppInfo.DEFAULT_HTTP_PORT,
    val isSessionActive: Boolean = false,
    val activeClientName: String? = null,
    val activeClientHostname: String? = null,
    val activeClientIp: String? = null,
    val hasPairedClients: Boolean = false,
    val hasFixedPassword: Boolean = false,
    val certFingerprint: String = ""
)

data class PairResponse(
    val success: Boolean = false,
    val token: String = "",
    val totemId: String = "",
    val totemName: String = "",
    val error: String? = null,
    val certFingerprint: String = ""
)

data class SessionResponse(
    val success: Boolean = false,
    val sessionId: String? = null,
    val timeoutSeconds: Int = AppInfo.SESSION_TIMEOUT_SECONDS,
    val activeClientName: String? = null,
    val activeClientHostname: String? = null,
    val activeClientIp: String? = null,
    val isReadOnly: Boolean = false,
    val queuePosition: Int = 0,
    val connectedCount: Int = 0,
    val maxConnections: Int = 3,
    val priorityGraceRemainingSeconds: Int = 0,
    val isInPriorityGrace: Boolean = false,
    val message: String? = null,
    val error: String? = null
)

data class StatusResponse(
    val isPlaying: Boolean = false,
    val currentFile: String = "",
    val currentFileName: String = "",
    val positionSeconds: Double = 0.0,
    val durationSeconds: Double = 0.0,
    val positionText: String = "00:00",
    val durationText: String = "00:00",
    val isMuted: Boolean = false,
    val mediaCount: Int = 0,
    val loopMode: String = "single",
    val playlistMode: Boolean = false,
    val loopSingle: Boolean = true,
    val startupMode: String = "Normal",
    val folderPath: String = "",
    val totemName: String = "",
    val activeClientName: String? = null,
    val activeClientHostname: String? = null,
    val activeClientIp: String? = null,
    val hasActiveSession: Boolean = false,
    val isSessionOwner: Boolean = false,
    val sessionRemainingSeconds: Int = 0,
    val tokenRemainingDays: Int = 0,
    val tokenExpiresAt: String = "",
    val queuePosition: Int = 0,
    val connectedCount: Int = 0,
    val maxConnections: Int = 3,
    val priorityGraceRemainingSeconds: Int = 0,
    val isInPriorityGrace: Boolean = false,
    val error: String? = null
)

data class MediaItem(
    val fileName: String = "",
    val filePath: String = "",
    val sizeBytes: Long = 0,
    val sizeFormatted: String = "",
    val lastModified: String = "",
    val isImage: Boolean = false
)

data class FolderResponse(
    val folderPath: String = "",
    val files: List<MediaItem> = emptyList()
)

data class TotemConfigResponse(
    val totemId: String = "",
    val totemName: String = "",
    val startupMode: String = "Normal",
    val playlistMode: Boolean = false,
    val loopSingle: Boolean = true,
    val muted: Boolean = false,
    val folderPath: String = "",
    val lastVideoPath: String = ""
)

data class ApiResponse(
    val success: Boolean = false,
    val message: String? = null,
    val error: String? = null
)
