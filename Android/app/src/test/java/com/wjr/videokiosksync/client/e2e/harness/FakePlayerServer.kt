package com.wjr.videokiosksync.client.e2e.harness

import com.sun.net.httpserver.HttpExchange
import com.sun.net.httpserver.HttpServer
import java.io.File
import java.net.InetSocketAddress
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.nio.file.Path
import java.nio.file.Paths
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.Random
import java.util.TreeMap
import java.util.UUID
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors
import java.util.concurrent.ThreadFactory

class FakePlayerServer(
    val mediaRoot: Path,
    val totemId: String = UUID.randomUUID().toString(),
    initialTotemName: String = "KIOSK TELA1",
    initialPin: String = "4829",
    val sessionTimeoutMs: Long = 15_000L,
    private val clockMs: () -> Long = { System.currentTimeMillis() },
    private val bindHost: String = "127.0.0.1",
    port: Int = 0
) : AutoCloseable {

    data class RecordedRequest(
        val method: String,
        val path: String,
        val query: String?,
        val headers: Map<String, String>,
        val bodyBytes: ByteArray
    )

    data class ServerStateSnapshot(
        val totemName: String,
        val folderPath: String,
        val currentFileName: String,
        val isPlaying: Boolean,
        val isMuted: Boolean,
        val playlistMode: Boolean,
        val startupMode: String,
        val activeSessionId: String?,
        val activeClientName: String?,
        val pairedTokenCount: Int
    )

    private data class ActiveSession(
        val sessionId: String,
        val token: String,
        var clientName: String,
        var hostname: String,
        var ip: String,
        var lastHeartbeatMs: Long
    )

    private data class InjectedError(
        val pathPrefix: String,
        val statusCode: Int,
        val errorMessage: String
    )

    private val lock = Any()
    private val random = Random()
    private val recordedRequests = CopyOnWriteArrayList<RecordedRequest>()
    private val injectedErrors = mutableListOf<InjectedError>()
    private val pairedTokens = linkedMapOf<String, String>()

    private var server: HttpServer? = null
    private var executorService: ExecutorService? = null

    @Volatile
    var port: Int = 0
        private set

    val baseUrl: String
        get() = "http://$bindHost:$port"

    private var totemName: String = initialTotemName
    private var pinCode: String = initialPin
    private var activeSession: ActiveSession? = null
    private var currentFolder: Path? = mediaRoot
    private var currentFile: Path? = null
    private var isPlaying: Boolean = false
    private var isMuted: Boolean = false
    private var playlistMode: Boolean = false
    private var startupMode: String = "Normal"
    private var positionSeconds: Double = 0.0
    private var durationSeconds: Double = 0.0
    private var startupModeFailureError: String? = null

    init {
        restartOnPort(port)
    }

    fun stop() {
        synchronized(lock) {
            server?.stop(0)
            server = null
            executorService?.shutdownNow()
            executorService = null
        }
    }

    fun restartOnPort(newPort: Int = 0): Int {
        synchronized(lock) {
            server?.stop(0)
            executorService?.shutdownNow()
            val pool = Executors.newCachedThreadPool(ThreadFactory { runnable ->
                Thread(runnable, "FakePlayerServer-Worker").apply { isDaemon = true }
            })
            val created = HttpServer.create(InetSocketAddress(bindHost, newPort), 0)
            created.executor = pool
            created.createContext("/") { exchange -> handleExchange(exchange) }
            created.start()
            executorService = pool
            server = created
            port = created.address.port
            return port
        }
    }

    override fun close() {
        stop()
    }

    fun currentPin(): String = synchronized(lock) { pinCode }

    fun setPin(pin: String) {
        synchronized(lock) {
            pinCode = pin
        }
    }

    fun seedPairedClient(token: String, clientName: String = "OperadorSeed") {
        synchronized(lock) {
            pairedTokens[token] = clientName
        }
    }

    fun revokeToken(token: String) {
        synchronized(lock) {
            val key = pairedTokens.keys.firstOrNull { it.equals(token, ignoreCase = true) }
            if (key != null) {
                pairedTokens.remove(key)
            }
            if (activeSession?.token?.equals(token, ignoreCase = true) == true) {
                activeSession = null
            }
        }
    }

    fun revokeAllTokens() {
        synchronized(lock) {
            pairedTokens.clear()
            activeSession = null
        }
    }

    fun occupySession(
        token: String,
        clientName: String,
        hostname: String = "PC-B",
        ip: String = "192.168.1.99"
    ): String {
        synchronized(lock) {
            if (pairedTokens.keys.none { it.equals(token, ignoreCase = true) }) {
                pairedTokens[token] = clientName
            }
            val newSessionId = UUID.randomUUID().toString().replace("-", "")
            activeSession = ActiveSession(
                sessionId = newSessionId,
                token = token,
                clientName = clientName.ifBlank { "Usuario1" },
                hostname = hostname,
                ip = ip,
                lastHeartbeatMs = clockMs()
            )
            return newSessionId
        }
    }

    fun forceExpireSession() {
        synchronized(lock) {
            activeSession = null
        }
    }

    fun injectNextError(pathPrefix: String, statusCode: Int, errorMessage: String) {
        synchronized(lock) {
            injectedErrors.add(InjectedError(pathPrefix.lowercase(Locale.ROOT), statusCode, errorMessage))
        }
    }

    fun setStartupModeFailure(errorMessage: String?) {
        synchronized(lock) {
            startupModeFailureError = errorMessage
        }
    }

    fun clearRecordedRequests() {
        recordedRequests.clear()
    }

    fun requestsFor(pathPrefix: String): List<RecordedRequest> {
        val norm = pathPrefix.lowercase(Locale.ROOT)
        return recordedRequests.filter { it.path.lowercase(Locale.ROOT).startsWith(norm) }
    }

    fun currentStateSnapshot(): ServerStateSnapshot {
        synchronized(lock) {
            cleanExpiredSessionLocked()
            return ServerStateSnapshot(
                totemName = totemName,
                folderPath = currentFolder?.toAbsolutePath()?.toString() ?: "",
                currentFileName = currentFile?.fileName?.toString() ?: "",
                isPlaying = isPlaying,
                isMuted = isMuted,
                playlistMode = playlistMode,
                startupMode = startupMode,
                activeSessionId = activeSession?.sessionId,
                activeClientName = activeSession?.clientName,
                pairedTokenCount = pairedTokens.size
            )
        }
    }

    fun setPlayingState(
        fileName: String?,
        playing: Boolean = true,
        positionSec: Double = 0.0,
        durationSec: Double = 120.0
    ) {
        synchronized(lock) {
            currentFile = if (fileName.isNullOrBlank()) null else currentFolder?.resolve(fileName)
            isPlaying = playing
            positionSeconds = positionSec
            durationSeconds = durationSec
        }
    }

    fun setTotemName(name: String) {
        synchronized(lock) {
            totemName = name.trim()
        }
    }

    private fun handleExchange(exchange: HttpExchange) {
        try {
            addCorsHeaders(exchange)

            val method = exchange.requestMethod.uppercase(Locale.ROOT)
            val rawPath = exchange.requestURI.rawPath ?: "/"
            val normalizedPath = normalizePath(rawPath)
            val rawQuery = exchange.requestURI.rawQuery
            val queryParams = parseQuery(rawQuery)
            val headersMap = TreeMap<String, String>(String.CASE_INSENSITIVE_ORDER)
            for ((k, v) in exchange.requestHeaders) {
                if (k != null && v != null) {
                    headersMap[k] = v.joinToString(", ")
                }
            }
            val bodyBytes = exchange.requestBody.use { it.readBytes() }
            recordedRequests.add(
                RecordedRequest(
                    method = method,
                    path = rawPath,
                    query = rawQuery,
                    headers = headersMap,
                    bodyBytes = bodyBytes
                )
            )

            if (method == "OPTIONS") {
                exchange.sendResponseHeaders(200, -1)
                exchange.close()
                return
            }

            val injected = consumeInjectedError(normalizedPath)
            if (injected != null) {
                sendJson(
                    exchange,
                    injected.statusCode,
                    buildApiResponseJson(success = false, message = null, error = injected.errorMessage)
                )
                return
            }

            // 1. Open endpoints
            if (normalizedPath == "/api/info" && method == "GET") {
                handleGetInfo(exchange)
                return
            }
            if (normalizedPath == "/api/pair" && method == "POST") {
                handlePair(exchange, bodyBytes)
                return
            }

            // 2. Bearer token gate
            val bearerToken = extractBearerToken(headersMap, queryParams)
            val pairedClientName = validateBearerToken(bearerToken)
            if (pairedClientName == null || bearerToken == null) {
                sendJson(
                    exchange,
                    401,
                    buildApiResponseJson(
                        success = false,
                        message = null,
                        error = "Acesso não autorizado. Token inválido ou não pareado."
                    )
                )
                return
            }

            // 3. Bearer-only session & unpair routes
            if (normalizedPath == "/api/session/acquire" && method == "POST") {
                handleAcquireSession(exchange, bearerToken, pairedClientName, bodyBytes)
                return
            }
            if (normalizedPath == "/api/session/release" && method == "POST") {
                val sid = extractSessionId(headersMap, queryParams)
                synchronized(lock) {
                    if (activeSession != null && sid != null && activeSession!!.sessionId.equals(sid, ignoreCase = true)) {
                        activeSession = null
                    }
                }
                sendJson(exchange, 200, buildApiResponseJson(true, "Sessão liberada.", null))
                return
            }
            if (normalizedPath == "/api/session/force-unlock" && method == "POST") {
                synchronized(lock) {
                    activeSession = null
                }
                sendJson(exchange, 200, buildApiResponseJson(true, "Sessão desbloqueada com sucesso.", null))
                return
            }
            if (normalizedPath == "/api/pair/unpair" && method == "POST") {
                synchronized(lock) {
                    if (activeSession?.token?.equals(bearerToken, ignoreCase = true) == true) {
                        activeSession = null
                    }
                    val key = pairedTokens.keys.firstOrNull { it.equals(bearerToken, ignoreCase = true) }
                    if (key != null) {
                        pairedTokens.remove(key)
                    }
                }
                sendJson(
                    exchange,
                    200,
                    buildApiResponseJson(true, "Dispositivo despareado e confiança removida.", null)
                )
                return
            }

            // 4. Bearer-only reads / telemetry
            if (normalizedPath == "/api/status" && method == "GET") {
                handleGetStatus(exchange, headersMap, queryParams)
                return
            }
            if (normalizedPath == "/api/config" && method == "GET") {
                handleGetConfig(exchange)
                return
            }
            if (normalizedPath == "/api/folder" && method == "GET") {
                val folderStr = synchronized(lock) { currentFolder?.toAbsolutePath()?.toString() ?: "" }
                sendJson(exchange, 200, buildFolderResponseJson(folderStr, emptyList()))
                return
            }
            if (normalizedPath == "/api/media" && method == "GET") {
                handleGetMedia(exchange)
                return
            }

            // 5. Exclusive X-Session-Id gate
            val sessionId = extractSessionId(headersMap, queryParams)
            val sessionError = validateExclusiveSession(sessionId)
            if (sessionError != null) {
                sendJson(exchange, 423, buildApiResponseJson(false, null, sessionError))
                return
            }

            // 6. Mutating routes
            when {
                normalizedPath == "/api/totem/rename" && method == "POST" -> {
                    handleRenameTotem(exchange, bodyBytes)
                }
                normalizedPath == "/api/config/startup" && method == "POST" -> {
                    handleSetStartupMode(exchange, bodyBytes)
                }
                normalizedPath == "/api/config/loop" && method == "POST" -> {
                    handleSetLoopMode(exchange, bodyBytes)
                }
                normalizedPath == "/api/folder" && method == "POST" -> {
                    handleSetFolder(exchange, bodyBytes)
                }
                normalizedPath == "/api/media/upload" && method == "POST" -> {
                    handleUploadMedia(exchange, headersMap, queryParams, bodyBytes, sessionId)
                }
                normalizedPath.startsWith("/api/media/") && method == "DELETE" -> {
                    val segment = rawPath.substring("/api/media/".length)
                    handleDeleteMedia(exchange, segment)
                }
                normalizedPath == "/api/control/play" && method == "POST" -> {
                    synchronized(lock) {
                        if (currentFile == null) {
                            currentFile = listSupportedMediaLocked().firstOrNull()
                        }
                        isPlaying = true
                    }
                    sendJson(exchange, 200, buildApiResponseJson(true, "Play executado.", null))
                }
                normalizedPath == "/api/control/pause" && method == "POST" -> {
                    synchronized(lock) { isPlaying = false }
                    sendJson(exchange, 200, buildApiResponseJson(true, "Pause executado.", null))
                }
                normalizedPath == "/api/control/stop" && method == "POST" -> {
                    synchronized(lock) {
                        isPlaying = false
                        positionSeconds = 0.0
                        currentFile = null
                    }
                    sendJson(exchange, 200, buildApiResponseJson(true, "Stop executado.", null))
                }
                normalizedPath == "/api/control/next" && method == "POST" -> {
                    stepPlaylist(exchange, delta = 1, message = "Próximo executado.")
                }
                normalizedPath == "/api/control/prev" && method == "POST" -> {
                    stepPlaylist(exchange, delta = -1, message = "Anterior executado.")
                }
                normalizedPath == "/api/control/select" && method == "POST" -> {
                    handleSelectMedia(exchange, bodyBytes)
                }
                normalizedPath == "/api/control/mute" && method == "POST" -> {
                    handleMute(exchange, bodyBytes)
                }
                else -> {
                    sendJson(exchange, 404, buildApiResponseJson(false, null, "Rota não encontrada."))
                }
            }
        } catch (ex: Exception) {
            try {
                sendJson(
                    exchange,
                    500,
                    buildApiResponseJson(false, null, ex.message ?: "Erro interno")
                )
            } catch (_: Exception) {
            }
        }
    }

    private fun handleGetInfo(exchange: HttpExchange) {
        val json = synchronized(lock) {
            cleanExpiredSessionLocked()
            val s = activeSession
            buildString {
                append('{')
                append("\"TotemId\":").append(jsonStr(totemId)).append(',')
                append("\"TotemName\":").append(jsonStr(totemName)).append(',')
                append("\"Version\":\"1.0.0\",")
                append("\"HttpPort\":").append(port).append(',')
                append("\"IsSessionActive\":").append(s != null).append(',')
                append("\"ActiveClientName\":").append(jsonNullableStr(s?.clientName)).append(',')
                append("\"ActiveClientHostname\":").append(jsonNullableStr(s?.hostname)).append(',')
                append("\"ActiveClientIp\":").append(jsonNullableStr(s?.ip)).append(',')
                append("\"HasPairedClients\":").append(pairedTokens.isNotEmpty())
                append('}')
            }
        }
        sendJson(exchange, 200, json)
    }

    private fun handlePair(exchange: HttpExchange, bodyBytes: ByteArray) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        val map = if (bodyStr.isBlank()) emptyMap() else parseJsonObject(bodyStr)
        val pin = getStringIgnoreCase(map, "Pin")
        if (pin.isNullOrEmpty()) {
            sendJson(exchange, 400, buildPairResponseJson(false, null, null, null, "PIN obrigatório."))
            return
        }
        val clientName = getStringIgnoreCase(map, "ClientName")
        val json = synchronized(lock) {
            if (!pin.trim().equals(pinCode, ignoreCase = true)) {
                400 to buildPairResponseJson(false, null, null, null, "PIN inválido ou expirado.")
            } else {
                val token = UUID.randomUUID().toString().replace("-", "")
                val name = if (clientName.isNullOrBlank()) "Cliente Remoto" else clientName.trim()
                pairedTokens[token] = name
                rotatePinLocked()
                200 to buildPairResponseJson(true, token, totemId, totemName, null)
            }
        }
        sendJson(exchange, json.first, json.second)
    }

    private fun handleAcquireSession(
        exchange: HttpExchange,
        token: String,
        pairedClientName: String,
        bodyBytes: ByteArray
    ) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        val map = try {
            if (bodyStr.isBlank()) emptyMap() else parseJsonObject(bodyStr)
        } catch (_: Exception) {
            emptyMap()
        }
        val reqName = getStringIgnoreCase(map, "ClientName")?.trim()?.ifEmpty { null }
        val reqHost = getStringIgnoreCase(map, "Hostname")?.trim() ?: ""
        val remoteIp = normalizeRemoteIp(exchange.remoteAddress?.address?.hostAddress)

        val timeoutSec = (sessionTimeoutMs / 1000L).toInt().coerceAtLeast(1)
        val responseJson = synchronized(lock) {
            cleanExpiredSessionLocked()
            val current = activeSession
            val effectiveName = reqName ?: pairedClientName
            if (current == null) {
                val newId = UUID.randomUUID().toString().replace("-", "")
                val created = ActiveSession(
                    sessionId = newId,
                    token = token,
                    clientName = effectiveName,
                    hostname = reqHost,
                    ip = remoteIp,
                    lastHeartbeatMs = clockMs()
                )
                activeSession = created
                buildSessionResponseJson(
                    success = true,
                    sessionId = newId,
                    timeoutSeconds = timeoutSec,
                    activeClientName = created.clientName,
                    activeClientHostname = created.hostname,
                    activeClientIp = created.ip,
                    isReadOnly = false,
                    message = "Sessão de controle exclusiva adquirida com sucesso.",
                    error = null
                )
            } else if (current.token.equals(token, ignoreCase = true)) {
                current.lastHeartbeatMs = clockMs()
                if (!reqName.isNullOrBlank()) current.clientName = reqName
                if (reqHost.isNotBlank()) current.hostname = reqHost
                if (remoteIp.isNotBlank()) current.ip = remoteIp
                buildSessionResponseJson(
                    success = true,
                    sessionId = current.sessionId,
                    timeoutSeconds = timeoutSec,
                    activeClientName = current.clientName,
                    activeClientHostname = current.hostname,
                    activeClientIp = current.ip,
                    isReadOnly = false,
                    message = "Sessão de controle exclusiva adquirida com sucesso.",
                    error = null
                )
            } else {
                buildSessionResponseJson(
                    success = true,
                    sessionId = null,
                    timeoutSeconds = timeoutSec,
                    activeClientName = current.clientName,
                    activeClientHostname = current.hostname,
                    activeClientIp = current.ip,
                    isReadOnly = true,
                    message = "Modo Observador ativado. O operador '${current.clientName}' está controlando o Totem.",
                    error = null
                )
            }
        }
        sendJson(exchange, 200, responseJson)
    }

    private fun handleGetStatus(
        exchange: HttpExchange,
        headers: Map<String, String>,
        queryParams: Map<String, String>
    ) {
        val sessionId = extractSessionId(headers, queryParams)
        val rawHdrName = headers["X-Client-Name"]
        val hdrName = if (!rawHdrName.isNullOrBlank()) percentDecode(rawHdrName).trim() else null
        val hdrHost = headers["X-Client-Hostname"]?.trim()
        val remoteIp = normalizeRemoteIp(exchange.remoteAddress?.address?.hostAddress)

        val json = synchronized(lock) {
            cleanExpiredSessionLocked()
            val s = activeSession
            val isOwner = s != null && !sessionId.isNullOrBlank() && s.sessionId.equals(sessionId, ignoreCase = true)
            if (isOwner) {
                s.lastHeartbeatMs = clockMs()
                if (!hdrName.isNullOrBlank()) s.clientName = hdrName
                if (!hdrHost.isNullOrBlank()) s.hostname = hdrHost
                if (remoteIp.isNotBlank()) s.ip = remoteIp
            }

            val mediaCount = listSupportedMediaLocked().size
            val curFile = currentFile
            val curFileStr = curFile?.toAbsolutePath()?.toString() ?: ""
            val curFileNameStr = curFile?.fileName?.toString() ?: ""
            val loopModeStr = if (playlistMode) "playlist" else "single"
            val folderStr = currentFolder?.toAbsolutePath()?.toString() ?: ""

            buildString {
                append('{')
                append("\"IsPlaying\":").append(isPlaying).append(',')
                append("\"CurrentFile\":").append(jsonStr(curFileStr)).append(',')
                append("\"CurrentFileName\":").append(jsonStr(curFileNameStr)).append(',')
                append("\"PositionSeconds\":").append(positionSeconds).append(',')
                append("\"DurationSeconds\":").append(durationSeconds).append(',')
                append("\"PositionText\":").append(jsonStr(formatTimeText(positionSeconds))).append(',')
                append("\"DurationText\":").append(jsonStr(formatTimeText(durationSeconds))).append(',')
                append("\"IsMuted\":").append(isMuted).append(',')
                append("\"MediaCount\":").append(mediaCount).append(',')
                append("\"LoopMode\":").append(jsonStr(loopModeStr)).append(',')
                append("\"PlaylistMode\":").append(playlistMode).append(',')
                append("\"LoopSingle\":").append(!playlistMode).append(',')
                append("\"StartupMode\":").append(jsonStr(startupMode)).append(',')
                append("\"FolderPath\":").append(jsonStr(folderStr)).append(',')
                append("\"TotemName\":").append(jsonStr(totemName)).append(',')
                append("\"ActiveClientName\":").append(jsonNullableStr(s?.clientName)).append(',')
                append("\"ActiveClientHostname\":").append(jsonNullableStr(s?.hostname)).append(',')
                append("\"ActiveClientIp\":").append(jsonNullableStr(s?.ip)).append(',')
                append("\"HasActiveSession\":").append(s != null).append(',')
                append("\"IsSessionOwner\":").append(isOwner).append(',')
                append("\"Error\":null")
                append('}')
            }
        }
        sendJson(exchange, 200, json)
    }

    private fun handleGetConfig(exchange: HttpExchange) {
        val json = synchronized(lock) {
            val folderStr = currentFolder?.toAbsolutePath()?.toString() ?: ""
            val lastVideoStr = currentFile?.toAbsolutePath()?.toString() ?: ""
            buildString {
                append('{')
                append("\"TotemId\":").append(jsonStr(totemId)).append(',')
                append("\"TotemName\":").append(jsonStr(totemName)).append(',')
                append("\"StartupMode\":").append(jsonStr(startupMode)).append(',')
                append("\"PlaylistMode\":").append(playlistMode).append(',')
                append("\"LoopSingle\":").append(!playlistMode).append(',')
                append("\"Muted\":").append(isMuted).append(',')
                append("\"FolderPath\":").append(jsonStr(folderStr)).append(',')
                append("\"LastVideoPath\":").append(jsonStr(lastVideoStr))
                append('}')
            }
        }
        sendJson(exchange, 200, json)
    }

    private fun handleGetMedia(exchange: HttpExchange) {
        val (folderStr, items) = synchronized(lock) {
            val folder = currentFolder
            val fStr = folder?.toAbsolutePath()?.toString() ?: ""
            val paths = listSupportedMediaLocked()
            val sdf = SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.US)
            val list = paths.map { p ->
                val size = Files.size(p)
                val lastMod = sdf.format(Date(Files.getLastModifiedTime(p).toMillis()))
                MediaEntry(
                    fileName = p.fileName.toString(),
                    filePath = p.toAbsolutePath().toString(),
                    sizeBytes = size,
                    sizeFormatted = formatFileSize(size),
                    lastModified = lastMod,
                    isImage = isImageFile(p.fileName.toString())
                )
            }
            fStr to list
        }
        sendJson(exchange, 200, buildFolderResponseJson(folderStr, items))
    }

    private fun handleRenameTotem(exchange: HttpExchange, bodyBytes: ByteArray) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        val map = if (bodyStr.isBlank()) emptyMap() else parseJsonObject(bodyStr)
        val newName = getStringIgnoreCase(map, "NewName")
        if (newName.isNullOrBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Nova identificação não informada."))
            return
        }
        val clean = newName.trim()
        synchronized(lock) {
            totemName = clean
        }
        sendJson(exchange, 200, buildApiResponseJson(true, "Identificação do Totem atualizada para: $clean", null))
    }

    private fun handleSetStartupMode(exchange: HttpExchange, bodyBytes: ByteArray) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        val map = if (bodyStr.isBlank()) emptyMap() else parseJsonObject(bodyStr)
        val rawMode = getStringIgnoreCase(map, "StartupMode")
        if (rawMode.isNullOrBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Modo de inicialização não informado."))
            return
        }
        val m = rawMode.trim()
        val resolved = when {
            m.equals("Kiosk", ignoreCase = true) -> "Kiosk"
            m.equals("Task", ignoreCase = true) ||
                m.equals("Desktop", ignoreCase = true) ||
                m.equals("AreaDeTrabalho", ignoreCase = true) -> "Task"
            else -> "Normal"
        }

        val failErr = synchronized(lock) {
            val err = startupModeFailureError
            if (err == null) {
                startupMode = resolved
            }
            err
        }
        if (failErr != null) {
            sendJson(exchange, 500, buildApiResponseJson(false, null, "Falha ao aplicar inicialização no Totem: $failErr"))
        } else {
            sendJson(exchange, 200, buildApiResponseJson(true, "Modo de inicialização do Totem alterado para: $resolved", null))
        }
    }

    private fun handleSetLoopMode(exchange: HttpExchange, bodyBytes: ByteArray) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        if (bodyStr.isBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Parâmetros de repetição inválidos."))
            return
        }
        val map = parseJsonObject(bodyStr)
        val loopModeVal = getStringIgnoreCase(map, "LoopMode")
        val playlistBool = getBooleanIgnoreCase(map, "PlaylistMode")
        if (loopModeVal == null && playlistBool == null) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Parâmetros de repetição inválidos."))
            return
        }
        val targetPlaylist = if (!loopModeVal.isNullOrBlank()) {
            loopModeVal.equals("playlist", ignoreCase = true)
        } else {
            playlistBool ?: false
        }
        synchronized(lock) {
            playlistMode = targetPlaylist
        }
        val msg = if (targetPlaylist) {
            "Modo de Repetição: Conteúdo da Pasta."
        } else {
            "Modo de Repetição: Arquivo Selecionado."
        }
        sendJson(exchange, 200, buildApiResponseJson(true, msg, null))
    }

    private fun handleSetFolder(exchange: HttpExchange, bodyBytes: ByteArray) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        val map = if (bodyStr.isBlank()) emptyMap() else parseJsonObject(bodyStr)
        val folderPathStr = getStringIgnoreCase(map, "FolderPath")
        if (folderPathStr.isNullOrBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Caminho da pasta obrigatório."))
            return
        }
        val trimmed = folderPathStr.trim()
        val path = try {
            Paths.get(trimmed)
        } catch (_: Exception) {
            null
        }
        if (path == null || !Files.isDirectory(path)) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "A pasta informada não existe no totem."))
            return
        }
        synchronized(lock) {
            currentFolder = path
            currentFile = null
            isPlaying = false
        }
        sendJson(exchange, 200, buildApiResponseJson(true, "Pasta do totem alterada com sucesso.", null))
    }

    private fun handleUploadMedia(
        exchange: HttpExchange,
        headers: Map<String, String>,
        queryParams: Map<String, String>,
        bodyBytes: ByteArray,
        sessionId: String?
    ) {
        val transferEncoding = headers["Transfer-Encoding"]
        val contentLengthHeader = headers["Content-Length"]
        if (transferEncoding?.contains("chunked", ignoreCase = true) == true) {
            sendJson(
                exchange,
                400,
                buildApiResponseJson(false, null, "Upload em modo chunked não suportado. Content-Length obrigatório.")
            )
            return
        }
        val expectedLength = contentLengthHeader?.trim()?.toLongOrNull()
        if (expectedLength == null || expectedLength < 0L) {
            sendJson(
                exchange,
                400,
                buildApiResponseJson(false, null, "Cabeçalho Content-Length obrigatório para upload.")
            )
            return
        }

        val folder = synchronized(lock) { currentFolder }
        if (folder == null || !Files.isDirectory(folder)) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Pasta do player não configurada ou inacessível."))
            return
        }

        var rawName = queryParams["filename"]
        if (rawName.isNullOrBlank()) {
            rawName = headers["X-File-Name"]
        }
        if (rawName.isNullOrBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Nome do arquivo não especificado na requisição."))
            return
        }

        val cleanName = File(rawName).name
        if (cleanName.isBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Nome do arquivo não especificado na requisição."))
            return
        }

        val overwrite = queryParams["overwrite"]?.equals("true", ignoreCase = true) == true
        val playImmediately = queryParams["playImmediately"]?.equals("true", ignoreCase = true) == true

        val targetPath = folder.resolve(cleanName)
        if (Files.exists(targetPath) && !overwrite) {
            sendJson(
                exchange,
                409,
                buildApiResponseJson(
                    false,
                    null,
                    "Arquivo já existe na pasta do totem. Ative 'Substituir' para sobrescrever."
                )
            )
            return
        }

        Files.write(targetPath, bodyBytes)
        synchronized(lock) {
            if (activeSession != null && !sessionId.isNullOrBlank() && activeSession!!.sessionId.equals(sessionId, ignoreCase = true)) {
                activeSession!!.lastHeartbeatMs = clockMs()
            }
            if (playImmediately) {
                currentFile = targetPath
                isPlaying = true
                positionSeconds = 0.0
                durationSeconds = if (isImageFile(cleanName)) 0.0 else 120.0
            }
        }

        val msg = "Arquivo '$cleanName' enviado com sucesso.${if (playImmediately) " Reprodução iniciada imediatamente." else ""}"
        sendJson(exchange, 200, buildApiResponseJson(true, msg, null))
    }

    private fun handleDeleteMedia(exchange: HttpExchange, rawSegment: String) {
        val decoded = percentDecode(rawSegment)
        val cleanName = File(decoded).name
        val folder = synchronized(lock) { currentFolder }
        if (folder == null || !Files.isDirectory(folder)) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Pasta do totem não configurada."))
            return
        }
        val target = folder.resolve(cleanName)
        if (!Files.exists(target)) {
            sendJson(exchange, 404, buildApiResponseJson(false, null, "Arquivo não encontrado."))
            return
        }
        Files.delete(target)
        synchronized(lock) {
            if (currentFile?.toAbsolutePath()?.normalize() == target.toAbsolutePath().normalize()) {
                currentFile = null
                isPlaying = false
                positionSeconds = 0.0
                durationSeconds = 0.0
            }
        }
        sendJson(exchange, 200, buildApiResponseJson(true, "Arquivo excluído com sucesso.", null))
    }

    private fun handleSelectMedia(exchange: HttpExchange, bodyBytes: ByteArray) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        val map = if (bodyStr.isBlank()) emptyMap() else parseJsonObject(bodyStr)
        val fileName = getStringIgnoreCase(map, "FileName")
        if (fileName.isNullOrBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Nome do arquivo obrigatório."))
            return
        }
        val folder = synchronized(lock) { currentFolder }
        if (folder == null) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Nenhuma pasta configurada no totem."))
            return
        }
        val cleanName = fileName.trim()
        val target = folder.resolve(cleanName)
        if (!Files.exists(target)) {
            sendJson(exchange, 404, buildApiResponseJson(false, null, "Arquivo não encontrado na pasta do totem."))
            return
        }
        synchronized(lock) {
            currentFile = target
            isPlaying = true
            positionSeconds = 0.0
            durationSeconds = if (isImageFile(cleanName)) 0.0 else 120.0
        }
        sendJson(exchange, 200, buildApiResponseJson(true, "Mídia selecionada e em reprodução.", null))
    }

    private fun handleMute(exchange: HttpExchange, bodyBytes: ByteArray) {
        val bodyStr = bodyBytes.toString(StandardCharsets.UTF_8)
        if (bodyStr.isBlank()) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Parâmetro muted obrigatório."))
            return
        }
        val map = parseJsonObject(bodyStr)
        val muted = getBooleanIgnoreCase(map, "Muted")
        if (muted == null) {
            sendJson(exchange, 400, buildApiResponseJson(false, null, "Parâmetro muted obrigatório."))
            return
        }
        synchronized(lock) {
            isMuted = muted
        }
        sendJson(exchange, 200, buildApiResponseJson(true, "Estado de áudio alterado.", null))
    }

    private fun stepPlaylist(exchange: HttpExchange, delta: Int, message: String) {
        synchronized(lock) {
            val files = listSupportedMediaLocked()
            if (files.isEmpty()) {
                currentFile = null
                isPlaying = false
            } else {
                val curIdx = if (currentFile == null) {
                    -1
                } else {
                    files.indexOfFirst {
                        it.toAbsolutePath().normalize() == currentFile!!.toAbsolutePath().normalize()
                    }
                }
                val nextIdx = if (curIdx < 0) {
                    0
                } else {
                    Math.floorMod(curIdx + delta, files.size)
                }
                val target = files[nextIdx]
                currentFile = target
                isPlaying = true
                positionSeconds = 0.0
                durationSeconds = if (isImageFile(target.fileName.toString())) 0.0 else 120.0
            }
        }
        sendJson(exchange, 200, buildApiResponseJson(true, message, null))
    }

    private fun cleanExpiredSessionLocked() {
        val s = activeSession ?: return
        if (clockMs() - s.lastHeartbeatMs > sessionTimeoutMs) {
            activeSession = null
        }
    }

    private fun validateBearerToken(token: String?): String? {
        if (token.isNullOrBlank()) return null
        val trimmed = token.trim()
        synchronized(lock) {
            return pairedTokens.entries.firstOrNull { it.key.equals(trimmed, ignoreCase = true) }?.value
        }
    }

    private fun validateExclusiveSession(sessionId: String?): String? {
        if (sessionId.isNullOrBlank()) {
            return "ID de sessão ausente."
        }
        synchronized(lock) {
            cleanExpiredSessionLocked()
            val s = activeSession ?: return "Nenhuma sessão ativa no totem."
            if (!s.sessionId.equals(sessionId.trim(), ignoreCase = true)) {
                return "Sessão inválida ou substituída por outro operador."
            }
            s.lastHeartbeatMs = clockMs()
            return null
        }
    }

    private fun consumeInjectedError(normalizedPath: String): InjectedError? {
        synchronized(lock) {
            val idx = injectedErrors.indexOfFirst { normalizedPath.startsWith(it.pathPrefix) }
            return if (idx >= 0) injectedErrors.removeAt(idx) else null
        }
    }

    private fun rotatePinLocked() {
        var next: String
        do {
            next = (1000 + random.nextInt(9000)).toString()
        } while (next == pinCode)
        pinCode = next
    }

    private fun listSupportedMediaLocked(): List<Path> {
        val folder = currentFolder ?: return emptyList()
        if (!Files.isDirectory(folder)) return emptyList()
        Files.list(folder).use { stream ->
            return stream
                .filter { Files.isRegularFile(it) && isSupportedMedia(it.fileName.toString()) }
                .sorted(Comparator { a, b ->
                    val cmp = a.fileName.toString().compareTo(b.fileName.toString(), ignoreCase = true)
                    if (cmp != 0) cmp else a.fileName.toString().compareTo(b.fileName.toString())
                })
                .toList()
        }
    }

    private fun addCorsHeaders(exchange: HttpExchange) {
        exchange.responseHeaders.set("Server", "VideoKioskSync/1.0")
        exchange.responseHeaders.set("Connection", "close")
        exchange.responseHeaders.set("Access-Control-Allow-Origin", "*")
        exchange.responseHeaders.set("Access-Control-Allow-Headers", "Content-Type, Authorization, X-Session-Id")
        exchange.responseHeaders.set("Access-Control-Allow-Methods", "GET, POST, DELETE, OPTIONS")
    }

    private fun sendJson(exchange: HttpExchange, statusCode: Int, jsonBody: String) {
        val bytes = jsonBody.toByteArray(StandardCharsets.UTF_8)
        exchange.responseHeaders.set("Content-Type", "application/json; charset=utf-8")
        exchange.sendResponseHeaders(statusCode, bytes.size.toLong())
        exchange.responseBody.use { it.write(bytes) }
    }

    private fun extractBearerToken(headers: Map<String, String>, queryParams: Map<String, String>): String? {
        val auth = headers["Authorization"]
        if (!auth.isNullOrBlank() && auth.startsWith("Bearer ", ignoreCase = true)) {
            return auth.substring(7).trim()
        }
        return queryParams["token"]?.trim()
    }

    private fun extractSessionId(headers: Map<String, String>, queryParams: Map<String, String>): String? {
        val hdr = headers["X-Session-Id"]
        if (!hdr.isNullOrBlank()) return hdr.trim()
        return queryParams["sessionId"]?.trim()
    }

    private fun normalizePath(rawPath: String): String {
        val lower = rawPath.lowercase(Locale.ROOT)
        return if (lower.length > 1 && lower.endsWith("/")) lower.dropLast(1) else lower
    }

    private fun normalizeRemoteIp(addr: String?): String {
        if (addr.isNullOrBlank()) return ""
        return if (addr == "0:0:0:0:0:0:0:1" || addr == "::1") "127.0.0.1" else addr
    }

    private fun parseQuery(rawQuery: String?): Map<String, String> {
        if (rawQuery.isNullOrBlank()) return emptyMap()
        val map = TreeMap<String, String>(String.CASE_INSENSITIVE_ORDER)
        for (pair in rawQuery.split('&')) {
            if (pair.isEmpty()) continue
            val eq = pair.indexOf('=')
            val key = if (eq >= 0) percentDecode(pair.substring(0, eq)) else percentDecode(pair)
            val value = if (eq >= 0) percentDecode(pair.substring(eq + 1)) else ""
            map[key] = value
        }
        return map
    }

    private fun percentDecode(input: String): String {
        val bytes = java.io.ByteArrayOutputStream(input.length)
        var i = 0
        while (i < input.length) {
            val c = input[i]
            if (c == '%' && i + 2 < input.length) {
                val hi = Character.digit(input[i + 1], 16)
                val lo = Character.digit(input[i + 2], 16)
                if (hi >= 0 && lo >= 0) {
                    bytes.write((hi shl 4) or lo)
                    i += 3
                    continue
                }
            }
            val utf = c.toString().toByteArray(StandardCharsets.UTF_8)
            bytes.write(utf)
            i++
        }
        return bytes.toString(StandardCharsets.UTF_8.name())
    }

    private fun isSupportedMedia(fileName: String): Boolean {
        val dot = fileName.lastIndexOf('.')
        if (dot < 0) return false
        return when (fileName.substring(dot).lowercase(Locale.ROOT)) {
            ".mp4", ".mkv", ".avi", ".webm", ".mov", ".wmv", ".m4v",
            ".jpg", ".jpeg", ".png", ".bmp", ".gif" -> true
            else -> false
        }
    }

    private fun isImageFile(fileName: String): Boolean {
        val dot = fileName.lastIndexOf('.')
        if (dot < 0) return false
        return when (fileName.substring(dot).lowercase(Locale.ROOT)) {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif" -> true
            else -> false
        }
    }

    private fun formatFileSize(bytes: Long): String {
        return when {
            bytes >= 1024L * 1024L * 1024L -> String.format(Locale.US, "%.1f GB", bytes.toDouble() / (1024.0 * 1024.0 * 1024.0))
            bytes >= 1024L * 1024L -> String.format(Locale.US, "%.1f MB", bytes.toDouble() / (1024.0 * 1024.0))
            bytes >= 1024L -> String.format(Locale.US, "%.1f KB", bytes.toDouble() / 1024.0)
            else -> "$bytes B"
        }
    }

    private fun formatTimeText(seconds: Double): String {
        val total = seconds.toLong().coerceAtLeast(0L)
        val mins = total / 60L
        val secs = total % 60L
        return String.format(Locale.US, "%02d:%02d", mins, secs)
    }

    private data class MediaEntry(
        val fileName: String,
        val filePath: String,
        val sizeBytes: Long,
        val sizeFormatted: String,
        val lastModified: String,
        val isImage: Boolean
    )

    private fun buildApiResponseJson(success: Boolean, message: String?, error: String?): String {
        return buildString {
            append('{')
            append("\"Success\":").append(success).append(',')
            append("\"Message\":").append(jsonNullableStr(message)).append(',')
            append("\"Error\":").append(jsonNullableStr(error))
            append('}')
        }
    }

    private fun buildPairResponseJson(
        success: Boolean,
        token: String?,
        totemId: String?,
        totemName: String?,
        error: String?
    ): String {
        return buildString {
            append('{')
            append("\"Success\":").append(success).append(',')
            append("\"Token\":").append(jsonNullableStr(token)).append(',')
            append("\"TotemId\":").append(jsonNullableStr(totemId)).append(',')
            append("\"TotemName\":").append(jsonNullableStr(totemName)).append(',')
            append("\"Error\":").append(jsonNullableStr(error))
            append('}')
        }
    }

    private fun buildSessionResponseJson(
        success: Boolean,
        sessionId: String?,
        timeoutSeconds: Int,
        activeClientName: String?,
        activeClientHostname: String?,
        activeClientIp: String?,
        isReadOnly: Boolean,
        message: String?,
        error: String?
    ): String {
        return buildString {
            append('{')
            append("\"Success\":").append(success).append(',')
            append("\"SessionId\":").append(jsonNullableStr(sessionId)).append(',')
            append("\"TimeoutSeconds\":").append(timeoutSeconds).append(',')
            append("\"ActiveClientName\":").append(jsonNullableStr(activeClientName)).append(',')
            append("\"ActiveClientHostname\":").append(jsonNullableStr(activeClientHostname)).append(',')
            append("\"ActiveClientIp\":").append(jsonNullableStr(activeClientIp)).append(',')
            append("\"IsReadOnly\":").append(isReadOnly).append(',')
            append("\"Message\":").append(jsonNullableStr(message)).append(',')
            append("\"Error\":").append(jsonNullableStr(error))
            append('}')
        }
    }

    private fun buildFolderResponseJson(folderPath: String, files: List<MediaEntry>): String {
        return buildString {
            append('{')
            append("\"FolderPath\":").append(jsonStr(folderPath)).append(',')
            append("\"Files\":[")
            files.forEachIndexed { idx, item ->
                if (idx > 0) append(',')
                append('{')
                append("\"FileName\":").append(jsonStr(item.fileName)).append(',')
                append("\"FilePath\":").append(jsonStr(item.filePath)).append(',')
                append("\"SizeBytes\":").append(item.sizeBytes).append(',')
                append("\"SizeFormatted\":").append(jsonStr(item.sizeFormatted)).append(',')
                append("\"LastModified\":").append(jsonStr(item.lastModified)).append(',')
                append("\"IsImage\":").append(item.isImage)
                append('}')
            }
            append("]}")
        }
    }

    private fun jsonNullableStr(value: String?): String {
        return if (value == null) "null" else jsonStr(value)
    }

    private fun jsonStr(value: String): String {
        val sb = StringBuilder(value.length + 2)
        sb.append('"')
        for (ch in value) {
            when (ch) {
                '"' -> sb.append("\\\"")
                '\\' -> sb.append("\\\\")
                '\b' -> sb.append("\\b")
                '\u000C' -> sb.append("\\f")
                '\n' -> sb.append("\\n")
                '\r' -> sb.append("\\r")
                '\t' -> sb.append("\\t")
                else -> {
                    if (ch < ' ') {
                        sb.append(String.format(Locale.US, "\\u%04x", ch.code))
                    } else {
                        sb.append(ch)
                    }
                }
            }
        }
        sb.append('"')
        return sb.toString()
    }

    private fun getStringIgnoreCase(map: Map<String, Any?>, key: String): String? {
        val entry = map.entries.firstOrNull { it.key.equals(key, ignoreCase = true) } ?: return null
        return entry.value?.toString()
    }

    private fun getBooleanIgnoreCase(map: Map<String, Any?>, key: String): Boolean? {
        val entry = map.entries.firstOrNull { it.key.equals(key, ignoreCase = true) } ?: return null
        return when (val v = entry.value) {
            is Boolean -> v
            is String -> v.toBooleanStrictOrNull()
            else -> null
        }
    }

    private fun parseJsonObject(input: String): Map<String, Any?> {
        val parser = SimpleJsonParser(input)
        val parsed = parser.parseValue()
        parser.skipWhitespace()
        if (!parser.isAtEnd()) {
            throw IllegalArgumentException("Unexpected trailing JSON content")
        }
        @Suppress("UNCHECKED_CAST")
        return parsed as? Map<String, Any?> ?: throw IllegalArgumentException("Expected JSON object")
    }

    private class SimpleJsonParser(private val s: String) {
        private var pos = 0

        fun isAtEnd(): Boolean = pos >= s.length

        fun skipWhitespace() {
            while (pos < s.length && s[pos].isWhitespace()) {
                pos++
            }
        }

        fun parseValue(): Any? {
            skipWhitespace()
            if (pos >= s.length) throw IllegalArgumentException("Unexpected end of JSON")
            return when (val ch = s[pos]) {
                '{' -> parseObject()
                '[' -> parseArray()
                '"' -> parseString()
                't', 'f' -> parseBoolean()
                'n' -> parseNull()
                '-', in '0'..'9' -> parseNumber()
                else -> throw IllegalArgumentException("Unexpected JSON char '$ch' at $pos")
            }
        }

        private fun parseObject(): Map<String, Any?> {
            expect('{')
            skipWhitespace()
            val result = linkedMapOf<String, Any?>()
            if (peek('}')) {
                pos++
                return result
            }
            while (true) {
                skipWhitespace()
                val key = parseString()
                skipWhitespace()
                expect(':')
                val value = parseValue()
                result[key] = value
                skipWhitespace()
                if (peek('}')) {
                    pos++
                    return result
                }
                expect(',')
            }
        }

        private fun parseArray(): List<Any?> {
            expect('[')
            skipWhitespace()
            val list = mutableListOf<Any?>()
            if (peek(']')) {
                pos++
                return list
            }
            while (true) {
                list.add(parseValue())
                skipWhitespace()
                if (peek(']')) {
                    pos++
                    return list
                }
                expect(',')
            }
        }

        private fun parseString(): String {
            expect('"')
            val sb = StringBuilder()
            while (pos < s.length) {
                val ch = s[pos++]
                when (ch) {
                    '"' -> return sb.toString()
                    '\\' -> {
                        if (pos >= s.length) throw IllegalArgumentException("Unterminated escape")
                        when (val esc = s[pos++]) {
                            '"' -> sb.append('"')
                            '\\' -> sb.append('\\')
                            '/' -> sb.append('/')
                            'b' -> sb.append('\b')
                            'f' -> sb.append('\u000C')
                            'n' -> sb.append('\n')
                            'r' -> sb.append('\r')
                            't' -> sb.append('\t')
                            'u' -> {
                                if (pos + 4 > s.length) throw IllegalArgumentException("Invalid unicode escape")
                                val hex = s.substring(pos, pos + 4)
                                sb.append(hex.toInt(16).toChar())
                                pos += 4
                            }
                            else -> throw IllegalArgumentException("Invalid escape '\\$esc'")
                        }
                    }
                    else -> sb.append(ch)
                }
            }
            throw IllegalArgumentException("Unterminated JSON string")
        }

        private fun parseBoolean(): Boolean {
            return if (s.startsWith("true", pos)) {
                pos += 4
                true
            } else if (s.startsWith("false", pos)) {
                pos += 5
                false
            } else {
                throw IllegalArgumentException("Invalid boolean at $pos")
            }
        }

        private fun parseNull(): Any? {
            if (s.startsWith("null", pos)) {
                pos += 4
                return null
            }
            throw IllegalArgumentException("Invalid null at $pos")
        }

        private fun parseNumber(): Number {
            val start = pos
            if (s[pos] == '-') pos++
            while (pos < s.length && s[pos].isDigit()) pos++
            var isFloat = false
            if (pos < s.length && s[pos] == '.') {
                isFloat = true
                pos++
                while (pos < s.length && s[pos].isDigit()) pos++
            }
            if (pos < s.length && (s[pos] == 'e' || s[pos] == 'E')) {
                isFloat = true
                pos++
                if (pos < s.length && (s[pos] == '+' || s[pos] == '-')) pos++
                while (pos < s.length && s[pos].isDigit()) pos++
            }
            val raw = s.substring(start, pos)
            return if (isFloat) raw.toDouble() else raw.toLong()
        }

        private fun peek(expected: Char): Boolean = pos < s.length && s[pos] == expected

        private fun expect(expected: Char) {
            if (pos >= s.length || s[pos] != expected) {
                throw IllegalArgumentException("Expected '$expected' at $pos")
            }
            pos++
        }
    }
}
