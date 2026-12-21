package com.wjr.videokiosksync.client.data

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import org.json.JSONArray
import org.json.JSONObject
import java.security.KeyStore
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

class ClientStorage(context: Context) {
    private val prefs = context.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE)

    var clientName: String
        get() = synchronized(lock) {
            prefs.getString("client_name", "Usuario1")?.ifBlank { "Usuario1" } ?: "Usuario1"
        }
        set(value) {
            synchronized(lock) {
                prefs.edit().putString("client_name", value.trim().ifBlank { "Usuario1" }).apply()
            }
        }

    var darkTheme: Boolean
        get() = synchronized(lock) { prefs.getBoolean("dark_theme", true) }
        set(value) {
            synchronized(lock) {
                prefs.edit().putBoolean("dark_theme", value).apply()
            }
        }

    var notifyConnectionLost: Boolean
        get() = synchronized(lock) { prefs.getBoolean("notify_connection_lost", true) }
        set(value) {
            synchronized(lock) { prefs.edit().putBoolean("notify_connection_lost", value).apply() }
        }

    var notifyUploadComplete: Boolean
        get() = synchronized(lock) { prefs.getBoolean("notify_upload_complete", true) }
        set(value) {
            synchronized(lock) { prefs.edit().putBoolean("notify_upload_complete", value).apply() }
        }

    var notifySessionExpiring: Boolean
        get() = synchronized(lock) { prefs.getBoolean("notify_session_expiring", true) }
        set(value) {
            synchronized(lock) { prefs.edit().putBoolean("notify_session_expiring", value).apply() }
        }

    var notifySound: Boolean
        get() = synchronized(lock) { prefs.getBoolean("notify_sound", false) }
        set(value) {
            synchronized(lock) { prefs.edit().putBoolean("notify_sound", value).apply() }
        }

    var pairedTotemId: String
        get() = synchronized(lock) { prefs.getString("paired_totem_id", "") ?: "" }
        set(value) {
            synchronized(lock) {
                prefs.edit().putString("paired_totem_id", value).apply()
            }
        }

    var pairedTotemName: String
        get() = synchronized(lock) { prefs.getString("paired_totem_name", "") ?: "" }
        set(value) {
            synchronized(lock) {
                prefs.edit().putString("paired_totem_name", value).apply()
            }
        }

    var lastKnownIp: String
        get() = synchronized(lock) { prefs.getString("last_known_ip", "") ?: "" }
        set(value) {
            synchronized(lock) {
                prefs.edit().putString("last_known_ip", value).apply()
            }
        }

    var httpPort: Int
        get() = synchronized(lock) {
            prefs.getInt("http_port", AppInfo.DEFAULT_HTTP_PORT).let {
                if (it <= 0 || it == 8899) AppInfo.DEFAULT_HTTP_PORT else it
            }
        }
        set(value) {
            synchronized(lock) {
                val safePort = if (value > 0) value else AppInfo.DEFAULT_HTTP_PORT
                prefs.edit().putInt("http_port", safePort).apply()
            }
        }

    var authToken: String
        get() = synchronized(lock) { decryptSecret(prefs.getString("auth_token", "") ?: "") }
        set(value) {
            synchronized(lock) {
                prefs.edit().putString("auth_token", encryptSecret(value)).apply()
            }
        }

    var certFingerprint: String
        get() = synchronized(lock) { prefs.getString("cert_fingerprint", "") ?: "" }
        set(value) {
            synchronized(lock) {
                prefs.edit().putString("cert_fingerprint", value).apply()
            }
        }

    val isPaired: Boolean
        get() = synchronized(lock) {
            (prefs.getString("paired_totem_id", "") ?: "").isNotBlank() &&
                decryptSecret(prefs.getString("auth_token", "") ?: "").isNotBlank()
        }

    fun setActivePairing(
        totemId: String,
        totemName: String,
        ip: String,
        port: Int,
        authToken: String,
        certFingerprint: String = ""
    ) = synchronized(lock) {
        setActivePairingLocked(totemId, totemName, ip, port, authToken, certFingerprint)
    }

    fun clearPairing() = synchronized(lock) {
        val currentId = prefs.getString("paired_totem_id", "") ?: ""
        val currentIp = prefs.getString("last_known_ip", "") ?: ""
        prefs.edit()
            .putString("paired_totem_id", "")
            .putString("paired_totem_name", "")
            .putString("last_known_ip", "")
            .putInt("http_port", AppInfo.DEFAULT_HTTP_PORT)
            .putString("auth_token", "")
            .putString("cert_fingerprint", "")
            .apply()
        if (currentId.isNotBlank() || currentIp.isNotBlank()) {
            removeTotemLocked(currentId, currentIp)
        }
    }

    fun getSavedTotems(): List<SavedTotemEntry> = synchronized(lock) {
        getSavedTotemsLocked()
    }

    fun findSavedTotem(totemId: String?, ip: String? = null): SavedTotemEntry? = synchronized(lock) {
        findSavedTotemLocked(getSavedTotemsLocked(), totemId, ip)
    }

    fun upsertTotem(
        totemId: String,
        totemName: String,
        ip: String,
        port: Int,
        token: String,
        certFingerprint: String = ""
    ): List<SavedTotemEntry> {
        return upsertTotem(
            SavedTotemEntry(
                totemId = totemId,
                totemName = totemName,
                lastKnownIp = ip,
                httpPort = port,
                authToken = token,
                certFingerprint = certFingerprint
            )
        )
    }

    fun upsertTotem(entry: SavedTotemEntry): List<SavedTotemEntry> = synchronized(lock) {
        val current = getSavedTotemsLocked().toMutableList()
        val existing = current.firstOrNull {
            (entry.totemId.isNotBlank() && it.totemId.equals(entry.totemId, ignoreCase = true)) ||
                (entry.totemId.isBlank() && entry.lastKnownIp.isNotBlank() &&
                    it.lastKnownIp.equals(entry.lastKnownIp, ignoreCase = true))
        }
        val wasFav = existing?.isFavorite ?: entry.isFavorite
        if (existing != null) current.remove(existing)

        val now = entry.lastConnected.ifBlank {
            SimpleDateFormat("dd/MM/yyyy HH:mm", Locale.getDefault()).format(Date())
        }
        val resolvedName = entry.totemName.ifBlank { entry.lastKnownIp.ifBlank { "Totem" } }
        val resolvedPort = if (entry.httpPort > 0) entry.httpPort else AppInfo.DEFAULT_HTTP_PORT
        val resolvedCertFp = entry.certFingerprint.ifBlank { existing?.certFingerprint.orEmpty() }
        val newEntry = SavedTotemEntry(
            totemId = entry.totemId,
            totemName = resolvedName,
            lastKnownIp = entry.lastKnownIp,
            httpPort = resolvedPort,
            authToken = entry.authToken,
            lastConnected = now,
            isFavorite = wasFav,
            certFingerprint = resolvedCertFp
        )

        current.add(0, newEntry)
        val trimmed = sortFavoritesFirst(current).take(15)
        saveTotemsLocked(trimmed)
        setActivePairingLocked(
            totemId = newEntry.totemId,
            totemName = newEntry.totemName,
            ip = newEntry.lastKnownIp,
            port = newEntry.httpPort,
            authToken = newEntry.authToken,
            certFingerprint = newEntry.certFingerprint
        )
        trimmed
    }

    fun toggleFavorite(totemId: String?, ip: String? = null): List<SavedTotemEntry> = synchronized(lock) {
        val list = getSavedTotemsLocked()
        val target = findSavedTotemLocked(list, totemId, ip) ?: return@synchronized list
        val updated = list.map { item ->
            if (item == target) item.copy(isFavorite = !item.isFavorite) else item
        }
        val sorted = sortFavoritesFirst(updated)
        saveTotemsLocked(sorted)
        sorted
    }

    fun removeTotem(totemId: String?, ip: String? = null): List<SavedTotemEntry> = synchronized(lock) {
        removeTotemLocked(totemId, ip)
    }

    private fun setActivePairingLocked(
        totemId: String,
        totemName: String,
        ip: String,
        port: Int,
        authToken: String,
        certFingerprint: String = ""
    ) {
        val safePort = if (port > 0) port else AppInfo.DEFAULT_HTTP_PORT
        prefs.edit()
            .putString("paired_totem_id", totemId)
            .putString("paired_totem_name", totemName)
            .putString("last_known_ip", ip)
            .putInt("http_port", safePort)
            .putString("auth_token", encryptSecret(authToken))
            .putString("cert_fingerprint", certFingerprint)
            .apply()
    }

    private fun getSavedTotemsLocked(): List<SavedTotemEntry> {
        val raw = prefs.getString("saved_totems", "[]") ?: "[]"
        val list = mutableListOf<SavedTotemEntry>()
        try {
            val arr = JSONArray(raw)
            for (i in 0 until arr.length()) {
                val obj = arr.optJSONObject(i) ?: continue
                list.add(
                    SavedTotemEntry(
                        totemId = optSafeString(obj, "totemId"),
                        totemName = optSafeString(obj, "totemName"),
                        lastKnownIp = optSafeString(obj, "lastKnownIp"),
                        httpPort = obj.optInt("httpPort", AppInfo.DEFAULT_HTTP_PORT).let {
                            if (it <= 0 || it == 8899) AppInfo.DEFAULT_HTTP_PORT else it
                        },
                        authToken = decryptSecret(optSafeString(obj, "authToken")),
                        lastConnected = optSafeString(obj, "lastConnected"),
                        isFavorite = obj.optBoolean("isFavorite", false),
                        certFingerprint = optSafeString(obj, "certFingerprint")
                    )
                )
            }
        } catch (_: Exception) {
            return emptyList()
        }
        return sortFavoritesFirst(list)
    }

    private fun findSavedTotemLocked(
        list: List<SavedTotemEntry>,
        totemId: String?,
        ip: String?
    ): SavedTotemEntry? {
        if (!totemId.isNullOrBlank()) {
            list.firstOrNull { it.totemId.equals(totemId, ignoreCase = true) }?.let { return it }
        }
        if (!ip.isNullOrBlank()) {
            list.firstOrNull { it.lastKnownIp.equals(ip, ignoreCase = true) }?.let { return it }
        }
        return null
    }

    private fun removeTotemLocked(totemId: String?, ip: String?): List<SavedTotemEntry> {
        val tid = totemId.orEmpty()
        val ipStr = ip.orEmpty()
        val current = getSavedTotemsLocked()
        val removed = mutableListOf<SavedTotemEntry>()
        val filtered = current.filterNot { item ->
            val match = (tid.isNotBlank() && item.totemId.equals(tid, ignoreCase = true)) ||
                (tid.isBlank() && ipStr.isNotBlank() && item.lastKnownIp.equals(ipStr, ignoreCase = true))
            if (match) removed.add(item)
            match
        }
        saveTotemsLocked(filtered)

        val activeId = prefs.getString("paired_totem_id", "") ?: ""
        val activeIp = prefs.getString("last_known_ip", "") ?: ""
        val activeRemoved = removed.any {
            (activeId.isNotBlank() && it.totemId.equals(activeId, ignoreCase = true)) ||
                (activeId.isBlank() && activeIp.isNotBlank() && it.lastKnownIp.equals(activeIp, ignoreCase = true))
        } || (tid.isNotBlank() && activeId.equals(tid, ignoreCase = true)) ||
            (tid.isBlank() && ipStr.isNotBlank() && activeId.isBlank() && activeIp.equals(ipStr, ignoreCase = true))

        if (activeRemoved) {
            prefs.edit()
                .putString("paired_totem_id", "")
                .putString("paired_totem_name", "")
                .putString("last_known_ip", "")
                .putInt("http_port", AppInfo.DEFAULT_HTTP_PORT)
                .putString("auth_token", "")
                .putString("cert_fingerprint", "")
                .apply()
        }
        return filtered
    }

    private fun sortFavoritesFirst(list: List<SavedTotemEntry>): List<SavedTotemEntry> {
        return list.sortedByDescending { it.isFavorite }
    }

    private fun saveTotemsLocked(list: List<SavedTotemEntry>) {
        val arr = JSONArray()
        for (item in list) {
            val obj = JSONObject()
            obj.put("totemId", item.totemId)
            obj.put("totemName", item.totemName)
            obj.put("lastKnownIp", item.lastKnownIp)
            obj.put("httpPort", item.httpPort)
            obj.put("authToken", encryptSecret(item.authToken))
            obj.put("lastConnected", item.lastConnected)
            obj.put("isFavorite", item.isFavorite)
            obj.put("certFingerprint", item.certFingerprint)
            arr.put(obj)
        }
        prefs.edit().putString("saved_totems", arr.toString()).apply()
    }

    private fun optSafeString(obj: JSONObject, key: String): String {
        if (obj.isNull(key)) return ""
        return obj.optString(key, "")
    }

    private fun getOrCreateKeyStoreKey(): SecretKey? {
        return try {
            val ks = KeyStore.getInstance(ANDROID_KEYSTORE).apply { load(null) }
            val existing = ks.getKey(KEYSTORE_ALIAS, null) as? SecretKey
            if (existing != null) return existing
            val keyGen = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, ANDROID_KEYSTORE)
            val spec = KeyGenParameterSpec.Builder(
                KEYSTORE_ALIAS,
                KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT
            )
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build()
            keyGen.init(spec)
            keyGen.generateKey()
        } catch (_: Throwable) {
            null
        }
    }

    private fun encryptSecret(plain: String): String {
        if (plain.isBlank()) return ""
        return try {
            val key = getOrCreateKeyStoreKey() ?: return plain
            val cipher = Cipher.getInstance(AES_GCM_TRANSFORMATION)
            cipher.init(Cipher.ENCRYPT_MODE, key)
            val iv = cipher.iv
            val ciphertext = cipher.doFinal(plain.toByteArray(Charsets.UTF_8))
            val combined = ByteArray(iv.size + ciphertext.size)
            System.arraycopy(iv, 0, combined, 0, iv.size)
            System.arraycopy(ciphertext, 0, combined, iv.size, ciphertext.size)
            ENC_PREFIX + Base64.encodeToString(combined, Base64.NO_WRAP)
        } catch (_: Throwable) {
            plain
        }
    }

    private fun decryptSecret(stored: String): String {
        if (stored.isBlank()) return ""
        if (!stored.startsWith(ENC_PREFIX)) return stored
        return try {
            val payload = Base64.decode(stored.removePrefix(ENC_PREFIX), Base64.NO_WRAP)
            if (payload.size <= GCM_IV_LENGTH_BYTES) return ""
            val iv = payload.copyOfRange(0, GCM_IV_LENGTH_BYTES)
            val ciphertext = payload.copyOfRange(GCM_IV_LENGTH_BYTES, payload.size)
            val key = getOrCreateKeyStoreKey() ?: return ""
            val cipher = Cipher.getInstance(AES_GCM_TRANSFORMATION)
            cipher.init(Cipher.DECRYPT_MODE, key, GCMParameterSpec(GCM_TAG_LENGTH_BITS, iv))
            String(cipher.doFinal(ciphertext), Charsets.UTF_8)
        } catch (_: Throwable) {
            ""
        }
    }

    companion object {
        private val lock = Any()
        private const val ANDROID_KEYSTORE = "AndroidKeyStore"
        private const val KEYSTORE_ALIAS = "vks_client_token_aes_key"
        private const val AES_GCM_TRANSFORMATION = "AES/GCM/NoPadding"
        private const val ENC_PREFIX = "enc:"
        private const val GCM_IV_LENGTH_BYTES = 12
        private const val GCM_TAG_LENGTH_BITS = 128
    }
}
