package com.wjr.videokiosksync.client.network

import android.content.ContentResolver
import android.net.Uri
import android.os.Build
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.model.FolderResponse
import com.wjr.videokiosksync.client.model.InfoResponse
import com.wjr.videokiosksync.client.model.MediaItem
import com.wjr.videokiosksync.client.model.PairResponse
import com.wjr.videokiosksync.client.model.SessionResponse
import com.wjr.videokiosksync.client.model.StatusResponse
import com.wjr.videokiosksync.client.model.TotemConfigResponse
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.BufferedInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.InetSocketAddress
import java.net.Socket
import java.net.URL
import java.net.URLEncoder
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicReference
import javax.net.ssl.HostnameVerifier
import javax.net.ssl.HttpsURLConnection
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory
import javax.net.ssl.X509TrustManager

class SyncApiClient(
    baseUrl: String,
    var authToken: String = "",
    var clientName: String = "Usuario1",
    var clientHostname: String = defaultHostname(),
    var onSessionLost: ((String) -> Unit)? = null
) {
    constructor(
        host: String,
        port: Int,
        authToken: String = "",
        clientName: String = "Usuario1",
        clientHostname: String = defaultHostname(),
        onSessionLost: ((String) -> Unit)? = null
    ) : this(
        baseUrl = buildBaseUrl(host, port),
        authToken = authToken,
        clientName = clientName,
        clientHostname = clientHostname,
        onSessionLost = onSessionLost
    )

    private var _scheme: String
    private var _host: String
    private var _port: Int
    private var _baseUrl: String

    init {
        val trimmed = baseUrl.trim().trimEnd('/')
        _scheme = if (trimmed.startsWith("https://", ignoreCase = true)) "https" else "http"
        val parsed = HostPortParser.parse(trimmed, AppInfo.DEFAULT_HTTP_PORT)
        _host = parsed?.host ?: "127.0.0.1"
        _port = parsed?.port ?: AppInfo.DEFAULT_HTTP_PORT
        _baseUrl = buildBaseUrl(_host, _port, _scheme)
    }

    var host: String
        get() = _host
        set(value) {
            _host = value.trim().ifBlank { "127.0.0.1" }
            _baseUrl = buildBaseUrl(_host, _port, _scheme)
        }

    var port: Int
        get() = _port
        set(value) {
            _port = if (value in 1..65535) value else AppInfo.DEFAULT_HTTP_PORT
            _baseUrl = buildBaseUrl(_host, _port, _scheme)
        }

    val baseUrl: String
        get() = _baseUrl

    @Volatile
    var sessionId: String? = null
        private set

    @Volatile
    var isReadOnly: Boolean = false
        private set

    @Volatile
    var activeOperator: String? = null
        private set

    @Volatile
    var pinnedCertFingerprint: String = ""

    @Volatile
    var lastPeerCertFingerprint: String = ""
        private set

    @Volatile
    var lastErrorWasCertMismatch: Boolean = false
        private set

    @Volatile
    var lastErrorWasAuthFailure: Boolean = false
        private set

    fun clearLocalSession(readOnly: Boolean, activeOperator: String? = null) {
        sessionId = null
        isReadOnly = readOnly
        this.activeOperator = activeOperator
    }

    suspend fun getInfo(): Result<InfoResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/info", null, auth = false, session = false, timeoutMs = 2500))
            InfoResponse(
                totemId = optSafeString(json, "TotemId"),
                totemName = optSafeString(json, "TotemName"),
                version = optSafeString(json, "Version"),
                httpPort = json.optInt("HttpPort", AppInfo.DEFAULT_HTTP_PORT).let {
                    if (it <= 0) AppInfo.DEFAULT_HTTP_PORT else it
                },
                isSessionActive = json.optBoolean("IsSessionActive"),
                activeClientName = optNonBlankString(json, "ActiveClientName"),
                activeClientHostname = optNonBlankString(json, "ActiveClientHostname"),
                activeClientIp = optNonBlankString(json, "ActiveClientIp"),
                hasPairedClients = json.optBoolean("HasPairedClients"),
                hasFixedPassword = json.optBoolean("HasFixedPassword"),
                certFingerprint = optSafeString(json, "CertFingerprint")
            )
        }
    }

    suspend fun pair(
        pin: String,
        clientName: String = this.clientName
    ): Result<PairResponse> = pairInternal(pin = pin, fixedPassword = null, clientName = clientName)

    suspend fun pairWithFixedPassword(
        fixedPassword: String,
        clientName: String = this.clientName
    ): Result<PairResponse> = pairInternal(pin = null, fixedPassword = fixedPassword, clientName = clientName)

    private suspend fun pairInternal(
        pin: String?,
        fixedPassword: String?,
        clientName: String
    ): Result<PairResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().apply {
                if (!pin.isNullOrBlank()) put("Pin", pin)
                if (!fixedPassword.isNullOrBlank()) put("FixedPassword", fixedPassword)
                put("ClientName", clientName)
                put("Hostname", clientHostname)
            }.toString()
            val json = JSONObject(sendHttp("POST", "/api/pair", body, auth = false, session = false, timeoutMs = 4000))
            val res = PairResponse(
                success = json.optBoolean("Success"),
                token = optSafeString(json, "Token"),
                totemId = optSafeString(json, "TotemId"),
                totemName = optSafeString(json, "TotemName"),
                error = optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message"),
                certFingerprint = optSafeString(json, "CertFingerprint")
            )
            if (res.success && res.token.isNotBlank()) {
                authToken = res.token
                val fp = lastPeerCertFingerprint.ifBlank { res.certFingerprint }
                if (fp.isNotBlank()) {
                    pinnedCertFingerprint = fp.trim().uppercase()
                }
            }
            res
        }
    }

    suspend fun setFixedPassword(fixedPassword: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("FixedPassword", fixedPassword).toString()
            val json = JSONObject(sendHttp("POST", "/api/pair/fixed-password", body, auth = true, session = false, timeoutMs = 4000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha ao salvar senha fixa.")
            }
        }
    }

    suspend fun acquireSession(
        token: String = this.authToken,
        clientName: String = this.clientName,
        hostname: String = this.clientHostname
    ): Result<SessionResponse> = withContext(Dispatchers.IO) {
        runCatching {
            if (token.isNotBlank()) {
                authToken = token
            }
            if (clientName.isNotBlank()) {
                this@SyncApiClient.clientName = clientName
            }
            if (hostname.isNotBlank()) {
                this@SyncApiClient.clientHostname = hostname
            }
            val body = JSONObject().apply {
                put("Token", authToken)
                put("ClientName", clientName)
                put("Hostname", hostname)
            }.toString()
            val json = JSONObject(sendHttp("POST", "/api/session/acquire", body, auth = true, session = false, timeoutMs = 3000))
            val res = SessionResponse(
                success = json.optBoolean("Success"),
                sessionId = optNonBlankString(json, "SessionId"),
                timeoutSeconds = json.optInt("TimeoutSeconds", AppInfo.SESSION_TIMEOUT_SECONDS),
                activeClientName = optNonBlankString(json, "ActiveClientName"),
                activeClientHostname = optNonBlankString(json, "ActiveClientHostname"),
                activeClientIp = optNonBlankString(json, "ActiveClientIp"),
                isReadOnly = json.optBoolean("IsReadOnly"),
                queuePosition = json.optInt("QueuePosition", 0),
                connectedCount = json.optInt("ConnectedCount", 0),
                maxConnections = json.optInt("MaxConnections", 3),
                priorityGraceRemainingSeconds = json.optInt("PriorityGraceRemainingSeconds", 0),
                isInPriorityGrace = json.optBoolean("IsInPriorityGrace"),
                message = optNonBlankString(json, "Message"),
                error = optNonBlankString(json, "Error")
            )
            if (res.success) {
                sessionId = res.sessionId
                isReadOnly = res.isReadOnly
                activeOperator = res.activeClientName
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
            isReadOnly = true
        }
    }

    suspend fun forceUnlock(): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("POST", "/api/session/force-unlock", null, auth = true, session = false, timeoutMs = 3000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha ao liberar sessão")
            }
        }
    }

    suspend fun unpair(): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            try {
                val json = JSONObject(sendHttp("POST", "/api/pair/unpair", null, auth = true, session = true, timeoutMs = 3000))
                if (!json.optBoolean("Success")) {
                    throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha ao desparear")
                }
            } finally {
                sessionId = null
                isReadOnly = false
                activeOperator = null
            }
        }
    }

    suspend fun getStatus(): Result<StatusResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/status", null, auth = true, session = true, timeoutMs = 4000))
            StatusResponse(
                isPlaying = json.optBoolean("IsPlaying"),
                currentFile = optSafeString(json, "CurrentFile"),
                currentFileName = optSafeString(json, "CurrentFileName"),
                positionSeconds = json.optDouble("PositionSeconds", 0.0),
                durationSeconds = json.optDouble("DurationSeconds", 0.0),
                positionText = optSafeString(json, "PositionText", "00:00"),
                durationText = optSafeString(json, "DurationText", "00:00"),
                isMuted = json.optBoolean("IsMuted"),
                mediaCount = json.optInt("MediaCount"),
                loopMode = optSafeString(json, "LoopMode", "single"),
                playlistMode = json.optBoolean("PlaylistMode"),
                loopSingle = json.optBoolean("LoopSingle", true),
                startupMode = optSafeString(json, "StartupMode", "Normal"),
                folderPath = optSafeString(json, "FolderPath"),
                totemName = optSafeString(json, "TotemName"),
                activeClientName = optNonBlankString(json, "ActiveClientName"),
                activeClientHostname = optNonBlankString(json, "ActiveClientHostname"),
                activeClientIp = optNonBlankString(json, "ActiveClientIp"),
                hasActiveSession = json.optBoolean("HasActiveSession"),
                isSessionOwner = json.optBoolean("IsSessionOwner"),
                sessionRemainingSeconds = json.optInt("SessionRemainingSeconds", 0),
                tokenRemainingDays = json.optInt("TokenRemainingDays", 0),
                tokenExpiresAt = optSafeString(json, "TokenExpiresAt"),
                queuePosition = json.optInt("QueuePosition", 0),
                connectedCount = json.optInt("ConnectedCount", 0),
                maxConnections = json.optInt("MaxConnections", 3),
                priorityGraceRemainingSeconds = json.optInt("PriorityGraceRemainingSeconds", 0),
                isInPriorityGrace = json.optBoolean("IsInPriorityGrace"),
                error = optNonBlankString(json, "Error")
            )
        }
    }

    suspend fun getConfig(): Result<TotemConfigResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/config", null, auth = true, session = false, timeoutMs = 3000))
            TotemConfigResponse(
                totemId = optSafeString(json, "TotemId"),
                totemName = optSafeString(json, "TotemName"),
                startupMode = optSafeString(json, "StartupMode", "Normal"),
                playlistMode = json.optBoolean("PlaylistMode"),
                loopSingle = json.optBoolean("LoopSingle", true),
                muted = json.optBoolean("Muted"),
                folderPath = optSafeString(json, "FolderPath"),
                lastVideoPath = optSafeString(json, "LastVideoPath")
            )
        }
    }

    suspend fun getFolder(): Result<FolderResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/folder", null, auth = true, session = true, timeoutMs = 3000))
            parseFolderResponse(json)
        }
    }

    suspend fun getMediaList(): Result<FolderResponse> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("GET", "/api/media", null, auth = true, session = true, timeoutMs = 4000))
            parseFolderResponse(json)
        }
    }

    suspend fun sendControl(action: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val json = JSONObject(sendHttp("POST", "/api/control/${action.lowercase()}", null, auth = true, session = true, timeoutMs = 3000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha no comando")
            }
        }
    }

    suspend fun closeKiosk(): Result<Unit> = sendControl("close-kiosk")

    suspend fun selectMedia(fileName: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("FileName", fileName).toString()
            val json = JSONObject(sendHttp("POST", "/api/control/select", body, auth = true, session = true, timeoutMs = 3000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha ao selecionar mídia")
            }
        }
    }

    suspend fun setMute(muted: Boolean): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("Muted", muted).toString()
            val json = JSONObject(sendHttp("POST", "/api/control/mute", body, auth = true, session = true, timeoutMs = 3000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha no áudio")
            }
        }
    }

    suspend fun setLoopMode(
        playlistMode: Boolean,
        loopMode: String = if (playlistMode) "playlist" else "single"
    ): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().apply {
                put("PlaylistMode", playlistMode)
                put("LoopMode", loopMode)
            }.toString()
            val json = JSONObject(sendHttp("POST", "/api/config/loop", body, auth = true, session = true, timeoutMs = 4000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha na repetição")
            }
        }
    }

    suspend fun setStartupMode(mode: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("StartupMode", mode).toString()
            val json = JSONObject(sendHttp("POST", "/api/config/startup", body, auth = true, session = true, timeoutMs = 4000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha na inicialização")
            }
        }
    }

    suspend fun renameTotem(newName: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("NewName", newName).toString()
            val json = JSONObject(sendHttp("POST", "/api/totem/rename", body, auth = true, session = true, timeoutMs = 3000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha ao renomear")
            }
        }
    }

    suspend fun setFolder(folderPath: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val body = JSONObject().put("FolderPath", folderPath).toString()
            val json = JSONObject(sendHttp("POST", "/api/folder", body, auth = true, session = true, timeoutMs = 4000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha ao alterar pasta")
            }
        }
    }

    suspend fun deleteMedia(fileName: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            val encoded = encodePathSegment(fileName)
            val json = JSONObject(sendHttp("DELETE", "/api/media/$encoded", null, auth = true, session = true, timeoutMs = 4000))
            if (!json.optBoolean("Success")) {
                throw Exception(optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message") ?: "Falha ao apagar arquivo")
            }
        }
    }

    suspend fun uploadMedia(
        contentResolver: ContentResolver,
        uri: Uri,
        fileName: String,
        fileSize: Long,
        playImmediately: Boolean,
        overwrite: Boolean,
        onBytesDelta: ((Long) -> Unit)? = null,
        onProgress: (Int) -> Unit = {}
    ): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            var resolvedSize = fileSize
            if (resolvedSize < 0L) {
                resolvedSize = try {
                    contentResolver.openAssetFileDescriptor(uri, "r")?.use { afd ->
                        if (afd.length >= 0L) afd.length else -1L
                    } ?: -1L
                } catch (_: Exception) {
                    -1L
                }
            }

            val stream = contentResolver.openInputStream(uri)
                ?: throw Exception("Não foi possível abrir o arquivo selecionado")
            stream.use { input ->
                uploadMediaInternal(
                    fileName = fileName,
                    contentLength = resolvedSize,
                    inputStream = input,
                    playImmediately = playImmediately,
                    overwrite = overwrite,
                    onProgress = onProgress,
                    onBytesDelta = onBytesDelta
                )
            }
        }
    }

    suspend fun uploadMedia(
        fileName: String,
        contentLength: Long,
        inputStream: InputStream,
        playImmediately: Boolean,
        overwrite: Boolean,
        onBytesDelta: ((Long) -> Unit)? = null,
        onProgress: (Int) -> Unit = {}
    ): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            uploadMediaInternal(
                fileName = fileName,
                contentLength = contentLength,
                inputStream = inputStream,
                playImmediately = playImmediately,
                overwrite = overwrite,
                onProgress = onProgress,
                onBytesDelta = onBytesDelta
            )
        }
    }

    private data class RawHttpResponse(
        val statusCode: Int,
        val body: String
    )

    private fun uploadMediaInternal(
        fileName: String,
        contentLength: Long,
        inputStream: InputStream,
        playImmediately: Boolean,
        overwrite: Boolean,
        onProgress: (Int) -> Unit,
        onBytesDelta: ((Long) -> Unit)? = null
    ) {
        lastErrorWasCertMismatch = false
        lastErrorWasAuthFailure = false

        val bufferedBytes: ByteArray?
        val exactLength: Long
        if (contentLength >= 0L) {
            bufferedBytes = null
            exactLength = contentLength
        } else {
            bufferedBytes = inputStream.readBytes()
            exactLength = bufferedBytes.size.toLong()
        }

        val encodedName = encodePathSegment(fileName)
        val url = URL("$_baseUrl/api/media/upload?filename=$encodedName&playImmediately=$playImmediately&overwrite=$overwrite")
        val isHttps = url.protocol.equals("https", ignoreCase = true)
        val targetHost = url.host
        val targetPort = if (url.port > 0) url.port else if (isHttps) 443 else 80

        val socket = if (isHttps) {
            createPinnedSslSocketFactory().createSocket() as SSLSocket
        } else {
            Socket()
        }

        val responseRef = AtomicReference<RawHttpResponse?>()
        val readErrorRef = AtomicReference<Throwable?>()
        val earlyErrorResponse = AtomicBoolean(false)
        var readerThread: Thread? = null

        try {
            socket.soTimeout = UPLOAD_TIMEOUT_MS
            socket.connect(InetSocketAddress(targetHost, targetPort), UPLOAD_TIMEOUT_MS)
            if (socket is SSLSocket) {
                socket.startHandshake()
            }

            val socketOut = socket.getOutputStream()
            val socketIn = socket.getInputStream()

            val headerSb = StringBuilder()
            headerSb.append("POST ").append(url.file).append(" HTTP/1.1\r\n")
            headerSb.append("Host: ").append(targetHost).append(':').append(targetPort).append("\r\n")
            headerSb.append("Connection: close\r\n")
            headerSb.append("Content-Length: ").append(exactLength).append("\r\n")
            if (authToken.isNotBlank()) {
                headerSb.append("Authorization: Bearer ").append(authToken).append("\r\n")
                headerSb.append("X-Client-Name: ").append(encodePathSegment(clientName)).append("\r\n")
                headerSb.append("X-Client-Hostname: ").append(clientHostname).append("\r\n")
            }
            if (!sessionId.isNullOrBlank()) {
                headerSb.append("X-Session-Id: ").append(sessionId).append("\r\n")
            }
            headerSb.append("\r\n")
            val headerBytes = headerSb.toString().toByteArray(Charsets.UTF_8)

            readerThread = Thread({
                try {
                    val parsed = readRawHttpResponse(socketIn) { statusCode ->
                        if (statusCode !in 200..299) {
                            earlyErrorResponse.set(true)
                        }
                    }
                    responseRef.set(parsed)
                } catch (t: Throwable) {
                    readErrorRef.set(t)
                }
            }, "VksUploadRespReader").apply {
                isDaemon = true
                start()
            }

            var writeException: IOException? = null
            try {
                socketOut.write(headerBytes)
                socketOut.flush()

                val sourceStream = bufferedBytes?.inputStream() ?: inputStream
                BufferedInputStream(sourceStream).use { bis ->
                    val buf = ByteArray(65536)
                    var sent = 0L
                    var lastPct = -1
                    while (!earlyErrorResponse.get()) {
                        val read = bis.read(buf)
                        if (read <= 0) break
                        socketOut.write(buf, 0, read)
                        sent += read
                        onBytesDelta?.invoke(read.toLong())
                        if (exactLength > 0L) {
                            val pct = ((sent * 100L) / exactLength).toInt().coerceIn(0, 100)
                            if (pct != lastPct) {
                                lastPct = pct
                                onProgress(pct)
                            }
                        }
                    }
                    if (!earlyErrorResponse.get()) {
                        socketOut.flush()
                        if (lastPct < 100) {
                            onProgress(100)
                        }
                    }
                }
            } catch (ex: IOException) {
                writeException = ex
            }

            val waitMs = if (writeException != null || earlyErrorResponse.get()) 2000L else UPLOAD_TIMEOUT_MS.toLong()
            readerThread.join(waitMs)

            val resp = responseRef.get()
            if (resp == null) {
                if (authToken.isNotBlank()) {
                    val statusRaw = try {
                        sendHttp("GET", "/api/status", null, auth = true, session = true, timeoutMs = 3000)
                    } catch (httpEx: HttpErrorException) {
                        throw httpEx
                    } catch (_: Exception) {
                        null
                    }
                    if (statusRaw != null) {
                        val statusJson = runCatching { JSONObject(statusRaw) }.getOrNull()
                        if (statusJson != null && !statusJson.optBoolean("IsSessionOwner", true)) {
                            val activeName = optNonBlankString(statusJson, "ActiveClientName")
                            val msg = if (activeName != null) {
                                "Sessão assumida por $activeName. Modo observador ativado."
                            } else {
                                "Sessão bloqueada ou expirada no Totem. Assuma o controle para continuar."
                            }
                            throw handleHttpError(423, JSONObject().put("Message", msg).toString())
                        }
                    }
                }
                val err = writeException ?: readErrorRef.get() ?: IOException("Resposta HTTP vazia do servidor")
                if (writeException != null) {
                    readErrorRef.get()?.let { writeException.addSuppressed(it) }
                }
                throw err
            }

            if (writeException != null && resp.statusCode !in 400..599) {
                throw writeException
            }

            if (resp.statusCode !in 200..299) {
                throw handleHttpError(resp.statusCode, resp.body)
            }

            val json = JSONObject(resp.body)
            if (!json.optBoolean("Success")) {
                val msg = optNonBlankString(json, "Error")
                    ?: optNonBlankString(json, "Message")
                    ?: "Falha no upload (${resp.statusCode})"
                throw Exception(msg)
            }
        } catch (ex: Throwable) {
            if (isCertificateExceptionInChain(ex)) {
                lastErrorWasCertMismatch = true
                throw CertificateException(CERT_MISMATCH_MESSAGE, ex)
            }
            throw ex
        } finally {
            try {
                socket.close()
            } catch (_: Exception) {
            }
            if (readerThread != null && readerThread.isAlive) {
                readerThread.interrupt()
                try {
                    readerThread.join(200)
                } catch (_: InterruptedException) {
                    Thread.currentThread().interrupt()
                }
            }
        }
    }

    private fun readRawHttpResponse(
        input: InputStream,
        onStatusParsed: (Int) -> Unit
    ): RawHttpResponse? {
        val statusLine = readAsciiLine(input) ?: return null
        val parts = statusLine.trim().split(' ', limit = 3)
        val statusCode = parts.getOrNull(1)?.toIntOrNull() ?: return null

        var contentLength: Long? = null
        var isChunked = false
        while (true) {
            val line = readAsciiLine(input) ?: break
            if (line.isEmpty()) break
            val colonIdx = line.indexOf(':')
            if (colonIdx > 0) {
                val name = line.substring(0, colonIdx).trim()
                val value = line.substring(colonIdx + 1).trim()
                if (name.equals("Content-Length", ignoreCase = true)) {
                    contentLength = value.toLongOrNull()
                } else if (name.equals("Transfer-Encoding", ignoreCase = true) &&
                    value.contains("chunked", ignoreCase = true)
                ) {
                    isChunked = true
                }
            }
        }

        onStatusParsed(statusCode)

        val bodyBytes = try {
            when {
                isChunked -> readChunkedBody(input)
                contentLength != null && contentLength >= 0L -> readFixedBody(input, contentLength)
                else -> readUntilEof(input)
            }
        } catch (_: IOException) {
            ByteArray(0)
        }

        return RawHttpResponse(
            statusCode = statusCode,
            body = String(bodyBytes, Charsets.UTF_8)
        )
    }

    private fun readAsciiLine(input: InputStream): String? {
        val out = ByteArrayOutputStream()
        var sawAny = false
        while (true) {
            val b = input.read()
            if (b == -1) {
                return if (sawAny) String(out.toByteArray(), Charsets.ISO_8859_1).trimEnd('\r') else null
            }
            sawAny = true
            if (b == '\n'.code) {
                return String(out.toByteArray(), Charsets.ISO_8859_1).trimEnd('\r')
            }
            out.write(b)
        }
    }

    private fun readFixedBody(input: InputStream, length: Long): ByteArray {
        if (length <= 0L) return ByteArray(0)
        val out = ByteArrayOutputStream(length.coerceAtMost(65536L).toInt())
        val buf = ByteArray(8192)
        var remaining = length
        while (remaining > 0L) {
            val toRead = minOf(buf.size.toLong(), remaining).toInt()
            val n = input.read(buf, 0, toRead)
            if (n <= 0) break
            out.write(buf, 0, n)
            remaining -= n
        }
        return out.toByteArray()
    }

    private fun readChunkedBody(input: InputStream): ByteArray {
        val out = ByteArrayOutputStream()
        while (true) {
            val sizeLine = readAsciiLine(input) ?: break
            val semi = sizeLine.indexOf(';')
            val hex = (if (semi >= 0) sizeLine.substring(0, semi) else sizeLine).trim()
            val chunkSize = hex.toIntOrNull(16) ?: break
            if (chunkSize <= 0) {
                while (true) {
                    val trailer = readAsciiLine(input)
                    if (trailer == null || trailer.isEmpty()) break
                }
                break
            }
            val chunk = readFixedBody(input, chunkSize.toLong())
            out.write(chunk)
            readAsciiLine(input)
        }
        return out.toByteArray()
    }

    private fun readUntilEof(input: InputStream): ByteArray {
        val out = ByteArrayOutputStream()
        val buf = ByteArray(8192)
        while (true) {
            val n = input.read(buf)
            if (n <= 0) break
            out.write(buf, 0, n)
        }
        return out.toByteArray()
    }

    private fun parseFolderResponse(json: JSONObject): FolderResponse {
        val files = mutableListOf<MediaItem>()
        val arr = json.optJSONArray("Files")
        if (arr != null) {
            for (i in 0 until arr.length()) {
                val f = arr.optJSONObject(i) ?: continue
                files.add(
                    MediaItem(
                        fileName = optSafeString(f, "FileName"),
                        filePath = optSafeString(f, "FilePath"),
                        sizeBytes = f.optLong("SizeBytes"),
                        sizeFormatted = optSafeString(f, "SizeFormatted"),
                        lastModified = optSafeString(f, "LastModified"),
                        isImage = f.optBoolean("IsImage")
                    )
                )
            }
        }
        return FolderResponse(folderPath = optSafeString(json, "FolderPath"), files = files)
    }

    private fun sendHttp(
        method: String,
        path: String,
        body: String?,
        auth: Boolean,
        session: Boolean,
        timeoutMs: Int
    ): String {
        lastErrorWasCertMismatch = false
        lastErrorWasAuthFailure = false
        val url = URL("$_baseUrl$path")
        val conn = (url.openConnection() as HttpURLConnection).apply {
            if (this is HttpsURLConnection) {
                sslSocketFactory = createPinnedSslSocketFactory()
                hostnameVerifier = HostnameVerifier { _, _ -> true }
            }
            requestMethod = method
            connectTimeout = timeoutMs
            readTimeout = timeoutMs
            setRequestProperty("Connection", "close")
            if (auth && authToken.isNotBlank()) {
                setRequestProperty("Authorization", "Bearer $authToken")
                setRequestProperty("X-Client-Name", encodePathSegment(clientName))
                setRequestProperty("X-Client-Hostname", clientHostname)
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
                throw handleHttpError(code, raw)
            }
            return raw
        } catch (ex: Throwable) {
            if (isCertificateExceptionInChain(ex)) {
                lastErrorWasCertMismatch = true
                throw CertificateException(CERT_MISMATCH_MESSAGE, ex)
            }
            throw ex
        } finally {
            conn.disconnect()
        }
    }

    private class HttpErrorException(
        val statusCode: Int,
        message: String
    ) : Exception(message)

    private fun handleHttpError(code: Int, rawBody: String): Exception {
        val parsedMsg = try {
            if (rawBody.isBlank()) null else {
                val json = JSONObject(rawBody)
                optNonBlankString(json, "Error") ?: optNonBlankString(json, "Message")
            }
        } catch (_: Exception) {
            null
        }

        val message = when (code) {
            423 -> {
                val msg = parsedMsg ?: "Sessão bloqueada ou expirada no Totem. Assuma o controle para continuar."
                sessionId = null
                isReadOnly = true
                onSessionLost?.invoke(msg)
                msg
            }
            401, 403 -> {
                lastErrorWasAuthFailure = true
                sessionId = null
                parsedMsg ?: "Erro HTTP $code"
            }
            else -> parsedMsg ?: "Erro HTTP $code"
        }
        return HttpErrorException(code, message)
    }

    private fun isCertificateExceptionInChain(t: Throwable): Boolean {
        var cur: Throwable? = t
        var depth = 0
        while (cur != null && depth < 16) {
            if (cur is CertificateException) return true
            cur = cur.cause
            depth++
        }
        return false
    }

    private fun readStream(stream: InputStream?): String {
        if (stream == null) return ""
        return stream.bufferedReader(Charsets.UTF_8).use { it.readText() }
    }

    private fun encodePathSegment(value: String): String {
        return URLEncoder.encode(value, "UTF-8").replace("+", "%20")
    }

    private fun optSafeString(obj: JSONObject, key: String, fallback: String = ""): String {
        if (obj.isNull(key)) return fallback
        return obj.optString(key, fallback)
    }

    private fun optNonBlankString(obj: JSONObject, key: String): String? {
        if (obj.isNull(key)) return null
        return obj.optString(key, "").trim().takeIf { it.isNotEmpty() }
    }

    private fun createPinnedSslSocketFactory(): SSLSocketFactory {
        val expected = pinnedCertFingerprint.trim().uppercase()
        val trustManager = object : X509TrustManager {
            override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) {}
            override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
                val leaf = chain?.firstOrNull()
                    ?: throw CertificateException("Servidor não apresentou certificado TLS.")
                val peerFp = sha256Hex(leaf.encoded)
                lastPeerCertFingerprint = peerFp
                if (expected.isNotBlank()) {
                    val ok = MessageDigest.isEqual(
                        expected.toByteArray(Charsets.US_ASCII),
                        peerFp.toByteArray(Charsets.US_ASCII)
                    )
                    if (!ok) {
                        throw CertificateException("Certificado TLS do servidor diverge do fingerprint fixado (possível MITM).")
                    }
                }
            }

            override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
        }
        val sslContext = SSLContext.getInstance("TLSv1.2")
        sslContext.init(null, arrayOf(trustManager), SecureRandom())
        return sslContext.socketFactory
    }

    private fun sha256Hex(bytes: ByteArray): String {
        val digest = MessageDigest.getInstance("SHA-256").digest(bytes)
        val sb = StringBuilder(digest.size * 2)
        for (b in digest) {
            sb.append("%02X".format(b))
        }
        return sb.toString()
    }

    companion object {
        private const val UPLOAD_TIMEOUT_MS = 300_000
        private const val CERT_MISMATCH_MESSAGE =
            "Certificado TLS do Player foi alterado. Pareie novamente com o PIN."

        private fun defaultHostname(): String {
            val combined = listOfNotNull(
                Build.MANUFACTURER?.takeIf { it.isNotBlank() },
                Build.MODEL?.takeIf { it.isNotBlank() }
            ).joinToString(" ").trim()
            return combined.ifBlank { "Android" }
        }

        private fun buildBaseUrl(host: String, port: Int, scheme: String = "https"): String {
            val cleanScheme = if (scheme.equals("https", ignoreCase = true)) "https" else "http"
            val cleanHost = host.trim().ifBlank { "127.0.0.1" }
            val safePort = if (port in 1..65535) port else AppInfo.DEFAULT_HTTP_PORT
            return if (cleanHost.contains(':') && !cleanHost.startsWith("[")) {
                "$cleanScheme://[$cleanHost]:$safePort"
            } else {
                "$cleanScheme://$cleanHost:$safePort"
            }
        }
    }
}
