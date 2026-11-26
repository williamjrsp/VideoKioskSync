package com.wjr.videokiosksync.client.network

import android.content.ContentResolver
import android.net.Uri
import android.os.Build
import com.wjr.videokiosksync.client.model.FolderResponse
import com.wjr.videokiosksync.client.model.InfoResponse
import com.wjr.videokiosksync.client.model.MediaItem
import com.wjr.videokiosksync.client.model.PairResponse
import com.wjr.videokiosksync.client.model.SessionResponse
import com.wjr.videokiosksync.client.model.StatusResponse
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.BufferedInputStream
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

class SyncApiClient(
    var host: String,
    var port: Int,
    var authToken: String = "",
    var clientName: String = "Usuario1"
) {
    @Volatile
    var sessionId: String? = null
        private set

    private val baseUrl: String
        get() = "http://$host:${if (port > 0) port else 8899}"

    private val deviceHostname: String
        get() = "${Build.MANUFACTURER} ${Build.MODEL}".trim()

    suspend fun getInfo(): Result<InfoResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/info", null, auth = false, session = false, timeoutMs = 2500))
            InfoResponse(
                totemId = json.optString("TotemId"),
                totemName = json.optString("TotemName"),
                version = json.optString("Version"),
                httpPort = json.optInt("HttpPort", 8899),
                isSessionActive = json.optBoolean("IsSessionActive"),
                activeClientName = json.optString("ActiveClientName").takeIf { it.isNotBlank() && it != "null" },
                activeClientHostname = json.optString("ActiveClientHostname").takeIf { it.isNotBlank() && it != "null" },
                activeClientIp = json.optString("ActiveClientIp").takeIf { it.isNotBlank() && it != "null" },
                hasPairedClients = json.optBoolean("HasPairedClients")
            )
        }
    }

    suspend fun pair(pin: String): Result<PairResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().apply {
                put("Pin", pin)
                put("ClientName", clientName)
                put("Hostname", deviceHostname)
            }.toString()
            val json = JSONObject(sendHttp("POST", "/api/pair", body, auth = false, session = false, timeoutMs = 4000))
            val res = PairResponse(
                success = json.optBoolean("Success"),
                token = json.optString("Token"),
                totemId = json.optString("TotemId"),
                totemName = json.optString("TotemName"),
                error = json.optString("Error").takeIf { it.isNotBlank() && it != "null" }
            )
            if (res.success && res.token.isNotBlank()) {
                authToken = res.token
            }
            res
        }
    }

    suspend fun acquireSession(): Result<SessionResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().apply {
                put("Token", authToken)
                put("ClientName", clientName)
                put("Hostname", deviceHostname)
            }.toString()
            val json = JSONObject(sendHttp("POST", "/api/session/acquire", body, auth = true, session = false, timeoutMs = 3500))
            val res = SessionResponse(
                success = json.optBoolean("Success"),
                sessionId = json.optString("SessionId").takeIf { it.isNotBlank() && it != "null" },
                timeoutSeconds = json.optInt("TimeoutSeconds", 15),
                activeClientName = json.optString("ActiveClientName").takeIf { it.isNotBlank() && it != "null" },
                isReadOnly = json.optBoolean("IsReadOnly"),
                message = json.optString("Message").takeIf { it.isNotBlank() && it != "null" },
                error = json.optString("Error").takeIf { it.isNotBlank() && it != "null" }
            )
            if (res.success) {
                sessionId = res.sessionId
            }
            res
        }
    }

    suspend fun releaseSession() = withContext(Dispatchers.IO) {
        if (sessionId.isNullOrBlank()) return@withContext
        try {
            sendHttp("POST", "/api/session/release", null, auth = true, session = true, timeoutMs = 1500)
        } catch (_: Exception) {
        } finally {
            sessionId = null
        }
    }

    suspend fun forceUnlock(): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("POST", "/api/session/force-unlock", null, auth = true, session = false, timeoutMs = 3000))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha ao liberar sessão"))
        }
    }

    suspend fun unpair(): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            sendHttp("POST", "/api/pair/unpair", null, auth = true, session = true, timeoutMs = 3000)
            sessionId = null
        }
    }

    suspend fun getStatus(): Result<StatusResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/status", null, auth = true, session = true, timeoutMs = 4000))
            StatusResponse(
                isPlaying = json.optBoolean("IsPlaying"),
                currentFile = json.optString("CurrentFile"),
                currentFileName = json.optString("CurrentFileName"),
                positionSeconds = json.optDouble("PositionSeconds", 0.0),
                durationSeconds = json.optDouble("DurationSeconds", 0.0),
                positionText = json.optString("PositionText", "00:00"),
                durationText = json.optString("DurationText", "00:00"),
                isMuted = json.optBoolean("IsMuted"),
                mediaCount = json.optInt("MediaCount"),
                loopMode = json.optString("LoopMode", "single"),
                playlistMode = json.optBoolean("PlaylistMode"),
                loopSingle = json.optBoolean("LoopSingle", true),
                startupMode = json.optString("StartupMode", "Normal"),
                folderPath = json.optString("FolderPath"),
                totemName = json.optString("TotemName"),
                activeClientName = json.optString("ActiveClientName").takeIf { it.isNotBlank() && it != "null" },
                activeClientHostname = json.optString("ActiveClientHostname").takeIf { it.isNotBlank() && it != "null" },
                activeClientIp = json.optString("ActiveClientIp").takeIf { it.isNotBlank() && it != "null" },
                hasActiveSession = json.optBoolean("HasActiveSession"),
                isSessionOwner = json.optBoolean("IsSessionOwner")
            )
        }
    }

    suspend fun getMediaList(): Result<FolderResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/media", null, auth = true, session = true, timeoutMs = 4000))
            val files = mutableListOf<MediaItem>()
            val arr = json.optJSONArray("Files")
            if (arr != null) {
                for (i in 0 until arr.length()) {
                    val f = arr.getJSONObject(i)
                    files.add(
                        MediaItem(
                            fileName = f.optString("FileName"),
                            filePath = f.optString("FilePath"),
                            sizeBytes = f.optLong("SizeBytes"),
                            sizeFormatted = f.optString("SizeFormatted"),
                            lastModified = f.optString("LastModified"),
                            isImage = f.optBoolean("IsImage")
                        )
                    )
                }
            }
            FolderResponse(folderPath = json.optString("FolderPath"), files = files)
        }
    }

    suspend fun sendControl(action: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("POST", "/api/control/${action.lowercase()}", null, auth = true, session = true, timeoutMs = 3000))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha no comando"))
        }
    }

    suspend fun selectMedia(fileName: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("FileName", fileName).toString()
            val json = JSONObject(sendHttp("POST", "/api/control/select", body, auth = true, session = true, timeoutMs = 3500))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha ao selecionar mídia"))
        }
    }

    suspend fun setMute(muted: Boolean): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("Muted", muted).toString()
            val json = JSONObject(sendHttp("POST", "/api/control/mute", body, auth = true, session = true, timeoutMs = 3000))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha no áudio"))
        }
    }

    suspend fun setLoopMode(playlistMode: Boolean): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().apply {
                put("PlaylistMode", playlistMode)
                put("LoopMode", if (playlistMode) "playlist" else "single")
            }.toString()
            val json = JSONObject(sendHttp("POST", "/api/config/loop", body, auth = true, session = true, timeoutMs = 3500))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha na repetição"))
        }
    }

    suspend fun setStartupMode(mode: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("StartupMode", mode).toString()
            val json = JSONObject(sendHttp("POST", "/api/config/startup", body, auth = true, session = true, timeoutMs = 4000))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha na inicialização"))
        }
    }

    suspend fun renameTotem(newName: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("NewName", newName).toString()
            val json = JSONObject(sendHttp("POST", "/api/totem/rename", body, auth = true, session = true, timeoutMs = 3500))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha ao renomear"))
        }
    }

    suspend fun setFolder(folderPath: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("FolderPath", folderPath).toString()
            val json = JSONObject(sendHttp("POST", "/api/folder", body, auth = true, session = true, timeoutMs = 4000))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha ao alterar pasta"))
        }
    }

    suspend fun deleteMedia(fileName: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val encoded = URLEncoder.encode(fileName, "UTF-8").replace("+", "%20")
            val json = JSONObject(sendHttp("DELETE", "/api/media/$encoded", null, auth = true, session = true, timeoutMs = 4000))
            if (!json.optBoolean("Success")) throw Exception(json.optString("Error", "Falha ao apagar arquivo"))
        }
    }

    suspend fun uploadMedia(
        contentResolver: ContentResolver,
        uri: Uri,
        fileName: String,
        fileSize: Long,
        playImmediately: Boolean,
        overwrite: Boolean,
        onProgress: (Int) -> Unit
    ): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val encodedName = URLEncoder.encode(fileName, "UTF-8").replace("+", "%20")
            val url = URL("$baseUrl/api/media/upload?filename=$encodedName&playImmediately=$playImmediately&overwrite=$overwrite")
            val conn = (url.openConnection() as HttpURLConnection).apply {
                requestMethod = "POST"
                connectTimeout = 5000
                readTimeout = 60000
                doOutput = true
                if (fileSize > 0) {
                    setFixedLengthStreamingMode(fileSize)
                } else {
                    setChunkedStreamingMode(65536)
                }
                setRequestProperty("Connection", "close")
                setRequestProperty("Authorization", "Bearer $authToken")
                if (!sessionId.isNullOrBlank()) {
                    setRequestProperty("X-Session-Id", sessionId)
                }
            }

            try {
                contentResolver.openInputStream(uri)?.use { input ->
                    BufferedInputStream(input).use { bis ->
                        conn.outputStream.use { out ->
                            val buf = ByteArray(65536)
                            var sent = 0L
                            var lastPct = -1
                            while (true) {
                                val read = bis.read(buf)
                                if (read <= 0) break
                                out.write(buf, 0, read)
                                sent += read
                                if (fileSize > 0) {
                                    val pct = ((sent * 100L) / fileSize).toInt().coerceIn(0, 100)
                                    if (pct != lastPct) {
                                        lastPct = pct
                                        onProgress(pct)
                                    }
                                }
                            }
                            out.flush()
                            onProgress(100)
                        }
                    }
                } ?: throw Exception("Não foi possível abrir o arquivo selecionado")

                val code = conn.responseCode
                val bodyStr = readStream(if (code in 200..299) conn.inputStream else conn.errorStream)
                val json = JSONObject(bodyStr)
                if (code !in 200..299 || !json.optBoolean("Success")) {
                    throw Exception(json.optString("Error", "Falha no upload ($code)"))
                }
            } finally {
                conn.disconnect()
            }
        }
    }

    private fun sendHttp(
        method: String,
        path: String,
        body: String?,
        auth: Boolean,
        session: Boolean,
        timeoutMs: Int
    ): String {
        val url = URL("$baseUrl$path")
        val conn = (url.openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = timeoutMs
            readTimeout = timeoutMs
            setRequestProperty("Connection", "close")
            if (auth && authToken.isNotBlank()) {
                setRequestProperty("Authorization", "Bearer $authToken")
                setRequestProperty("X-Client-Name", URLEncoder.encode(clientName, "UTF-8").replace("+", "%20"))
                setRequestProperty("X-Client-Hostname", deviceHostname)
            }
            if (session && !sessionId.isNullOrBlank()) {
                setRequestProperty("X-Session-Id", sessionId)
            }
            if (!body.isNullOrEmpty()) {
                doOutput = true
                setRequestProperty("Content-Type", "application/json; charset=utf-8")
            } else if (method == "POST") {
                doOutput = true
                setFixedLengthStreamingMode(0)
            }
        }

        try {
            if (!body.isNullOrEmpty()) {
                val bytes = body.toByteArray(Charsets.UTF_8)
                conn.setFixedLengthStreamingMode(bytes.size)
                conn.outputStream.use { it.write(bytes) }
            }
            val code = conn.responseCode
            val raw = readStream(if (code in 200..299) conn.inputStream else conn.errorStream)
            if (code !in 200..299) {
                val msg = try {
                    JSONObject(raw).optString("Error").ifBlank { "Erro HTTP $code" }
                } catch (_: Exception) {
                    "Erro HTTP $code"
                }
                if (code == 423 || code == 401) {
                    sessionId = null
                }
                throw Exception(msg)
            }
            return raw
        } finally {
            conn.disconnect()
        }
    }

    private fun readStream(stream: InputStream?): String {
        if (stream == null) return ""
        return stream.bufferedReader(Charsets.UTF_8).use { it.readText() }
    }
}
