package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.model.AuditLogEntry
import org.json.JSONObject
import java.io.File
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter

class AuditLogger(
    private val logsDir: File,
    private val retentionDays: Int = DEFAULT_RETENTION_DAYS
) {
    companion object {
        const val DEFAULT_RETENTION_DAYS = 15
        private const val CSV_HEADER =
            "DataHoraLocal;Evento;Resultado;Operador;UsuarioWindows;Hostname;IP;VersaoRemote;MetodoAuth;ArquivoOuAlvo;TamanhoBytes;Detalhes"
        private val DATE_FMT = DateTimeFormatter.ofPattern("yyyy-MM-dd")
        private val LOCAL_TS_FMT = DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm:ss")
        private val UTC_TS_FMT = DateTimeFormatter.ofPattern("yyyy-MM-dd'T'HH:mm:ss'Z'").withZone(ZoneOffset.UTC)
    }

    private val lock = Any()
    private var lastCleanupDate: LocalDate? = null

    fun log(
        eventType: String,
        actor: String?,
        ip: String?,
        detail: String,
        result: String = "OK",
        target: String? = null,
        sizeBytes: Long = 0L,
        clientVersion: String? = null,
        authMethod: String? = null,
        hostname: String? = null,
        windowsUser: String? = null
    ) {
        log(
            AuditLogEntry(
                eventType = eventType,
                result = result,
                actor = actor.orEmpty(),
                windowsUser = windowsUser.orEmpty(),
                hostname = hostname.orEmpty(),
                ip = ip.orEmpty(),
                clientVersion = clientVersion.orEmpty(),
                authMethod = authMethod.orEmpty(),
                target = target.orEmpty(),
                sizeBytes = sizeBytes,
                detail = detail
            )
        )
    }

    fun log(entry: AuditLogEntry) {
        val nowLocal = LocalDateTime.now()
        val nowUtc = Instant.now()
        val normalized = AuditLogEntry(
            timestampLocal = entry.timestampLocal.ifBlank { nowLocal.format(LOCAL_TS_FMT) },
            timestampUtc = entry.timestampUtc.ifBlank { UTC_TS_FMT.format(nowUtc) },
            eventType = cleanField(entry.eventType, "INFO"),
            result = cleanField(entry.result, "OK"),
            actor = cleanField(entry.actor, "-"),
            windowsUser = cleanField(entry.windowsUser, "-"),
            hostname = cleanField(entry.hostname, "-"),
            ip = cleanField(entry.ip, "-"),
            clientVersion = cleanField(entry.clientVersion, "-"),
            authMethod = cleanField(entry.authMethod, "-"),
            target = cleanField(entry.target, "-"),
            sizeBytes = entry.sizeBytes.coerceAtLeast(0L),
            detail = entry.detail
        )
        val jsonLine = normalized.toJson().toString() + "\n"
        val csvLine = buildCsvLine(normalized) + "\n"

        synchronized(lock) {
            try {
                if (!logsDir.exists()) logsDir.mkdirs()
                val today = nowLocal.toLocalDate()
                if (lastCleanupDate != today) {
                    cleanupOldLogsLocked(today, retentionDays)
                    lastCleanupDate = today
                }
                val datePart = today.format(DATE_FMT)
                File(logsDir, "vks-audit-$datePart.jsonl").appendText(jsonLine, Charsets.UTF_8)
                val csvFile = File(logsDir, "vks-audit-$datePart.csv")
                if (!csvFile.exists() || csvFile.length() == 0L) {
                    csvFile.writeText("\uFEFF$CSV_HEADER\n$csvLine", Charsets.UTF_8)
                } else {
                    csvFile.appendText(csvLine, Charsets.UTF_8)
                }
            } catch (_: Exception) {
            }
        }
    }

    fun readRecent(limit: Int = 100): List<AuditLogEntry> {
        val maxItems = limit.coerceIn(1, 500)
        val result = mutableListOf<AuditLogEntry>()
        synchronized(lock) {
            if (!logsDir.exists()) return result
            val files = logsDir.listFiles { f ->
                f.isFile && f.name.startsWith("vks-audit-", ignoreCase = true) && f.name.endsWith(".jsonl", ignoreCase = true)
            }?.sortedByDescending { it.name.lowercase() } ?: return result

            for (file in files) {
                if (result.size >= maxItems) break
                val lines = try {
                    file.readLines(Charsets.UTF_8)
                } catch (_: Exception) {
                    continue
                }
                for (i in lines.lastIndex downTo 0) {
                    if (result.size >= maxItems) break
                    val line = lines[i]
                    if (line.isBlank()) continue
                    try {
                        result.add(AuditLogEntry.fromJson(JSONObject(line)))
                    } catch (_: Exception) {
                    }
                }
            }
        }
        return result
    }

    fun cleanupOldLogs(referenceDate: LocalDate = LocalDate.now()): Int {
        synchronized(lock) {
            return cleanupOldLogsLocked(referenceDate, retentionDays)
        }
    }

    private fun cleanupOldLogsLocked(referenceDate: LocalDate, days: Int): Int {
        if (!logsDir.exists()) return 0
        val effectiveDays = days.coerceAtLeast(1)
        val cutoff = referenceDate.minusDays(effectiveDays.toLong())
        var removed = 0
        val files = logsDir.listFiles { f -> f.isFile && f.name.startsWith("vks-audit-", ignoreCase = true) } ?: return 0
        for (file in files) {
            val nameNoExt = file.nameWithoutExtension
            if (nameNoExt.length < "vks-audit-".length + 10) continue
            val datePart = nameNoExt.substring("vks-audit-".length)
            val fileDate = try {
                LocalDate.parse(datePart, DATE_FMT)
            } catch (_: Exception) {
                null
            }
            if (fileDate != null && fileDate.isBefore(cutoff)) {
                try {
                    if (file.delete()) removed++
                } catch (_: Exception) {
                }
            }
        }
        return removed
    }

    private fun cleanField(value: String?, fallback: String): String {
        val t = value?.trim().orEmpty()
        return t.ifEmpty { fallback }
    }

    private fun buildCsvLine(e: AuditLogEntry): String {
        val localTs = e.timestampLocal.ifBlank { e.timestampUtc.ifBlank { "-" } }
        val sizeStr = if (e.sizeBytes > 0L) e.sizeBytes.toString() else "-"
        return listOf(
            localTs,
            e.eventType,
            e.result,
            e.actor,
            e.windowsUser,
            e.hostname,
            e.ip,
            e.clientVersion,
            e.authMethod,
            e.target,
            sizeStr,
            e.detail
        ).joinToString(";") { csvEscape(it) }
    }

    private fun csvEscape(raw: String): String {
        var s = raw.replace('\r', ' ').replace('\n', ' ')
        if (s.isNotEmpty() && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t')) {
            s = "'$s"
        }
        val mustQuote = s.contains(';') || s.contains('"') || s.contains(',')
        return if (!mustQuote) s else "\"${s.replace("\"", "\"\"")}\""
    }
}
