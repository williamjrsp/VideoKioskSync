package com.wjr.videokiosksync.playertv.network

import android.os.Environment
import com.wjr.videokiosksync.playertv.AppInfo
import com.wjr.videokiosksync.playertv.core.PairingService
import com.wjr.videokiosksync.playertv.core.PlayerController
import com.wjr.videokiosksync.playertv.core.PlaylistManager
import com.wjr.videokiosksync.playertv.core.SessionManager
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.model.JsonResponses
import com.wjr.videokiosksync.playertv.model.StatusResponse
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.net.URLDecoder
import java.util.Locale

class ApiRouter(
    private val config: PlayerConfig,
    private val pairingService: PairingService,
    private val sessionManager: SessionManager,
    private val playlist: PlaylistManager,
    private val player: PlayerController
) {
    fun handle(
        req: HttpRequestContext,
        respond: (Int, String) -> Unit,
        respondFile: ((File, String) -> Unit)? = null
    ) {
        try {
            val path = req.path.trimEnd('/').ifEmpty { "/" }

            if (path == "/api/info" && req.method == "GET") {
                val obj = JSONObject().apply {
                    put("TotemId", config.totemId)
                    put("TotemName", config.totemName)
                    put("Version", AppInfo.VERSION)
                    put("HttpPort", config.effectiveHttpPort)
                    put("IsSessionActive", sessionManager.isSessionActive)
                    put("HasPairedClients", pairingService.hasPairedClients())
                    put("HasFixedPassword", config.hasFixedPassword)
                    if (config.runtimeCertFingerprint.isNotBlank()) {
                        put("CertFingerprint", config.runtimeCertFingerprint)
                    }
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

                val (ok, token, err) = if (fixedPwd.isNotBlank()) {
                    pairingService.validateFixedPasswordAndPair(fixedPwd, clientName, req.remoteIp)
                } else {
                    pairingService.validatePinAndPair(pin, clientName, req.remoteIp)
                }

                if (!ok || token == null) {
                    respond(401, JSONObject().apply {
                        put("Success", false)
                        put("Error", err ?: "Falha no pareamento.")
                    }.toString())
                    return
                }
                respond(200, JSONObject().apply {
                    put("Success", true)
                    put("Token", token)
                    put("TotemId", config.totemId)
                    put("TotemName", config.totemName)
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
                respond(200, JsonResponses.apiResponse(true, message = "Controle liberado."))
                return
            }

            if (path == "/api/pair/unpair" && req.method == "POST") {
                val sessId = req.header("x-session-id")
                if (!sessId.isNullOrBlank()) sessionManager.releaseSession(sessId, authToken)
                pairingService.revokeToken(authToken)
                respond(200, JsonResponses.apiResponse(true, message = "Pareamento removido."))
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

                val status = StatusResponse(
                    isPlaying = snap.isPlaying,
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
                    isInPriorityGrace = grace > 0
                )
                respond(200, status.toJson().toString())
                return
            }

            if (path == "/api/config" && req.method == "GET") {
                sessionManager.heartbeatIfOwner(reqSessionId, authToken, cNameHdr, cHost, req.remoteIp)
                val obj = JSONObject().apply {
                    put("TotemId", config.totemId)
                    put("TotemName", config.totemName)
                    put("StartupMode", config.startupMode)
                    put("PlaylistMode", config.playlistMode)
                    put("LoopSingle", !config.playlistMode)
                    put("Muted", config.muted)
                    put("FolderPath", playlist.getFolderPath())
                    put("LastVideoPath", config.lastVideoPath)
                }
                respond(200, obj.toString())
                return
            }

            if (path == "/api/media" && req.method == "GET") {
                sessionManager.heartbeatIfOwner(reqSessionId, authToken, cNameHdr, cHost, req.remoteIp)
                playlist.refresh()
                respond(200, JsonResponses.mediaList(playlist.getMediaItems(), playlist.getFolderPath()))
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
                    if (newName.isEmpty()) {
                        respond(400, JsonResponses.apiResponse(false, error = "Nome inválido."))
                        return
                    }
                    config.totemName = newName
                    config.save()
                    player.onTotemRenamed(newName)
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
                        put("FolderHistory", JSONArray().put(playlist.getFolderPath()))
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
                    config.save()
                    playlist.setFolder(target.absolutePath)
                    player.onFolderChanged(target.absolutePath)
                    respond(200, JsonResponses.apiResponse(true, message = "Pasta alterada."))
                }

                path == "/api/media/upload" && req.method == "POST" -> {
                    handleUpload(req, respond)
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
                    respond(200, JsonResponses.apiResponse(true, message = "Arquivo apagado."))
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

                else -> respond(404, JsonResponses.apiResponse(false, error = "Rota não encontrada."))
            }
        } catch (ex: Exception) {
            respond(500, JsonResponses.apiResponse(false, error = ex.message ?: "Erro interno."))
        }
    }

    private fun handleUpload(req: HttpRequestContext, respond: (Int, String) -> Unit) {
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
        val total = req.contentLength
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
            android.util.Log.e("VksApiRouter", "Upload failed: $detail", ex)
            player.onUploadProgress(dest.name, 0, false, detail)
            respond(500, JsonResponses.apiResponse(false, error = detail))
        }
    }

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
