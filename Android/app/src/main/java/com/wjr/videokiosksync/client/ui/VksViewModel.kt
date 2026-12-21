package com.wjr.videokiosksync.client.ui

import android.app.Application
import android.net.Uri
import android.os.Build
import android.provider.OpenableColumns
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.data.ClientStorage
import com.wjr.videokiosksync.client.model.DiscoveredTotem
import com.wjr.videokiosksync.client.model.MediaItem
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import com.wjr.videokiosksync.client.model.SessionResponse
import com.wjr.videokiosksync.client.model.StatusResponse
import com.wjr.videokiosksync.client.network.DiscoveryClient
import com.wjr.videokiosksync.client.network.HostPortParser
import com.wjr.videokiosksync.client.network.SyncApiClient
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import java.util.Locale

class VksViewModel(application: Application) : AndroidViewModel(application) {
    private val storage = ClientStorage(application)

    internal var ioDispatcher: CoroutineDispatcher = Dispatchers.IO
    internal var mainDispatcher: CoroutineDispatcher = Dispatchers.Main.immediate
    internal var clockMs: () -> Long = { System.currentTimeMillis() }
    internal var apiFactory: (
        host: String,
        port: Int,
        token: String,
        clientName: String,
        onSessionLost: (String) -> Unit
    ) -> SyncApiClient = { host, port, token, name, onLost ->
        SyncApiClient(
            host = host,
            port = port,
            authToken = token,
            clientName = name,
            onSessionLost = onLost
        )
    }

    private var api: SyncApiClient? = null
    private var telemetryJob: Job? = null
    private var reconnectJob: Job? = null
    private var consecutiveFailures = 0
    private var userReleasedControl = false
    @Volatile
    private var isReconnecting = false
    @Volatile
    private var isClosing = false
    private var lastAutoReconnectAttemptMs = 0L
    private var lastAvailabilityRefreshMs = 0L
    private var selectedPairingTotemId: String? = null
    private var selectedPairingSavedEntry: SavedTotemEntry? = null

    val deviceHostname: String = resolveDeviceHostname()

    var darkTheme by mutableStateOf(storage.darkTheme)
    var notifyConnectionLost by mutableStateOf(storage.notifyConnectionLost)
        private set
    var notifyUploadComplete by mutableStateOf(storage.notifyUploadComplete)
        private set
    var notifySessionExpiring by mutableStateOf(storage.notifySessionExpiring)
        private set
    var notifySound by mutableStateOf(storage.notifySound)
        private set
    var operatorName by mutableStateOf(storage.clientName)
    var savedTotems by mutableStateOf(storage.getSavedTotems())
    var discoveredTotems by mutableStateOf<List<DiscoveredTotem>>(emptyList())
    var totemAvailability by mutableStateOf<Map<String, Boolean>>(emptyMap())
    var checkedTargetKeys by mutableStateOf<Set<String>>(emptySet())
    var isScanning by mutableStateOf(false)
    var scanMessage by mutableStateOf("")

    var isConnected by mutableStateOf(false)
    var isPaired by mutableStateOf(storage.isPaired)
    var isObserverMode by mutableStateOf(false)
    var connectionLabel by mutableStateOf("Desconectado")
    var totemName by mutableStateOf(AppInfo.APP_NAME)
    var currentHost by mutableStateOf("")
    var currentPort by mutableIntStateOf(AppInfo.DEFAULT_HTTP_PORT)
    var currentTotemId by mutableStateOf("")
    var offlineBanner by mutableStateOf<String?>(null)
    var observerBanner by mutableStateOf<String?>(null)
    var toastMessage by mutableStateOf<String?>(null)

    var status by mutableStateOf(StatusResponse())
    var currentFolder by mutableStateOf("Pasta: Clique em \"Conectar / Parear\" para iniciar")
    var mediaFiles by mutableStateOf<List<MediaItem>>(emptyList())
    var selectedMediaName by mutableStateOf<String?>(null)

    var isUploading by mutableStateOf(false)
    var uploadProgress by mutableIntStateOf(0)
    var uploadStatusText by mutableStateOf("")
    var selectedUploadUri by mutableStateOf<Uri?>(null)
    var selectedUploadUris by mutableStateOf<List<Uri>>(emptyList())
    var selectedUploadFileLabel by mutableStateOf("Nenhum arquivo selecionado")
    private var uploadJob: Job? = null
    private var oneMinuteReminderShownForSession = false

    var showPairingSheet by mutableStateOf(false)
    var isConnecting by mutableStateOf(false)
    var pairingError by mutableStateOf<String?>(null)
    var pairingTargetHost by mutableStateOf("")
    var pairingTargetLabel by mutableStateOf(
        "Nenhum totem selecionado. Toque em um totem acima ou informe o IP abaixo."
    )
    var pairingTargetIsPaired by mutableStateOf(false)
    var pinFocusTick by mutableIntStateOf(0)

    init {
        DiscoveryClient.init(application)
    }

    fun toggleTheme() {
        darkTheme = !darkTheme
        storage.darkTheme = darkTheme
    }

    fun updateNotifyConnectionLost(enabled: Boolean) {
        notifyConnectionLost = enabled
        storage.notifyConnectionLost = enabled
    }

    fun updateNotifyUploadComplete(enabled: Boolean) {
        notifyUploadComplete = enabled
        storage.notifyUploadComplete = enabled
    }

    fun updateNotifySessionExpiring(enabled: Boolean) {
        notifySessionExpiring = enabled
        storage.notifySessionExpiring = enabled
    }

    fun updateNotifySound(enabled: Boolean) {
        notifySound = enabled
        storage.notifySound = enabled
    }

    fun updateOperatorName(newName: String) {
        val clean = newName.trim().ifBlank { "Usuario1" }
        operatorName = clean
        storage.clientName = clean
        api?.clientName = clean
    }

    fun openPairingModal(prefillHost: String? = null, promptNewPin: Boolean = false) {
        pairingError = null
        if (!prefillHost.isNullOrBlank()) {
            pairingTargetHost = prefillHost
            val parsed = HostPortParser.parse(prefillHost)
            selectedPairingSavedEntry = parsed?.let { storage.findSavedTotem(null, it.host) }
        }
        if (promptNewPin) {
            selectedPairingSavedEntry = null
            pairingTargetIsPaired = false
            pairingTargetLabel = "Informe o novo PIN de ${AppInfo.PIN_LENGTH} dígitos exibido no Player."
            pinFocusTick++
        }
        showPairingSheet = true
        scanNetwork()
    }

    fun scanNetwork() {
        if (isScanning) return
        viewModelScope.launch {
            isScanning = true
            scanMessage = "Buscando totens na rede local via UDP..."
            val found = DiscoveryClient.discoverTotems(timeoutMs = 2200)
            discoveredTotems = found
            isScanning = false
            scanMessage = if (found.isEmpty()) {
                "Nenhum totem encontrado na rede local. Verifique se o Player está aberto ou use a opção manual abaixo."
            } else {
                "${found.size} totem(ns) encontrado(s). Toque em um totem para conectar ou parear."
            }
        }
    }

    fun selectDiscoveredTotem(totem: DiscoveredTotem) {
        val match = storage.findSavedTotem(totem.totemId, totem.ipAddress)
        selectedPairingTotemId = totem.totemId
        selectedPairingSavedEntry = match
        pairingTargetHost = "${totem.ipAddress}:${totem.httpPort}"
        pairingTargetIsPaired = match != null && match.authToken.isNotBlank()
        pairingError = null
        pairingTargetLabel = if (pairingTargetIsPaired) {
            "Selecionado: ${totem.totemName} (${totem.ipAddress}) [Pareado]"
        } else {
            "Selecionado: ${totem.totemName} (${totem.ipAddress}) — Digite o PIN de 6 dígitos exibido no Player."
        }
        if (!pairingTargetIsPaired) {
            pinFocusTick++
        }
    }

    fun onManualHostChanged(input: String) {
        pairingTargetHost = input
        val parsed = HostPortParser.parse(input)
        selectedPairingTotemId = null
        selectedPairingSavedEntry = parsed?.let { storage.findSavedTotem(null, it.host) }
        pairingTargetIsPaired = selectedPairingSavedEntry?.authToken?.isNotBlank() == true
    }

    fun connectSaved(entry: SavedTotemEntry) {
        viewModelScope.launch {
            isConnecting = true
            pairingError = null

            var targetIp = entry.lastKnownIp
            var targetPort = if (entry.httpPort > 0) entry.httpPort else AppInfo.DEFAULT_HTTP_PORT
            val client = createManagedApiClient(targetIp, targetPort, entry.authToken, entry.certFingerprint)

            var infoRes = client.getInfo()
            if (client.lastErrorWasCertMismatch) {
                pairingError = CERT_MISMATCH_PROMPT
                isConnecting = false
                return@launch
            }
            var mismatch = isTotemIdMismatch(entry.totemId, infoRes.getOrNull()?.totemId)

            if ((infoRes.isFailure || mismatch) && entry.totemId.isNotBlank()) {
                val found = DiscoveryClient.findTotemByUuid(entry.totemId, timeoutMs = 2500)
                if (found != null) {
                    targetIp = found.ipAddress
                    targetPort = if (found.httpPort > 0) found.httpPort else targetPort
                    client.host = targetIp
                    client.port = targetPort
                    infoRes = client.getInfo()
                    if (client.lastErrorWasCertMismatch) {
                        pairingError = CERT_MISMATCH_PROMPT
                        isConnecting = false
                        return@launch
                    }
                    if (infoRes.isFailure && entry.lastKnownIp == "127.0.0.1" && targetIp != "127.0.0.1") {
                        client.host = "127.0.0.1"
                        val loopbackRes = client.getInfo()
                        if (client.lastErrorWasCertMismatch) {
                            pairingError = CERT_MISMATCH_PROMPT
                            isConnecting = false
                            return@launch
                        }
                        if (loopbackRes.isSuccess) {
                            targetIp = "127.0.0.1"
                            infoRes = loopbackRes
                        } else {
                            client.host = targetIp
                        }
                    }
                    mismatch = isTotemIdMismatch(entry.totemId, infoRes.getOrNull()?.totemId)
                } else if (mismatch) {
                    pairingError = "Outro Totem respondeu no endereço salvo."
                    isConnecting = false
                    return@launch
                }
            }

            if (infoRes.isFailure) {
                pairingError = "Totem \"${entry.totemName}\" inacessível em $targetIp:$targetPort."
                isConnecting = false
                return@launch
            }

            if (mismatch) {
                pairingError = "Outro Totem respondeu no endereço salvo."
                isConnecting = false
                return@launch
            }

            val info = infoRes.getOrThrow()

            // Pre-check token via GET /api/config without disturbing any active peer session
            val cfgRes = client.getConfig()
            if (cfgRes.isFailure) {
                if (client.lastErrorWasCertMismatch) {
                    pairingError = CERT_MISMATCH_PROMPT
                    isConnecting = false
                    return@launch
                }
                val displayName = info.totemName.ifBlank { entry.totemName }
                selectedPairingTotemId = entry.totemId
                selectedPairingSavedEntry = null
                pairingTargetHost = if (targetPort != AppInfo.DEFAULT_HTTP_PORT) {
                    "$targetIp:$targetPort"
                } else {
                    targetIp
                }
                pairingTargetIsPaired = false
                if (client.lastErrorWasAuthFailure && info.hasFixedPassword) {
                    pairingTargetLabel =
                        "Selecionado: $displayName ($targetIp) — Revalide com a Senha Fixa de ${AppInfo.FIXED_PASSWORD_LENGTH} dígitos ou PIN de ${AppInfo.PIN_LENGTH} dígitos."
                    pairingError =
                        "Sessão/token expirado ou revogado neste Totem. Use a Senha Fixa ou o PIN exibido no Player para revalidar."
                } else {
                    pairingTargetLabel =
                        "Selecionado: $displayName ($targetIp) — Digite o PIN de ${AppInfo.PIN_LENGTH} dígitos exibido no Player."
                    pairingError =
                        "Pareamento expirado neste Totem. Digite o PIN de ${AppInfo.PIN_LENGTH} dígitos para parear novamente."
                }
                pinFocusTick++
                isConnecting = false
                return@launch
            }

            val sessRes = client.acquireSession()
            if (client.lastErrorWasCertMismatch) {
                pairingError = CERT_MISMATCH_PROMPT
                isConnecting = false
                return@launch
            }
            val sess = sessRes.getOrNull()
            if (sessRes.isFailure || sess == null || !sess.success) {
                pairingError = sess?.error
                    ?: sessRes.exceptionOrNull()?.message
                    ?: "Não foi possível adquirir a sessão."
                isConnecting = false
                return@launch
            }

            val resolvedName = info.totemName.ifBlank { entry.totemName.ifBlank { targetIp } }
            val resolvedId = info.totemId.ifBlank { entry.totemId }
            val resolvedFp = entry.certFingerprint.ifBlank { client.lastPeerCertFingerprint.ifBlank { info.certFingerprint } }

            releasePreviousClientIfDifferent(client)
            savedTotems = storage.upsertTotem(resolvedId, resolvedName, targetIp, targetPort, entry.authToken, resolvedFp)
            isPaired = storage.isPaired
            activateClient(client, resolvedId, resolvedName, targetIp, targetPort, sess)
            showPairingSheet = false
            isConnecting = false
        }
    }

    fun pairAndConnect(hostInput: String, pin: String, useFixedPassword: Boolean = false) {
        val parsed = HostPortParser.parse(hostInput)
        if (parsed == null) {
            pairingError = "Selecione um totem ou informe o IP."
            return
        }

        val host = parsed.host
        val port = parsed.port
        val cleanPin = pin.trim()

        if (cleanPin.isBlank()) {
            val existing = selectedPairingSavedEntry ?: storage.findSavedTotem(selectedPairingTotemId, host)
            if (existing != null && existing.authToken.isNotBlank()) {
                connectSaved(existing.copy(lastKnownIp = host, httpPort = port))
                return
            }
            pairingError = if (useFixedPassword) {
                "Informe a Senha Fixa de ${AppInfo.FIXED_PASSWORD_LENGTH} dígitos."
            } else {
                "Informe o PIN de ${AppInfo.PIN_LENGTH} dígitos exibido no Player."
            }
            pinFocusTick++
            return
        }

        if (useFixedPassword) {
            val (okPwd, pwdErr) = AppInfo.isValidFixedPassword(cleanPin)
            if (!okPwd) {
                pairingError = pwdErr ?: "Senha fixa inválida."
                pinFocusTick++
                return
            }
        } else if (cleanPin.length != AppInfo.PIN_LENGTH || !cleanPin.all { it.isDigit() }) {
            pairingError = "Informe o PIN de ${AppInfo.PIN_LENGTH} dígitos exibido no Player."
            pinFocusTick++
            return
        }

        viewModelScope.launch {
            isConnecting = true
            pairingError = null
            val client = createManagedApiClient(host, port, "")

            val infoRes = client.getInfo()
            if (infoRes.isFailure) {
                pairingError = "Não foi possível conectar a $host:$port."
                isConnecting = false
                return@launch
            }

            val pairRes = if (useFixedPassword) {
                client.pairWithFixedPassword(cleanPin, operatorName)
            } else {
                client.pair(cleanPin, operatorName)
            }
            val paired = pairRes.getOrNull()
            if (pairRes.isFailure || paired == null || !paired.success) {
                pairingError = paired?.error
                    ?: pairRes.exceptionOrNull()?.message
                    ?: "PIN inválido."
                isConnecting = false
                return@launch
            }

            val sessRes = client.acquireSession()
            val sess = sessRes.getOrNull()
            if (sessRes.isFailure || sess == null || !sess.success) {
                pairingError = sess?.error
                    ?: sessRes.exceptionOrNull()?.message
                    ?: "Erro ao iniciar sessão."
                isConnecting = false
                return@launch
            }

            val resolvedName = paired.totemName
                .ifBlank { infoRes.getOrNull()?.totemName.orEmpty() }
                .ifBlank { host }
            val resolvedId = paired.totemId
                .ifBlank { infoRes.getOrNull()?.totemId.orEmpty() }
            val resolvedFp = client.lastPeerCertFingerprint.ifBlank {
                paired.certFingerprint.ifBlank { infoRes.getOrNull()?.certFingerprint.orEmpty() }
            }

            releasePreviousClientIfDifferent(client)
            savedTotems = storage.upsertTotem(resolvedId, resolvedName, host, port, paired.token, resolvedFp)
            isPaired = storage.isPaired
            activateClient(client, resolvedId, resolvedName, host, port, sess)
            showPairingSheet = false
            isConnecting = false
        }
    }

    fun toggleFavorite(entry: SavedTotemEntry) {
        savedTotems = storage.toggleFavorite(entry.totemId, entry.lastKnownIp)
    }

    fun removeSaved(entry: SavedTotemEntry) {
        savedTotems = storage.removeTotem(entry.totemId, entry.lastKnownIp)
        isPaired = storage.isPaired
    }

    fun disconnectSessionOnly() {
        val current = api ?: return
        viewModelScope.launch {
            userReleasedControl = true
            current.releaseSession()
            isObserverMode = true
            observerBanner = "Você liberou o controle deste Totem e agora está em Modo Observador."
            connectionLabel = "Observando ($currentHost)"
        }
    }

    fun unpairCurrent() {
        viewModelScope.launch {
            telemetryJob?.cancel()
            reconnectJob?.cancel()
            val prev = api
            api = null
            if (prev != null) {
                prev.onSessionLost = null
                runCatching { prev.unpair() }
            }
            storage.clearPairing()
            savedTotems = storage.getSavedTotems()
            isPaired = storage.isPaired
            resetDisconnectedState(folderLabel = "Pasta: Totem despareado")
        }
    }

    fun unpairFromPairingModal() {
        viewModelScope.launch {
            telemetryJob?.cancel()
            reconnectJob?.cancel()
            val prev = api
            api = null
            if (prev != null) {
                prev.onSessionLost = null
                runCatching { prev.releaseSession() }
            }
            storage.clearPairing()
            savedTotems = storage.getSavedTotems()
            isPaired = storage.isPaired
            resetDisconnectedState(folderLabel = "Pasta: Nenhum totem conectado")
            selectedPairingTotemId = null
            selectedPairingSavedEntry = null
            pairingTargetIsPaired = false
            pairingTargetHost = ""
            pairingTargetLabel = "Totem atual despareado. Selecione outro totem ou informe o IP abaixo."
            pairingError = null
        }
    }

    fun assumeControl() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.acquireSession()
            val sess = res.getOrNull()
            if (res.isSuccess && sess != null && sess.success && !sess.isReadOnly) {
                userReleasedControl = false
                isObserverMode = false
                observerBanner = null
                connectionLabel = "Conectado ($currentHost)"
                refreshFilesInternal(current)
                refreshStatusOnce()
            } else {
                val activeName = sess?.activeClientName ?: "outro operador"
                toastMessage = "Totem ainda em uso por $activeName."
            }
        }
    }

    fun forceUnlock() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.forceUnlock()
            if (res.isSuccess) {
                userReleasedControl = false
                val acqRes = current.acquireSession()
                val sess = acqRes.getOrNull()
                if (acqRes.isSuccess && sess != null && sess.success && !sess.isReadOnly) {
                    isObserverMode = false
                    observerBanner = null
                    connectionLabel = "Conectado ($currentHost)"
                    refreshFilesInternal(current)
                    refreshStatusOnce()
                } else {
                    toastMessage = sess?.error
                        ?: acqRes.exceptionOrNull()?.message
                        ?: "Não foi possível assumir o controle após desbloqueio."
                }
            } else {
                toastMessage = res.exceptionOrNull()?.message ?: "Falha ao liberar sessão."
            }
        }
    }

    fun tryReconnectNow() {
        if (isReconnecting || (!storage.isPaired && currentTotemId.isBlank())) return
        reconnectJob?.cancel()
        reconnectJob = viewModelScope.launch {
            tryReconnectInternal(forceDiscoveryFirst = false)
        }
    }

    fun searchTotemOnLan() {
        if (isReconnecting || (currentTotemId.isBlank() && !storage.isPaired)) return
        reconnectJob?.cancel()
        reconnectJob = viewModelScope.launch {
            tryReconnectInternal(forceDiscoveryFirst = true)
        }
    }

    fun sendControl(action: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.sendControl(action)
            if (res.isFailure) {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            } else {
                refreshStatusOnce()
            }
        }
    }

    fun selectMedia(fileName: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.selectMedia(fileName)
            if (res.isFailure) {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            } else {
                selectedMediaName = fileName
                status = status.copy(
                    currentFileName = fileName,
                    currentFile = fileName,
                    isPlaying = true
                )
                refreshStatusOnce()
            }
        }
    }

    fun deleteMedia(fileName: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.deleteMedia(fileName)
            if (res.isFailure) {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            } else {
                if (selectedMediaName == fileName) {
                    selectedMediaName = null
                }
                refreshFilesInternal(current)
                refreshStatusOnce()
            }
        }
    }

    fun toggleMute() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.setMute(!status.isMuted)
            if (res.isFailure) {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            } else {
                refreshStatusOnce()
            }
        }
    }

    fun closeKiosk() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.closeKiosk()
            if (res.isFailure) {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            } else {
                toastMessage = "Comando para fechar tela cheia enviado."
            }
        }
    }

    fun setFixedPassword(password: String, onSuccess: () -> Unit = {}, onError: (String) -> Unit = {}) {
        val current = api ?: run {
            onError("Conecte-se a um Player antes de definir a senha fixa.")
            return
        }
        val (valid, err) = AppInfo.isValidFixedPassword(password)
        if (!valid) {
            onError(err ?: "Senha fixa inválida.")
            return
        }
        viewModelScope.launch {
            val res = current.setFixedPassword(password.trim())
            if (res.isSuccess) {
                toastMessage = "Senha fixa de 8 dígitos configurada com sucesso!"
                onSuccess()
            } else {
                onError(res.exceptionOrNull()?.message ?: "Erro ao definir senha fixa.")
            }
        }
    }

    fun totemKey(entry: SavedTotemEntry): String {
        return entry.totemId.ifBlank { "${entry.lastKnownIp}:${entry.httpPort}" }
    }

    fun toggleTargetChecked(entry: SavedTotemEntry) {
        val key = totemKey(entry)
        checkedTargetKeys = if (checkedTargetKeys.contains(key)) {
            checkedTargetKeys - key
        } else {
            checkedTargetKeys + key
        }
    }

    fun toggleAllTargets() {
        val allKeys = savedTotems.map { totemKey(it) }.toSet()
        checkedTargetKeys = if (allKeys.isNotEmpty() && checkedTargetKeys.containsAll(allKeys)) {
            emptySet()
        } else {
            allKeys
        }
    }

    fun refreshTotemsAvailability(force: Boolean = false) {
        val list = savedTotems
        if (list.isEmpty()) return
        val now = clockMs()
        if (!force && lastAvailabilityRefreshMs > 0L &&
            (now - lastAvailabilityRefreshMs) < AppInfo.AVAILABILITY_REFRESH_INTERVAL_MS
        ) {
            return
        }
        lastAvailabilityRefreshMs = now
        viewModelScope.launch(ioDispatcher) {
            val map = linkedMapOf<String, Boolean>()
            for (entry in list) {
                val key = totemKey(entry)
                val probe = createManagedApiClient(
                    entry.lastKnownIp,
                    entry.httpPort,
                    entry.authToken,
                    entry.certFingerprint
                )
                val online = probe.getInfo().isSuccess
                map[key] = online
            }
            viewModelScope.launch(mainDispatcher) {
                totemAvailability = map
            }
        }
    }

    fun setLoopMode(playlistMode: Boolean) {
        val current = api ?: return
        viewModelScope.launch {
            val loopModeStr = if (playlistMode) "playlist" else "single"
            val res = current.setLoopMode(playlistMode, loopModeStr)
            if (res.isFailure) {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            } else {
                refreshStatusOnce()
            }
        }
    }

    fun setStartupMode(mode: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.setStartupMode(mode)
            if (res.isFailure) {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            } else {
                refreshStatusOnce()
            }
        }
    }

    fun renameTotem(newName: String) {
        val current = api ?: return
        val clean = newName.trim()
        if (clean.isBlank() || clean == totemName) return
        viewModelScope.launch {
            val res = current.renameTotem(clean)
            if (res.isSuccess) {
                totemName = clean
                if (currentTotemId.isNotBlank() && current.authToken.isNotBlank()) {
                    savedTotems = storage.upsertTotem(
                        currentTotemId,
                        clean,
                        currentHost,
                        currentPort,
                        current.authToken
                    )
                    isPaired = storage.isPaired
                }
                toastMessage = "Identificação do Totem alterada com sucesso para:\n\"$clean\""
            } else {
                if (!current.isReadOnly) {
                    toastMessage = res.exceptionOrNull()?.message
                }
            }
        }
    }

    fun changeRemoteFolder(
        folderPath: String,
        onSuccess: (() -> Unit)? = null,
        onError: ((String) -> Unit)? = null
    ) {
        val clean = folderPath.trim()
        if (clean.isBlank()) {
            val msg = "O caminho da pasta não pode ser vazio."
            if (onError != null) onError(msg) else toastMessage = msg
            return
        }
        val current = api ?: run {
            val msg = "Nenhum totem conectado."
            if (onError != null) onError(msg) else toastMessage = msg
            return
        }
        viewModelScope.launch {
            val res = current.setFolder(clean)
            if (res.isSuccess) {
                delay(400L)
                refreshFilesInternal(current)
                refreshStatusOnce()
                onSuccess?.invoke()
            } else {
                val err = res.exceptionOrNull()?.message ?: "Falha ao alterar pasta"
                if (onError != null) {
                    onError(err)
                } else if (!current.isReadOnly) {
                    toastMessage = err
                }
            }
        }
    }

    fun refreshFiles() {
        val current = api ?: return
        viewModelScope.launch {
            refreshFilesInternal(current)
        }
    }

    fun selectUploadFile(uri: Uri) {
        selectUploadFiles(listOf(uri))
    }

    fun selectUploadFiles(uris: List<Uri>) {
        if (uris.isEmpty()) return
        selectedUploadUris = uris
        selectedUploadUri = uris.first()
        selectedUploadFileLabel = if (uris.size == 1) {
            val (fileName, fileSize) = resolveUriMetadata(uris.first())
            if (fileSize >= 0L) {
                val mb = String.format(Locale.US, "%.1f", fileSize / (1024.0 * 1024.0))
                "$fileName ($mb MB)"
            } else {
                fileName
            }
        } else {
            val totalBytes = uris.sumOf { resolveUriMetadata(it).second.coerceAtLeast(0L) }
            val mb = String.format(Locale.US, "%.1f", totalBytes / (1024.0 * 1024.0))
            "${uris.size} arquivos selecionados ($mb MB)"
        }
    }

    fun clearSelectedUploadFiles() {
        selectedUploadUris = emptyList()
        selectedUploadUri = null
        selectedUploadFileLabel = "Nenhum arquivo selecionado"
    }

    fun cancelUpload() {
        uploadJob?.cancel()
        uploadJob = null
        isUploading = false
        uploadStatusText = "Envio cancelado."
    }

    fun uploadSelectedFiles(playImmediately: Boolean, overwrite: Boolean) {
        val uris = if (selectedUploadUris.isNotEmpty()) selectedUploadUris else listOfNotNull(selectedUploadUri)
        if (uris.isEmpty() || isUploading) return

        val checkedTargets = savedTotems.filter { checkedTargetKeys.contains(totemKey(it)) }
        if (uris.size == 1 && checkedTargets.size <= 1) {
            val singleTarget = checkedTargets.firstOrNull()
            if (singleTarget == null || singleTarget.totemId.equals(currentTotemId, true)) {
                uploadFile(uris.first(), playImmediately, overwrite)
                return
            }
        }

        val targets: List<SavedTotemEntry> = if (checkedTargets.isNotEmpty()) {
            checkedTargets
        } else {
            val cur = api ?: return
            listOf(
                SavedTotemEntry(
                    totemId = currentTotemId,
                    totemName = totemName,
                    lastKnownIp = currentHost,
                    httpPort = currentPort,
                    authToken = cur.authToken,
                    certFingerprint = cur.pinnedCertFingerprint.ifBlank { storage.certFingerprint }
                )
            )
        }

        val resolver = getApplication<Application>().contentResolver
        uploadJob?.cancel()
        uploadJob = viewModelScope.launch {
            isUploading = true
            uploadProgress = 0
            uploadStatusText = formatUploadStatusText(uris.size, targets.size, 0, null)

            val totalBytesSent = java.util.concurrent.atomic.AtomicLong(0L)
            val progressPerTarget = IntArray(targets.size)
            var currentSpeedText: String? = null
            var lastAvgPct = 0

            val speedTicker = launch(ioDispatcher) {
                var lastBytes = 0L
                var lastTime = System.currentTimeMillis()
                var smoothedBps = 0.0
                while (isActive && isUploading) {
                    delay(400L)
                    val now = System.currentTimeMillis()
                    val dt = (now - lastTime).coerceAtLeast(1L)
                    val curBytes = totalBytesSent.get()
                    val delta = (curBytes - lastBytes).coerceAtLeast(0L)
                    lastBytes = curBytes
                    lastTime = now
                    val instantBps = (delta * 1000.0) / dt
                    smoothedBps = if (smoothedBps <= 0.0) instantBps else (smoothedBps * 0.65 + instantBps * 0.35)
                    currentSpeedText = formatTransferSpeed(smoothedBps)
                    val txt = formatUploadStatusText(uris.size, targets.size, lastAvgPct, currentSpeedText)
                    launch(mainDispatcher) {
                        if (isUploading) uploadStatusText = txt
                    }
                }
            }

            var okTargets = 0
            val errors = mutableListOf<String>()
            try {
                for (tIdx in targets.indices) {
                    val target = targets[tIdx]
                    val isCurrentActive = target.totemId.equals(currentTotemId, true) && api != null && !isObserverMode
                    val client = if (isCurrentActive) {
                        api!!
                    } else {
                        createManagedApiClient(target.lastKnownIp, target.httpPort, target.authToken, target.certFingerprint)
                    }
                    var tempSessionAcquired = false
                    var targetOk = true
                    try {
                        if (!isCurrentActive || client.sessionId.isNullOrBlank()) {
                            val sessRes = client.acquireSession()
                            val sess = sessRes.getOrNull()
                            if (sessRes.isFailure || sess == null || !sess.success || sess.isReadOnly) {
                                targetOk = false
                                errors.add("${target.totemName}: ${sess?.error ?: sessRes.exceptionOrNull()?.message ?: "Indisponível"}")
                            } else {
                                tempSessionAcquired = !isCurrentActive
                            }
                        }
                        if (targetOk) {
                            for (fIdx in uris.indices) {
                                val uri = uris[fIdx]
                                val (fName, fSize) = resolveUriMetadata(uri)
                                var fileSent = false
                                var lastErr = "Falha no envio"
                                for (attempt in 1..3) {
                                    val res = client.uploadMedia(
                                        contentResolver = resolver,
                                        uri = uri,
                                        fileName = fName,
                                        fileSize = fSize,
                                        playImmediately = playImmediately && fIdx == 0,
                                        overwrite = overwrite,
                                        onProgress = { pct ->
                                            val tPct = ((fIdx * 100) + pct) / uris.size
                                            progressPerTarget[tIdx] = tPct
                                            val avg = progressPerTarget.sum() / targets.size
                                            lastAvgPct = avg
                                            viewModelScope.launch(mainDispatcher) {
                                                if (isUploading) {
                                                    uploadProgress = avg
                                                    uploadStatusText = formatUploadStatusText(uris.size, targets.size, avg, currentSpeedText)
                                                }
                                            }
                                        },
                                        onBytesDelta = { delta -> totalBytesSent.addAndGet(delta) }
                                    )
                                    if (res.isSuccess) {
                                        fileSent = true
                                        break
                                    }
                                    lastErr = res.exceptionOrNull()?.message ?: "Erro"
                                    if (attempt < 3) delay(1200L)
                                }
                                if (!fileSent) {
                                    targetOk = false
                                    errors.add("${target.totemName} ($fName): $lastErr")
                                }
                            }
                        }
                    } finally {
                        if (tempSessionAcquired) {
                            runCatching { client.releaseSession() }
                        }
                    }
                    progressPerTarget[tIdx] = 100
                    if (targetOk) okTargets++
                }

                api?.let {
                    refreshFilesInternal(it)
                    refreshStatusOnce()
                }
                if (okTargets == targets.size) {
                    uploadProgress = 100
                    uploadStatusText = if (targets.size == 1) "Enviado com sucesso!" else "Enviado para $okTargets/${targets.size} Players!"
                    if (notifyUploadComplete) {
                        toastMessage = uploadStatusText
                        playAlertSound(isWarning = false)
                    }
                } else {
                    uploadStatusText = "Falha: ${errors.firstOrNull() ?: "Erro no envio"}"
                }
            } finally {
                speedTicker.cancel()
                isUploading = false
            }
        }
    }

    fun uploadFile(uri: Uri, playImmediately: Boolean, overwrite: Boolean) {
        val current = api ?: return
        if (isUploading) return

        val (fileName, fileSize) = resolveUriMetadata(uri)
        selectedUploadUri = uri
        selectedUploadUris = listOf(uri)
        selectedUploadFileLabel = if (fileSize >= 0L) {
            val mb = String.format(Locale.US, "%.1f", fileSize / (1024.0 * 1024.0))
            "$fileName ($mb MB)"
        } else {
            fileName
        }

        val resolver = getApplication<Application>().contentResolver
        uploadJob?.cancel()
        uploadJob = viewModelScope.launch {
            isUploading = true
            uploadProgress = 0
            uploadStatusText = "Verificando sessão..."

            if (current.sessionId.isNullOrBlank() || isObserverMode) {
                val sessRes = current.acquireSession()
                val sess = sessRes.getOrNull()
                if (sessRes.isSuccess && sess != null && sess.success && !sess.isReadOnly) {
                    userReleasedControl = false
                    isObserverMode = false
                    observerBanner = null
                    connectionLabel = "Conectado ($currentHost)"
                } else {
                    val err = sess?.error
                        ?: sessRes.exceptionOrNull()?.message
                        ?: "Sessão não adquirida"
                    uploadStatusText = "Falha: $err"
                    isUploading = false
                    return@launch
                }
            }

            val totalBytesSent = java.util.concurrent.atomic.AtomicLong(0L)
            var currentSpeedText: String? = null
            var lastPct = 0

            val speedTicker = launch(ioDispatcher) {
                var lastBytes = 0L
                var lastTime = System.currentTimeMillis()
                var smoothedBps = 0.0
                while (isActive && isUploading) {
                    delay(400L)
                    val now = System.currentTimeMillis()
                    val dt = (now - lastTime).coerceAtLeast(1L)
                    val curBytes = totalBytesSent.get()
                    val delta = (curBytes - lastBytes).coerceAtLeast(0L)
                    lastBytes = curBytes
                    lastTime = now
                    val instantBps = (delta * 1000.0) / dt
                    smoothedBps = if (smoothedBps <= 0.0) instantBps else (smoothedBps * 0.65 + instantBps * 0.35)
                    currentSpeedText = formatTransferSpeed(smoothedBps)
                    val txt = formatUploadStatusText(1, 1, lastPct, currentSpeedText)
                    launch(mainDispatcher) {
                        if (isUploading) uploadStatusText = txt
                    }
                }
            }

            uploadStatusText = formatUploadStatusText(1, 1, 0, null)
            try {
                val res = current.uploadMedia(
                    contentResolver = resolver,
                    uri = uri,
                    fileName = fileName,
                    fileSize = fileSize,
                    playImmediately = playImmediately,
                    overwrite = overwrite,
                    onProgress = { pct ->
                        lastPct = pct
                        viewModelScope.launch(mainDispatcher) {
                            if (isUploading) {
                                uploadProgress = pct
                                uploadStatusText = formatUploadStatusText(1, 1, pct, currentSpeedText)
                            }
                        }
                    },
                    onBytesDelta = { delta -> totalBytesSent.addAndGet(delta) }
                )

                if (res.isSuccess) {
                    uploadProgress = 100
                    refreshFilesInternal(current)
                    refreshStatusOnce()
                    uploadStatusText = if (playImmediately) {
                        "Enviada e reproduzindo!"
                    } else {
                        "Enviada com sucesso!"
                    }
                    if (notifyUploadComplete) {
                        playAlertSound(isWarning = false)
                    }
                } else {
                    uploadStatusText = "Falha: ${res.exceptionOrNull()?.message ?: "Erro"}"
                }
            } finally {
                speedTicker.cancel()
                isUploading = false
            }
        }
    }

    private fun formatUploadStatusText(fileCount: Int, targetCount: Int, pct: Int, speedText: String?): String {
        val base = when {
            fileCount == 1 && targetCount == 1 -> "Enviando... $pct%"
            fileCount == 1 -> "Enviando para $targetCount Players... $pct%"
            targetCount == 1 -> "Enviando $fileCount arquivos... $pct%"
            else -> "Enviando $fileCount arquivos ($targetCount Players)... $pct%"
        }
        return if (speedText.isNullOrBlank()) base else "$base • $speedText"
    }

    private fun formatTransferSpeed(bytesPerSec: Double): String {
        if (bytesPerSec >= 1024.0 * 1024.0) {
            return String.format(Locale.US, "%.1f MB/s", bytesPerSec / (1024.0 * 1024.0))
        }
        if (bytesPerSec >= 1024.0) {
            return String.format(Locale.US, "%.0f KB/s", bytesPerSec / 1024.0)
        }
        return String.format(Locale.US, "%.0f B/s", bytesPerSec.coerceAtLeast(0.0))
    }

    private fun playAlertSound(isWarning: Boolean) {
        if (!notifySound) return
        runCatching {
            val tone = if (isWarning) {
                android.media.ToneGenerator.TONE_PROP_BEEP2
            } else {
                android.media.ToneGenerator.TONE_PROP_ACK
            }
            val tg = android.media.ToneGenerator(android.media.AudioManager.STREAM_NOTIFICATION, 80)
            tg.startTone(tone, 250)
        }
    }

    private fun createManagedApiClient(
        host: String,
        port: Int,
        token: String,
        certFingerprint: String = ""
    ): SyncApiClient {
        lateinit var client: SyncApiClient
        client = apiFactory(host, port, token, operatorName) { msg ->
            handleApiSessionLost(client, msg)
        }
        if (certFingerprint.isNotBlank()) {
            client.pinnedCertFingerprint = certFingerprint.trim().uppercase()
        }
        return client
    }

    private fun handleApiSessionLost(sourceClient: SyncApiClient, message: String) {
        viewModelScope.launch(mainDispatcher) {
            if (isClosing || api !== sourceClient || isObserverMode) return@launch
            isObserverMode = true
            val suffix = "Clique em \"Assumir Controle\" para operar."
            observerBanner = if (message.isBlank()) {
                "Sessão liberada ou expirada no Totem. $suffix"
            } else {
                "$message $suffix"
            }
            connectionLabel = "Observando ($currentHost)"
        }
    }

    private suspend fun releasePreviousClientIfDifferent(nextClient: SyncApiClient) {
        val prev = api
        if (prev != null && prev !== nextClient) {
            prev.onSessionLost = null
            if (!isObserverMode && !prev.sessionId.isNullOrBlank()) {
                runCatching { prev.releaseSession() }
            }
        }
    }

    private fun activateClient(
        client: SyncApiClient,
        totemId: String,
        name: String,
        host: String,
        port: Int,
        session: SessionResponse
    ) {
        telemetryJob?.cancel()
        api = client
        currentTotemId = totemId
        totemName = name
        currentHost = host
        currentPort = port
        consecutiveFailures = 0
        userReleasedControl = false
        offlineBanner = null
        isConnected = true
        isPaired = storage.isPaired
        isObserverMode = session.isReadOnly
        if (session.isReadOnly) {
            observerBanner =
                "Modo Observador — O operador \"${session.activeClientName ?: "Remoto"}\" está no controle. Visualização em tempo real."
            connectionLabel = "Observando ($host)"
        } else {
            observerBanner = null
            connectionLabel = "Conectado ($host)"
        }
        viewModelScope.launch {
            refreshFilesInternal(client)
            refreshStatusOnce()
        }
        startTelemetry()
    }

    private fun startTelemetry() {
        telemetryJob?.cancel()
        telemetryJob = viewModelScope.launch {
            while (isActive && !isClosing) {
                delay(AppInfo.HEARTBEAT_INTERVAL_MS)
                if (!isClosing && !isReconnecting) {
                    refreshStatusOnce()
                }
            }
        }
    }

    private suspend fun refreshFilesInternal(client: SyncApiClient) {
        val res = client.getMediaList()
        if (api !== client) return
        if (res.isSuccess) {
            val folder = res.getOrThrow()
            currentFolder = if (folder.folderPath.isBlank()) {
                "Pasta: (não configurada)"
            } else {
                "Pasta: ${folder.folderPath}"
            }
            mediaFiles = folder.files
            if (selectedMediaName != null && folder.files.none { it.fileName == selectedMediaName }) {
                selectedMediaName = null
            }
        }
    }

    private suspend fun refreshStatusOnce() {
        val current = api ?: return
        val res = current.getStatus()
        if (api !== current || isClosing) return

        if (res.isFailure) {
            if (current.lastErrorWasCertMismatch) {
                isReconnecting = false
                isConnected = false
                connectionLabel = "Certificado alterado"
                offlineBanner = CERT_MISMATCH_PROMPT
                toastMessage = CERT_MISMATCH_PROMPT
                reconnectJob?.cancel()
                return
            }
            consecutiveFailures++
            if (consecutiveFailures >= AppInfo.OFFLINE_FAILURE_THRESHOLD) {
                isConnected = false
                connectionLabel = "Conexão perdida"
                if (offlineBanner == null) {
                    offlineBanner = "Conexão perdida com o Totem ($currentHost). Tentando reconectar..."
                }
                val now = clockMs()
                if (!isReconnecting && (now - lastAutoReconnectAttemptMs) >= AppInfo.RECONNECT_INTERVAL_MS) {
                    lastAutoReconnectAttemptMs = now
                    reconnectJob?.cancel()
                    reconnectJob = viewModelScope.launch {
                        tryReconnectInternal(forceDiscoveryFirst = false)
                    }
                }
            }
            return
        }

        val s = res.getOrThrow()
        if (consecutiveFailures > 0 || offlineBanner != null || !isConnected) {
            consecutiveFailures = 0
            offlineBanner = null
            isConnected = true
            connectionLabel = if (isObserverMode) "Observando ($currentHost)" else "Conectado ($currentHost)"
        }

        status = s
        if (s.sessionRemainingSeconds > 90) {
            oneMinuteReminderShownForSession = false
        } else if (!isObserverMode && s.sessionRemainingSeconds in 1..60 && !oneMinuteReminderShownForSession) {
            oneMinuteReminderShownForSession = true
            if (notifySessionExpiring) {
                toastMessage = "Lembrete: sua sessão expira em menos de 1 minuto."
                playAlertSound(isWarning = true)
            }
        }

        if (s.totemName.isNotBlank() && s.totemName != totemName) {
            totemName = s.totemName
            if (storage.isPaired && currentTotemId.isNotBlank() && current.authToken.isNotBlank()) {
                savedTotems = storage.upsertTotem(
                    currentTotemId,
                    s.totemName,
                    currentHost,
                    currentPort,
                    current.authToken
                )
            }
        }

        if (!isObserverMode && !s.isSessionOwner) {
            var reacquired = false
            if (!s.hasActiveSession && !userReleasedControl) {
                val reRes = current.acquireSession()
                val reSess = reRes.getOrNull()
                if (api === current && reRes.isSuccess && reSess != null && reSess.success && !reSess.isReadOnly) {
                    reacquired = true
                    isObserverMode = false
                    observerBanner = null
                    connectionLabel = "Conectado ($currentHost)"
                }
            }
            if (!reacquired) {
                current.clearLocalSession(readOnly = true, activeOperator = s.activeClientName)
                isObserverMode = true
                observerBanner = if (s.hasActiveSession) {
                    "Modo Observador — O operador \"${s.activeClientName ?: "Remoto"}\" assumiu o controle."
                } else {
                    "Sessão liberada ou expirada no Totem. Clique em \"Assumir Controle\" para operar."
                }
                connectionLabel = "Observando ($currentHost)"
            }
        } else if (isObserverMode) {
            observerBanner = if (!s.hasActiveSession) {
                "O Totem está livre! Clique em \"Assumir Controle\" para operar."
            } else {
                "Modo Observador — O operador \"${s.activeClientName ?: "Remoto"}\" está no controle. Visualização em tempo real."
            }
        }
    }

    private suspend fun tryReconnectInternal(forceDiscoveryFirst: Boolean) {
        isReconnecting = true
        try {
            val targetId = currentTotemId.ifBlank { storage.pairedTotemId }
            val fallbackName = totemName.takeIf { it.isNotBlank() && it != AppInfo.APP_NAME }
                ?: storage.pairedTotemName
            var host = currentHost.ifBlank { storage.lastKnownIp }
            var port = if (currentPort > 0) currentPort else storage.httpPort
            val token = api?.authToken?.takeIf { it.isNotBlank() } ?: storage.authToken
            val pinnedFp = api?.pinnedCertFingerprint?.takeIf { it.isNotBlank() }
                ?: storage.findSavedTotem(targetId, host)?.certFingerprint?.takeIf { it.isNotBlank() }
                ?: storage.certFingerprint

            if (token.isBlank()) return

            if (!forceDiscoveryFirst && host.isNotBlank()) {
                val probe = createManagedApiClient(host, port, token, pinnedFp)
                val infoRes = probe.getInfo()
                if (probe.lastErrorWasCertMismatch) {
                    handleCertMismatchStopReconnect()
                    return
                }
                val mismatch = isTotemIdMismatch(targetId, infoRes.getOrNull()?.totemId)
                if (infoRes.isSuccess && !mismatch) {
                    val sessRes = probe.acquireSession()
                    if (probe.lastErrorWasCertMismatch) {
                        handleCertMismatchStopReconnect()
                        return
                    }
                    val sess = sessRes.getOrNull()
                    if (sessRes.isSuccess && sess != null && sess.success) {
                        val info = infoRes.getOrThrow()
                        val resolvedName = info.totemName.ifBlank { fallbackName.ifBlank { host } }
                        val resolvedId = info.totemId.ifBlank { targetId }
                        val resolvedFp = pinnedFp.ifBlank { probe.lastPeerCertFingerprint.ifBlank { info.certFingerprint } }
                        savedTotems = storage.upsertTotem(resolvedId, resolvedName, host, port, token, resolvedFp)
                        activateClient(probe, resolvedId, resolvedName, host, port, sess)
                        return
                    }
                }
            }

            if (targetId.isNotBlank()) {
                offlineBanner = "Totem não encontrado em $host. Buscando na rede local via UDP..."
                val found = DiscoveryClient.findTotemByUuid(targetId, timeoutMs = 2500)
                if (found != null) {
                    val savedWasLoopback = host == "127.0.0.1"
                    host = found.ipAddress
                    port = if (found.httpPort > 0) found.httpPort else port
                    val probe = createManagedApiClient(host, port, token, pinnedFp)
                    var infoRes = probe.getInfo()
                    if (probe.lastErrorWasCertMismatch) {
                        handleCertMismatchStopReconnect()
                        return
                    }
                    if (infoRes.isFailure && savedWasLoopback && host != "127.0.0.1") {
                        probe.host = "127.0.0.1"
                        val loopbackRes = probe.getInfo()
                        if (probe.lastErrorWasCertMismatch) {
                            handleCertMismatchStopReconnect()
                            return
                        }
                        if (loopbackRes.isSuccess) {
                            host = "127.0.0.1"
                            infoRes = loopbackRes
                        } else {
                            probe.host = host
                        }
                    }
                    val sessRes = if (infoRes.isSuccess) probe.acquireSession() else Result.failure(Exception("Offline"))
                    if (probe.lastErrorWasCertMismatch) {
                        handleCertMismatchStopReconnect()
                        return
                    }
                    val sess = sessRes.getOrNull()
                    if (infoRes.isSuccess && sessRes.isSuccess && sess != null && sess.success) {
                        val resolvedName = found.totemName
                            .ifBlank { infoRes.getOrNull()?.totemName.orEmpty() }
                            .ifBlank { fallbackName.ifBlank { host } }
                        api?.onSessionLost = null
                        val resolvedFp = pinnedFp.ifBlank { probe.lastPeerCertFingerprint.ifBlank { infoRes.getOrNull()?.certFingerprint.orEmpty() } }
                        savedTotems = storage.upsertTotem(targetId, resolvedName, host, port, token, resolvedFp)
                        activateClient(probe, targetId, resolvedName, host, port, sess)
                        return
                    }
                }
            }

            isConnected = false
            connectionLabel = "Conexão perdida"
            offlineBanner = "Totem não encontrado na rede local. Verifique se o Player está aberto."
        } finally {
            isReconnecting = false
        }
    }

    private fun handleCertMismatchStopReconnect() {
        isReconnecting = false
        isConnected = false
        connectionLabel = "Certificado alterado"
        offlineBanner = CERT_MISMATCH_PROMPT
        toastMessage = CERT_MISMATCH_PROMPT
    }

    private fun resetDisconnectedState(folderLabel: String) {
        userReleasedControl = false
        isConnected = false
        isObserverMode = false
        offlineBanner = null
        observerBanner = null
        connectionLabel = "Desconectado"
        totemName = AppInfo.APP_NAME
        currentHost = ""
        currentPort = AppInfo.DEFAULT_HTTP_PORT
        currentTotemId = ""
        currentFolder = folderLabel
        mediaFiles = emptyList()
        selectedMediaName = null
        status = StatusResponse()
    }

    private fun isTotemIdMismatch(expectedId: String, actualId: String?): Boolean {
        return expectedId.isNotBlank() &&
            !actualId.isNullOrBlank() &&
            !actualId.equals(expectedId, ignoreCase = true)
    }

    private fun resolveUriMetadata(uri: Uri): Pair<String, Long> {
        val resolver = getApplication<Application>().contentResolver
        var fileName = "midia_celular.mp4"
        var fileSize = -1L
        try {
            resolver.query(uri, null, null, null, null)?.use { cursor ->
                if (cursor.moveToFirst()) {
                    val nameIdx = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                    val sizeIdx = cursor.getColumnIndex(OpenableColumns.SIZE)
                    if (nameIdx >= 0 && !cursor.isNull(nameIdx)) {
                        fileName = cursor.getString(nameIdx)?.takeIf { it.isNotBlank() } ?: fileName
                    }
                    if (sizeIdx >= 0 && !cursor.isNull(sizeIdx)) {
                        fileSize = cursor.getLong(sizeIdx)
                    }
                }
            }
        } catch (_: Exception) {
        }
        if (fileName == "midia_celular.mp4") {
            uri.lastPathSegment?.substringAfterLast('/')?.takeIf { it.isNotBlank() }?.let {
                fileName = it
            }
        }
        return fileName to fileSize
    }

    fun shutdown() {
        isClosing = true
        telemetryJob?.cancel()
        reconnectJob?.cancel()
        uploadJob?.cancel()
        val current = api
        api = null
        if (current != null && !isObserverMode && !current.sessionId.isNullOrBlank()) {
            current.onSessionLost = null
            CoroutineScope(ioDispatcher + NonCancellable).launch {
                try {
                    current.releaseSession()
                } catch (_: Exception) {
                }
            }
        }
    }

    override fun onCleared() {
        shutdown()
        super.onCleared()
    }

    private companion object {
        private const val CERT_MISMATCH_PROMPT =
            "Certificado TLS do Player foi alterado. Pareie novamente com o PIN."

        private fun resolveDeviceHostname(): String {
            val combined = listOfNotNull(
                Build.MANUFACTURER?.takeIf { it.isNotBlank() },
                Build.MODEL?.takeIf { it.isNotBlank() }
            ).joinToString(" ").trim()
            return combined.ifBlank { "Android" }
        }
    }
}
