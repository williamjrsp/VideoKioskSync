package com.wjr.videokiosksync.client.model

data class SavedTotemEntry(
    val totemId: String,
    val totemName: String,
    val lastKnownIp: String,
    val httpPort: Int = 8899,
    val authToken: String,
    val lastConnected: String = "",
    val isFavorite: Boolean = false
)

data class DiscoveredTotem(
    val totemId: String,
    val totemName: String,
    val ipAddress: String,
    val httpPort: Int = 8899,
    val version: String = ""
)

data class InfoResponse(
    val totemId: String = "",
    val totemName: String = "",
    val version: String = "",
    val httpPort: Int = 8899,
    val isSessionActive: Boolean = false,
    val activeClientName: String? = null,
    val activeClientHostname: String? = null,
    val activeClientIp: String? = null,
    val hasPairedClients: Boolean = false
)

data class PairResponse(
    val success: Boolean = false,
    val token: String = "",
    val totemId: String = "",
    val totemName: String = "",
    val error: String? = null
)

data class SessionResponse(
    val success: Boolean = false,
    val sessionId: String? = null,
    val timeoutSeconds: Int = 15,
    val activeClientName: String? = null,
    val isReadOnly: Boolean = false,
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
