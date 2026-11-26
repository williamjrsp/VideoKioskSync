package com.wjr.videokiosksync.client.data

import android.content.Context
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import org.json.JSONArray
import org.json.JSONObject
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class ClientStorage(context: Context) {
    private val prefs = context.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE)

    var clientName: String
        get() = prefs.getString("client_name", "Usuario1")?.ifBlank { "Usuario1" } ?: "Usuario1"
        set(value) {
            prefs.edit().putString("client_name", value.trim().ifBlank { "Usuario1" }).apply()
        }

    var darkTheme: Boolean
        get() = prefs.getBoolean("dark_theme", true)
        set(value) {
            prefs.edit().putBoolean("dark_theme", value).apply()
        }

    fun getSavedTotems(): List<SavedTotemEntry> {
        val raw = prefs.getString("saved_totems", "[]") ?: "[]"
        val list = mutableListOf<SavedTotemEntry>()
        try {
            val arr = JSONArray(raw)
            for (i in 0 until arr.length()) {
                val obj = arr.getJSONObject(i)
                list.add(
                    SavedTotemEntry(
                        totemId = obj.optString("totemId"),
                        totemName = obj.optString("totemName"),
                        lastKnownIp = obj.optString("lastKnownIp"),
                        httpPort = obj.optInt("httpPort", 8899).let { if (it <= 0) 8899 else it },
                        authToken = obj.optString("authToken"),
                        lastConnected = obj.optString("lastConnected"),
                        isFavorite = obj.optBoolean("isFavorite", false)
                    )
                )
            }
        } catch (_: Exception) {
        }
        return sortFavoritesFirst(list)
    }

    fun upsertTotem(
        totemId: String,
        totemName: String,
        ip: String,
        port: Int,
        token: String
    ): List<SavedTotemEntry> {
        val current = getSavedTotems().toMutableList()
        val existing = current.firstOrNull {
            (totemId.isNotBlank() && it.totemId.equals(totemId, ignoreCase = true)) ||
                (totemId.isBlank() && it.lastKnownIp.equals(ip, ignoreCase = true))
        }
        val wasFav = existing?.isFavorite ?: false
        if (existing != null) current.remove(existing)

        val now = SimpleDateFormat("dd/MM/yyyy HH:mm", Locale.getDefault()).format(Date())
        current.add(
            0,
            SavedTotemEntry(
                totemId = totemId,
                totemName = totemName.ifBlank { ip },
                lastKnownIp = ip,
                httpPort = if (port > 0) port else 8899,
                authToken = token,
                lastConnected = now,
                isFavorite = wasFav
            )
        )
        val trimmed = sortFavoritesFirst(current).take(15)
        saveTotems(trimmed)
        return trimmed
    }

    fun toggleFavorite(totemId: String, ip: String): List<SavedTotemEntry> {
        val current = getSavedTotems().map {
            val match = (totemId.isNotBlank() && it.totemId.equals(totemId, ignoreCase = true)) ||
                (totemId.isBlank() && it.lastKnownIp.equals(ip, ignoreCase = true))
            if (match) it.copy(isFavorite = !it.isFavorite) else it
        }
        val sorted = sortFavoritesFirst(current)
        saveTotems(sorted)
        return sorted
    }

    fun removeTotem(totemId: String, ip: String): List<SavedTotemEntry> {
        val filtered = getSavedTotems().filterNot {
            (totemId.isNotBlank() && it.totemId.equals(totemId, ignoreCase = true)) ||
                (totemId.isBlank() && it.lastKnownIp.equals(ip, ignoreCase = true))
        }
        saveTotems(filtered)
        return filtered
    }

    private fun sortFavoritesFirst(list: List<SavedTotemEntry>): List<SavedTotemEntry> {
        return list.sortedByDescending { it.isFavorite }
    }

    private fun saveTotems(list: List<SavedTotemEntry>) {
        val arr = JSONArray()
        for (item in list) {
            val obj = JSONObject()
            obj.put("totemId", item.totemId)
            obj.put("totemName", item.totemName)
            obj.put("lastKnownIp", item.lastKnownIp)
            obj.put("httpPort", item.httpPort)
            obj.put("authToken", item.authToken)
            obj.put("lastConnected", item.lastConnected)
            obj.put("isFavorite", item.isFavorite)
            arr.put(obj)
        }
        prefs.edit().putString("saved_totems", arr.toString()).apply()
    }
}
