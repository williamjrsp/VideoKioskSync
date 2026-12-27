package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.model.MediaScheduleRule
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime
import java.time.format.DateTimeFormatter

class PlaylistRulesStore(private val rulesFile: File) {
    private data class FolderRules(
        var order: MutableList<String> = mutableListOf(),
        var disabled: MutableSet<String> = linkedSetOf(),
        var schedules: MutableMap<String, MediaScheduleRule> = linkedMapOf()
    )

    private val lock = Any()
    private var cache: MutableMap<String, FolderRules>? = null

    fun normalizeFolderKey(folderPath: String): String {
        val trimmed = folderPath.trim()
        if (trimmed.isEmpty()) return ""
        val normalized = try {
            File(trimmed).canonicalPath
        } catch (_: Exception) {
            trimmed
        }
        return normalized.trimEnd('/', '\\').lowercase()
    }

    private fun normalizeFileName(fileName: String): String {
        val trimmed = fileName.trim()
        if (trimmed.isEmpty()) return ""
        return File(trimmed).name.ifBlank { trimmed }
    }

    fun setOrder(folderPath: String, orderedFileNames: List<String>) {
        val key = normalizeFolderKey(folderPath)
        if (key.isEmpty()) return
        val seen = linkedSetOf<String>()
        val cleaned = mutableListOf<String>()
        for (raw in orderedFileNames) {
            val name = normalizeFileName(raw)
            if (name.isNotEmpty() && seen.add(name.lowercase())) {
                cleaned.add(name)
            }
        }
        synchronized(lock) {
            val store = loadLocked()
            val rules = store.getOrPut(key) { FolderRules() }
            rules.order = cleaned
            saveLocked(store)
        }
    }

    fun getOrder(folderPath: String): List<String> {
        val key = normalizeFolderKey(folderPath)
        if (key.isEmpty()) return emptyList()
        synchronized(lock) {
            return loadLocked()[key]?.order?.toList() ?: emptyList()
        }
    }

    fun setDisabled(folderPath: String, fileName: String, disabled: Boolean) {
        val key = normalizeFolderKey(folderPath)
        val name = normalizeFileName(fileName)
        if (key.isEmpty() || name.isEmpty()) return
        synchronized(lock) {
            val store = loadLocked()
            val rules = store.getOrPut(key) { FolderRules() }
            rules.disabled.removeAll { it.equals(name, ignoreCase = true) }
            if (disabled) rules.disabled.add(name)
            saveLocked(store)
        }
    }

    fun isDisabled(folderPath: String, fileName: String): Boolean {
        val key = normalizeFolderKey(folderPath)
        val name = normalizeFileName(fileName)
        if (key.isEmpty() || name.isEmpty()) return false
        synchronized(lock) {
            return loadLocked()[key]?.disabled?.any { it.equals(name, ignoreCase = true) } == true
        }
    }

    fun setSchedule(folderPath: String, fileName: String, rule: MediaScheduleRule?) {
        val key = normalizeFolderKey(folderPath)
        val name = normalizeFileName(fileName)
        if (key.isEmpty() || name.isEmpty()) return
        synchronized(lock) {
            val store = loadLocked()
            val rules = store.getOrPut(key) { FolderRules() }
            val existingKey = rules.schedules.keys.firstOrNull { it.equals(name, ignoreCase = true) }
            if (existingKey != null) rules.schedules.remove(existingKey)
            if (rule != null) {
                rules.schedules[name] = rule.copy(
                    startDate = rule.startDate.trim(),
                    endDate = rule.endDate.trim(),
                    startTime = rule.startTime.trim(),
                    endTime = rule.endTime.trim(),
                    daysOfWeek = rule.daysOfWeek.filter { it in 0..6 }.distinct().sorted()
                )
            }
            saveLocked(store)
        }
    }

    fun getSchedule(folderPath: String, fileName: String): MediaScheduleRule? {
        val key = normalizeFolderKey(folderPath)
        val name = normalizeFileName(fileName)
        if (key.isEmpty() || name.isEmpty()) return null
        synchronized(lock) {
            val map = loadLocked()[key]?.schedules ?: return null
            return map.entries.firstOrNull { it.key.equals(name, ignoreCase = true) }?.value
        }
    }

    fun isScheduleActiveAt(rule: MediaScheduleRule?, localNow: LocalDateTime): Boolean {
        if (rule == null || !rule.enabled) return true
        val dateFmt = DateTimeFormatter.ISO_LOCAL_DATE

        if (rule.startDate.isNotBlank()) {
            val start = try { LocalDate.parse(rule.startDate.trim(), dateFmt) } catch (_: Exception) { null }
            if (start != null && localNow.toLocalDate().isBefore(start)) return false
        }
        if (rule.endDate.isNotBlank()) {
            val end = try { LocalDate.parse(rule.endDate.trim(), dateFmt) } catch (_: Exception) { null }
            if (end != null && localNow.toLocalDate().isAfter(end)) return false
        }
        if (rule.daysOfWeek.isNotEmpty()) {
            // C# DayOfWeek: Sunday=0 .. Saturday=6
            val dow = localNow.dayOfWeek.value % 7
            if (!rule.daysOfWeek.contains(dow)) return false
        }
        val startTime = parseHourMinute(rule.startTime)
        val endTime = parseHourMinute(rule.endTime)
        if (startTime != null || endTime != null) {
            val nowTime = localNow.toLocalTime()
            if (startTime != null && endTime != null) {
                if (!startTime.isAfter(endTime)) {
                    if (nowTime.isBefore(startTime) || nowTime.isAfter(endTime)) return false
                } else {
                    // Midnight-wrap range (e.g. 22:00 - 06:00)
                    if (nowTime.isBefore(startTime) && nowTime.isAfter(endTime)) return false
                }
            } else if (startTime != null) {
                if (nowTime.isBefore(startTime)) return false
            } else if (endTime != null) {
                if (nowTime.isAfter(endTime)) return false
            }
        }
        return true
    }

    fun isMediaActiveAt(folderPath: String, fileName: String, localNow: LocalDateTime = LocalDateTime.now()): Boolean {
        if (isDisabled(folderPath, fileName)) return false
        return isScheduleActiveAt(getSchedule(folderPath, fileName), localNow)
    }

    fun applyOrder(folderPath: String, files: List<File>): List<File> {
        if (files.isEmpty()) return emptyList()
        val customOrder = getOrder(folderPath)
        if (customOrder.isEmpty()) {
            return files.sortedBy { it.name.lowercase() }
        }
        val byName = LinkedHashMap<String, File>()
        val remaining = mutableListOf<File>()
        for (f in files) {
            val key = f.name.lowercase()
            if (!byName.containsKey(key)) byName[key] = f else remaining.add(f)
        }
        val added = hashSetOf<String>()
        val result = mutableListOf<File>()
        for (orderedName in customOrder) {
            val key = orderedName.lowercase()
            val match = byName[key]
            if (match != null && added.add(key)) result.add(match)
        }
        for ((k, v) in byName) {
            if (!added.contains(k)) remaining.add(v)
        }
        remaining.sortBy { it.name.lowercase() }
        result.addAll(remaining)
        return result
    }

    private fun parseHourMinute(raw: String?): LocalTime? {
        val s = raw?.trim().orEmpty()
        if (s.isEmpty()) return null
        val parts = s.split(':')
        if (parts.size !in 2..3) return null
        val h = parts[0].toIntOrNull() ?: return null
        val m = parts[1].toIntOrNull() ?: return null
        val sec = if (parts.size == 3) parts[2].toIntOrNull() ?: return null else 0
        if (h !in 0..23 || m !in 0..59 || sec !in 0..59) return null
        return LocalTime.of(h, m, sec)
    }

    private fun loadLocked(): MutableMap<String, FolderRules> {
        cache?.let { return it }
        val result = LinkedHashMap<String, FolderRules>()
        if (rulesFile.exists()) {
            try {
                val root = JSONObject(rulesFile.readText(Charsets.UTF_8))
                val keys = root.keys()
                while (keys.hasNext()) {
                    val rawKey = keys.next()
                    val normKey = normalizeFolderKey(rawKey)
                    val obj = root.optJSONObject(rawKey) ?: continue
                    val fr = FolderRules()
                    val orderArr = obj.optJSONArray("Order")
                    if (orderArr != null) {
                        for (i in 0 until orderArr.length()) {
                            val name = normalizeFileName(orderArr.optString(i, ""))
                            if (name.isNotEmpty()) fr.order.add(name)
                        }
                    }
                    val disabledArr = obj.optJSONArray("Disabled")
                    if (disabledArr != null) {
                        for (i in 0 until disabledArr.length()) {
                            val name = normalizeFileName(disabledArr.optString(i, ""))
                            if (name.isNotEmpty()) fr.disabled.add(name)
                        }
                    }
                    val schedObj = obj.optJSONObject("Schedules")
                    if (schedObj != null) {
                        val skeys = schedObj.keys()
                        while (skeys.hasNext()) {
                            val sk = skeys.next()
                            val fname = normalizeFileName(sk)
                            val rule = MediaScheduleRule.fromJson(schedObj.optJSONObject(sk))
                            if (fname.isNotEmpty() && rule != null) fr.schedules[fname] = rule
                        }
                    }
                    result[normKey] = fr
                }
            } catch (_: Exception) {
            }
        }
        cache = result
        return result
    }

    private fun saveLocked(store: MutableMap<String, FolderRules>) {
        cache = store
        try {
            val root = JSONObject()
            for ((k, fr) in store) {
                val obj = JSONObject()
                obj.put("Order", JSONArray().apply { fr.order.forEach { put(it) } })
                obj.put("Disabled", JSONArray().apply { fr.disabled.forEach { put(it) } })
                obj.put("Schedules", JSONObject().apply {
                    fr.schedules.forEach { (fname, rule) -> put(fname, rule.toJson()) }
                })
                root.put(k, obj)
            }
            PlayerConfig.writeAtomic(rulesFile, root.toString(2))
        } catch (_: Exception) {
        }
    }
}
