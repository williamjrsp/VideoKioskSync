package com.wjr.videokiosksync.playertv.model

import org.json.JSONArray
import org.json.JSONObject

data class PairedClientInfo(
    val token: String,
    val clientName: String,
    val pairedAt: String,
    val expiresAt: String,
    val pairedViaPin: Boolean = true
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("Token", token)
        put("ClientName", clientName)
        put("PairedAt", pairedAt)
        put("ExpiresAt", expiresAt)
        put("PairedViaPin", pairedViaPin)
    }

    companion object {
        fun fromJson(obj: JSONObject): PairedClientInfo = PairedClientInfo(
            token = obj.optString("Token", obj.optString("token", "")),
            clientName = obj.optString("ClientName", obj.optString("clientName", "Cliente Remoto")),
            pairedAt = obj.optString("PairedAt", obj.optString("pairedAt", "")),
            expiresAt = obj.optString("ExpiresAt", obj.optString("expiresAt", "")),
            pairedViaPin = obj.optBoolean("PairedViaPin", obj.optBoolean("pairedViaPin", true))
        )
    }
}

data class MediaItem(
    val fileName: String,
    val filePath: String,
    val sizeBytes: Long,
    val sizeFormatted: String,
    val lastModified: String,
    val isImage: Boolean
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("FileName", fileName)
        put("FilePath", filePath)
        put("SizeBytes", sizeBytes)
        put("SizeFormatted", sizeFormatted)
        put("LastModified", lastModified)
        put("IsImage", isImage)
    }
}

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
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("IsPlaying", isPlaying)
        put("CurrentFile", currentFile)
        put("CurrentFileName", currentFileName)
        put("PositionSeconds", positionSeconds)
        put("DurationSeconds", durationSeconds)
        put("PositionText", positionText)
        put("DurationText", durationText)
        put("IsMuted", isMuted)
        put("MediaCount", mediaCount)
        put("LoopMode", loopMode)
        put("PlaylistMode", playlistMode)
        put("LoopSingle", loopSingle)
        put("StartupMode", startupMode)
        put("FolderPath", folderPath)
        put("TotemName", totemName)
        put("ActiveClientName", activeClientName ?: JSONObject.NULL)
        put("ActiveClientHostname", activeClientHostname ?: JSONObject.NULL)
        put("ActiveClientIp", activeClientIp ?: JSONObject.NULL)
        put("HasActiveSession", hasActiveSession)
        put("IsSessionOwner", isSessionOwner)
        put("SessionRemainingSeconds", sessionRemainingSeconds)
        put("TokenRemainingDays", tokenRemainingDays)
        put("TokenExpiresAt", tokenExpiresAt)
        put("QueuePosition", queuePosition)
        put("ConnectedCount", connectedCount)
        put("MaxConnections", maxConnections)
        put("PriorityGraceRemainingSeconds", priorityGraceRemainingSeconds)
        put("IsInPriorityGrace", isInPriorityGrace)
        put("Error", error ?: JSONObject.NULL)
    }
}

object JsonResponses {
    fun apiResponse(success: Boolean, message: String? = null, error: String? = null): String {
        return JSONObject().apply {
            put("Success", success)
            put("Message", message ?: JSONObject.NULL)
            put("Error", error ?: JSONObject.NULL)
        }.toString()
    }

    fun mediaList(files: List<MediaItem>, folderPath: String): String {
        val arr = JSONArray()
        for (f in files) arr.put(f.toJson())
        return JSONObject().apply {
            put("Success", true)
            put("FolderPath", folderPath)
            put("Files", arr)
        }.toString()
    }
}
