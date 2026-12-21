package com.wjr.videokiosksync.client.unit

import android.app.Application
import android.content.ContentProvider
import android.content.ContentValues
import android.content.Context
import android.content.pm.ProviderInfo
import android.database.Cursor
import android.database.MatrixCursor
import android.net.Uri
import android.os.ParcelFileDescriptor
import android.provider.OpenableColumns
import androidx.test.core.app.ApplicationProvider
import com.sun.net.httpserver.HttpExchange
import com.sun.net.httpserver.HttpServer
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.MainActivity
import com.wjr.videokiosksync.client.data.ClientStorage
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import com.wjr.videokiosksync.client.ui.VksViewModel
import org.json.JSONArray
import org.json.JSONObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.shadows.ShadowContentResolver
import org.robolectric.shadows.ShadowLooper
import java.io.File
import java.io.FileNotFoundException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.nio.charset.StandardCharsets
import java.util.TreeMap
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicReference
import androidx.lifecycle.ViewModelProvider

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class VksViewModelTest {

    @Rule
    @JvmField
    val tempFolder = TemporaryFolder()

    private lateinit var app: Application
    private val servers = mutableListOf<HttpServer>()
    private val udpClosers = mutableListOf<AutoCloseable>()

    private data class ReqLog(
        val method: String,
        val path: String,
        val query: String?,
        val headers: Map<String, String>,
        val body: String,
        val bodyBytes: ByteArray
    )

    private class LocalMockTotem(val totemId: String = "totem-unit-1", var totemName: String = "TOTEM UNIT") {
        val requests = CopyOnWriteArrayList<ReqLog>()
        var pin = "4829"
        var validToken = "tok-unit-1"
        var tokenRevoked = false
        var activeSessionId: String? = null
        var activeOperatorName: String? = null
        var isPlaying = false
        var currentFileName = ""
        var isMuted = false
        var playlistMode = false
        var startupMode = "Normal"
        var folderPath = "C:\\Media"
        val files = mutableListOf("spot_01.mp4", "banner_02.png")
        val nextError = AtomicReference<Pair<String, Pair<Int, String>>?>(null)
        val failStatusCount = AtomicInteger(0)
        @Volatile var offlineMode = false

        fun start(): HttpServer {
            return HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0).apply {
                executor = Executors.newCachedThreadPool()
                createContext("/") { ex -> handle(ex) }
                start()
            }
        }

        private fun handle(ex: HttpExchange) {
            val headers = TreeMap<String, String>(String.CASE_INSENSITIVE_ORDER)
            for ((k, v) in ex.requestHeaders) {
                if (k != null && v != null) headers[k] = v.joinToString(", ")
            }
            val bytes = ex.requestBody.use { it.readBytes() }
            val path = ex.requestURI.rawPath ?: "/"
            val bodyStr = String(bytes, StandardCharsets.UTF_8)
            requests.add(ReqLog(ex.requestMethod, path, ex.requestURI.rawQuery, headers, bodyStr, bytes))

            if (offlineMode) {
                sendJson(ex, 503, """{"Success":false,"Error":"Offline"}""")
                return
            }

            val injected = nextError.get()
            if (injected != null && path.startsWith(injected.first)) {
                nextError.set(null)
                sendJson(ex, injected.second.first, """{"Success":false,"Error":"${injected.second.second}"}""")
                return
            }

            if (path == "/api/status" && failStatusCount.get() > 0) {
                failStatusCount.decrementAndGet()
                sendJson(ex, 500, """{"Success":false,"Error":"Simulated status outage"}""")
                return
            }

            val port = ex.localAddress.port
            when (path) {
                "/api/info" -> {
                    sendJson(
                        ex,
                        200,
                        JSONObject().apply {
                            put("TotemId", totemId)
                            put("TotemName", totemName)
                            put("Version", "1.0.0")
                            put("HttpPort", port)
                            put("IsSessionActive", activeSessionId != null)
                            put("ActiveClientName", activeOperatorName)
                            put("HasPairedClients", !tokenRevoked)
                        }.toString()
                    )
                }
                "/api/pair" -> {
                    val req = JSONObject(bodyStr)
                    if (req.optString("Pin") == pin) {
                        tokenRevoked = false
                        sendJson(
                            ex,
                            200,
                            """{"Success":true,"Token":"$validToken","TotemId":"$totemId","TotemName":"$totemName"}"""
                        )
                    } else {
                        sendJson(ex, 400, """{"Success":false,"Error":"PIN inválido."}""")
                    }
                }
                "/api/session/acquire" -> {
                    if (!isAuthorized(headers)) {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token inválido"}""")
                        return
                    }
                    if (activeSessionId == null) {
                        activeSessionId = "sid-${System.nanoTime()}"
                        activeOperatorName = headers["X-Client-Name"] ?: "Usuario1"
                        sendJson(
                            ex,
                            200,
                            """{"Success":true,"SessionId":"$activeSessionId","TimeoutSeconds":15,"ActiveClientName":"$activeOperatorName","IsReadOnly":false}"""
                        )
                    } else {
                        sendJson(
                            ex,
                            200,
                            """{"Success":true,"SessionId":null,"TimeoutSeconds":15,"ActiveClientName":"$activeOperatorName","IsReadOnly":true}"""
                        )
                    }
                }
                "/api/session/release" -> {
                    if (!isAuthorized(headers)) {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token inválido"}""")
                        return
                    }
                    activeSessionId = null
                    activeOperatorName = null
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/session/force-unlock" -> {
                    if (!isAuthorized(headers)) {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token inválido"}""")
                        return
                    }
                    activeSessionId = null
                    activeOperatorName = null
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/pair/unpair" -> {
                    if (!isAuthorized(headers)) {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token inválido"}""")
                        return
                    }
                    tokenRevoked = true
                    activeSessionId = null
                    activeOperatorName = null
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/config" -> {
                    if (!isAuthorized(headers)) {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token expirado"}""")
                        return
                    }
                    sendJson(
                        ex,
                        200,
                        JSONObject().apply {
                            put("TotemId", totemId)
                            put("TotemName", totemName)
                            put("StartupMode", startupMode)
                            put("PlaylistMode", playlistMode)
                            put("LoopSingle", !playlistMode)
                            put("Muted", isMuted)
                            put("FolderPath", folderPath)
                        }.toString()
                    )
                }
                "/api/status" -> {
                    if (!isAuthorized(headers)) {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token inválido"}""")
                        return
                    }
                    val reqSid = headers["X-Session-Id"]
                    val isOwner = activeSessionId != null && reqSid == activeSessionId
                    if (isOwner && !headers["X-Client-Name"].isNullOrBlank()) {
                        activeOperatorName = headers["X-Client-Name"]
                    }
                    sendJson(
                        ex,
                        200,
                        JSONObject().apply {
                            put("IsPlaying", isPlaying)
                            put("CurrentFile", currentFileName)
                            put("CurrentFileName", currentFileName)
                            put("PositionSeconds", if (isPlaying) 12.0 else 0.0)
                            put("DurationSeconds", if (isPlaying) 60.0 else 0.0)
                            put("PositionText", if (isPlaying) "00:12" else "00:00")
                            put("DurationText", if (isPlaying) "01:00" else "00:00")
                            put("IsMuted", isMuted)
                            put("MediaCount", files.size)
                            put("LoopMode", if (playlistMode) "playlist" else "single")
                            put("PlaylistMode", playlistMode)
                            put("LoopSingle", !playlistMode)
                            put("StartupMode", startupMode)
                            put("FolderPath", folderPath)
                            put("TotemName", totemName)
                            put("ActiveClientName", activeOperatorName)
                            put("HasActiveSession", activeSessionId != null)
                            put("IsSessionOwner", isOwner)
                        }.toString()
                    )
                }
                "/api/media" -> {
                    if (!isAuthorized(headers)) {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token inválido"}""")
                        return
                    }
                    val arr = JSONArray()
                    files.forEach { f ->
                        arr.put(
                            JSONObject().apply {
                                put("FileName", f)
                                put("FilePath", "$folderPath\\$f")
                                put("SizeBytes", 1024)
                                put("SizeFormatted", "1.0 KB")
                                put("IsImage", f.endsWith(".png"))
                            }
                        )
                    }
                    sendJson(ex, 200, JSONObject().apply {
                        put("FolderPath", folderPath)
                        put("Files", arr)
                    }.toString())
                }
                "/api/media/upload" -> {
                    if (!requireExclusive(ex, headers)) return
                    val te = headers["Transfer-Encoding"]
                    if (!te.isNullOrBlank() || headers["Content-Length"].isNullOrBlank()) {
                        sendJson(ex, 400, """{"Success":false,"Error":"Content-Length obrigatório"}""")
                        return
                    }
                    val name = (ex.requestURI.rawQuery ?: "")
                        .split("&")
                        .firstOrNull { it.startsWith("filename=") }
                        ?.substringAfter("=")
                        ?.let { java.net.URLDecoder.decode(it, "UTF-8") }
                        ?: "upload.mp4"
                    val playImm = (ex.requestURI.rawQuery ?: "").contains("playImmediately=true")
                    if (!files.contains(name)) files.add(name)
                    if (playImm) {
                        currentFileName = name
                        isPlaying = true
                    }
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/folder" -> {
                    if (!requireExclusive(ex, headers)) return
                    val pathReq = JSONObject(bodyStr).optString("FolderPath")
                    if (pathReq.contains("NaoExiste")) {
                        sendJson(ex, 400, """{"Success":false,"Error":"Pasta não existe no Totem."}""")
                    } else {
                        folderPath = pathReq
                        sendJson(ex, 200, """{"Success":true}""")
                    }
                }
                "/api/totem/rename" -> {
                    if (!requireExclusive(ex, headers)) return
                    val bodyJson = JSONObject(bodyStr)
                    totemName = bodyJson.optString("NewName").ifBlank { bodyJson.optString("TotemName") }
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/config/startup" -> {
                    if (!requireExclusive(ex, headers)) return
                    val bodyJson = JSONObject(bodyStr)
                    startupMode = bodyJson.optString("StartupMode").ifBlank { bodyJson.optString("Mode") }
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/config/loop" -> {
                    if (!requireExclusive(ex, headers)) return
                    playlistMode = JSONObject(bodyStr).optBoolean("PlaylistMode")
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/control/mute" -> {
                    if (!requireExclusive(ex, headers)) return
                    isMuted = JSONObject(bodyStr).optBoolean("Muted")
                    sendJson(ex, 200, """{"Success":true}""")
                }
                "/api/control/select" -> {
                    if (!requireExclusive(ex, headers)) return
                    val fn = JSONObject(bodyStr).optString("FileName")
                    if (!files.contains(fn)) {
                        sendJson(ex, 404, """{"Success":false,"Error":"Arquivo não encontrado."}""")
                    } else {
                        currentFileName = fn
                        isPlaying = true
                        sendJson(ex, 200, """{"Success":true}""")
                    }
                }
                "/api/control/play", "/api/control/pause", "/api/control/stop", "/api/control/next", "/api/control/prev" -> {
                    if (!requireExclusive(ex, headers)) return
                    isPlaying = path != "/api/control/pause" && path != "/api/control/stop"
                    if (path == "/api/control/stop") currentFileName = ""
                    sendJson(ex, 200, """{"Success":true}""")
                }
                else -> {
                    if (path.startsWith("/api/media/") && ex.requestMethod == "DELETE") {
                        if (!requireExclusive(ex, headers)) return
                        val target = java.net.URLDecoder.decode(path.removePrefix("/api/media/"), "UTF-8")
                        if (!files.remove(target)) {
                            sendJson(ex, 404, """{"Success":false,"Error":"Arquivo não encontrado."}""")
                        } else {
                            sendJson(ex, 200, """{"Success":true}""")
                        }
                    } else {
                        sendJson(ex, 404, """{"Success":false,"Error":"Not found"}""")
                    }
                }
            }
        }

        private fun isAuthorized(headers: Map<String, String>): Boolean {
            return !tokenRevoked && headers["Authorization"] == "Bearer $validToken"
        }

        private fun requireExclusive(ex: HttpExchange, headers: Map<String, String>): Boolean {
            if (!isAuthorized(headers)) {
                sendJson(ex, 401, """{"Success":false,"Error":"Token inválido"}""")
                return false
            }
            val sid = headers["X-Session-Id"]
            if (activeSessionId == null || sid != activeSessionId) {
                sendJson(ex, 423, """{"Success":false,"Error":"Sessão bloqueada por ${activeOperatorName ?: "outro operador"}."}""")
                return false
            }
            return true
        }

        private fun sendJson(ex: HttpExchange, status: Int, json: String) {
            val bytes = json.toByteArray(StandardCharsets.UTF_8)
            ex.responseHeaders.set("Content-Type", "application/json; charset=utf-8")
            ex.sendResponseHeaders(status, bytes.size.toLong())
            ex.responseBody.use { it.write(bytes) }
        }
    }

    @Before
    fun setUp() {
        app = ApplicationProvider.getApplicationContext()
        app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE).edit().clear().commit()
    }

    @After
    fun tearDown() {
        udpClosers.forEach { runCatching { it.close() } }
        udpClosers.clear()
        servers.forEach { runCatching { it.stop(0) } }
        servers.clear()
        unknownSizeFiles.clear()
        app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE).edit().clear().commit()
    }

    private fun startMock(totem: LocalMockTotem = LocalMockTotem()): Pair<LocalMockTotem, HttpServer> {
        val srv = totem.start()
        servers.add(srv)
        return totem to srv
    }

    private fun startUdpResponder(totemId: String, totemName: String, httpPort: Int) {
        val running = AtomicBoolean(true)
        val socket = DatagramSocket(null).apply {
            reuseAddress = true
            bind(InetSocketAddress(AppInfo.DEFAULT_DISCOVERY_PORT))
            soTimeout = 200
        }
        val thread = Thread {
            val buf = ByteArray(1024)
            while (running.get()) {
                try {
                    val pkt = DatagramPacket(buf, buf.size)
                    socket.receive(pkt)
                    val msg = String(pkt.data, 0, pkt.length, StandardCharsets.UTF_8)
                    if (msg.contains("DISCOVER_VIDEOKIOSK")) {
                        val reply = """{"Type":"DISCOVER_RESPONSE","TotemId":"$totemId","TotemName":"$totemName","HttpPort":$httpPort,"Version":"1.0.0"}"""
                        val out = reply.toByteArray(StandardCharsets.UTF_8)
                        socket.send(DatagramPacket(out, out.size, pkt.address, pkt.port))
                    }
                } catch (_: Exception) {
                }
            }
        }.apply {
            isDaemon = true
            start()
        }
        udpClosers.add(AutoCloseable {
            running.set(false)
            runCatching { socket.close() }
            runCatching { thread.join(300) }
        })
    }

    private fun waitUntil(timeoutMs: Long = 8000L, cond: () -> Boolean) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) {
            ShadowLooper.idleMainLooper(50L, java.util.concurrent.TimeUnit.MILLISECONDS)
            if (cond()) return
            Thread.sleep(25L)
        }
        ShadowLooper.idleMainLooper(50L, java.util.concurrent.TimeUnit.MILLISECONDS)
        assertTrue("Timed out waiting for condition", cond())
    }

    @Test
    fun defaultsAndPersonalization_persistThemeAndOperatorNameFallback() {
        val vm = VksViewModel(app)
        assertTrue(vm.darkTheme)
        assertEquals("Usuario1", vm.operatorName)
        assertEquals("Desconectado", vm.connectionLabel)
        assertEquals(AppInfo.APP_NAME, vm.totemName)

        vm.toggleTheme()
        assertFalse(vm.darkTheme)
        assertFalse(ClientStorage(app).darkTheme)

        vm.updateOperatorName("  Maria Silva  ")
        assertEquals("Maria Silva", vm.operatorName)
        assertEquals("Maria Silva", ClientStorage(app).clientName)

        vm.updateOperatorName("   ")
        assertEquals("Usuario1", vm.operatorName)
        assertEquals("Usuario1", ClientStorage(app).clientName)
    }

    private fun newHttpVm(): VksViewModel = VksViewModel(app).apply {
        apiFactory = { host, port, token, name, onLost ->
            com.wjr.videokiosksync.client.network.SyncApiClient(
                baseUrl = "http://$host:$port",
                authToken = token,
                clientName = name,
                onSessionLost = onLost
            )
        }
    }

    @Test
    fun pairAndConnect_validatesInputsParsesHostAndReusesSavedWithBlankPin() {
        val (totem, srv) = startMock(LocalMockTotem("id-pair", "TOTEM PAIR"))
        val vm = newHttpVm()

        vm.pairAndConnect("   ", "4829")
        assertNotNull(vm.pairingError)

        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "12345")
        assertTrue(vm.pairingError!!.contains("4 dígitos"))

        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "9999")
        waitUntil { !vm.isConnecting && vm.pairingError != null }
        assertFalse(vm.isConnected)
        assertFalse(ClientStorage(app).isPaired)

        vm.showPairingSheet = true
        vm.pairAndConnect("http://127.0.0.1:${srv.address.port}/api/info", "4829")
        waitUntil { vm.isConnected }
        assertFalse(vm.showPairingSheet)
        assertTrue(ClientStorage(app).isPaired)
        assertEquals("TOTEM PAIR", vm.totemName)

        // New ViewModel: blank PIN reuses saved totem without /api/pair
        totem.requests.clear()
        val vm2 = newHttpVm()
        vm2.pairAndConnect("127.0.0.1:${srv.address.port}", "")
        waitUntil { vm2.isConnected }
        assertTrue(totem.requests.none { it.path == "/api/pair" })
    }

    @Test
    fun connectSaved_recoversViaUdpOnTotemIdMismatchAndHandles401PreCheck() {
        val (_, wrongSrv) = startMock(LocalMockTotem("wrong-id", "WRONG"))
        val (realTotem, realSrv) = startMock(LocalMockTotem("real-id", "REAL TOTEM"))
        startUdpResponder("real-id", "REAL TOTEM", realSrv.address.port)

        val stale = SavedTotemEntry("real-id", "REAL TOTEM", "127.0.0.1", wrongSrv.address.port, realTotem.validToken)
        ClientStorage(app).upsertTotem(stale)

        val vm = newHttpVm()
        vm.connectSaved(stale)
        waitUntil(8000L) { vm.isConnected }
        assertEquals("real-id", vm.currentTotemId)
        assertEquals(realSrv.address.port, vm.currentPort)
        assertEquals("REAL TOTEM", vm.totemName)

        // Now revoke token -> GET /api/config returns 401 -> prompts PIN without calling acquireSession
        realTotem.tokenRevoked = true
        realTotem.activeSessionId = "peer-active"
        realTotem.activeOperatorName = "PeerOperador"
        realTotem.requests.clear()

        val vm2 = newHttpVm()
        vm2.showPairingSheet = true
        vm2.connectSaved(ClientStorage(app).getSavedTotems().first())
        waitUntil { !vm2.isConnecting && vm2.pairingError != null }

        assertFalse(vm2.isConnected)
        assertTrue(vm2.pairingError!!.contains("PIN") || vm2.pairingError!!.contains("expirado"))
        assertTrue(realTotem.requests.any { it.path == "/api/config" })
        assertTrue(realTotem.requests.none { it.path == "/api/session/acquire" })
        assertEquals("peer-active", realTotem.activeSessionId)
    }

    @Test
    fun favoritesAndUnpairFromModal_preservePairingSheetAndClearTrust() {
        val (totem, srv) = startMock(LocalMockTotem("id-unp", "TOTEM UNP"))
        val vm = newHttpVm()
        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "4829")
        waitUntil { vm.isConnected }

        val entry = vm.savedTotems.first()
        vm.toggleFavorite(entry)
        assertTrue(vm.savedTotems.first().isFavorite)

        vm.showPairingSheet = true
        vm.unpairFromPairingModal()
        waitUntil { !vm.isConnected && !vm.isPaired }
        assertTrue(vm.showPairingSheet)
        assertFalse(ClientStorage(app).isPaired)
        assertNull(totem.activeSessionId)

        // Re-pair and test unpairCurrent()
        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "4829")
        waitUntil { vm.isConnected }
        vm.unpairCurrent()
        waitUntil { !vm.isConnected && !vm.isPaired }
        assertEquals("Pasta: Totem despareado", vm.currentFolder)
        assertTrue(totem.requests.any { it.path == "/api/pair/unpair" })
    }

    @Test
    fun sessionContention_423Transition_voluntaryRelease_andAutoReacquire() {
        val (totem, srv) = startMock()
        val vm = newHttpVm()
        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "4829")
        waitUntil { vm.isConnected && !vm.isObserverMode }

        // Voluntary release keeps observer mode even across telemetry ticks
        vm.disconnectSessionOnly()
        waitUntil { vm.isObserverMode }
        assertTrue(vm.connectionLabel.startsWith("Observando"))
        totem.requests.clear()
        waitUntil(6000L) { totem.requests.count { it.path == "/api/status" } >= 2 }
        assertTrue(vm.isObserverMode)
        assertTrue(totem.requests.none { it.path == "/api/session/acquire" })

        // Assume control -> clears userReleasedControl
        vm.assumeControl()
        waitUntil { !vm.isObserverMode }
        assertNull(vm.observerBanner)

        // Peer seizes session -> next command triggers 423 -> immediate observer mode without blocking toast
        totem.activeSessionId = "peer-sid"
        totem.activeOperatorName = "OperadorB"
        vm.sendControl("next")
        waitUntil { vm.isObserverMode }
        assertNull(vm.toastMessage)
        assertTrue(vm.observerBanner!!.contains("OperadorB"))

        // Force unlock acquires control
        vm.forceUnlock()
        waitUntil { !vm.isObserverMode }
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)

        // Silent session expiry (without userReleasedControl) -> telemetry auto-reacquires
        totem.activeSessionId = null
        totem.activeOperatorName = null
        totem.requests.clear()
        waitUntil(6000L) { totem.requests.any { it.path == "/api/session/acquire" } && !vm.isObserverMode }
    }

    @Test
    fun telemetryRemoteRename_andThreeFailureOfflineWith10sThrottleAndReconnect() {
        val (totem, srv) = startMock(LocalMockTotem("id-off", "TOTEM INICIAL"))
        val fakeNow = java.util.concurrent.atomic.AtomicLong(1_000_000L)
        val vm = newHttpVm().apply {
            clockMs = { fakeNow.get() }
        }
        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "4829")
        waitUntil { vm.isConnected }

        // Remote rename via telemetry updates vm.totemName and storage
        totem.totemName = "TOTEM REMOTO 2"
        waitUntil(6000L) { vm.totemName == "TOTEM REMOTO 2" }
        assertEquals("TOTEM REMOTO 2", ClientStorage(app).findSavedTotem("id-off", null)?.totemName)

        // 2 failures stay connected
        totem.failStatusCount.set(2)
        totem.requests.clear()
        waitUntil(7000L) { totem.requests.count { it.path == "/api/status" } >= 2 }
        assertNull(vm.offlineBanner)
        assertTrue(vm.isConnected)

        // 3 consecutive failures trigger offlineBanner + throttled auto-reconnect at T0
        totem.offlineMode = true
        waitUntil(10000L) { vm.offlineBanner != null && !vm.isConnected && totem.requests.any { it.path == "/api/info" } }
        assertEquals("Conexão perdida", vm.connectionLabel)

        // Wait for T0 UDP fallback (~2500ms) to finish, then verify < 10s stays throttled (no new /api/info)
        Thread.sleep(2700L)
        totem.requests.clear()
        fakeNow.addAndGet(5_000L)
        waitUntil(6000L) { totem.requests.count { it.path == "/api/status" } >= 2 }
        assertFalse(vm.isConnected)
        assertTrue(totem.requests.none { it.path == "/api/info" })

        // Restore server and advance fake clock >= 10s -> auto-reconnect fires and recovers
        totem.offlineMode = false
        fakeNow.addAndGet(6_000L)
        waitUntil(8000L) { vm.isConnected && vm.offlineBanner == null }
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)
    }

    @Test
    fun mediaConfigRenameFolderAndUnknownSizeUpload_workEndToEnd() {
        val (totem, srv) = startMock()
        val vm = newHttpVm()
        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "4829")
        waitUntil { vm.isConnected }

        vm.selectMedia("spot_01.mp4")
        waitUntil { vm.status.currentFileName == "spot_01.mp4" && vm.status.isPlaying }

        vm.setStartupMode("Kiosk")
        waitUntil { vm.status.startupMode == "Kiosk" }

        vm.setLoopMode(true)
        waitUntil { vm.status.playlistMode && vm.status.loopMode == "playlist" }

        vm.toggleMute()
        waitUntil { vm.status.isMuted }

        vm.renameTotem("TOTEM NOVO")
        waitUntil { vm.totemName == "TOTEM NOVO" && vm.toastMessage != null }
        vm.toastMessage = null

        vm.changeRemoteFolder("   ")
        assertEquals("O caminho da pasta não pode ser vazio.", vm.toastMessage)
        vm.toastMessage = null

        vm.changeRemoteFolder("C:\\PastaNaoExiste")
        waitUntil { vm.toastMessage != null }
        vm.toastMessage = null

        // Upload with OpenableColumns.SIZE == NULL (!cursor.isNull(sizeIdx) check)
        val file = tempFolder.newFile("sem_tamanho.mp4")
        file.writeBytes(ByteArray(4096) { 0x33 })
        val uri = registerNullSizeUri(file)

        vm.uploadFile(uri, playImmediately = true, overwrite = true)
        waitUntil(8000L) { !vm.isUploading && vm.uploadStatusText == "Enviada e reproduzindo!" }
        val uploadReq = totem.requests.last { it.path == "/api/media/upload" }
        assertEquals("4096", uploadReq.headers["Content-Length"])
        assertNull(uploadReq.headers["Transfer-Encoding"])
        assertEquals(100, vm.uploadProgress)
    }

    @Test
    fun onCleared_releasesExclusiveSessionOnlyAndNeverReleasesPeerInObserverMode() {
        val (totem, srv) = startMock()
        val controller = Robolectric.buildActivity(MainActivity::class.java).setup()
        val activity = controller.get()
        val vm = ViewModelProvider(activity)[VksViewModel::class.java].apply {
            apiFactory = { host, port, token, name, onLost ->
                com.wjr.videokiosksync.client.network.SyncApiClient(
                    baseUrl = "http://$host:$port",
                    authToken = token,
                    clientName = name,
                    onSessionLost = onLost
                )
            }
        }

        vm.pairAndConnect("127.0.0.1:${srv.address.port}", "4829")
        waitUntil { vm.isConnected }
        assertNotNull(totem.activeSessionId)

        activity.viewModelStore.clear()
        waitUntil { totem.requests.any { it.path == "/api/session/release" } && totem.activeSessionId == null }

        // Observer mode must NOT release peer session
        val controller2 = Robolectric.buildActivity(MainActivity::class.java).setup()
        val activity2 = controller2.get()
        val vm2 = ViewModelProvider(activity2)[VksViewModel::class.java].apply {
            apiFactory = { host, port, token, name, onLost ->
                com.wjr.videokiosksync.client.network.SyncApiClient(
                    baseUrl = "http://$host:$port",
                    authToken = token,
                    clientName = name,
                    onSessionLost = onLost
                )
            }
        }
        totem.activeSessionId = "peer-locked"
        totem.activeOperatorName = "PeerOwner"
        vm2.pairAndConnect("127.0.0.1:${srv.address.port}", "4829")
        waitUntil { vm2.isConnected && vm2.isObserverMode }

        totem.requests.clear()
        activity2.viewModelStore.clear()
        Thread.sleep(150)
        assertEquals("peer-locked", totem.activeSessionId)
        assertTrue(totem.requests.none { it.path == "/api/session/release" })
    }

    private fun registerNullSizeUri(file: File): Uri {
        val provider = NullSizeProvider()
        val info = ProviderInfo().apply {
            authority = NULL_SIZE_AUTH
            exported = false
        }
        provider.attachInfo(app, info)
        ShadowContentResolver.registerProviderInternal(NULL_SIZE_AUTH, provider)
        unknownSizeFiles[file.name] = file
        return Uri.Builder()
            .scheme("content")
            .authority(NULL_SIZE_AUTH)
            .appendPath(file.name)
            .build()
    }

    private class NullSizeProvider : ContentProvider() {
        override fun onCreate(): Boolean = true
        override fun query(
            uri: Uri,
            projection: Array<out String>?,
            selection: String?,
            selectionArgs: Array<out String>?,
            sortOrder: String?
        ): Cursor? {
            val file = unknownSizeFiles[uri.lastPathSegment] ?: return null
            val cols = projection ?: arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE)
            val cursor = MatrixCursor(cols, 1)
            val row = Array<Any?>(cols.size) { i ->
                if (cols[i] == OpenableColumns.DISPLAY_NAME) file.name else null
            }
            cursor.addRow(row)
            return cursor
        }

        override fun getType(uri: Uri): String = "video/mp4"
        override fun openFile(uri: Uri, mode: String): ParcelFileDescriptor {
            val file = unknownSizeFiles[uri.lastPathSegment] ?: throw FileNotFoundException()
            return ParcelFileDescriptor.open(file, ParcelFileDescriptor.MODE_READ_ONLY)
        }
        override fun insert(uri: Uri, values: ContentValues?): Uri? = null
        override fun delete(uri: Uri, selection: String?, selectionArgs: Array<out String>?): Int = 0
        override fun update(uri: Uri, values: ContentValues?, selection: String?, selectionArgs: Array<out String>?): Int = 0
    }

    companion object {
        private const val NULL_SIZE_AUTH = "com.wjr.videokiosksync.client.unit.nullsize"
        private val unknownSizeFiles = ConcurrentHashMap<String, File>()
    }
}
