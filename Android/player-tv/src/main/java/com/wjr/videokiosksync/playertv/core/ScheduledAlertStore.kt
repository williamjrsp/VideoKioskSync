package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.model.EmergencyAlertRequest
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.time.Duration
import java.time.Instant
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.util.UUID

class ScheduledAlertStore(private val storeFile: File) {
    companion object {
        const val MAX_SCHEDULE_DAYS = 14
        private val ISO_UTC_FMT = DateTimeFormatter.ofPattern("yyyy-MM-dd'T'HH:mm:ss'Z'").withZone(ZoneOffset.UTC)

        fun tryParseUtc(raw: String?): Instant? {
            val s = raw?.trim().orEmpty()
            if (s.isEmpty()) return null
            return try {
                Instant.parse(s)
            } catch (_: Exception) {
                try {
                    java.time.OffsetDateTime.parse(s).toInstant()
                } catch (_: Exception) {
                    null
                }
            }
        }

        fun normalizeTags(raw: List<String>): List<String> {
            val seen = linkedSetOf<String>()
            val out = mutableListOf<String>()
            for (item in raw) {
                val t = item.trim()
                if (t.isNotEmpty() && seen.add(t.lowercase())) out.add(t)
            }
            return out
        }
    }

    private val lock = Any()
    private var cache: MutableList<EmergencyAlertRequest>? = null

    fun addOrUpdate(alert: EmergencyAlertRequest, utcNow: Instant = Instant.now()): Pair<Boolean, String?> {
        if (alert.title.isBlank() && alert.message.isBlank()) {
            return false to "Informe o título ou a mensagem do aviso."
        }
        val scheduledUtc = tryParseUtc(alert.scheduledStartUtc)
            ?: return false to "Data e hora de agendamento inválidas. Informe uma data UTC válida (ISO-8601)."
        if (scheduledUtc.isAfter(utcNow.plus(Duration.ofDays(MAX_SCHEDULE_DAYS.toLong())))) {
            return false to "O agendamento de avisos permite no máximo $MAX_SCHEDULE_DAYS dias de antecedência."
        }

        val id = alert.alertId.trim().ifBlank { UUID.randomUUID().toString().replace("-", "").take(12) }
        val mode = when (alert.mode.trim().lowercase()) {
            "fullscreen" -> "fullscreen"
            else -> "ticker"
        }
        val severity = when (alert.severity.trim().lowercase()) {
            "warning" -> "warning"
            "critical" -> "critical"
            else -> "info"
        }
        val priority = if (alert.priority > 0) alert.priority else if (severity == "critical") 1 else 0
        val normalized = EmergencyAlertRequest(
            alertId = id,
            title = alert.title.trim(),
            message = alert.message.trim(),
            mode = mode,
            severity = severity,
            durationSeconds = alert.durationSeconds.coerceAtLeast(0),
            scheduledStartUtc = ISO_UTC_FMT.format(scheduledUtc),
            tags = normalizeTags(alert.tags),
            qrUrl = alert.qrUrl.trim(),
            priority = priority,
            enabled = alert.enabled
        )

        synchronized(lock) {
            val list = loadLocked()
            val idx = list.indexOfFirst { it.alertId.equals(id, ignoreCase = true) }
            if (idx >= 0) list[idx] = normalized else list.add(normalized)
            sortByScheduledUtc(list)
            saveLocked(list)
        }
        return true to null
    }

    fun remove(alertId: String): Boolean {
        val id = alertId.trim()
        if (id.isEmpty()) return false
        synchronized(lock) {
            val list = loadLocked()
            val removed = list.removeAll { it.alertId.equals(id, ignoreCase = true) }
            if (removed) saveLocked(list)
            return removed
        }
    }

    fun listAll(): List<EmergencyAlertRequest> = synchronized(lock) {
        val list = loadLocked()
        sortByScheduledUtc(list)
        list.toList()
    }

    fun popDueAlerts(utcNow: Instant = Instant.now()): List<EmergencyAlertRequest> {
        synchronized(lock) {
            val list = loadLocked()
            if (list.isEmpty()) return emptyList()
            val due = mutableListOf<EmergencyAlertRequest>()
            val remaining = mutableListOf<EmergencyAlertRequest>()
            for (item in list) {
                val ts = tryParseUtc(item.scheduledStartUtc)
                if (item.enabled && ts != null && !ts.isAfter(utcNow)) due.add(item) else remaining.add(item)
            }
            if (due.isNotEmpty()) {
                sortByScheduledUtc(due)
                sortByScheduledUtc(remaining)
                saveLocked(remaining)
            }
            return due
        }
    }

    private fun sortByScheduledUtc(list: MutableList<EmergencyAlertRequest>) {
        list.sortWith { a, b ->
            val da = tryParseUtc(a.scheduledStartUtc)
            val db = tryParseUtc(b.scheduledStartUtc)
            when {
                da == null && db == null -> 0
                da == null -> 1
                db == null -> -1
                else -> da.compareTo(db)
            }
        }
    }

    private fun loadLocked(): MutableList<EmergencyAlertRequest> {
        cache?.let { return it }
        val loaded = mutableListOf<EmergencyAlertRequest>()
        if (storeFile.exists()) {
            try {
                val arr = JSONArray(storeFile.readText(Charsets.UTF_8))
                for (i in 0 until arr.length()) {
                    val obj = arr.optJSONObject(i) ?: continue
                    val item = EmergencyAlertRequest.fromJson(obj)
                    val withId = if (item.alertId.isBlank()) {
                        item.copy(alertId = UUID.randomUUID().toString().replace("-", "").take(12))
                    } else item
                    loaded.add(withId)
                }
            } catch (_: Exception) {
            }
        }
        sortByScheduledUtc(loaded)
        cache = loaded
        return loaded
    }

    private fun saveLocked(list: MutableList<EmergencyAlertRequest>) {
        cache = list
        try {
            val arr = JSONArray()
            list.forEach { arr.put(it.toJson()) }
            PlayerConfig.writeAtomic(storeFile, arr.toString(2))
        } catch (_: Exception) {
        }
    }
}
