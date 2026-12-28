package com.wjr.videokiosksync.playertv.network

import android.os.Environment
import com.wjr.videokiosksync.playertv.AppInfo
import com.wjr.videokiosksync.playertv.core.AlertQueueManager
import com.wjr.videokiosksync.playertv.core.AuditLogger
import com.wjr.videokiosksync.playertv.core.OtaUpdateManager
import com.wjr.videokiosksync.playertv.core.PairingService
import com.wjr.videokiosksync.playertv.core.PlayerController
import com.wjr.videokiosksync.playertv.core.PlaylistManager
import com.wjr.videokiosksync.playertv.core.PlaylistRulesStore
import com.wjr.videokiosksync.playertv.core.ScheduledAlertStore
import com.wjr.videokiosksync.playertv.core.SessionManager
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.model.EmergencyAlertRequest
import com.wjr.videokiosksync.playertv.model.JsonResponses
import com.wjr.videokiosksync.playertv.model.MediaScheduleRule
import com.wjr.videokiosksync.playertv.model.StatusResponse
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.net.URLDecoder
import java.time.Instant
import java.util.Locale

class ApiRouter(
    private val config: PlayerConfig,
    private val pairingService: PairingService,
    private val sessionManager: SessionManager,
    private val playlist: PlaylistManager,
    private val player: PlayerController,
    private val rulesStore: PlaylistRulesStore? = null,
    private val scheduledAlertStore: ScheduledAlertStore? = null,
    private val alertQueue: AlertQueueManager? = null,
    private val auditLogger: AuditLogger? = null,
    private val otaUpdateManager: OtaUpdateManager? = null,
    private val freeSpaceProvider: (File) -> Long = { dir -> dir.usableSpace }
) {
    fun handle(
        req: HttpRequestContext,
        respond: (Int, String) -> Unit,
        respondFile: ((File, String) -> Unit)? = null,
        respondWithHeaders: ((Int, String, Map<String, String>) -> Unit)? = null,
        respondBytes: ((Int, ByteArray, String, Map<String, String>) -> Unit)? = null
    ) {
        val sendWithHeaders: (Int, String, Map<String, String>) -> Unit = { code, body, headers ->
            if (respondWithHeaders != null) {
                respondWithHeaders(code, body, headers)
            } else {
                respond(code, body)
            }
        }

        try {
            val path = req.path.trimEnd('/').ifEmpty { "/" }

            if (path == "/api/info" && req.method == "GET") {
                val nonce = req.queryParams["nonce"]?.trim().orEmpty()
                val proofHmac = if (nonce.isNotEmpty() && nonce.length <= 64 && config.discoveryProofKey.isNotBlank()) {
                    pairingService.computeProofHmac(config.totemId, nonce)
                } else ""
                val obj = JSONObject().apply {
                    put("TotemId", config.totemId)
                    put("TotemName", config.totemName)
                    put("Version", AppInfo.VERSION)
                    put("Platform", "AndroidTV")
                    put("HttpPort", config.effectiveHttpPort)
                    put("IsSessionActive", sessionManager.isSessionActive)
                    put("ActiveClientName", sessionManager.activeClientName ?: JSONObject.NULL)
                    put("ActiveClientHostname", sessionManager.activeClientHostname ?: JSONObject.NULL)
                    put("ActiveClientIp", sessionManager.activeClientIp ?: JSONObject.NULL)
                    put("HasPairedClients", pairingService.hasPairedClients())
                    put("HasFixedPassword", config.hasFixedPassword)
                    if (proofHmac.isNotEmpty()) put("ProofHmac", proofHmac)
                    if (config.runtimeCertFingerprint.isNotBlank()) {
                        put("CertFingerprint", config.runtimeCertFingerprint)
                    }
                    put("ProcessInstanceId", AppInfo.PROCESS_INSTANCE_ID)
                }
                respond(200, obj.toString())
                return
            }

            if (path == "/api/pair" && req.method == "POST") {
                val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                val pin = optNonNullString(body, "Pin", "pin")
                val fixedPwd = optNonNullString(body, "FixedPassword", "fixedPassword")
                val clientName = optNonNullString(body, "ClientName", "clientName", default = "Cliente Remoto")
                    .ifBlank { "Cliente Remoto" }
                val clientVersion = optNonNullString(body, "ClientVersion", "clientVersion")
                val hostname = optNonNullString(body, "Hostname", "hostname")
                val methodLabel = if (fixedPwd.isNotBlank()) "Senha Fixa" else "PIN"

                val (ok, token, err) = if (fixedPwd.isNotBlank()) {
                    pairingService.validateFixedPasswordAndPair(fixedPwd, clientName, req.remoteIp)
                } else {
                    pairingService.validatePinAndPair(pin, clientName, req.remoteIp)
                }

                if (!ok || token == null) {
                    auditLogger?.log(
                        eventType = "PAREAMENTO_FALHA",
                        actor = clientName,
                        ip = req.remoteIp,
                        detail = err ?: "Falha no pareamento",
                        result = "REJECTED",
                        target = config.totemName,
                        clientVersion = clientVersion,
                        authMethod = methodLabel,
                        hostname = hostname
                    )
                    val statusCode = if (pairingService.isLockoutError(err)) 429 else 401
                    val headers = if (statusCode == 429) mapOf("Retry-After" to "120") else emptyMap()
                    sendWithHeaders(statusCode, JSONObject().apply {
                        put("Success", false)
                        put("Error", err ?: "Falha no pareamento.")
                    }.toString(), headers)
                    return
                }
                auditLogger?.log(
                    eventType = "PAREAMENTO_OK",
                    actor = clientName,
                    ip = req.remoteIp,
                    detail = "Pareado via $methodLabel",
                    result = "OK",
                    target = config.totemName,
                    clientVersion = clientVersion,
                    authMethod = methodLabel,
                    hostname = hostname
                )
                respond(200, JSONObject().apply {
                    put("Success", true)
                    put("Token", token)
                    put("TotemId", config.totemId)
                    put("TotemName", config.totemName)
                    put("ProofKey", config.discoveryProofKey)
                    if (config.runtimeCertFingerprint.isNotBlank()) {
                        put("CertFingerprint", config.runtimeCertFingerprint)
                    }
                }.toString())
                return
            }

            // Endpoints autenticados via Bearer Token
            val authToken = extractBearerToken(req)
            val (tokenValid, tokenClientName) = pairingService.isTokenValid(authToken)
            if (!tokenValid) {
                respond(401, JsonResponses.apiResponse(false, error = "Token inválido ou expirado."))
                return
            }
            pairingService.touchClient(authToken, req.remoteIp)

            if (path == "/api/session/acquire" && req.method == "POST") {
                val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                val cName = optNonNullString(body, "ClientName", "clientName").ifBlank { tokenClientName ?: "Usuario" }
                val hostname = optNonNullString(body, "Hostname", "hostname", default = req.header("x-client-hostname") ?: "")
                val sessId = optNonNullString(body, "SessionId", "sessionId", default = req.header("x-session-id") ?: "")

                val res = sessionManager.tryAcquireQueuedSession(authToken, cName, hostname, req.remoteIp, sessId)
                if (!res.success) {
                    respond(423, JSONObject().apply {
                        put("Success", false)
                        put("Error", res.error ?: "Limite de conexões atingido.")
                    }.toString())
                    return
                }
                pairingService.trySlidingRenewToken(authToken)
                val (remDays, expAt) = pairingService.getTokenValidity(authToken)
                val grace = sessionManager.priorityGraceRemainingSeconds
                respond(200, JSONObject().apply {
                    put("Success", true)
                    put("SessionId", res.sessionId)
                    put("TimeoutSeconds", AppInfo.SESSION_TIMEOUT_SECONDS)
                    put("IsReadOnly", res.isReadOnly)
                    put("QueuePosition", res.queuePosition)
                    put("ConnectedCount", sessionManager.connectedCount)
                    put("MaxConnections", AppInfo.MAX_CONCURRENT_CONNECTIONS)
                    put("PriorityGraceRemainingSeconds", grace)
                    put("IsInPriorityGrace", grace > 0)
                    put("TokenRemainingDays", remDays)
                    put("TokenExpiresAt", expAt)
                    put("ActiveClientName", sessionManager.activeClientName ?: JSONObject.NULL)
                    put("ActiveClientHostname", sessionManager.activeClientHostname ?: JSONObject.NULL)
                    put("ActiveClientIp", sessionManager.activeClientIp ?: JSONObject.NULL)
                }.toString())
                return
            }

            if (path == "/api/session/release" && req.method == "POST") {
                val sessId = req.header("x-session-id")
                sessionManager.releaseSession(sessId, authToken)
                respond(200, JsonResponses.apiResponse(true, message = "Sessão liberada."))
                return
            }

            if (path == "/api/session/force-unlock" && req.method == "POST") {
                if (!pairingService.isPinPairedToken(authToken)) {
                    respond(403, JsonResponses.apiResponse(false, error = "Apenas conexões pareadas via PIN podem forçar a liberação."))
                    return
                }
                sessionManager.forceUnlock()
                auditLogger?.log("SESSION_FORCE_UNLOCK", tokenClientName, req.remoteIp, "Desbloqueio forçado pelo Remote")
                respond(200, JsonResponses.apiResponse(true, message = "Controle liberado."))
                return
            }

            if (path == "/api/pair/unpair" && req.method == "POST") {
                val sessId = req.header("x-session-id")
                if (!sessId.isNullOrBlank()) sessionManager.releaseSession(sessId, authToken)
                pairingService.revokeToken(authToken)
                auditLogger?.log("UNPAIR", tokenClientName, req.remoteIp, "Dispositivo despareado pelo Remote")
                respond(200, JsonResponses.apiResponse(true, message = "Pareamento removido."))
                return
            }

            if (path == "/api/pair/clients" && req.method == "GET") {
                val arr = JSONArray()
                pairingService.listPairedClients(authToken).forEach { arr.put(it.toJson()) }
                respond(200, JSONObject().put("Clients", arr).toString())
                return
            }

            if (path.startsWith("/api/pair/clients/") && req.method == "DELETE") {
                if (!pairingService.isPinPairedToken(authToken)) {
                    respond(403, JsonResponses.apiResponse(false, error = "Apenas dispositivos pareados via PIN podem revogar outros dispositivos."))
                    return
                }
                val clientId = path.substring("/api/pair/clients/".LengthOrEmpty()).trim('/')
                val (revoked, revokedName) = pairingService.revokeClientById(clientId)
                if (revoked) {
                    auditLogger?.log("CLIENT_REVOKED", tokenClientName, req.remoteIp, "Revogado dispositivo: ${revokedName ?: clientId}")
                    respond(200, JsonResponses.apiResponse(true, message = "Dispositivo revogado com sucesso."))
                } else {
                    respond(404, JsonResponses.apiResponse(false, error = "Dispositivo confiado não encontrado."))
                }
                return
            }

            if (path == "/api/audit" && req.method == "GET") {
                val limit = req.queryParams["limit"]?.toIntOrNull() ?: 100
                val arr = JSONArray()
                auditLogger?.readRecent(limit)?.forEach { arr.put(it.toJson()) }
                respond(200, JSONObject().put("Entries", arr).toString())
                return
            }

            if (path == "/api/pair/fixed-password" && req.method == "POST") {
                if (!pairingService.isPinPairedToken(authToken)) {
                    respond(403, JsonResponses.apiResponse(false, error = "Apenas conexões pareadas via PIN podem definir senha fixa."))
                    return
                }
                val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                val pwd = optNonNullString(body, "FixedPassword", "fixedPassword")
                val (ok, err) = pairingService.setFixedPassword(pwd)
                if (!ok) {
                    respond(400, JsonResponses.apiResponse(false, error = err))
                    return
                }
                respond(200, JsonResponses.apiResponse(true, message = "Senha fixa salva com sucesso."))
                return
            }

            if (path == "/api/pair/renew-fixed-password" && req.method == "POST") {
                val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                val pwd = optNonNullString(body, "FixedPassword", "fixedPassword")
                val (ok, newExpiresAt, err) = pairingService.renewTokenWithFixedPassword(authToken, pwd, req.remoteIp)
                if (!ok) {
                    respond(400, JsonResponses.apiResponse(false, error = err ?: "Falha ao renovar com senha fixa."))
                    return
                }
                respond(200, JsonResponses.apiResponse(true, message = "Senha fixa revalidada! Novo vencimento em $newExpiresAt (+${AppInfo.FIXED_PASSWORD_TOKEN_VALIDITY_DAYS} dias)."))
                return
            }

            val reqSessionId = req.header("x-session-id") ?: req.queryParams["sessionId"]
            val cHost = req.header("x-client-hostname")
            val cNameHdr = req.header("x-client-name") ?: tokenClientName

            if (path == "/api/status" && req.method == "GET") {
                val isOwner = sessionManager.heartbeatIfOwner(reqSessionId, authToken, cNameHdr, cHost, req.remoteIp)
                val connInfo = sessionManager.getConnectionInfo(reqSessionId, authToken)
                val snap = player.getPlaybackSnapshot()
                val (remDays, expAt) = pairingService.getTokenValidity(authToken)
                val grace = sessionManager.priorityGraceRemainingSeconds
                val mediaDir = File(playlist.getFolderPath())
                val freeBytes = try { freeSpaceProvider(mediaDir) } catch (_: Exception) { 0L }
                val totalBytes = try { mediaDir.totalSpace } catch (_: Exception) { 0L }
                val activeAlert = alertQueue?.activeAlert ?: player.getActiveAlert()
                val scheduledCount = scheduledAlertStore?.listAll()?.size ?: 0

                val status = StatusResponse(
                    isPlaying = snap.isPlaying,
                    isKioskOpen = player.isKioskOpen(),
                    currentFile = snap.currentFile,
                    currentFileName = snap.currentFileName,
                    positionSeconds = snap.positionSeconds,
                    durationSeconds = snap.durationSeconds,
                    positionText = formatMmSs(snap.positionSeconds),
                    durationText = formatMmSs(snap.durationSeconds),
                    isMuted = config.muted || snap.isMuted,
                    mediaCount = playlist.count,
                    loopMode = if (config.playlistMode) "playlist" else "single",
                    playlistMode = config.playlistMode,
                    loopSingle = !config.playlistMode,
                    imageDisplaySeconds = config.imageDisplaySeconds,
                    startupMode = config.startupMode,
                    folderPath = playlist.getFolderPath(),
                    totemName = config.totemName,
                    activeClientName = sessionManager.activeClientName,
                    activeClientHostname = sessionManager.activeClientHostname,
                    activeClientIp = sessionManager.activeClientIp,
                    hasActiveSession = sessionManager.isSessionActive,
                    isSessionOwner = isOwner,
                    sessionRemainingSeconds = connInfo.sessionRemainingSeconds,
                    tokenRemainingDays = remDays,
                    tokenExpiresAt = expAt,
                    queuePosition = connInfo.queuePosition,
                    connectedCount = connInfo.connectedCount,
                    maxConnections = AppInfo.MAX_CONCURRENT_CONNECTIONS,
                    priorityGraceRemainingSeconds = grace,
                    isInPriorityGrace = grace > 0,
                    hasFixedPassword = config.hasFixedPassword,
                    canSetFixedPassword = pairingService.canTokenSetFixedPassword(authToken),
                    diskFreeBytes = freeBytes,
                    diskTotalBytes = totalBytes,
                    uptimeSeconds = AppInfo.uptimeSeconds,
                    displayCount = 1,
                    selectedDisplayIndex = 0,
                    displayResolution = player.getDisplayResolution(),
                    folderEmptyWarning = playlist.count == 0,
                    activeAlertTitle = activeAlert?.title,
                    activeAlertMode = activeAlert?.mode,
                    scheduledAlertCount = scheduledCount
                )
                respond(200, status.toJson().toString())
                return
            }

            if (path == "/api/config" && req.method == "GET") {
                sessionManager.heartbeatIfOwner(reqSessionId, authToken, cNameHdr, cHost, req.remoteIp)
                val durObj = JSONObject().apply { config.imageDurations.forEach { (k, v) -> put(k, v) } }
                val obj = JSONObject().apply {
                    put("TotemId", config.totemId)
                    put("TotemName", config.totemName)
                    put("StartupMode", config.startupMode)
                    put("PlaylistMode", config.playlistMode)
                    put("LoopSingle", !config.playlistMode)
                    put("ImageDisplaySeconds", config.imageDisplaySeconds)
                    put("ImageDurations", durObj)
                    put("Muted", config.muted)
                    put("FolderPath", playlist.getFolderPath())
                    put("LastVideoPath", config.lastVideoPath)
                    put("TargetDisplayIndex", 0)
                    put("AutoCheckUpdates", config.autoCheckUpdates)
                    put("AutoInstallOffHours", config.autoInstallOffHours)
                    put("AutoInstallTime", config.autoInstallTime)
                    put("WeatherEnabled", config.weatherEnabled)
                    put("WeatherShowCity", config.weatherShowCity)
                    put("WeatherMode", config.weatherMode)
                    put("WeatherCity", config.weatherCity)
                    put("WeatherRefreshMinutes", config.weatherRefreshMinutes)
                    put("TickerSpeed", config.tickerSpeed)
                    put("RssEnabled", config.rssEnabled)
                    put("RssRefreshMinutes", config.rssRefreshMinutes)
                    put("RssMaxItemsPerFeed", config.rssMaxItemsPerFeed)
                    put("RssAlertPasses", config.rssAlertPasses)
                    put("RssHeadlinesPerCycle", config.rssHeadlinesPerCycle)
                    put("RssFeeds", JSONArray().apply { config.rssFeeds.forEach { put(it.toJson()) } })
                    put("ScreenLayout", config.screenLayout)
                    put("RssShowQrCode", config.rssShowQrCode)
                    put("LayoutExtraText", config.layoutExtraText)
                    put("LayoutAlwaysShowWeather", config.layoutAlwaysShowWeather)
                }
                respond(200, obj.toString())
                return
            }

            if (path == "/api/config/updates" && req.method == "GET") {
                respond(200, JSONObject().apply {
                    put("Success", true)
                    put("AutoCheckUpdates", config.autoCheckUpdates)
                    put("AutoInstallOffHours", config.autoInstallOffHours)
                    put("AutoInstallTime", config.autoInstallTime)
                    put("WeatherEnabled", config.weatherEnabled)
                    put("WeatherShowCity", config.weatherShowCity)
                    put("WeatherMode", config.weatherMode)
                    put("WeatherCity", config.weatherCity)
                    put("WeatherRefreshMinutes", config.weatherRefreshMinutes)
                    put("TickerSpeed", config.tickerSpeed)
                    put("RssEnabled", config.rssEnabled)
                    put("RssRefreshMinutes", config.rssRefreshMinutes)
                    put("RssMaxItemsPerFeed", config.rssMaxItemsPerFeed)
                    put("RssAlertPasses", config.rssAlertPasses)
                    put("RssHeadlinesPerCycle", config.rssHeadlinesPerCycle)
                    put("RssFeeds", JSONArray().apply { config.rssFeeds.forEach { put(it.toJson()) } })
                    put("ScreenLayout", config.screenLayout)
                    put("RssShowQrCode", config.rssShowQrCode)
                    put("LayoutExtraText", config.layoutExtraText)
                    put("LayoutAlwaysShowWeather", config.layoutAlwaysShowWeather)
                }.toString())
                return
            }

            if (path == "/api/displays" && req.method == "GET") {
                val res = player.getDisplayResolution()
                val parts = res.split('x', 'X')
                val w = parts.getOrNull(0)?.trim()?.toIntOrNull() ?: 1920
                val h = parts.getOrNull(1)?.trim()?.toIntOrNull() ?: 1080
                val display = JSONObject().apply {
                    put("Index", 0)
                    put("DeviceName", "DISPLAY0")
                    put("FriendlyName", config.totemName)
                    put("IsPrimary", true)
                    put("Width", w)
                    put("Height", h)
                    put("X", 0)
                    put("Y", 0)
                }
                respond(200, JSONObject().apply {
                    put("SelectedDisplayIndex", 0)
                    put("Displays", JSONArray().put(display))
                }.toString())
                return
            }

            if (path == "/api/control/screenshot" && req.method == "GET") {
                if (!player.isInForeground()) {
                    respond(503, JsonResponses.apiResponse(false, error = "VKS Player está em segundo plano na TV."))
                    return
                }
                val jpg = player.captureScreenshot()
                if (jpg == null || jpg.isEmpty()) {
                    respond(503, JsonResponses.apiResponse(false, error = "Não foi possível capturar a tela do Player."))
                    return
                }
                if (respondBytes != null) {
                    respondBytes(200, jpg, "image/jpeg", mapOf("Cache-Control" to "no-store"))
                } else {
                    respond(200, JsonResponses.apiResponse(true, message = "Screenshot captured (${jpg.size} bytes)."))
                }
                return
            }

            if (path == "/api/control/alerts" && req.method == "GET") {
                val active = alertQueue?.activeAlert ?: player.getActiveAlert()
                val scheduled = scheduledAlertStore?.listAll() ?: emptyList()
                val queued = alertQueue?.queuedAlerts() ?: player.getQueuedAlerts()
                respond(200, JSONObject().apply {
                    put("ActiveAlert", active?.toJson() ?: JSONObject.NULL)
                    put("ScheduledAlerts", JSONArray().apply { scheduled.forEach { put(it.toJson()) } })
                    put("QueuedAlerts", JSONArray().apply { queued.forEach { put(it.toJson()) } })
                }.toString())
                return
            }

            if (path == "/api/media" && req.method == "GET") {
                sessionManager.heartbeatIfOwner(reqSessionId, authToken, cNameHdr, cHost, req.remoteIp)
                playlist.refresh()
                respond(200, JsonResponses.mediaList(playlist.getMediaItems(), playlist.getFolderPath(), config.getFolderHistorySnapshot()))
                return
            }

            if (path == "/api/media/file" && req.method == "GET") {
                sessionManager.heartbeatIfOwner(reqSessionId, authToken, cNameHdr, cHost, req.remoteIp)
                val rawName = req.queryParams["name"] ?: ""
                if (rawName.isBlank()) {
                    respond(400, JsonResponses.apiResponse(false, error = "Nome do arquivo não informado."))
                    return
                }
                val safeName = File(rawName).name
                val target = File(playlist.getFolderPath(), safeName)
                if (!target.exists() || !target.isFile) {
                    respond(404, JsonResponses.apiResponse(false, error = "Arquivo não encontrado."))
                    return
                }
                if (respondFile != null) {
                    respondFile(target, getMimeType(target.name))
                } else {
                    respond(200, JsonResponses.apiResponse(true, message = target.absolutePath))
                }
                return
            }

            if (path == "/api/folder" && req.method == "GET") {
                sessionManager.heartbeatIfOwner(reqSessionId, authToken, cNameHdr, cHost, req.remoteIp)
                respond(200, JSONObject().apply {
                    put("Success", true)
                    put("FolderPath", playlist.getFolderPath())
                    put("FolderHistory", JSONArray().apply { config.getFolderHistorySnapshot().forEach { put(it) } })
                }.toString())
                return
            }

            // A partir daqui, exige sessão exclusiva ativa (operador)
            if (!sessionManager.validateSession(reqSessionId, authToken)) {
                respond(423, JsonResponses.apiResponse(false, error = "Sessão inválida, expirada ou em modo observador."))
                return
            }

            when {
                path == "/api/totem/rename" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val newName = optNonNullString(body, "NewName", "newName").trim()
                    if (newName.isEmpty() || newName.length > 64) {
                        respond(400, JsonResponses.apiResponse(false, error = "Nome inválido (máx. 64 caracteres)."))
                        return
                    }
                    config.totemName = newName
                    config.save()
                    player.onTotemRenamed(newName)
                    auditLogger?.log("TOTEM_RENAME", tokenClientName, req.remoteIp, "Renomeado para: $newName")
                    respond(200, JsonResponses.apiResponse(true, message = "Nome atualizado."))
                }

                path == "/api/config/startup" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val mode = optNonNullString(body, "StartupMode", "startupMode", default = "Normal")
                    val normalized = if (mode.equals("Kiosk", true)) "Kiosk" else "Normal"
                    config.startupMode = normalized
                    config.save()
                    player.applyStartupMode(normalized)
                    respond(200, JsonResponses.apiResponse(true, message = "Modo de inicialização atualizado."))
                }

                path == "/api/config/loop" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val pMode = body.optBoolean("PlaylistMode", config.playlistMode)
                    config.playlistMode = pMode
                    config.loopSingle = !pMode
                    config.save()
                    player.applyLoopMode(pMode)
                    respond(200, JsonResponses.apiResponse(true, message = "Modo de repetição atualizado."))
                }

                path == "/api/config/image-duration" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    if (body.has("ImageDisplaySeconds")) {
                        config.imageDisplaySeconds = body.optInt("ImageDisplaySeconds", config.imageDisplaySeconds)
                            .coerceIn(AppInfo.MIN_IMAGE_DURATION_SECONDS, AppInfo.MAX_IMAGE_DURATION_SECONDS)
                    }
                    val mapObj = body.optJSONObject("ImageDurations")
                    if (mapObj != null) {
                        val updates = LinkedHashMap<String, Int>()
                        val keys = mapObj.keys()
                        while (keys.hasNext()) {
                            val k = keys.next()
                            updates[k] = mapObj.optInt(k, 0)
                        }
                        config.updateImageDurations(updates)
                    }
                    config.save()
                    respond(200, JsonResponses.apiResponse(true, message = "Duração de imagem atualizada."))
                }

                path == "/api/config/updates" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    config.autoCheckUpdates = body.optBoolean("AutoCheckUpdates", config.autoCheckUpdates)
                    config.autoInstallOffHours = body.optBoolean("AutoInstallOffHours", config.autoInstallOffHours)
                    val time = optNonNullString(body, "AutoInstallTime", "autoInstallTime", default = config.autoInstallTime)
                    if (time.matches(Regex("^\\d{2}:\\d{2}$"))) config.autoInstallTime = time
                    config.save()
                    respond(200, JSONObject().apply {
                        put("Success", true)
                        put("AutoCheckUpdates", config.autoCheckUpdates)
                        put("AutoInstallOffHours", config.autoInstallOffHours)
                        put("AutoInstallTime", config.autoInstallTime)
                    }.toString())
                }

                path == "/api/config/weather" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    config.weatherEnabled = body.optBoolean("WeatherEnabled", config.weatherEnabled)
                    config.weatherShowCity = body.optBoolean("WeatherShowCity", config.weatherShowCity)
                    val mode = optNonNullString(body, "WeatherMode", "weatherMode", default = config.weatherMode).lowercase()
                    config.weatherMode = if (mode == "manual") "manual" else "ip"
                    if (body.has("WeatherCity") || body.has("weatherCity")) {
                        config.weatherCity = optNonNullString(body, "WeatherCity", "weatherCity").trim()
                        config.weatherLat = 0.0
                        config.weatherLon = 0.0
                    }
                    if (body.has("WeatherRefreshMinutes") || body.has("weatherRefreshMinutes")) {
                        config.weatherRefreshMinutes = body.optInt("WeatherRefreshMinutes", config.weatherRefreshMinutes)
                            .coerceIn(15, 180)
                    }
                    if (body.has("TickerSpeed") || body.has("tickerSpeed")) {
                        val spd = optNonNullString(body, "TickerSpeed", "tickerSpeed", default = "normal").lowercase()
                        config.tickerSpeed = if (spd == "slow" || spd == "fast") spd else "normal"
                    }
                    config.save()
                    player.onWeatherConfigChanged()
                    respond(200, JSONObject().apply {
                        put("Success", true)
                        put("WeatherEnabled", config.weatherEnabled)
                        put("WeatherShowCity", config.weatherShowCity)
                        put("WeatherMode", config.weatherMode)
                        put("WeatherCity", config.weatherCity)
                        put("WeatherRefreshMinutes", config.weatherRefreshMinutes)
                        put("TickerSpeed", config.tickerSpeed)
                    }.toString())
                }

                path == "/api/config/rss" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    config.rssEnabled = body.optBoolean("RssEnabled", config.rssEnabled)
                    config.rssRefreshMinutes = body.optInt("RssRefreshMinutes", config.rssRefreshMinutes).coerceIn(15, 180)
                    config.rssMaxItemsPerFeed = body.optInt("RssMaxItemsPerFeed", config.rssMaxItemsPerFeed).coerceIn(1, 20)
                    config.rssAlertPasses = body.optInt("RssAlertPasses", config.rssAlertPasses).coerceIn(1, 10)
                    config.rssHeadlinesPerCycle = body.optInt("RssHeadlinesPerCycle", config.rssHeadlinesPerCycle).coerceIn(1, 10)
                    val arr = body.optJSONArray("RssFeeds") ?: body.optJSONArray("rssFeeds")
                    if (arr != null) {
                        config.rssFeeds = com.wjr.videokiosksync.playertv.core.RssFeedItem.listFromJsonArray(arr)
                    }
                    config.save()
                    player.onRssConfigChanged()
                    respond(200, JSONObject().apply {
                        put("Success", true)
                        put("RssEnabled", config.rssEnabled)
                        put("RssRefreshMinutes", config.rssRefreshMinutes)
                        put("RssMaxItemsPerFeed", config.rssMaxItemsPerFeed)
                        put("RssAlertPasses", config.rssAlertPasses)
                        put("RssHeadlinesPerCycle", config.rssHeadlinesPerCycle)
                    }.toString())
                }

                path == "/api/config/layout" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    config.screenLayout = com.wjr.videokiosksync.playertv.data.normalizeScreenLayout(
                        body.optString("ScreenLayout", config.screenLayout)
                    )
                    config.rssShowQrCode = body.optBoolean("RssShowQrCode", config.rssShowQrCode)
                    config.layoutExtraText = body.optString("LayoutExtraText", config.layoutExtraText).trim().take(140)
                    config.layoutAlwaysShowWeather = body.optBoolean("LayoutAlwaysShowWeather", config.layoutAlwaysShowWeather)
                    config.save()
                    player.onLayoutConfigChanged()
                    respond(200, JSONObject().apply {
                        put("Success", true)
                        put("ScreenLayout", config.screenLayout)
                        put("RssShowQrCode", config.rssShowQrCode)
                        put("LayoutExtraText", config.layoutExtraText)
                        put("LayoutAlwaysShowWeather", config.layoutAlwaysShowWeather)
                    }.toString())
                }

                path == "/api/folder/browse" && req.method == "GET" -> {
                    val rawDirPath = req.queryParams["path"]?.takeIf { it.isNotBlank() } ?: playlist.getFolderPath()
                    val dir = resolveSafeExternalMediaDir(rawDirPath)
                    if (dir == null) {
                        respond(403, JsonResponses.apiResponse(false, error = "Caminho fora dos diretórios de mídia permitidos."))
                        return
                    }
                    val subdirs = JSONArray()
                    if (dir.exists() && dir.isDirectory) {
                        dir.listFiles()?.filter { it.isDirectory }?.sortedBy { it.name.lowercase() }?.forEach {
                            val subSafe = resolveSafeExternalMediaDir(it.absolutePath)
                            if (subSafe != null) {
                                subdirs.put(JSONObject().apply {
                                    put("Name", subSafe.name)
                                    put("FullPath", subSafe.absolutePath)
                                })
                            }
                        }
                    }
                    val parentSafe = dir.parentFile?.let { resolveSafeExternalMediaDir(it.absolutePath) }
                    respond(200, JSONObject().apply {
                        put("Success", true)
                        put("CurrentPath", dir.absolutePath)
                        put("ParentPath", parentSafe?.absolutePath ?: JSONObject.NULL)
                        put("Directories", subdirs)
                        put("FolderHistory", JSONArray().apply { config.getFolderHistorySnapshot().forEach { put(it) } })
                    }.toString())
                }

                path == "/api/folder" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val newPath = optNonNullString(body, "FolderPath", "folderPath").trim()
                    if (newPath.isEmpty()) {
                        respond(400, JsonResponses.apiResponse(false, error = "Caminho inválido."))
                        return
                    }
                    val target = resolveSafeExternalMediaDir(newPath)
                    if (target == null) {
                        respond(403, JsonResponses.apiResponse(false, error = "Caminho não permitido. Selecione uma pasta no armazenamento externo."))
                        return
                    }
                    if (!target.exists() && !target.mkdirs()) {
                        respond(400, JsonResponses.apiResponse(false, error = "Não foi possível acessar a pasta."))
                        return
                    }
                    config.folderPath = target.absolutePath
                    config.addFolderToHistory(target.absolutePath)
                    config.save()
                    playlist.setFolder(target.absolutePath)
                    player.onFolderChanged(target.absolutePath)
                    respond(200, JsonResponses.apiResponse(true, message = "Pasta alterada."))
                }

                path == "/api/media/order" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val arr = body.optJSONArray("Order") ?: body.optJSONArray("order") ?: JSONArray()
                    val order = (0 until arr.length()).mapNotNull { arr.optString(it, "").takeIf { s -> s.isNotBlank() } }
                    rulesStore?.setOrder(playlist.getFolderPath(), order)
                    playlist.reloadRules()
                    player.reloadPlaylistRules()
                    respond(200, JsonResponses.apiResponse(true, message = "Ordem da playlist atualizada."))
                }

                path == "/api/media/toggle" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val fileName = optNonNullString(body, "FileName", "fileName")
                    val disabled = body.optBoolean("Disabled", body.optBoolean("disabled", false))
                    if (fileName.isBlank()) {
                        respond(400, JsonResponses.apiResponse(false, error = "Nome do arquivo obrigatório."))
                        return
                    }
                    rulesStore?.setDisabled(playlist.getFolderPath(), fileName, disabled)
                    playlist.reloadRules()
                    player.reloadPlaylistRules()
                    respond(200, JsonResponses.apiResponse(true, message = "Status da mídia atualizado."))
                }

                path == "/api/media/schedule" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val fileName = optNonNullString(body, "FileName", "fileName")
                    if (fileName.isBlank()) {
                        respond(400, JsonResponses.apiResponse(false, error = "Nome do arquivo obrigatório."))
                        return
                    }
                    val rule = if (body.isNull("Schedule") && body.isNull("schedule")) {
                        null
                    } else {
                        MediaScheduleRule.fromJson(body.optJSONObject("Schedule") ?: body.optJSONObject("schedule"))
                    }
                    rulesStore?.setSchedule(playlist.getFolderPath(), fileName, rule)
                    playlist.reloadRules()
                    player.reloadPlaylistRules()
                    respond(200, JsonResponses.apiResponse(true, message = "Agendamento salvo."))
                }

                path == "/api/media/upload" && req.method == "POST" -> {
                    handleUpload(req, respond, tokenClientName)
                }

                path.startsWith("/api/media/") && req.method == "DELETE" -> {
                    val encoded = path.substring("/api/media/".length)
                    val fileName = URLDecoder.decode(encoded, "UTF-8")
                    val safeName = File(fileName).name
                    val target = File(playlist.getFolderPath(), safeName)
                    if (!target.exists()) {
                        respond(404, JsonResponses.apiResponse(false, error = "Arquivo não encontrado."))
                        return
                    }
                    val snap = player.getPlaybackSnapshot()
                    if (snap.currentFile.equals(target.absolutePath, true)) {
                        player.stop()
                    }
                    if (!target.delete()) {
                        respond(500, JsonResponses.apiResponse(false, error = "Falha ao apagar arquivo."))
                        return
                    }
                    playlist.refresh()
                    auditLogger?.log("MEDIA_DELETE", tokenClientName, req.remoteIp, "Excluído: $safeName", target = safeName)
                    respond(200, JsonResponses.apiResponse(true, message = "Arquivo apagado."))
                }

                path == "/api/control/alert" && req.method == "POST" -> {
                    handlePostAlert(req, respond, tokenClientName)
                }

                path == "/api/control/alert" && req.method == "DELETE" -> {
                    alertQueue?.clearActive()
                    player.clearEmergencyAlert()
                    auditLogger?.log("ALERT_CLEAR", tokenClientName, req.remoteIp, "Alerta ativo encerrado")
                    respond(200, JsonResponses.apiResponse(true, message = "Alerta encerrado."))
                }

                path.startsWith("/api/control/alerts/") && req.method == "DELETE" -> {
                    val alertId = path.substring("/api/control/alerts/".length).trim('/')
                    val removed = scheduledAlertStore?.remove(alertId) ?: false
                    if (removed) {
                        auditLogger?.log("ALERT_SCHEDULE_CANCEL", tokenClientName, req.remoteIp, "Agendamento cancelado: $alertId")
                        respond(200, JsonResponses.apiResponse(true, message = "Agendamento cancelado."))
                    } else {
                        respond(404, JsonResponses.apiResponse(false, error = "Alerta agendado não encontrado."))
                    }
                }

                path == "/api/control/play" && req.method == "POST" -> {
                    player.play()
                    respond(200, JsonResponses.apiResponse(true, message = "Play executado."))
                }

                path == "/api/control/pause" && req.method == "POST" -> {
                    player.pause()
                    respond(200, JsonResponses.apiResponse(true, message = "Pause executado."))
                }

                path == "/api/control/stop" && req.method == "POST" -> {
                    player.stop()
                    respond(200, JsonResponses.apiResponse(true, message = "Stop executado."))
                }

                path == "/api/control/next" && req.method == "POST" -> {
                    player.playNext()
                    respond(200, JsonResponses.apiResponse(true, message = "Próximo executado."))
                }

                path == "/api/control/prev" && req.method == "POST" -> {
                    player.playPrevious()
                    respond(200, JsonResponses.apiResponse(true, message = "Anterior executado."))
                }

                path == "/api/control/select" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val name = optNonNullString(body, "FileName", "fileName")
                    val selected = playlist.selectByName(name)
                    if (selected == null) {
                        respond(404, JsonResponses.apiResponse(false, error = "Mídia não encontrada."))
                        return
                    }
                    config.lastVideoPath = selected.absolutePath
                    config.save()
                    player.playFile(selected.absolutePath)
                    respond(200, JsonResponses.apiResponse(true, message = "Mídia selecionada."))
                }

                path == "/api/control/mute" && req.method == "POST" -> {
                    val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
                    val muted = body.optBoolean("Muted", !config.muted)
                    config.muted = muted
                    config.save()
                    player.setMuted(muted)
                    respond(200, JsonResponses.apiResponse(true, message = "Áudio atualizado."))
                }

                path == "/api/control/close-kiosk" && req.method == "POST" -> {
                    player.closeKiosk()
                    respond(200, JsonResponses.apiResponse(true, message = "Tela cheia fechada."))
                }

                path == "/api/control/open-kiosk" && req.method == "POST" -> {
                    player.play()
                    respond(200, JsonResponses.apiResponse(true, message = "Tela cheia aberta."))
                }

                path == "/api/control/open-standby" && req.method == "POST" -> {
                    player.openStandby()
                    respond(200, JsonResponses.apiResponse(true, message = "Modo de espera aberto."))
                }

                path == "/api/control/restart" && req.method == "POST" -> {
                    auditLogger?.log("APP_RESTART", tokenClientName, req.remoteIp, "Reinício remoto solicitado")
                    respond(200, JsonResponses.apiResponse(true, message = "Reiniciando VKS Player TV..."))
                    player.restartApp()
                }

                path == "/api/system/update/check-github" && req.method == "POST" -> {
                    auditLogger?.log("OTA_CHECK_GITHUB", tokenClientName, req.remoteIp, "Verificação de atualização via GitHub solicitada remotamente")
                    player.checkGithubUpdateNow()
                    respond(200, JsonResponses.apiResponse(true, message = "Verificação de atualização no GitHub iniciada no VKS TV."))
                }

                path == "/api/system/update" && req.method == "POST" -> {
                    val manager = otaUpdateManager ?: OtaUpdateManager()
                    val sha = req.header("x-update-sha256").orEmpty()
                    val ver = req.header("x-update-version").orEmpty().ifBlank { "update" }
                    val sig = req.header("x-update-signature")
                    val updatesDir = File(config.getBaseDir(), "updates")
                    player.onOtaUpdateProgress("Recebendo atualização v$ver...")
                    val (ok, apkFile, err) = manager.stageUploadedApk(
                        input = req.bodyStream,
                        contentLength = req.contentLength,
                        expectedSha256 = sha,
                        targetVersion = ver,
                        signatureBase64 = sig,
                        updatesDir = updatesDir
                    )
                    if (!ok || apkFile == null) {
                        player.onOtaUpdateProgress(err ?: "Falha na validação da atualização.")
                        auditLogger?.log("OTA_REJECTED", tokenClientName, req.remoteIp, err ?: "Falha na validação OTA", result = "REJECTED", target = ver)
                        respond(400, JsonResponses.apiResponse(false, error = err ?: "Pacote OTA inválido."))
                        return
                    }
                    auditLogger?.log("OTA_STAGED", tokenClientName, req.remoteIp, "Atualização OTA validada: $ver", target = apkFile.name, sizeBytes = apkFile.length())
                    player.onOtaUpdateStaged(ver, apkFile)
                    respond(200, JsonResponses.apiResponse(true, message = "Atualização v$ver validada e pronta para instalação."))
                }

                else -> respond(404, JsonResponses.apiResponse(false, error = "Rota não encontrada."))
            }
        } catch (ex: Exception) {
            respond(500, JsonResponses.apiResponse(false, error = ex.message ?: "Erro interno."))
        }
    }

    private fun handlePostAlert(
        req: HttpRequestContext,
        respond: (Int, String) -> Unit,
        actor: String?
    ) {
        val body = JSONObject(req.readBodyAsString().ifBlank { "{}" })
        val alert = EmergencyAlertRequest.fromJson(body)
        if (alert.title.isBlank() && alert.message.isBlank()) {
            respond(400, JsonResponses.apiResponse(false, error = "Informe o título ou a mensagem do aviso."))
            return
        }
        if (alert.title.length > 200) {
            respond(400, JsonResponses.apiResponse(false, error = "Título muito longo (máximo 200 caracteres)."))
            return
        }
        if (alert.message.length > 2000) {
            respond(400, JsonResponses.apiResponse(false, error = "Mensagem muito longa (máximo 2000 caracteres)."))
            return
        }
        if (alert.tags.size > 20) {
            respond(400, JsonResponses.apiResponse(false, error = "Máximo de 20 tags por aviso."))
            return
        }

        val scheduledUtc = ScheduledAlertStore.tryParseUtc(alert.scheduledStartUtc)
        if (scheduledUtc != null && scheduledUtc.isAfter(Instant.now().plusSeconds(2))) {
            val store = scheduledAlertStore
            if (store == null) {
                respond(500, JsonResponses.apiResponse(false, error = "Armazenamento de agendamentos indisponível."))
                return
            }
            val (ok, err) = store.addOrUpdate(alert)
            if (!ok) {
                respond(400, JsonResponses.apiResponse(false, error = err ?: "Erro ao agendar aviso."))
                return
            }
            auditLogger?.log("ALERT_SCHEDULED", actor, req.remoteIp, "Aviso agendado: ${alert.title}", target = alert.mode)
            respond(200, JsonResponses.apiResponse(true, message = "Aviso agendado com sucesso."))
            return
        }

        val active = alertQueue?.enqueue(alert) ?: alert
        player.showEmergencyAlert(active)
        auditLogger?.log("ALERT_SENT", actor, req.remoteIp, "Aviso exibido: ${alert.title}", target = alert.mode)
        respond(200, JsonResponses.apiResponse(true, message = "Alerta exibido com sucesso."))
    }

    private fun handleUpload(req: HttpRequestContext, respond: (Int, String) -> Unit, actor: String?) {
        val rawName = req.queryParams["filename"] ?: ""
        val safeName = File(rawName).name.replace(Regex("[\\\\/:*?\"<>|]"), "_").trim()
        if (safeName.isBlank() || !AppInfo.isMediaFile(safeName)) {
            respond(400, JsonResponses.apiResponse(false, error = "Extensão de mídia não suportada."))
            return
        }
        val playImmediately = req.queryParams["playImmediately"]?.equals("true", true) == true
        val overwrite = req.queryParams["overwrite"]?.equals("false", true) != true

        var dir = File(playlist.getFolderPath())
        if (!PlayerConfig.isDirWritable(dir)) {
            val fallback = config.fallbackMediaDir()
            if (PlayerConfig.isDirWritable(fallback)) {
                dir = fallback
                config.folderPath = dir.absolutePath
                config.save()
                playlist.setFolder(dir.absolutePath)
                player.onFolderChanged(dir.absolutePath)
            }
        }
        if (!dir.exists()) dir.mkdirs()

        val total = req.contentLength
        if (total > 0L) {
            val available = try { freeSpaceProvider(dir) } catch (_: Exception) { Long.MAX_VALUE }
            val required = total + AppInfo.UPLOAD_MIN_FREE_BYTES
            if (available < required) {
                respond(507, JsonResponses.apiResponse(false, error = "Espaço insuficiente no armazenamento para receber o arquivo (margem mínima de 256 MB)."))
                return
            }
        }

        var dest = File(dir, safeName)
        if (!overwrite && dest.exists()) {
            val dot = safeName.lastIndexOf('.')
            val base = if (dot > 0) safeName.substring(0, dot) else safeName
            val ext = if (dot > 0) safeName.substring(dot) else ""
            var n = 1
            while (dest.exists()) {
                dest = File(dir, "${base}_$n$ext")
                n++
            }
        }

        val tempFile = File(dir, "${dest.name}.part")
        var received = 0L
        var lastPct = -1

        try {
            FileOutputStream(tempFile).use { fos ->
                val buf = ByteArray(65536)
                while (total <= 0 || received < total) {
                    val toRead = if (total > 0) minOf(buf.size.toLong(), total - received).toInt() else buf.size
                    if (toRead <= 0) break
                    val read = req.bodyStream.read(buf, 0, toRead)
                    if (read <= 0) break
                    fos.write(buf, 0, read)
                    received += read
                    if (total > 0) {
                        val pct = ((received * 100L) / total).toInt().coerceIn(0, 100)
                        if (pct != lastPct) {
                            lastPct = pct
                            player.onUploadProgress(dest.name, pct, false, null)
                        }
                    }
                }
            }
            if (dest.exists()) dest.delete()
            if (!tempFile.renameTo(dest)) {
                tempFile.copyTo(dest, overwrite = true)
                tempFile.delete()
            }
            playlist.refresh(dest.absolutePath)
            player.onUploadProgress(dest.name, 100, true, null)
            auditLogger?.log("MEDIA_UPLOAD", actor, req.remoteIp, "Arquivo recebido: ${dest.name}", target = dest.name, sizeBytes = received)

            if (playImmediately) {
                config.lastVideoPath = dest.absolutePath
                config.save()
                playlist.selectByName(dest.name)
                player.playFile(dest.absolutePath)
            }
            respond(200, JsonResponses.apiResponse(true, message = "Arquivo recebido: ${dest.name}"))
        } catch (ex: Exception) {
            try { tempFile.delete() } catch (_: Exception) {}
            val detail = "${ex.javaClass.simpleName}: ${ex.message ?: "Erro ao salvar arquivo."} (${dir.absolutePath})"
            player.onUploadProgress(dest.name, 0, false, detail)
            respond(500, JsonResponses.apiResponse(false, error = detail))
        }
    }

    private fun String.LengthOrEmpty(): Int = this.length

    private fun optNonNullString(obj: JSONObject, vararg keys: String, default: String = ""): String {
        for (key in keys) {
            if (!obj.has(key) || obj.isNull(key)) continue
            val value = obj.opt(key) ?: continue
            if (value === JSONObject.NULL) continue
            val text = value.toString()
            if (text.isNotEmpty()) return text
        }
        return default
    }

    private fun resolveSafeExternalMediaDir(rawPath: String): File? {
        val trimmed = rawPath.trim()
        if (trimmed.isEmpty()) return null
        if (trimmed.split('/', '\\').any { it == ".." }) return null

        val canonical = try {
            File(trimmed).canonicalFile
        } catch (_: Exception) {
            return null
        }
        val canonPath = canonical.path
        if (isForbiddenSystemPath(canonPath)) return null

        val allowedRoots = buildList {
            try {
                val ext = Environment.getExternalStorageDirectory()?.canonicalPath
                if (!ext.isNullOrBlank() && !isForbiddenSystemPath(ext)) add(ext)
            } catch (_: Exception) {
            }
            add("/storage")
            try {
                val fallback = config.fallbackMediaDir().canonicalPath
                if (!isForbiddenSystemPath(fallback)) add(fallback)
            } catch (_: Exception) {
            }
        }

        val withinAllowed = allowedRoots.any { root ->
            canonPath == root || canonPath.startsWith("$root/")
        }
        return if (withinAllowed) canonical else null
    }

    private fun isForbiddenSystemPath(canonPath: String): Boolean {
        val forbiddenPrefixes = listOf("/data", "/system", "/proc", "/dev", "/vendor", "/apex", "/sys")
        return forbiddenPrefixes.any { prefix ->
            canonPath == prefix || canonPath.startsWith("$prefix/")
        }
    }

    private fun extractBearerToken(req: HttpRequestContext): String? {
        val auth = req.header("authorization")
        if (!auth.isNullOrBlank() && auth.startsWith("Bearer ", ignoreCase = true)) {
            return auth.substring(7).trim()
        }
        return null
    }

    private fun getMimeType(fileName: String): String {
        val dot = fileName.lastIndexOf('.')
        val ext = if (dot >= 0) fileName.substring(dot).lowercase(Locale.US) else ""
        return when (ext) {
            ".mp4" -> "video/mp4"
            ".m4v" -> "video/x-m4v"
            ".mov" -> "video/quicktime"
            ".wmv" -> "video/x-ms-wmv"
            ".avi" -> "video/x-msvideo"
            ".mkv" -> "video/x-matroska"
            ".webm" -> "video/webm"
            ".jpg", ".jpeg" -> "image/jpeg"
            ".png" -> "image/png"
            ".bmp" -> "image/bmp"
            ".gif" -> "image/gif"
            ".webp" -> "image/webp"
            else -> "application/octet-stream"
        }
    }

    private fun formatMmSs(seconds: Double): String {
        val total = seconds.toInt().coerceAtLeast(0)
        return String.format(Locale.US, "%02d:%02d", total / 60, total % 60)
    }
}
