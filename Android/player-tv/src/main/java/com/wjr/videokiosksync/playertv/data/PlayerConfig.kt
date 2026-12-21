package com.wjr.videokiosksync.playertv.data

import android.content.Context
import android.os.Build
import android.os.Environment
import com.wjr.videokiosksync.playertv.AppInfo
import com.wjr.videokiosksync.playertv.model.PairedClientInfo
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.UUID

class PlayerConfig(private val baseDir: File, private val defaultMediaDir: File) {
    private val settingsFile = File(baseDir, "player_settings.json")
    private val pairedClientsFile = File(baseDir, "paired_clients.json")
    private val lock = Any()

    @Volatile var totemId: String = UUID.randomUUID().toString()
    @Volatile var totemName: String = defaultDeviceName()
    @Volatile var httpPort: Int = AppInfo.DEFAULT_HTTP_PORT
    @Volatile var discoveryPort: Int = AppInfo.DEFAULT_DISCOVERY_PORT
    @Volatile var folderPath: String = defaultMediaDir.absolutePath
    @Volatile var lastVideoPath: String = ""
    @Volatile var playlistMode: Boolean = false
    @Volatile var loopSingle: Boolean = true
    @Volatile var muted: Boolean = false
    @Volatile var startupMode: String = "Kiosk" // "Normal" ou "Kiosk"
    @Volatile var fixedPasswordHash: String = ""
    @Volatile var imageSlideSeconds: Int = 10
    @Volatile var runtimeHttpPort: Int = 0
    @Volatile var runtimeCertFingerprint: String = ""

    val effectiveHttpPort: Int
        get() = if (runtimeHttpPort > 0) runtimeHttpPort else if (httpPort > 0) httpPort else AppInfo.DEFAULT_HTTP_PORT

    val hasFixedPassword: Boolean
        get() = fixedPasswordHash.isNotBlank()

    fun fallbackMediaDir(): File = defaultMediaDir

    init {
        if (!baseDir.exists()) baseDir.mkdirs()
        if (!defaultMediaDir.exists()) defaultMediaDir.mkdirs()
        load()
    }

    fun load() {
        synchronized(lock) {
            if (!settingsFile.exists()) {
                save()
                return
            }
            try {
                val obj = JSONObject(settingsFile.readText())
                totemId = optNonNullString(obj, "TotemId").ifBlank { UUID.randomUUID().toString() }
                totemName = optNonNullString(obj, "TotemName").ifBlank { defaultDeviceName() }
                val hp = obj.optInt("HttpPort", AppInfo.DEFAULT_HTTP_PORT)
                httpPort = if (hp <= 0 || hp == 8899) AppInfo.DEFAULT_HTTP_PORT else hp
                val dp = obj.optInt("DiscoveryPort", AppInfo.DEFAULT_DISCOVERY_PORT)
                discoveryPort = if (dp <= 0 || dp == 8898) AppInfo.DEFAULT_DISCOVERY_PORT else dp
                val fp = optNonNullString(obj, "FolderPath")
                val publicPreferred = publicDownloadsMediaDir()
                val isLegacyPrivateDefault = fp.contains("/Android/data/", ignoreCase = true) ||
                    fp.contains("/files/media", ignoreCase = true)
                folderPath = when {
                    fp.isBlank() -> defaultMediaDir.absolutePath
                    isLegacyPrivateDefault && isDirWritable(publicPreferred) -> publicPreferred.absolutePath
                    isDirWritable(File(fp)) -> fp
                    else -> defaultMediaDir.absolutePath
                }
                lastVideoPath = optNonNullString(obj, "LastVideoPath")
                playlistMode = obj.optBoolean("PlaylistMode", false)
                loopSingle = obj.optBoolean("LoopSingle", true)
                muted = obj.optBoolean("Muted", false)
                startupMode = optNonNullString(obj, "StartupMode", "Kiosk").ifBlank { "Kiosk" }
                fixedPasswordHash = optNonNullString(obj, "FixedPasswordHash")
                imageSlideSeconds = obj.optInt("ImageSlideSeconds", 10).coerceIn(3, 300)
            } catch (_: Exception) {
                save()
            }
        }
    }

    fun save() {
        synchronized(lock) {
            try {
                if (!baseDir.exists()) baseDir.mkdirs()
                val obj = JSONObject().apply {
                    put("TotemId", totemId)
                    put("TotemName", totemName)
                    put("HttpPort", httpPort)
                    put("DiscoveryPort", discoveryPort)
                    put("FolderPath", folderPath)
                    put("LastVideoPath", lastVideoPath)
                    put("PlaylistMode", playlistMode)
                    put("LoopSingle", loopSingle)
                    put("Muted", muted)
                    put("StartupMode", startupMode)
                    put("FixedPasswordHash", fixedPasswordHash)
                    put("ImageSlideSeconds", imageSlideSeconds)
                }
                settingsFile.writeText(obj.toString(2))
            } catch (_: Exception) {
            }
        }
    }

    fun loadPairedClients(): MutableList<PairedClientInfo> {
        synchronized(lock) {
            val result = mutableListOf<PairedClientInfo>()
            if (!pairedClientsFile.exists()) return result
            try {
                val arr = JSONArray(pairedClientsFile.readText())
                for (i in 0 until arr.length()) {
                    val obj = arr.optJSONObject(i) ?: continue
                    result.add(PairedClientInfo.fromJson(obj))
                }
            } catch (_: Exception) {
            }
            return result
        }
    }

    fun savePairedClients(list: List<PairedClientInfo>) {
        synchronized(lock) {
            try {
                if (!baseDir.exists()) baseDir.mkdirs()
                val arr = JSONArray()
                for (item in list) arr.put(item.toJson())
                pairedClientsFile.writeText(arr.toString(2))
            } catch (_: Exception) {
            }
        }
    }

    companion object {
        fun publicDownloadsMediaDir(): File {
            val downloads = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS)
            return File(downloads, "VKS Player")
        }

        fun isDirWritable(dir: File): Boolean {
            return try {
                if (!dir.exists() && !dir.mkdirs()) return false
                if (!dir.isDirectory) return false
                val probe = File(dir, ".vks_write_probe_${System.nanoTime()}")
                probe.outputStream().use { it.write(1) }
                probe.delete()
                true
            } catch (_: Exception) {
                false
            }
        }

        fun resolveWritableMediaDir(context: Context): File {
            val appCtx = context.applicationContext
            val publicDir = publicDownloadsMediaDir()
            if (isDirWritable(publicDir)) return publicDir

            val extDir = appCtx.getExternalFilesDir("media")
            if (extDir != null && isDirWritable(extDir)) return extDir

            return File(appCtx.filesDir, "media").apply {
                if (!exists()) mkdirs()
            }
        }

        fun fromContext(context: Context): PlayerConfig {
            val appCtx = context.applicationContext
            val mediaDir = resolveWritableMediaDir(appCtx)
            return PlayerConfig(appCtx.filesDir, mediaDir)
        }

        private fun optNonNullString(obj: JSONObject, key: String, default: String = ""): String {
            if (obj.isNull(key)) return default
            val v = obj.opt(key) ?: return default
            return if (v === JSONObject.NULL) default else v.toString()
        }

        private fun defaultDeviceName(): String {
            val model = Build.MODEL?.trim().orEmpty()
            return if (model.isNotEmpty()) "VKS TV ($model)" else "VKS TV 1"
        }
    }
}
