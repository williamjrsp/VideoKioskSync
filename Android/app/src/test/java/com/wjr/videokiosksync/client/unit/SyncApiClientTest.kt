package com.wjr.videokiosksync.client.unit

import android.app.Application
import android.content.ContentProvider
import android.content.ContentValues
import android.content.pm.ProviderInfo
import android.content.res.AssetFileDescriptor
import android.database.Cursor
import android.net.Uri
import android.os.ParcelFileDescriptor
import androidx.test.core.app.ApplicationProvider
import com.sun.net.httpserver.HttpExchange
import com.sun.net.httpserver.HttpServer
import com.wjr.videokiosksync.client.network.SyncApiClient
import kotlinx.coroutines.runBlocking
import org.json.JSONArray
import org.json.JSONObject
import org.junit.After
import org.junit.Assert.assertArrayEquals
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
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.shadows.ShadowContentResolver
import java.io.ByteArrayInputStream
import java.io.File
import java.io.FileNotFoundException
import java.io.InputStream
import java.net.InetSocketAddress
import java.nio.charset.StandardCharsets
import java.util.TreeMap
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.Executors

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class SyncApiClientTest {

    @Rule
    @JvmField
    val tempFolder = TemporaryFolder()

    data class CapturedRequest(
        val method: String,
        val path: String,
        val query: String?,
        val headers: Map<String, String>,
        val bodyBytes: ByteArray
    )

    private lateinit var server: HttpServer
    private val requests = CopyOnWriteArrayList<CapturedRequest>()
    private var handler: (HttpExchange, CapturedRequest) -> Unit = { ex, _ ->
        sendJson(ex, 200, """{"Success":true}""")
    }

    @Before
    fun setUp() {
        requests.clear()
        server = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0).apply {
            executor = Executors.newCachedThreadPool()
            createContext("/") { ex ->
                val headers = TreeMap<String, String>(String.CASE_INSENSITIVE_ORDER)
                for ((k, v) in ex.requestHeaders) {
                    if (k != null && v != null) {
                        headers[k] = v.joinToString(", ")
                    }
                }
                val bytes = ex.requestBody.use { it.readBytes() }
                val captured = CapturedRequest(
                    method = ex.requestMethod,
                    path = ex.requestURI.rawPath,
                    query = ex.requestURI.rawQuery,
                    headers = headers,
                    bodyBytes = bytes
                )
                requests.add(captured)
                handler(ex, captured)
            }
            start()
        }
    }

    @After
    fun tearDown() {
        server.stop(0)
    }

    private fun baseUrl(): String = "http://127.0.0.1:${server.address.port}"

    private fun sendJson(ex: HttpExchange, status: Int, json: String) {
        val bytes = json.toByteArray(StandardCharsets.UTF_8)
        ex.responseHeaders.add("Content-Type", "application/json; charset=utf-8")
        ex.sendResponseHeaders(status, bytes.size.toLong())
        ex.responseBody.use { it.write(bytes) }
    }

    @Test
    fun getInfo_parsesAllPascalCaseFieldsWithoutAuthHeaders() = runBlocking {
        handler = { ex, _ ->
            sendJson(
                ex,
                200,
                """{
                  "TotemId":"totem-1",
                  "TotemName":"TOTEM LOBBY",
                  "Version":"1.0.0",
                  "HttpPort":48899,
                  "IsSessionActive":true,
                  "ActiveClientName":"Maria",
                  "ActiveClientHostname":"NOTE-01",
                  "ActiveClientIp":"192.168.1.50",
                  "HasPairedClients":true
                }"""
            )
        }

        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-unused")
        val info = api.getInfo().getOrThrow()

        assertEquals("totem-1", info.totemId)
        assertEquals("TOTEM LOBBY", info.totemName)
        assertEquals("1.0.0", info.version)
        assertEquals(48899, info.httpPort)
        assertTrue(info.isSessionActive)
        assertEquals("Maria", info.activeClientName)
        assertEquals("NOTE-01", info.activeClientHostname)
        assertEquals("192.168.1.50", info.activeClientIp)
        assertTrue(info.hasPairedClients)
        assertNull(requests.single().headers["Authorization"])
    }

    @Test
    fun pair_updatesAuthTokenOnSuccessAndSurfacesHttp400Error() = runBlocking {
        handler = { ex, req ->
            val body = JSONObject(String(req.bodyBytes, StandardCharsets.UTF_8))
            if (body.optString("Pin") == "4829") {
                sendJson(
                    ex,
                    200,
                    """{"Success":true,"Token":"new-tok-1","TotemId":"t-1","TotemName":"Totem 1"}"""
                )
            } else {
                sendJson(ex, 400, """{"Success":false,"Error":"PIN inválido."}""")
            }
        }

        val api = SyncApiClient(baseUrl = baseUrl(), clientName = "OpA", clientHostname = "Pixel8")
        val bad = api.pair("0000")
        assertTrue(bad.isFailure)
        assertEquals("PIN inválido.", bad.exceptionOrNull()?.message)
        assertEquals("", api.authToken)

        val good = api.pair("4829", "OpB").getOrThrow()
        assertTrue(good.success)
        assertEquals("new-tok-1", good.token)
        assertEquals("new-tok-1", api.authToken)
        val reqBody = JSONObject(String(requests.last().bodyBytes, StandardCharsets.UTF_8))
        assertEquals("OpB", reqBody.getString("ClientName"))
        assertEquals("Pixel8", reqBody.getString("Hostname"))
    }

    @Test
    fun acquireSession_handlesFreeAndOccupiedReadOnlyResponses() = runBlocking {
        var occupied = false
        handler = { ex, _ ->
            if (!occupied) {
                sendJson(
                    ex,
                    200,
                    """{"Success":true,"SessionId":"sess-1","TimeoutSeconds":15,"ActiveClientName":"Op1","ActiveClientHostname":"Pixel","ActiveClientIp":"127.0.0.1","IsReadOnly":false}"""
                )
            } else {
                sendJson(
                    ex,
                    200,
                    """{"Success":true,"SessionId":null,"TimeoutSeconds":15,"ActiveClientName":"OpOther","ActiveClientHostname":"PC-B","ActiveClientIp":"192.168.1.99","IsReadOnly":true,"Message":"Em uso"}"""
                )
            }
        }

        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-a")
        val free = api.acquireSession("tok-a", "Op1", "Android").getOrThrow()
        assertTrue(free.success)
        assertEquals("sess-1", free.sessionId)
        assertFalse(free.isReadOnly)
        assertEquals("sess-1", api.sessionId)
        assertFalse(api.isReadOnly)

        occupied = true
        val ro = api.acquireSession().getOrThrow()
        assertTrue(ro.success)
        assertNull(ro.sessionId)
        assertTrue(ro.isReadOnly)
        assertEquals("PC-B", ro.activeClientHostname)
        assertEquals("192.168.1.99", ro.activeClientIp)
        assertNull(api.sessionId)
        assertTrue(api.isReadOnly)
    }

    @Test
    fun releaseForceUnlockAndUnpair_manageSessionStateAndJsonSuccess() = runBlocking {
        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-1")

        // releaseSession is a no-op when sessionId is null
        api.releaseSession()
        assertTrue(requests.isEmpty())

        handler = { ex, req ->
            when (req.path) {
                "/api/session/acquire" -> sendJson(ex, 200, """{"Success":true,"SessionId":"sess-x","IsReadOnly":false}""")
                "/api/session/release" -> sendJson(ex, 200, """{"Success":true}""")
                "/api/session/force-unlock" -> sendJson(ex, 200, """{"Success":true}""")
                "/api/pair/unpair" -> sendJson(ex, 200, """{"Success":false,"Error":"Recusado"}""")
                else -> sendJson(ex, 200, """{"Success":true}""")
            }
        }

        api.acquireSession().getOrThrow()
        assertEquals("sess-x", api.sessionId)

        api.releaseSession()
        assertNull(api.sessionId)
        assertTrue(api.isReadOnly)
        assertEquals("/api/session/release", requests.last().path)

        assertTrue(api.forceUnlock().isSuccess)

        api.acquireSession().getOrThrow()
        val failedUnpair = api.unpair()
        assertTrue(failedUnpair.isFailure)
        assertNull(api.sessionId)
        assertFalse(api.isReadOnly)
    }

    @Test
    fun getStatusConfigFolderAndMediaList_sendExpectedHeadersAndParseNullSafely() = runBlocking {
        handler = { ex, req ->
            when (req.path) {
                "/api/status" -> sendJson(
                    ex,
                    200,
                    """{
                      "IsPlaying":true,
                      "CurrentFile":"C:\\Midia\\clipe.mp4",
                      "CurrentFileName":"clipe.mp4",
                      "PositionSeconds":12.5,
                      "DurationSeconds":60.0,
                      "PositionText":"00:12",
                      "DurationText":"01:00",
                      "IsMuted":false,
                      "MediaCount":2,
                      "LoopMode":"playlist",
                      "PlaylistMode":true,
                      "LoopSingle":false,
                      "StartupMode":"Kiosk",
                      "FolderPath":"C:\\Midia",
                      "TotemName":"Totem 1",
                      "ActiveClientName":"João Silva",
                      "ActiveClientHostname":"GalaxyS24",
                      "ActiveClientIp":"192.168.1.40",
                      "HasActiveSession":true,
                      "IsSessionOwner":true,
                      "Error":null
                    }"""
                )
                "/api/config" -> sendJson(
                    ex,
                    200,
                    """{"TotemId":"t-cfg","TotemName":"Totem Cfg","StartupMode":"Task","PlaylistMode":true,"LoopSingle":false,"Muted":true,"FolderPath":"D:\\Videos","LastVideoPath":"D:\\Videos\\a.mp4"}"""
                )
                "/api/folder" -> sendJson(ex, 200, """{"FolderPath":"D:\\Videos","Files":[]}""")
                "/api/media" -> {
                    val files = JSONArray().put(
                        JSONObject()
                            .put("FileName", "a.mp4")
                            .put("FilePath", "D:\\Videos\\a.mp4")
                            .put("SizeBytes", 2048L)
                            .put("SizeFormatted", "2 KB")
                            .put("LastModified", "2026-11-27")
                            .put("IsImage", false)
                    )
                    sendJson(ex, 200, JSONObject().put("FolderPath", "D:\\Videos").put("Files", files).toString())
                }
                else -> sendJson(ex, 200, """{"Success":true,"SessionId":"s-1","IsReadOnly":false}""")
            }
        }

        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-st", clientName = "João Silva", clientHostname = "GalaxyS24")
        api.acquireSession().getOrThrow()

        val status = api.getStatus().getOrThrow()
        val statusReq = requests.last()
        assertEquals("Bearer tok-st", statusReq.headers["Authorization"])
        assertEquals("Jo%C3%A3o%20Silva", statusReq.headers["X-Client-Name"])
        assertEquals("GalaxyS24", statusReq.headers["X-Client-Hostname"])
        assertEquals("s-1", statusReq.headers["X-Session-Id"])
        assertTrue(status.isPlaying)
        assertEquals("playlist", status.loopMode)
        assertEquals("Kiosk", status.startupMode)
        assertNull(status.error)

        val cfg = api.getConfig().getOrThrow()
        assertNull(requests.last().headers["X-Session-Id"])
        assertEquals("Task", cfg.startupMode)
        assertTrue(cfg.playlistMode)
        assertFalse(cfg.loopSingle)
        assertTrue(cfg.muted)

        val folder = api.getFolder().getOrThrow()
        assertEquals("D:\\Videos", folder.folderPath)
        assertTrue(folder.files.isEmpty())

        val media = api.getMediaList().getOrThrow()
        assertEquals(1, media.files.size)
        assertEquals("a.mp4", media.files.single().fileName)
    }

    @Test
    fun controlAndConfigMutations_andDeleteMediaSpacePercent20Encoding() = runBlocking {
        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-mut")
        handler = { ex, req ->
            if (req.path == "/api/session/acquire") {
                sendJson(ex, 200, """{"Success":true,"SessionId":"s-mut","IsReadOnly":false}""")
            } else {
                sendJson(ex, 200, """{"Success":true}""")
            }
        }
        api.acquireSession().getOrThrow()

        assertTrue(api.sendControl("PLAY").isSuccess)
        assertEquals("/api/control/play", requests.last().path)

        assertTrue(api.selectMedia("spot 01.mp4").isSuccess)
        assertEquals("spot 01.mp4", JSONObject(String(requests.last().bodyBytes)).getString("FileName"))

        assertTrue(api.setMute(true).isSuccess)
        assertTrue(JSONObject(String(requests.last().bodyBytes)).getBoolean("Muted"))

        assertTrue(api.setStartupMode("Kiosk").isSuccess)
        assertEquals("Kiosk", JSONObject(String(requests.last().bodyBytes)).getString("StartupMode"))

        assertTrue(api.setLoopMode(true, "playlist").isSuccess)
        val loopJson = JSONObject(String(requests.last().bodyBytes))
        assertTrue(loopJson.getBoolean("PlaylistMode"))
        assertEquals("playlist", loopJson.getString("LoopMode"))

        assertTrue(api.setFolder("C:\\Totem\\Midias").isSuccess)
        assertEquals("C:\\Totem\\Midias", JSONObject(String(requests.last().bodyBytes)).getString("FolderPath"))

        assertTrue(api.renameTotem("TOTEM NOVO").isSuccess)
        assertEquals("TOTEM NOVO", JSONObject(String(requests.last().bodyBytes)).getString("NewName"))

        assertTrue(api.deleteMedia("meu video ação 01.mp4").isSuccess)
        val delReq = requests.last()
        assertEquals("DELETE", delReq.method)
        assertEquals("/api/media/meu%20video%20a%C3%A7%C3%A3o%2001.mp4", delReq.path)
        assertFalse(delReq.path.contains("+"))
    }

    @Test
    fun uploadMedia_enforcesFixedContentLengthNeverChunkedForZeroMultiChunkAndUnknownSize() = runBlocking {
        handler = { ex, req ->
            if (req.path == "/api/session/acquire") {
                sendJson(ex, 200, """{"Success":true,"SessionId":"s-up","IsReadOnly":false}""")
            } else {
                sendJson(ex, 200, """{"Success":true}""")
            }
        }

        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-up", clientName = "Op Upload", clientHostname = "Device1")
        api.acquireSession().getOrThrow()

        // 1. 0-byte upload
        val zeroProgress = mutableListOf<Int>()
        assertTrue(
            api.uploadMedia("empty.mp4", 0L, ByteArrayInputStream(ByteArray(0)), false, true) {
                zeroProgress.add(it)
            }.isSuccess
        )
        val zeroReq = requests.last()
        assertEquals("0", zeroReq.headers["Content-Length"])
        assertNull(zeroReq.headers["Transfer-Encoding"])
        assertEquals("Op%20Upload", zeroReq.headers["X-Client-Name"])
        assertEquals("Device1", zeroReq.headers["X-Client-Hostname"])
        assertEquals("s-up", zeroReq.headers["X-Session-Id"])
        assertEquals(listOf(100), zeroProgress)

        // 2. 150 KB upload (spans multiple 64 KB chunks)
        val largeBytes = ByteArray(150 * 1024) { (it and 0xFF).toByte() }
        val progress = mutableListOf<Int>()
        assertTrue(
            api.uploadMedia("grande video.mp4", largeBytes.size.toLong(), ByteArrayInputStream(largeBytes), true, true) {
                progress.add(it)
            }.isSuccess
        )
        val largeReq = requests.last()
        assertEquals(largeBytes.size.toString(), largeReq.headers["Content-Length"])
        assertNull(largeReq.headers["Transfer-Encoding"])
        assertArrayEquals(largeBytes, largeReq.bodyBytes)
        assertTrue(largeReq.query!!.contains("filename=grande%20video.mp4"))
        assertTrue(largeReq.query!!.contains("playImmediately=true"))
        assertEquals(100, progress.last())
        for (i in 1 until progress.size) {
            assertTrue(progress[i] >= progress[i - 1])
        }

        // 3. Unknown length (< 0) buffers and sends exact Content-Length without chunked encoding
        val unknownBytes = ByteArray(4096) { ((it * 7) and 0xFF).toByte() }
        val unknownStream: InputStream = ByteArrayInputStream(unknownBytes)
        assertTrue(
            api.uploadMedia("unknown.mp4", -1L, unknownStream, false, false).isSuccess
        )
        val unknownReq = requests.last()
        assertEquals(unknownBytes.size.toString(), unknownReq.headers["Content-Length"])
        assertNull(unknownReq.headers["Transfer-Encoding"])
        assertArrayEquals(unknownBytes, unknownReq.bodyBytes)
    }

    @Test
    fun http423And401_handleSessionLossCallbacksAndStateResetConsistently() = runBlocking {
        var mode = "acquire"
        handler = { ex, _ ->
            when (mode) {
                "acquire" -> sendJson(ex, 200, """{"Success":true,"SessionId":"s-lock","IsReadOnly":false}""")
                "423_msg" -> sendJson(ex, 423, """{"Success":false,"Message":"Sessão tomada por PC-2"}""")
                "423_empty" -> sendJson(ex, 423, "{}")
                "401" -> sendJson(ex, 401, """{"Success":false,"Error":"Token revogado"}""")
                else -> sendJson(ex, 200, """{"Success":true}""")
            }
        }

        val lostMessages = mutableListOf<String>()
        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-1") { msg ->
            lostMessages.add(msg)
        }
        api.acquireSession().getOrThrow()
        assertEquals("s-lock", api.sessionId)
        assertFalse(api.isReadOnly)

        // 423 on sendHttp
        mode = "423_msg"
        val ctrlFail = api.sendControl("play")
        assertTrue(ctrlFail.isFailure)
        assertNull(api.sessionId)
        assertTrue(api.isReadOnly)
        assertEquals(listOf("Sessão tomada por PC-2"), lostMessages)

        // Re-acquire then hit 423 on uploadMedia with fallback message
        mode = "acquire"
        api.acquireSession().getOrThrow()
        assertFalse(api.isReadOnly)

        mode = "423_empty"
        val upFail = api.uploadMedia("a.mp4", 4L, ByteArrayInputStream(byteArrayOf(1, 2, 3, 4)), false, true)
        assertTrue(upFail.isFailure)
        assertNull(api.sessionId)
        assertTrue(api.isReadOnly)
        assertEquals(2, lostMessages.size)
        assertTrue(lostMessages[1].contains("Assuma o controle"))

        // Re-acquire then hit 401 -> clears sessionId WITHOUT invoking onSessionLost
        mode = "acquire"
        api.acquireSession().getOrThrow()
        mode = "401"
        val unauthFail = api.sendControl("stop")
        assertTrue(unauthFail.isFailure)
        assertNull(api.sessionId)
        assertEquals(2, lostMessages.size)
    }

    @Test
    fun secondaryConstructor_andHostPortMutation_routeToUpdatedEndpoint() = runBlocking {
        handler = { ex, _ ->
            sendJson(ex, 200, """{"TotemId":"t-sec","TotemName":"Sec","HttpPort":${server.address.port}}""")
        }

        val api = SyncApiClient(
            baseUrl = "http://127.0.0.1:59999",
            authToken = "tok-sec",
            clientName = "OpSec"
        )
        assertTrue(api.getInfo().isFailure)

        val defaultHttps = SyncApiClient(host = "127.0.0.1", port = 48899)
        assertEquals("https://127.0.0.1:48899", defaultHttps.baseUrl)

        api.host = "127.0.0.1"
        api.port = server.address.port
        val info = api.getInfo().getOrThrow()
        assertEquals("t-sec", info.totemId)
    }

    @Test
    fun baseUrlNormalization_defaultsPortStripsPathPreservesSchemeAndBracketsIpv6() = runBlocking {
        val noPort = SyncApiClient("http://127.0.0.1")
        assertEquals("127.0.0.1", noPort.host)
        assertEquals(48899, noPort.port)
        assertEquals("http://127.0.0.1:48899", noPort.baseUrl)

        handler = { ex, _ ->
            sendJson(ex, 200, """{"TotemId":"t-norm","TotemName":"Norm","HttpPort":${server.address.port}}""")
        }
        val withPath = SyncApiClient("http://127.0.0.1:${server.address.port}/api/info?x=1")
        assertEquals("127.0.0.1", withPath.host)
        assertEquals(server.address.port, withPath.port)
        assertEquals("http://127.0.0.1:${server.address.port}", withPath.baseUrl)
        val info = withPath.getInfo().getOrThrow()
        assertEquals("t-norm", info.totemId)
        assertEquals("/api/info", requests.last().path)

        val httpsClient = SyncApiClient("HTTPS://totem.local/media#h")
        assertEquals("totem.local", httpsClient.host)
        assertEquals(48899, httpsClient.port)
        assertEquals("https://totem.local:48899", httpsClient.baseUrl)
        httpsClient.port = 9443
        httpsClient.host = "10.0.0.5"
        assertEquals("https://10.0.0.5:9443", httpsClient.baseUrl)
        httpsClient.port = 0
        assertEquals(48899, httpsClient.port)
        assertEquals("https://10.0.0.5:48899", httpsClient.baseUrl)
        httpsClient.port = 70000
        assertEquals(48899, httpsClient.port)

        val ipv6Default = SyncApiClient("http://[::1]")
        assertEquals("::1", ipv6Default.host)
        assertEquals(48899, ipv6Default.port)
        assertEquals("http://[::1]:48899", ipv6Default.baseUrl)

        val ipv6Https = SyncApiClient("https://[2001:db8::1]:8443/api/info")
        assertEquals("2001:db8::1", ipv6Https.host)
        assertEquals(8443, ipv6Https.port)
        assertEquals("https://[2001:db8::1]:8443", ipv6Https.baseUrl)
        ipv6Https.host = "::1"
        assertEquals("https://[::1]:8443", ipv6Https.baseUrl)
    }

    @Test
    fun uploadMedia_largePayloadEarly423And401WithoutDraining_triggersHandleHttpError() = runBlocking {
        var mode = "acquire"
        val earlyServer = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0).apply {
            executor = Executors.newCachedThreadPool()
            createContext("/") { ex ->
                when (mode) {
                    "acquire" -> {
                        ex.requestBody.use { it.readBytes() }
                        sendJson(ex, 200, """{"Success":true,"SessionId":"s-early","IsReadOnly":false}""")
                    }
                    "423" -> {
                        // Intentionally do NOT drain ex.requestBody to mirror Player/HttpServer.cs >1MB early close
                        sendJson(ex, 423, """{"Success":false,"Message":"Upload bloqueado"}""")
                        ex.close()
                    }
                    "401" -> {
                        sendJson(ex, 401, """{"Success":false,"Error":"Token expirado"}""")
                        ex.close()
                    }
                    else -> {
                        ex.requestBody.use { it.readBytes() }
                        sendJson(ex, 200, """{"Success":true}""")
                    }
                }
            }
            start()
        }

        try {
            val lostMessages = mutableListOf<String>()
            val api = SyncApiClient(
                baseUrl = "http://127.0.0.1:${earlyServer.address.port}",
                authToken = "tok-early"
            ) { msg ->
                lostMessages.add(msg)
            }

            api.acquireSession().getOrThrow()
            assertEquals("s-early", api.sessionId)
            assertFalse(api.isReadOnly)

            val payload = ByteArray(512 * 1024) { (it and 0xFF).toByte() }

            mode = "423"
            val res423 = api.uploadMedia(
                fileName = "grande_423.mp4",
                contentLength = payload.size.toLong(),
                inputStream = ByteArrayInputStream(payload),
                playImmediately = false,
                overwrite = true
            )
            assertTrue("Expected failure on 423, got $res423", res423.isFailure)
            assertEquals("Upload bloqueado", res423.exceptionOrNull()?.message)
            assertNull(api.sessionId)
            assertTrue(api.isReadOnly)
            assertEquals(listOf("Upload bloqueado"), lostMessages)

            mode = "acquire"
            api.acquireSession().getOrThrow()
            assertFalse(api.isReadOnly)

            mode = "401"
            val res401 = api.uploadMedia(
                fileName = "grande_401.mp4",
                contentLength = payload.size.toLong(),
                inputStream = ByteArrayInputStream(payload),
                playImmediately = false,
                overwrite = true
            )
            assertTrue("Expected failure on 401, got $res401", res401.isFailure)
            assertEquals("Token expirado", res401.exceptionOrNull()?.message)
            assertNull(api.sessionId)
            assertEquals(1, lostMessages.size)
        } finally {
            earlyServer.stop(0)
        }
    }

    @Test
    fun uploadMedia_abortedSocketDistinguishesGenuineDropFromSessionLoss() = runBlocking {
        var sessionOwnerOnStatus = true
        val abortServer = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0).apply {
            executor = Executors.newCachedThreadPool()
            createContext("/") { ex ->
                when (ex.requestURI.rawPath) {
                    "/api/session/acquire" -> {
                        ex.requestBody.use { it.readBytes() }
                        sendJson(ex, 200, """{"Success":true,"SessionId":"s-drop","IsReadOnly":false}""")
                    }
                    "/api/status" -> {
                        ex.requestBody.use { it.readBytes() }
                        sendJson(
                            ex,
                            200,
                            """{"IsSessionOwner":$sessionOwnerOnStatus,"ActiveClientName":"PC-C"}"""
                        )
                    }
                    else -> {
                        // Simulate abrupt socket abort mid-upload without HTTP response
                        ex.close()
                    }
                }
            }
            start()
        }

        try {
            val lostMessages = mutableListOf<String>()
            val api = SyncApiClient(
                baseUrl = "http://127.0.0.1:${abortServer.address.port}",
                authToken = "tok-drop"
            ) { msg ->
                lostMessages.add(msg)
            }
            api.acquireSession().getOrThrow()

            val payload = ByteArray(512 * 1024) { (it and 0xFF).toByte() }

            // 1. Genuine drop while session is still ours -> fails with IOException, preserves session
            sessionOwnerOnStatus = true
            val dropRes = api.uploadMedia(
                fileName = "drop.mp4",
                contentLength = payload.size.toLong(),
                inputStream = ByteArrayInputStream(payload),
                playImmediately = false,
                overwrite = true
            )
            assertTrue(dropRes.isFailure)
            assertEquals("s-drop", api.sessionId)
            assertFalse(api.isReadOnly)
            assertTrue(lostMessages.isEmpty())

            // 2. Real Player/ApiRouter.cs session takeover -> /api/status reports IsSessionOwner=false -> transitions to Observer
            sessionOwnerOnStatus = false
            val lostRes = api.uploadMedia(
                fileName = "taken.mp4",
                contentLength = payload.size.toLong(),
                inputStream = ByteArrayInputStream(payload),
                playImmediately = false,
                overwrite = true
            )
            assertTrue(lostRes.isFailure)
            assertNull(api.sessionId)
            assertTrue(api.isReadOnly)
            assertEquals(1, lostMessages.size)
            assertTrue(lostMessages.single().contains("PC-C"))
        } finally {
            abortServer.stop(0)
        }
    }

    @Test
    fun uploadMediaContentResolver_coversExplicitSizeAfdFallbackUnknownLengthAndMissingUri() = runBlocking {
        val app = ApplicationProvider.getApplicationContext<Application>()
        val authority = "com.wjr.videokiosksync.test.provider"

        val explicitBytes = ByteArray(140 * 1024) { ((it * 3) and 0xFF).toByte() }
        val explicitFile = File(tempFolder.root, "explicit.mp4").apply { writeBytes(explicitBytes) }

        val afdBytes = ByteArray(90 * 1024) { ((it * 5) and 0xFF).toByte() }
        val afdFile = File(tempFolder.root, "afd_known.mp4").apply { writeBytes(afdBytes) }

        val unknownBytes = ByteArray(25 * 1024) { ((it * 11) and 0xFF).toByte() }
        val unknownFile = File(tempFolder.root, "unknown_len.mp4").apply { writeBytes(unknownBytes) }

        val provider = object : ContentProvider() {
            override fun onCreate(): Boolean = true
            override fun query(
                uri: Uri,
                projection: Array<out String>?,
                selection: String?,
                selectionArgs: Array<out String>?,
                sortOrder: String?
            ): Cursor? = null
            override fun getType(uri: Uri): String = "video/mp4"
            override fun insert(uri: Uri, values: ContentValues?): Uri? = null
            override fun delete(uri: Uri, selection: String?, selectionArgs: Array<out String>?): Int = 0
            override fun update(
                uri: Uri,
                values: ContentValues?,
                selection: String?,
                selectionArgs: Array<out String>?
            ): Int = 0

            override fun openFile(uri: Uri, mode: String): ParcelFileDescriptor {
                val target = when (uri.lastPathSegment) {
                    "explicit" -> explicitFile
                    "afd_known" -> afdFile
                    "unknown_len" -> unknownFile
                    else -> throw FileNotFoundException("Not found: $uri")
                }
                return ParcelFileDescriptor.open(target, ParcelFileDescriptor.MODE_READ_ONLY)
            }

            override fun openAssetFile(uri: Uri, mode: String): AssetFileDescriptor? {
                if (uri.lastPathSegment == "afd_known") {
                    val pfd = ParcelFileDescriptor.open(afdFile, ParcelFileDescriptor.MODE_READ_ONLY)
                    return AssetFileDescriptor(pfd, 0L, afdFile.length())
                }
                if (uri.lastPathSegment == "unknown_len") {
                    val pfd = ParcelFileDescriptor.open(unknownFile, ParcelFileDescriptor.MODE_READ_ONLY)
                    return AssetFileDescriptor(pfd, 0L, AssetFileDescriptor.UNKNOWN_LENGTH)
                }
                if (uri.lastPathSegment == "missing") {
                    throw FileNotFoundException("Missing: $uri")
                }
                return super.openAssetFile(uri, mode)
            }
        }
        val providerInfo = ProviderInfo().apply {
            this.authority = authority
            this.exported = false
        }
        provider.attachInfo(app, providerInfo)
        ShadowContentResolver.registerProviderInternal(authority, provider)

        handler = { ex, req ->
            if (req.path == "/api/session/acquire") {
                sendJson(ex, 200, """{"Success":true,"SessionId":"s-cr","IsReadOnly":false}""")
            } else {
                sendJson(ex, 200, """{"Success":true}""")
            }
        }

        val api = SyncApiClient(baseUrl = baseUrl(), authToken = "tok-cr", clientName = "Op CR", clientHostname = "Robo")
        api.acquireSession().getOrThrow()

        // 1. Explicit fileSize >= 0L
        val explicitUri = Uri.parse("content://$authority/explicit")
        val explicitProgress = mutableListOf<Int>()
        val explicitRes = api.uploadMedia(
            contentResolver = app.contentResolver,
            uri = explicitUri,
            fileName = "video explicito.mp4",
            fileSize = explicitBytes.size.toLong(),
            playImmediately = true,
            overwrite = true
        ) { explicitProgress.add(it) }
        assertTrue("explicit upload failed: ${explicitRes.exceptionOrNull()}", explicitRes.isSuccess)
        val explicitReq = requests.last()
        assertEquals(explicitBytes.size.toString(), explicitReq.headers["Content-Length"])
        assertNull(explicitReq.headers["Transfer-Encoding"])
        assertArrayEquals(explicitBytes, explicitReq.bodyBytes)
        assertTrue(explicitReq.query!!.contains("filename=video%20explicito.mp4"))
        assertTrue(explicitReq.query!!.contains("playImmediately=true"))
        assertTrue(explicitReq.query!!.contains("overwrite=true"))
        assertEquals(100, explicitProgress.last())

        // 2. fileSize = -1L resolved via openAssetFileDescriptor (afd.length >= 0L)
        val afdUri = Uri.parse("content://$authority/afd_known")
        val afdRes = api.uploadMedia(
            contentResolver = app.contentResolver,
            uri = afdUri,
            fileName = "afd.mp4",
            fileSize = -1L,
            playImmediately = false,
            overwrite = false
        )
        assertTrue("afd upload failed: ${afdRes.exceptionOrNull()}", afdRes.isSuccess)
        val afdReq = requests.last()
        assertEquals(afdBytes.size.toString(), afdReq.headers["Content-Length"])
        assertNull(afdReq.headers["Transfer-Encoding"])
        assertArrayEquals(afdBytes, afdReq.bodyBytes)

        // 3. fileSize = -1L with afd.length == UNKNOWN_LENGTH (-1L) -> buffer fallback
        val unknownUri = Uri.parse("content://$authority/unknown_len")
        val unknownRes = api.uploadMedia(
            contentResolver = app.contentResolver,
            uri = unknownUri,
            fileName = "unknown_cr.mp4",
            fileSize = -1L,
            playImmediately = false,
            overwrite = true
        )
        assertTrue("unknown upload failed: ${unknownRes.exceptionOrNull()}", unknownRes.isSuccess)
        val unknownReq = requests.last()
        assertEquals(unknownBytes.size.toString(), unknownReq.headers["Content-Length"])
        assertNull(unknownReq.headers["Transfer-Encoding"])
        assertArrayEquals(unknownBytes, unknownReq.bodyBytes)

        // 4. Missing / unopenable URI -> Result.failure
        val missingUri = Uri.parse("content://$authority/missing")
        val missingRes = api.uploadMedia(
            contentResolver = app.contentResolver,
            uri = missingUri,
            fileName = "missing.mp4",
            fileSize = -1L,
            playImmediately = false,
            overwrite = false
        )
        assertTrue(missingRes.isFailure)
        assertNotNull(missingRes.exceptionOrNull())
    }
}
