package com.wjr.videokiosksync.client.ui

import android.app.Application
import android.net.Uri
import android.provider.OpenableColumns
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.wjr.videokiosksync.client.data.ClientStorage
import com.wjr.videokiosksync.client.model.DiscoveredTotem
import com.wjr.videokiosksync.client.model.MediaItem
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import com.wjr.videokiosksync.client.model.StatusResponse
import com.wjr.videokiosksync.client.network.DiscoveryClient
import com.wjr.videokiosksync.client.network.SyncApiClient
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

class VksViewModel(application: Application) : AndroidViewModel(application) {
    private val storage = ClientStorage(application)
    private var api: SyncApiClient? = null
    private var telemetryJob: Job? = null
    private var consecutiveFailures = 0

    var darkTheme by mutableStateOf(storage.darkTheme)
    var operatorName by mutableStateOf(storage.clientName)
    var savedTotems by mutableStateOf(storage.getSavedTotems())
    var discoveredTotems by mutableStateOf<List<DiscoveredTotem>>(emptyList())
    var isScanning by mutableStateOf(false)
    var scanMessage by mutableStateOf("")

    var isConnected by mutableStateOf(false)
    var isObserverMode by mutableStateOf(false)
    var connectionLabel by mutableStateOf("Desconectado")
    var totemName by mutableStateOf("VideoKioskSync Client")
    var currentHost by mutableStateOf("")
    var currentPort by mutableIntStateOf(8899)
    var currentTotemId by mutableStateOf("")
    var offlineBanner by mutableStateOf<String?>(null)
    var observerBanner by mutableStateOf<String?>(null)
    var toastMessage by mutableStateOf<String?>(null)

    var status by mutableStateOf(StatusResponse())
    var currentFolder by mutableStateOf("Pasta: Nenhum totem conectado")
    var mediaFiles by mutableStateOf<List<MediaItem>>(emptyList())

    var isUploading by mutableStateOf(false)
    var uploadProgress by mutableIntStateOf(0)
    var uploadStatusText by mutableStateOf("")

    var showPairingSheet by mutableStateOf(false)
    var isConnecting by mutableStateOf(false)
    var pairingError by mutableStateOf<String?>(null)

    fun toggleTheme() {
        darkTheme = !darkTheme
        storage.darkTheme = darkTheme
    }

    fun updateOperatorName(newName: String) {
        val clean = newName.trim().ifBlank { "Usuario1" }
        operatorName = clean
        storage.clientName = clean
        api?.clientName = clean
    }

    fun scanNetwork() {
        if (isScanning) return
        viewModelScope.launch {
            isScanning = true
            scanMessage = "Buscando totens na rede Wi-Fi via UDP..."
            val found = DiscoveryClient.discoverTotems(getApplication())
            discoveredTotems = found
            scanMessage = if (found.isEmpty()) {
                "Nenhum totem respondeu ao broadcast UDP. Use o IP manual se necessário."
            } else {
                "${found.size} totem(ns) encontrado(s). Toque para selecionar."
            }
            isScanning = false
        }
    }

    fun connectSaved(entry: SavedTotemEntry) {
        viewModelScope.launch {
            isConnecting = true
            pairingError = null
            val client = SyncApiClient(entry.lastKnownIp, entry.httpPort, entry.authToken, operatorName)
            var targetIp = entry.lastKnownIp
            var targetPort = entry.httpPort

            var infoRes = client.getInfo()
            if (infoRes.isFailure && entry.totemId.isNotBlank()) {
                val found = DiscoveryClient.discoverTotems(getApplication(), 2000)
                    .firstOrNull { it.totemId.equals(entry.totemId, ignoreCase = true) }
                if (found != null) {
                    targetIp = found.ipAddress
                    targetPort = found.httpPort
                    client.host = targetIp
                    client.port = targetPort
                    infoRes = client.getInfo()
                }
            }

            if (infoRes.isFailure) {
                pairingError = "Totem \"${entry.totemName}\" inacessível em $targetIp:$targetPort."
                isConnecting = false
                return@launch
            }

            val info = infoRes.getOrThrow()
            val sessRes = client.acquireSession()
            if (sessRes.isFailure) {
                pairingError = sessRes.exceptionOrNull()?.message ?: "Pareamento expirado. Informe o PIN."
                isConnecting = false
                return@launch
            }

            val resolvedName = info.totemName.ifBlank { entry.totemName }
            val resolvedId = info.totemId.ifBlank { entry.totemId }
            savedTotems = storage.upsertTotem(resolvedId, resolvedName, targetIp, targetPort, entry.authToken)
            activateClient(client, resolvedId, resolvedName, targetIp, targetPort, sessRes.getOrThrow().isReadOnly, sessRes.getOrThrow().activeClientName)
            showPairingSheet = false
            isConnecting = false
        }
    }

    fun pairAndConnect(hostInput: String, pin: String) {
        val (host, port) = parseHostAndPort(hostInput)
        if (host.isBlank()) {
            pairingError = "Selecione um totem ou informe o IP."
            return
        }

        // Se já está salvo e PIN ficou vazio, tenta conectar direto
        val existing = savedTotems.firstOrNull { it.lastKnownIp.equals(host, ignoreCase = true) }
        if (existing != null && pin.isBlank()) {
            connectSaved(existing)
            return
        }

        if (pin.length != 6) {
            pairingError = "Informe o PIN de 6 dígitos exibido no Player."
            return
        }

        viewModelScope.launch {
            isConnecting = true
            pairingError = null
            val client = SyncApiClient(host, port, "", operatorName)
            val infoRes = client.getInfo()
            if (infoRes.isFailure) {
                pairingError = "Não foi possível conectar a $host:$port."
                isConnecting = false
                return@launch
            }
            val pairRes = client.pair(pin)
            if (pairRes.isFailure || !pairRes.getOrThrow().success) {
                pairingError = pairRes.getOrNull()?.error ?: pairRes.exceptionOrNull()?.message ?: "PIN inválido."
                isConnecting = false
                return@launch
            }
            val paired = pairRes.getOrThrow()
            val sessRes = client.acquireSession()
            if (sessRes.isFailure) {
                pairingError = sessRes.exceptionOrNull()?.message ?: "Erro ao iniciar sessão."
                isConnecting = false
                return@launch
            }
            val resolvedName = paired.totemName.ifBlank { host }
            savedTotems = storage.upsertTotem(paired.totemId, resolvedName, host, port, paired.token)
            activateClient(client, paired.totemId, resolvedName, host, port, sessRes.getOrThrow().isReadOnly, sessRes.getOrThrow().activeClientName)
            showPairingSheet = false
            isConnecting = false
        }
    }

    fun toggleFavorite(entry: SavedTotemEntry) {
        savedTotems = storage.toggleFavorite(entry.totemId, entry.lastKnownIp)
    }

    fun removeSaved(entry: SavedTotemEntry) {
        savedTotems = storage.removeTotem(entry.totemId, entry.lastKnownIp)
    }

    fun disconnectSessionOnly() {
        val current = api ?: return
        viewModelScope.launch {
            current.releaseSession()
            isObserverMode = true
            observerBanner = "Você desconectou a sessão. Outro Client pode assumir (pareamento mantido)."
            connectionLabel = "Observando ($currentHost)"
        }
    }

    fun unpairCurrent() {
        val current = api ?: return
        viewModelScope.launch {
            telemetryJob?.cancel()
            current.unpair()
            if (currentTotemId.isNotBlank() || currentHost.isNotBlank()) {
                savedTotems = storage.removeTotem(currentTotemId, currentHost)
            }
            api = null
            isConnected = false
            isObserverMode = false
            offlineBanner = null
            observerBanner = null
            connectionLabel = "Desconectado"
            totemName = "VideoKioskSync Client"
            currentFolder = "Pasta: Totem despareado"
            mediaFiles = emptyList()
            status = StatusResponse()
        }
    }

    fun assumeControl() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.acquireSession()
            val sess = res.getOrNull()
            if (sess != null && !sess.isReadOnly) {
                isObserverMode = false
                observerBanner = null
                connectionLabel = "Conectado ($currentHost)"
            } else {
                toastMessage = "Totem ainda em uso por ${sess?.activeClientName ?: "outro operador"}."
            }
        }
    }

    fun forceUnlock() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.forceUnlock()
            if (res.isSuccess) {
                assumeControl()
            } else {
                toastMessage = res.exceptionOrNull()?.message ?: "Falha ao liberar sessão."
            }
        }
    }

    fun sendControl(action: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.sendControl(action)
            if (res.isFailure) {
                toastMessage = res.exceptionOrNull()?.message
            } else {
                refreshStatusOnce()
            }
        }
    }

    fun selectMedia(fileName: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.selectMedia(fileName)
            if (res.isFailure) toastMessage = res.exceptionOrNull()?.message
            else refreshStatusOnce()
        }
    }

    fun deleteMedia(fileName: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.deleteMedia(fileName)
            if (res.isFailure) toastMessage = res.exceptionOrNull()?.message
            else refreshFiles()
        }
    }

    fun toggleMute() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.setMute(!status.isMuted)
            if (res.isFailure) toastMessage = res.exceptionOrNull()?.message
            else refreshStatusOnce()
        }
    }

    fun setLoopMode(playlistMode: Boolean) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.setLoopMode(playlistMode)
            if (res.isFailure) toastMessage = res.exceptionOrNull()?.message
            else refreshStatusOnce()
        }
    }

    fun setStartupMode(mode: String) {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.setStartupMode(mode)
            if (res.isFailure) toastMessage = res.exceptionOrNull()?.message
            else refreshStatusOnce()
        }
    }

    fun renameTotem(newName: String) {
        val current = api ?: return
        val clean = newName.trim()
        if (clean.isBlank()) return
        viewModelScope.launch {
            val res = current.renameTotem(clean)
            if (res.isSuccess) {
                totemName = clean
                savedTotems = storage.upsertTotem(currentTotemId, clean, currentHost, currentPort, current.authToken)
            } else {
                toastMessage = res.exceptionOrNull()?.message
            }
        }
    }

    fun changeRemoteFolder(folderPath: String) {
        val current = api ?: return
        val clean = folderPath.trim()
        if (clean.isBlank()) return
        viewModelScope.launch {
            val res = current.setFolder(clean)
            if (res.isSuccess) {
                refreshFiles()
            } else {
                toastMessage = res.exceptionOrNull()?.message
            }
        }
    }

    fun refreshFiles() {
        val current = api ?: return
        viewModelScope.launch {
            val res = current.getMediaList()
            if (res.isSuccess) {
                val folder = res.getOrThrow()
                currentFolder = "Pasta: ${folder.folderPath}"
                mediaFiles = folder.files
            }
        }
    }

    fun uploadFile(uri: Uri, playImmediately: Boolean, overwrite: Boolean) {
        val current = api ?: return
        if (isUploading) return

        val resolver = getApplication<Application>().contentResolver
        var fileName = "midia_celular.mp4"
        var fileSize = -1L
        resolver.query(uri, null, null, null, null)?.use { cursor ->
            if (cursor.moveToFirst()) {
                val nameIdx = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                val sizeIdx = cursor.getColumnIndex(OpenableColumns.SIZE)
                if (nameIdx >= 0) fileName = cursor.getString(nameIdx) ?: fileName
                if (sizeIdx >= 0) fileSize = cursor.getLong(sizeIdx)
            }
        }

        viewModelScope.launch {
            isUploading = true
            uploadProgress = 0
            uploadStatusText = "Verificando sessão..."
            if (current.sessionId.isNullOrBlank() || isObserverMode) {
                val sessRes = current.acquireSession()
                if (sessRes.isSuccess && sessRes.getOrThrow().success) {
                    isObserverMode = false
                    observerBanner = null
                    connectionLabel = "Conectado ($currentHost)"
                } else {
                    val err = sessRes.getOrNull()?.error ?: sessRes.exceptionOrNull()?.message ?: "Sessão não adquirida"
                    uploadStatusText = "Falha: $err"
                    isUploading = false
                    return@launch
                }
            }
            uploadStatusText = "Enviando... 0%"
            val res = current.uploadMedia(resolver, uri, fileName, fileSize, playImmediately, overwrite) { pct ->
                uploadProgress = pct
                uploadStatusText = "Enviando... $pct%"
            }
            if (res.isSuccess) {
                uploadStatusText = if (playImmediately) "Enviada e reproduzindo!" else "Enviada com sucesso!"
                refreshFiles()
            } else {
                uploadStatusText = "Falha: ${res.exceptionOrNull()?.message ?: "Erro"}"
            }
            isUploading = false
        }
    }

    private fun activateClient(
        client: SyncApiClient,
        totemId: String,
        name: String,
        host: String,
        port: Int,
        readOnly: Boolean,
        activeOperator: String?
    ) {
        telemetryJob?.cancel()
        api = client
        currentTotemId = totemId
        totemName = name
        currentHost = host
        currentPort = port
        consecutiveFailures = 0
        offlineBanner = null
        isConnected = true
        isObserverMode = readOnly
        if (readOnly) {
            observerBanner = "Modo Observador — \"${activeOperator ?: "Remoto"}\" está controlando."
            connectionLabel = "Observando ($host)"
        } else {
            observerBanner = null
            connectionLabel = "Conectado ($host)"
        }
        refreshFiles()
        startTelemetry()
    }

    private fun startTelemetry() {
        telemetryJob?.cancel()
        telemetryJob = viewModelScope.launch {
            while (isActive) {
                refreshStatusOnce()
                delay(2000)
            }
        }
    }

    private suspend fun refreshStatusOnce() {
        val current = api ?: return
        val res = current.getStatus()
        if (res.isFailure) {
            consecutiveFailures++
            if (consecutiveFailures >= 3) {
                isConnected = false
                connectionLabel = "Conexão perdida"
                offlineBanner = "Conexão perdida com $currentHost. Tentando reconectar..."
            }
            return
        }

        val s = res.getOrThrow()
        if (consecutiveFailures > 0 || offlineBanner != null) {
            consecutiveFailures = 0
            offlineBanner = null
            isConnected = true
            connectionLabel = if (isObserverMode) "Observando ($currentHost)" else "Conectado ($currentHost)"
        }
        status = s
        if (s.totemName.isNotBlank() && s.totemName != totemName) {
            totemName = s.totemName
        }
        if (!isObserverMode && !s.isSessionOwner) {
            isObserverMode = true
            observerBanner = if (s.hasActiveSession) {
                "Modo Observador — \"${s.activeClientName ?: "Remoto"}\" assumiu o controle."
            } else {
                "Sessão livre no Totem. Toque em Assumir Controle."
            }
            connectionLabel = "Observando ($currentHost)"
        }
    }

    private fun parseHostAndPort(raw: String): Pair<String, Int> {
        val cleaned = raw.trim().removePrefix("http://").removePrefix("https://").substringBefore("/")
        val colonIdx = cleaned.lastIndexOf(':')
        if (colonIdx > 0) {
            val h = cleaned.substring(0, colonIdx).trim()
            val p = cleaned.substring(colonIdx + 1).trim().toIntOrNull()
            if (p != null && p in 1024..65535) return h to p
        }
        return cleaned to 8899
    }

    override fun onCleared() {
        telemetryJob?.cancel()
        super.onCleared()
    }
}
