package com.wjr.videokiosksync.playertv.data

import android.content.Context
import android.os.Build
import android.os.Environment
import com.wjr.videokiosksync.playertv.AppInfo
import com.wjr.videokiosksync.playertv.model.PairedClientInfo
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.security.SecureRandom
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
    @Volatile var startupMode: String = "Normal" // "Normal" ou "Kiosk"
    @Volatile var fixedPasswordHash: String = ""
    @Volatile var discoveryProofKey: String = generateProofKey()
    @Volatile var imageDisplaySeconds: Int = 8
    @Volatile var imageDurations: Map<String, Int> = emptyMap()
    @Volatile var folderHistory: List<String> = emptyList()
    @Volatile var rotationDegrees: Int = 0
    @Volatile var autoCheckUpdates: Boolean = true
    @Volatile var autoInstallOffHours: Boolean = false
    @Volatile var autoInstallTime: String = "03:00"
    @Volatile var weatherEnabled: Boolean = true
    @Volatile var weatherShowCity: Boolean = false
    @Volatile var weatherMode: String = "ip" // "ip" ou "manual"
    @Volatile var weatherCity: String = ""
    @Volatile var weatherLat: Double = 0.0
    @Volatile var weatherLon: Double = 0.0
    @Volatile var weatherRefreshMinutes: Int = 30
    @Volatile var tickerSpeed: String = "normal" // "slow", "normal", "fast"
    @Volatile var rssEnabled: Boolean = false
    @Volatile var rssRefreshMinutes: Int = 30
    @Volatile var rssMaxItemsPerFeed: Int = 8
    @Volatile var rssAlertPasses: Int = 1
    @Volatile var rssHeadlinesPerCycle: Int = 3
    @Volatile var rssFeeds: List<com.wjr.videokiosksync.playertv.core.RssFeedItem> = emptyList()
    @Volatile var screenLayout: String = "compact"
    @Volatile var rssShowQrCode: Boolean = true
    @Volatile var layoutExtraText: String = ""
    @Volatile var layoutAlwaysShowWeather: Boolean = false
    @Volatile var runtimeHttpPort: Int = 0
    @Volatile var runtimeCertFingerprint: String = ""

    val effectiveHttpPort: Int
        get() = if (runtimeHttpPort > 0) runtimeHttpPort else if (httpPort > 0) httpPort else AppInfo.DEFAULT_HTTP_PORT

    val hasFixedPassword: Boolean
        get() = fixedPasswordHash.isNotBlank()

    var imageSlideSeconds: Int
        get() = imageDisplaySeconds
        set(value) {
            imageDisplaySeconds = value.coerceIn(AppInfo.MIN_IMAGE_DURATION_SECONDS, AppInfo.MAX_IMAGE_DURATION_SECONDS)
        }

    fun getBaseDir(): File = baseDir
    fun fallbackMediaDir(): File = defaultMediaDir

    init {
        if (!baseDir.exists()) baseDir.mkdirs()
        if (!defaultMediaDir.exists()) defaultMediaDir.mkdirs()
        load()
    }

    fun getImageDurationSeconds(filePathOrName: String?): Int {
        synchronized(lock) {
            if (!filePathOrName.isNullOrBlank()) {
                val key = File(filePathOrName).name.lowercase()
                val custom = imageDurations.entries.firstOrNull { it.key.lowercase() == key }?.value
                if (custom != null && custom in AppInfo.MIN_IMAGE_DURATION_SECONDS..AppInfo.MAX_IMAGE_DURATION_SECONDS) {
                    return custom
                }
            }
            return imageDisplaySeconds.coerceIn(AppInfo.MIN_IMAGE_DURATION_SECONDS, AppInfo.MAX_IMAGE_DURATION_SECONDS)
        }
    }

    fun updateImageDurations(updates: Map<String, Int>) {
        synchronized(lock) {
            val next = LinkedHashMap<String, Int>(imageDurations)
            for ((k, v) in updates) {
                val fname = File(k).name
                if (fname.isBlank()) continue
                val existingKey = next.keys.firstOrNull { it.equals(fname, ignoreCase = true) }
                if (v <= 0) {
                    if (existingKey != null) next.remove(existingKey)
                } else {
                    if (existingKey != null) next.remove(existingKey)
                    next[fname] = v.coerceIn(AppInfo.MIN_IMAGE_DURATION_SECONDS, AppInfo.MAX_IMAGE_DURATION_SECONDS)
                }
            }
            imageDurations = next
        }
    }

    fun addFolderToHistory(path: String?) {
        val clean = path?.trim().orEmpty()
        if (clean.isEmpty()) return
        synchronized(lock) {
            val next = folderHistory.filterNot { it.equals(clean, ignoreCase = true) }.toMutableList()
            next.add(0, clean)
            while (next.size > 8) next.removeAt(next.lastIndex)
            folderHistory = next
        }
    }

    fun getFolderHistorySnapshot(): List<String> = synchronized(lock) { folderHistory.toList() }

    fun load() {
        synchronized(lock) {
            if (!settingsFile.exists()) {
                save()
                return
            }
            try {
                val obj = JSONObject(settingsFile.readText(Charsets.UTF_8))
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
                loopSingle = obj.optBoolean("LoopSingle", !playlistMode)
                muted = obj.optBoolean("Muted", false)
                startupMode = optNonNullString(obj, "StartupMode", "Normal").ifBlank { "Normal" }
                fixedPasswordHash = optNonNullString(obj, "FixedPasswordHash")
                discoveryProofKey = optNonNullString(obj, "DiscoveryProofKey").ifBlank { generateProofKey() }
                val imgSec = if (obj.has("ImageDisplaySeconds")) {
                    obj.optInt("ImageDisplaySeconds", 8)
                } else {
                    obj.optInt("ImageSlideSeconds", 8)
                }
                imageDisplaySeconds = imgSec.coerceIn(AppInfo.MIN_IMAGE_DURATION_SECONDS, AppInfo.MAX_IMAGE_DURATION_SECONDS)

                val durMap = LinkedHashMap<String, Int>()
                val durObj = obj.optJSONObject("ImageDurations")
                if (durObj != null) {
                    val keys = durObj.keys()
                    while (keys.hasNext()) {
                        val k = keys.next()
                        val fname = File(k).name
                        val v = durObj.optInt(k, 0)
                        if (fname.isNotBlank() && v > 0) {
                            durMap[fname] = v.coerceIn(AppInfo.MIN_IMAGE_DURATION_SECONDS, AppInfo.MAX_IMAGE_DURATION_SECONDS)
                        }
                    }
                }
                imageDurations = durMap

                val hist = mutableListOf<String>()
                val histArr = obj.optJSONArray("FolderHistory")
                if (histArr != null) {
                    for (i in 0 until histArr.length()) {
                        val h = histArr.optString(i, "").trim()
                        if (h.isNotEmpty() && hist.none { it.equals(h, ignoreCase = true) }) {
                            hist.add(h)
                        }
                    }
                }
                if (hist.isEmpty() && folderPath.isNotBlank()) hist.add(folderPath)
                folderHistory = hist.take(8)

                rotationDegrees = (obj.optInt("RotationDegrees", 0) % 360 + 360) % 360
                autoCheckUpdates = obj.optBoolean("AutoCheckUpdates", true)
                autoInstallOffHours = obj.optBoolean("AutoInstallOffHours", false)
                autoInstallTime = optNonNullString(obj, "AutoInstallTime", "autoInstallTime").ifBlank { "03:00" }
                weatherEnabled = obj.optBoolean("WeatherEnabled", true)
                weatherShowCity = obj.optBoolean("WeatherShowCity", false)
                weatherMode = optNonNullString(obj, "WeatherMode", "ip").lowercase().let { if (it == "manual") "manual" else "ip" }
                weatherCity = optNonNullString(obj, "WeatherCity")
                weatherLat = obj.optDouble("WeatherLat", 0.0).let { if (it.isNaN()) 0.0 else it }
                weatherLon = obj.optDouble("WeatherLon", 0.0).let { if (it.isNaN()) 0.0 else it }
                weatherRefreshMinutes = obj.optInt("WeatherRefreshMinutes", 30).coerceIn(15, 180)
                tickerSpeed = optNonNullString(obj, "TickerSpeed", "normal").lowercase().let {
                    if (it == "slow" || it == "fast") it else "normal"
                }
                rssEnabled = obj.optBoolean("RssEnabled", false)
                rssRefreshMinutes = obj.optInt("RssRefreshMinutes", 30).coerceIn(15, 180)
                rssMaxItemsPerFeed = obj.optInt("RssMaxItemsPerFeed", 8).coerceIn(1, 20)
                rssAlertPasses = obj.optInt("RssAlertPasses", 1).coerceIn(1, 10)
                rssHeadlinesPerCycle = obj.optInt("RssHeadlinesPerCycle", 3).coerceIn(1, 10)
                rssFeeds = com.wjr.videokiosksync.playertv.core.RssFeedItem.listFromJsonArray(obj.optJSONArray("RssFeeds"))
                screenLayout = normalizeScreenLayout(optNonNullString(obj, "ScreenLayout", "compact"))
                rssShowQrCode = obj.optBoolean("RssShowQrCode", true)
                layoutExtraText = optNonNullString(obj, "LayoutExtraText").trim().take(140)
                layoutAlwaysShowWeather = obj.optBoolean("LayoutAlwaysShowWeather", false)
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
                    put("DiscoveryProofKey", discoveryProofKey)
                    put("ImageDisplaySeconds", imageDisplaySeconds)
                    put("ImageSlideSeconds", imageDisplaySeconds)
                    put("ImageDurations", JSONObject().apply {
                        imageDurations.forEach { (k, v) -> put(k, v) }
                    })
                    put("FolderHistory", JSONArray().apply {
                        folderHistory.forEach { put(it) }
                    })
                    put("RotationDegrees", rotationDegrees)
                    put("AutoCheckUpdates", autoCheckUpdates)
                    put("AutoInstallOffHours", autoInstallOffHours)
                    put("AutoInstallTime", autoInstallTime)
                    put("WeatherEnabled", weatherEnabled)
                    put("WeatherShowCity", weatherShowCity)
                    put("WeatherMode", weatherMode)
                    put("WeatherCity", weatherCity)
                    put("WeatherLat", weatherLat)
                    put("WeatherLon", weatherLon)
                    put("WeatherRefreshMinutes", weatherRefreshMinutes)
                    put("TickerSpeed", tickerSpeed)
                    put("RssEnabled", rssEnabled)
                    put("RssRefreshMinutes", rssRefreshMinutes)
                    put("RssMaxItemsPerFeed", rssMaxItemsPerFeed)
                    put("RssAlertPasses", rssAlertPasses)
                    put("RssHeadlinesPerCycle", rssHeadlinesPerCycle)
                    put("RssFeeds", JSONArray().apply { rssFeeds.forEach { put(it.toJson()) } })
                    put("ScreenLayout", normalizeScreenLayout(screenLayout))
                    put("RssShowQrCode", rssShowQrCode)
                    put("LayoutExtraText", layoutExtraText.trim().take(140))
                    put("LayoutAlwaysShowWeather", layoutAlwaysShowWeather)
                }
                writeAtomic(settingsFile, obj.toString(2))
            } catch (_: Exception) {
            }
        }
    }

    fun loadPairedClients(): MutableList<PairedClientInfo> {
        synchronized(lock) {
            val result = mutableListOf<PairedClientInfo>()
            if (!pairedClientsFile.exists()) return result
            try {
                val arr = JSONArray(pairedClientsFile.readText(Charsets.UTF_8))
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
                writeAtomic(pairedClientsFile, arr.toString(2))
            } catch (_: Exception) {
            }
        }
    }

    companion object {
        fun writeAtomic(target: File, content: String) {
            val dir = target.parentFile
            if (dir != null && !dir.exists()) dir.mkdirs()
            val tmp = File(dir, "${target.name}.tmp.${UUID.randomUUID().toString().take(8)}")
            try {
                FileOutputStream(tmp).use { fos ->
                    fos.write(content.toByteArray(Charsets.UTF_8))
                    fos.flush()
                    try { fos.fd.sync() } catch (_: Exception) {}
                }
                if (target.exists()) {
                    if (!tmp.renameTo(target)) {
                        tmp.copyTo(target, overwrite = true)
                        tmp.delete()
                    }
                } else {
                    if (!tmp.renameTo(target)) {
                        tmp.copyTo(target, overwrite = true)
                        tmp.delete()
                    }
                }
            } finally {
                try { if (tmp.exists()) tmp.delete() } catch (_: Exception) {}
            }
        }

        private fun generateProofKey(): String {
            val buf = ByteArray(32)
            SecureRandom().nextBytes(buf)
            return buf.joinToString("") { "%02x".format(it) }
        }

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

fun normalizeScreenLayout(raw: String?): String {
    val s = raw?.trim()?.lowercase().orEmpty()
    return when (s) {
        "lbar_right", "lbar_left", "bottom_expanded", "top_bottom" -> s
        else -> "compact"
    }
}
