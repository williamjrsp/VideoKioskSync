package com.wjr.videokiosksync.playertv.model

import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID

data class PairedClientInfo(
    val token: String,
    val clientName: String,
    val pairedAt: String,
    val expiresAt: String,
    val pairedViaPin: Boolean = true,
    val clientId: String = UUID.randomUUID().toString().replace("-", "").take(12),
    val lastSeenAt: String = "",
    val lastIp: String = ""
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("ClientId", clientId)
        put("Token", token)
        put("ClientName", clientName)
        put("PairedAt", pairedAt)
        put("ExpiresAt", expiresAt)
        put("LastSeenAt", lastSeenAt)
        put("LastIp", lastIp)
        put("PairedViaPin", pairedViaPin)
    }

    companion object {
        fun fromJson(obj: JSONObject): PairedClientInfo {
            val rawId = obj.optString("ClientId", obj.optString("clientId", "")).trim()
            return PairedClientInfo(
                clientId = rawId.ifBlank { UUID.randomUUID().toString().replace("-", "").take(12) },
                token = obj.optString("Token", obj.optString("token", "")),
                clientName = obj.optString("ClientName", obj.optString("clientName", "Cliente Remoto")),
                pairedAt = obj.optString("PairedAt", obj.optString("pairedAt", "")),
                expiresAt = obj.optString("ExpiresAt", obj.optString("expiresAt", "")),
                lastSeenAt = obj.optString("LastSeenAt", obj.optString("lastSeenAt", "")),
                lastIp = obj.optString("LastIp", obj.optString("lastIp", "")),
                pairedViaPin = obj.optBoolean("PairedViaPin", obj.optBoolean("pairedViaPin", true))
            )
        }
    }
}

data class TrustedClientSummary(
    val clientId: String,
    val clientName: String,
    val pairedAt: String,
    val expiresAt: String,
    val lastSeenAt: String,
    val lastIp: String,
    val pairedViaPin: Boolean,
    val isCurrent: Boolean
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("ClientId", clientId)
        put("ClientName", clientName)
        put("PairedAt", pairedAt)
        put("ExpiresAt", expiresAt)
        put("LastSeenAt", lastSeenAt)
        put("LastIp", lastIp)
        put("PairedViaPin", pairedViaPin)
        put("IsCurrent", isCurrent)
    }
}

data class MediaScheduleRule(
    val enabled: Boolean = false,
    val startDate: String = "",
    val endDate: String = "",
    val startTime: String = "",
    val endTime: String = "",
    val daysOfWeek: List<Int> = emptyList()
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("Enabled", enabled)
        put("StartDate", startDate)
        put("EndDate", endDate)
        put("StartTime", startTime)
        put("EndTime", endTime)
        put("DaysOfWeek", JSONArray().apply { daysOfWeek.forEach { put(it) } })
    }

    companion object {
        fun fromJson(obj: JSONObject?): MediaScheduleRule? {
            if (obj == null) return null
            val days = mutableListOf<Int>()
            val arr = obj.optJSONArray("DaysOfWeek") ?: obj.optJSONArray("daysOfWeek")
            if (arr != null) {
                for (i in 0 until arr.length()) {
                    val d = arr.optInt(i, -1)
                    if (d in 0..6 && !days.contains(d)) days.add(d)
                }
                days.sort()
            }
            return MediaScheduleRule(
                enabled = obj.optBoolean("Enabled", obj.optBoolean("enabled", false)),
                startDate = obj.optString("StartDate", obj.optString("startDate", "")).trim(),
                endDate = obj.optString("EndDate", obj.optString("endDate", "")).trim(),
                startTime = obj.optString("StartTime", obj.optString("startTime", "")).trim(),
                endTime = obj.optString("EndTime", obj.optString("endTime", "")).trim(),
                daysOfWeek = days
            )
        }
    }
}

data class MediaItem(
    val fileName: String,
    val filePath: String,
    val sizeBytes: Long,
    val sizeFormatted: String,
    val lastModified: String,
    val isImage: Boolean,
    val isDisabled: Boolean = false,
    val orderIndex: Int = 0,
    val schedule: MediaScheduleRule? = null,
    val isCurrentlyScheduled: Boolean = true
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("FileName", fileName)
        put("FilePath", filePath)
        put("SizeBytes", sizeBytes)
        put("SizeFormatted", sizeFormatted)
        put("LastModified", lastModified)
        put("IsImage", isImage)
        put("IsDisabled", isDisabled)
        put("OrderIndex", orderIndex)
        put("Schedule", schedule?.toJson() ?: JSONObject.NULL)
        put("IsCurrentlyScheduled", isCurrentlyScheduled)
    }
}

data class EmergencyAlertRequest(
    val alertId: String = "",
    val title: String = "",
    val message: String = "",
    val mode: String = "ticker",
    val severity: String = "info",
    val durationSeconds: Int = 0,
    val scheduledStartUtc: String = "",
    val tags: List<String> = emptyList(),
    val qrUrl: String = "",
    val priority: Int = 0,
    val enabled: Boolean = true
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("AlertId", alertId)
        put("Title", title)
        put("Message", message)
        put("Mode", mode)
        put("Severity", severity)
        put("DurationSeconds", durationSeconds)
        put("ScheduledStartUtc", scheduledStartUtc)
        put("Tags", JSONArray().apply { tags.forEach { put(it) } })
        put("QrUrl", qrUrl)
        put("Priority", priority)
        put("Enabled", enabled)
    }

    companion object {
        fun fromJson(obj: JSONObject): EmergencyAlertRequest {
            val tags = mutableListOf<String>()
            val arr = obj.optJSONArray("Tags") ?: obj.optJSONArray("tags")
            if (arr != null) {
                for (i in 0 until arr.length()) {
                    val t = arr.optString(i, "").trim()
                    if (t.isNotEmpty()) tags.add(t)
                }
            }
            return EmergencyAlertRequest(
                alertId = optStr(obj, "AlertId", "alertId"),
                title = optStr(obj, "Title", "title"),
                message = optStr(obj, "Message", "message"),
                mode = optStr(obj, "Mode", "mode", "ticker"),
                severity = optStr(obj, "Severity", "severity", "info"),
                durationSeconds = obj.optInt("DurationSeconds", obj.optInt("durationSeconds", 0)),
                scheduledStartUtc = optStr(obj, "ScheduledStartUtc", "scheduledStartUtc"),
                tags = tags,
                qrUrl = optStr(obj, "QrUrl", "qrUrl"),
                priority = obj.optInt("Priority", obj.optInt("priority", 0)),
                enabled = obj.optBoolean("Enabled", obj.optBoolean("enabled", true))
            )
        }

        private fun optStr(obj: JSONObject, k1: String, k2: String, default: String = ""): String {
            for (k in listOf(k1, k2)) {
                if (obj.has(k) && !obj.isNull(k)) {
                    val v = obj.opt(k)
                    if (v != null && v !== JSONObject.NULL) return v.toString()
                }
            }
            return default
        }
    }
}

data class AuditLogEntry(
    val timestampLocal: String = "",
    val timestampUtc: String = "",
    val eventType: String = "INFO",
    val result: String = "OK",
    val actor: String = "-",
    val windowsUser: String = "-",
    val hostname: String = "-",
    val ip: String = "-",
    val clientVersion: String = "-",
    val authMethod: String = "-",
    val target: String = "-",
    val sizeBytes: Long = 0L,
    val detail: String = ""
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("TimestampLocal", timestampLocal)
        put("TimestampUtc", timestampUtc)
        put("EventType", eventType)
        put("Result", result)
        put("Actor", actor)
        put("WindowsUser", windowsUser)
        put("Hostname", hostname)
        put("Ip", ip)
        put("ClientVersion", clientVersion)
        put("AuthMethod", authMethod)
        put("Target", target)
        put("SizeBytes", sizeBytes)
        put("Detail", detail)
    }

    companion object {
        fun fromJson(obj: JSONObject): AuditLogEntry = AuditLogEntry(
            timestampLocal = obj.optString("TimestampLocal", ""),
            timestampUtc = obj.optString("TimestampUtc", ""),
            eventType = obj.optString("EventType", "INFO"),
            result = obj.optString("Result", "OK"),
            actor = obj.optString("Actor", "-"),
            windowsUser = obj.optString("WindowsUser", "-"),
            hostname = obj.optString("Hostname", "-"),
            ip = obj.optString("Ip", "-"),
            clientVersion = obj.optString("ClientVersion", "-"),
            authMethod = obj.optString("AuthMethod", "-"),
            target = obj.optString("Target", "-"),
            sizeBytes = obj.optLong("SizeBytes", 0L),
            detail = obj.optString("Detail", "")
        )
    }
}

data class StatusResponse(
    val isPlaying: Boolean = false,
    val isKioskOpen: Boolean = false,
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
    val imageDisplaySeconds: Int = 8,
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
    val tokenRemainingHours: Int = 0,
    val tokenExpiresAt: String = "",
    val queuePosition: Int = 0,
    val connectedCount: Int = 0,
    val maxConnections: Int = 3,
    val priorityGraceRemainingSeconds: Int = 0,
    val isInPriorityGrace: Boolean = false,
    val hasFixedPassword: Boolean = false,
    val canSetFixedPassword: Boolean = false,
    val diskFreeBytes: Long = 0L,
    val diskTotalBytes: Long = 0L,
    val uptimeSeconds: Long = 0L,
    val displayCount: Int = 1,
    val selectedDisplayIndex: Int = 0,
    val displayResolution: String = "",
    val folderEmptyWarning: Boolean = false,
    val activeAlertTitle: String? = null,
    val activeAlertMode: String? = null,
    val scheduledAlertCount: Int = 0,
    val platform: String = "AndroidTV",
    val error: String? = null
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("IsPlaying", isPlaying)
        put("IsKioskOpen", isKioskOpen)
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
        put("ImageDisplaySeconds", imageDisplaySeconds)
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
        put("TokenRemainingHours", tokenRemainingHours)
        put("TokenExpiresAt", tokenExpiresAt)
        put("QueuePosition", queuePosition)
        put("ConnectedCount", connectedCount)
        put("MaxConnections", maxConnections)
        put("Platform", platform)
        put("PriorityGraceRemainingSeconds", priorityGraceRemainingSeconds)
        put("IsInPriorityGrace", isInPriorityGrace)
        put("HasFixedPassword", hasFixedPassword)
        put("CanSetFixedPassword", canSetFixedPassword)
        put("DiskFreeBytes", diskFreeBytes)
        put("DiskTotalBytes", diskTotalBytes)
        put("UptimeSeconds", uptimeSeconds)
        put("DisplayCount", displayCount)
        put("SelectedDisplayIndex", selectedDisplayIndex)
        put("DisplayResolution", displayResolution)
        put("FolderEmptyWarning", folderEmptyWarning)
        put("ActiveAlertTitle", activeAlertTitle ?: JSONObject.NULL)
        put("ActiveAlertMode", activeAlertMode ?: JSONObject.NULL)
        put("ScheduledAlertCount", scheduledAlertCount)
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

    fun mediaList(files: List<MediaItem>, folderPath: String, folderHistory: List<String> = emptyList()): String {
        val arr = JSONArray()
        for (f in files) arr.put(f.toJson())
        val histArr = JSONArray()
        for (h in folderHistory) histArr.put(h)
        return JSONObject().apply {
            put("Success", true)
            put("FolderPath", folderPath)
            put("Files", arr)
            put("FolderHistory", histArr)
        }.toString()
    }
}
