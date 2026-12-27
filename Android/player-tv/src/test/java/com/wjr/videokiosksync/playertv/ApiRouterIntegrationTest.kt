package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.PairingService
import com.wjr.videokiosksync.playertv.core.PlaybackSnapshot
import com.wjr.videokiosksync.playertv.core.PlayerController
import com.wjr.videokiosksync.playertv.core.PlaylistManager
import com.wjr.videokiosksync.playertv.core.SessionManager
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.network.ApiRouter
import com.wjr.videokiosksync.playertv.network.EmbeddedHttpServer
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.nio.file.Files

class ApiRouterIntegrationTest {

    private class FakeController : PlayerController {
        var playing = false
        var mutedState = false
        var closedKiosk = false
        var lastFile = ""

        override fun getPlaybackSnapshot() = PlaybackSnapshot(playing, lastFile, File(lastFile).name, 1.0, 10.0, mutedState)
        override fun play() { playing = true }
        override fun pause() { playing = false }
        override fun stop() { playing = false }
        override fun playNext() {}
        override fun playPrevious() {}
        override fun playFile(filePath: String) { lastFile = filePath; playing = true }
        override fun setMuted(muted: Boolean) { mutedState = muted }
        override fun closeKiosk() { closedKiosk = true }
        override fun applyLoopMode(playlistMode: Boolean) {}
        override fun applyStartupMode(startupMode: String) {}
        override fun onFolderChanged(newFolderPath: String) {}
        override fun onTotemRenamed(newName: String) {}
        override fun onUploadProgress(fileName: String, percent: Int, completed: Boolean, error: String?) {}
    }

    @Test
    fun pairSessionUploadAndCloseKioskOverHttp() {
        val tempDir = Files.createTempDirectory("vks_tv_http_test").toFile()
        val mediaDir = tempDir.resolve("media")
        val cfg = PlayerConfig(tempDir, mediaDir)
        val pairing = PairingService(cfg)
        val sm = SessionManager()
        val pl = PlaylistManager(mediaDir.absolutePath)
        val ctrl = FakeController()
        val router = ApiRouter(cfg, pairing, sm, pl, ctrl)
        val server = EmbeddedHttpServer(router)

        try {
            val (port, err) = server.startWithFallback(0, 0)
            assertTrue("Server failed: $err", port > 0)
            cfg.runtimeHttpPort = port
            val base = "http://127.0.0.1:$port"

            // 1. /api/info
            val infoResp = httpRequest("GET", "$base/api/info", null, null, null)
            assertEquals(200, infoResp.first)
            assertEquals(port, JSONObject(infoResp.second).getInt("HttpPort"))

            // 2. /api/pair
            val pairBody = JSONObject().put("Pin", pairing.getCurrentPin()).put("ClientName", "JUnit").toString()
            val pairResp = httpRequest("POST", "$base/api/pair", pairBody, null, null)
            assertEquals(200, pairResp.first)
            val token = JSONObject(pairResp.second).getString("Token")

            // 3. /api/session/acquire
            val acqResp = httpRequest("POST", "$base/api/session/acquire", "{}", token, null)
            assertEquals(200, acqResp.first)
            val sessId = JSONObject(acqResp.second).getString("SessionId")

            // 4. /api/media/upload (streaming)
            val uploadResp = httpRequest(
                "POST",
                "$base/api/media/upload?filename=demo.mp4&playImmediately=true&overwrite=true",
                "FAKE_MP4_BYTES",
                token,
                sessId
            )
            assertEquals(200, uploadResp.first)
            assertTrue(File(mediaDir, "demo.mp4").exists())
            assertTrue(ctrl.playing)

            // 5. /api/control/close-kiosk
            val closeResp = httpRequest("POST", "$base/api/control/close-kiosk", "{}", token, sessId)
            assertEquals(200, closeResp.first)
            assertTrue(ctrl.closedKiosk)
        } finally {
            server.stop()
            tempDir.deleteRecursively()
        }
    }

    @Test
    fun pairWithExplicitNullFixedPasswordFromWindowsRemoteSucceeds() {
        val tempDir = Files.createTempDirectory("vks_tv_null_pair").toFile()
        val mediaDir = tempDir.resolve("media")
        val cfg = PlayerConfig(tempDir, mediaDir)
        val pairing = PairingService(cfg)
        val sm = SessionManager()
        val pl = PlaylistManager(mediaDir.absolutePath)
        val ctrl = FakeController()
        val router = ApiRouter(cfg, pairing, sm, pl, ctrl)
        val server = EmbeddedHttpServer(router)

        try {
            val (port, err) = server.startWithFallback(0, 0)
            assertTrue("Server failed: $err", port > 0)
            val base = "http://127.0.0.1:$port"

            val windowsPairPayload = JSONObject()
                .put("Pin", pairing.getCurrentPin())
                .put("FixedPassword", JSONObject.NULL)
                .put("ClientName", "William Jr")
                .toString()
            val pairResp = httpRequest("POST", "$base/api/pair", windowsPairPayload, null, null)
            assertEquals("Pair failed: ${pairResp.second}", 200, pairResp.first)
            val token = JSONObject(pairResp.second).getString("Token")
            assertTrue(token.isNotBlank())

            val windowsAcquirePayload = JSONObject()
                .put("ClientName", "William Jr")
                .put("Hostname", "DESKTOP")
                .put("SessionId", JSONObject.NULL)
                .toString()
            val acqResp = httpRequest("POST", "$base/api/session/acquire", windowsAcquirePayload, token, null)
            assertEquals("Acquire failed: ${acqResp.second}", 200, acqResp.first)
            assertTrue(JSONObject(acqResp.second).getString("SessionId").isNotBlank())
        } finally {
            server.stop()
            tempDir.deleteRecursively()
        }
    }

    @Test
    fun uploadWithChunkedEncodingAndFallbackDirSucceeds() {
        val tempDir = Files.createTempDirectory("vks_tv_chunked_upload").toFile()
        val fallbackDir = tempDir.resolve("fallback_media")
        val blockingFile = tempDir.resolve("not_a_directory").apply { writeText("occupied") }
        val cfg = PlayerConfig(tempDir, fallbackDir)
        val pairing = PairingService(cfg)
        val sm = SessionManager()
        val pl = PlaylistManager(blockingFile.absolutePath)
        val ctrl = FakeController()
        val router = ApiRouter(cfg, pairing, sm, pl, ctrl)
        val server = EmbeddedHttpServer(router)

        try {
            val (port, err) = server.startWithFallback(0, 0)
            assertTrue("Server failed: $err", port > 0)
            val base = "http://127.0.0.1:$port"

            val pairBody = JSONObject().put("Pin", pairing.getCurrentPin()).put("ClientName", "JUnit").toString()
            val token = JSONObject(httpRequest("POST", "$base/api/pair", pairBody, null, null).second).getString("Token")
            val sessId = JSONObject(httpRequest("POST", "$base/api/session/acquire", "{}", token, null).second).getString("SessionId")

            val conn = (URL("$base/api/media/upload?filename=video%20teste.mp4&playImmediately=true&overwrite=true").openConnection() as HttpURLConnection).apply {
                requestMethod = "POST"
                doOutput = true
                setChunkedStreamingMode(4)
                setRequestProperty("Authorization", "Bearer $token")
                setRequestProperty("X-Session-Id", sessId)
                outputStream.use { it.write("CHUNKED_MP4_DATA".toByteArray(Charsets.UTF_8)) }
            }
            val code = conn.responseCode
            val body = (if (code in 200..299) conn.inputStream else conn.errorStream)?.bufferedReader()?.readText().orEmpty()
            assertEquals("Chunked upload failed: $body", 200, code)
            assertTrue(File(fallbackDir, "video teste.mp4").exists())
            assertEquals("CHUNKED_MP4_DATA", File(fallbackDir, "video teste.mp4").readText())
        } finally {
            server.stop()
            tempDir.deleteRecursively()
        }
    }

    @Test
    fun renewFixedPasswordAndDownloadMediaFileOverHttp() {
        val tempDir = Files.createTempDirectory("vks_tv_renew_file_test").toFile()
        val mediaDir = tempDir.resolve("media")
        val cfg = PlayerConfig(tempDir, mediaDir)
        val pairing = PairingService(cfg)
        val sm = SessionManager()
        val pl = PlaylistManager(mediaDir.absolutePath)
        val ctrl = FakeController()
        val router = ApiRouter(cfg, pairing, sm, pl, ctrl)
        val server = EmbeddedHttpServer(router)

        try {
            val (port, err) = server.startWithFallback(0, 0)
            assertTrue("Server failed: $err", port > 0)
            val base = "http://127.0.0.1:$port"

            val pairBody = JSONObject().put("Pin", pairing.getCurrentPin()).put("ClientName", "JUnit").toString()
            val token = JSONObject(httpRequest("POST", "$base/api/pair", pairBody, null, null).second).getString("Token")
            val sessId = JSONObject(httpRequest("POST", "$base/api/session/acquire", "{}", token, null).second).getString("SessionId")

            // 1. Set fixed password and renew token
            val setPwdResp = httpRequest(
                "POST",
                "$base/api/pair/fixed-password",
                JSONObject().put("FixedPassword", "84920371").toString(),
                token,
                sessId
            )
            assertEquals(200, setPwdResp.first)

            val badRenew = httpRequest(
                "POST",
                "$base/api/pair/renew-fixed-password",
                JSONObject().put("FixedPassword", "11111111").toString(),
                token,
                sessId
            )
            assertEquals(400, badRenew.first)

            val okRenew = httpRequest(
                "POST",
                "$base/api/pair/renew-fixed-password",
                JSONObject().put("FixedPassword", "84920371").toString(),
                token,
                sessId
            )
            assertEquals(200, okRenew.first)
            assertTrue(JSONObject(okRenew.second).getBoolean("Success"))

            // 2. Upload media and fetch via /api/media/file
            val uploadResp = httpRequest(
                "POST",
                "$base/api/media/upload?filename=preview.mp4&overwrite=true",
                "STREAM_PREVIEW_BYTES",
                token,
                sessId
            )
            assertEquals(200, uploadResp.first)

            val fileResp = httpRequest("GET", "$base/api/media/file?name=preview.mp4", null, token, sessId)
            assertEquals(200, fileResp.first)
            assertEquals("STREAM_PREVIEW_BYTES", fileResp.second)

            val missingResp = httpRequest("GET", "$base/api/media/file?name=missing.mp4", null, token, sessId)
            assertEquals(404, missingResp.first)
        } finally {
            server.stop()
            tempDir.deleteRecursively()
        }
    }

    @Test
    fun stage1ParityEndpointsRangeLockoutAndStorageCheck() {
        val tempDir = Files.createTempDirectory("vks_tv_stage1_http").toFile()
        val mediaDir = tempDir.resolve("media").apply { mkdirs() }
        val cfg = PlayerConfig(tempDir, mediaDir)
        val pairing = PairingService(cfg)
        val sm = SessionManager()
        val rules = com.wjr.videokiosksync.playertv.core.PlaylistRulesStore(File(tempDir, "playlist_rules.json"))
        val schedAlerts = com.wjr.videokiosksync.playertv.core.ScheduledAlertStore(File(tempDir, "scheduled_alerts.json"))
        val alertQueue = com.wjr.videokiosksync.playertv.core.AlertQueueManager()
        val audit = com.wjr.videokiosksync.playertv.core.AuditLogger(File(tempDir, "logs"))
        val pl = PlaylistManager(mediaDir.absolutePath, rules)
        var restarted = false
        val ctrl = object : PlayerController {
            override fun getPlaybackSnapshot() = PlaybackSnapshot(false, "", "", 0.0, 0.0, false)
            override fun play() {}
            override fun pause() {}
            override fun stop() {}
            override fun playNext() {}
            override fun playPrevious() {}
            override fun playFile(filePath: String) {}
            override fun setMuted(muted: Boolean) {}
            override fun closeKiosk() {}
            override fun applyLoopMode(playlistMode: Boolean) {}
            override fun applyStartupMode(startupMode: String) {}
            override fun onFolderChanged(newFolderPath: String) {}
            override fun onTotemRenamed(newName: String) {}
            override fun onUploadProgress(fileName: String, percent: Int, completed: Boolean, error: String?) {}
            override fun restartApp() { restarted = true }
            override fun getDisplayResolution() = "1920x1080"
        }

        var simulatedFreeBytes = 1024L * 1024L * 1024L
        val router = ApiRouter(
            config = cfg,
            pairingService = pairing,
            sessionManager = sm,
            playlist = pl,
            player = ctrl,
            rulesStore = rules,
            scheduledAlertStore = schedAlerts,
            alertQueue = alertQueue,
            auditLogger = audit,
            freeSpaceProvider = { simulatedFreeBytes }
        )
        val server = EmbeddedHttpServer(router)

        try {
            val (port, err) = server.startWithFallback(0, 0)
            assertTrue("Server failed: $err", port > 0)
            cfg.runtimeHttpPort = port
            val base = "http://127.0.0.1:$port"

            // /api/info with nonce -> ProofHmac
            val infoResp = httpRequest("GET", "$base/api/info?nonce=testnonce", null, null, null)
            assertEquals(200, infoResp.first)
            val infoJson = JSONObject(infoResp.second)
            assertEquals(pairing.computeProofHmac(cfg.totemId, "testnonce"), infoJson.getString("ProofHmac"))

            // Pair valid first
            val pairResp = httpRequest("POST", "$base/api/pair", JSONObject().put("Pin", pairing.getCurrentPin()).put("ClientName", "Op1").toString(), null, null)
            assertEquals(200, pairResp.first)
            val token = JSONObject(pairResp.second).getString("Token")
            val sessId = JSONObject(httpRequest("POST", "$base/api/session/acquire", "{}", token, null).second).getString("SessionId")

            // HTTP 507 on upload when insufficient space
            simulatedFreeBytes = 1024L
            val lowSpaceUpload = httpRequest("POST", "$base/api/media/upload?filename=big.mp4", "0123456789", token, sessId)
            assertEquals(507, lowSpaceUpload.first)

            // Normal upload + HTTP Range 206
            simulatedFreeBytes = 1024L * 1024L * 1024L
            assertEquals(200, httpRequest("POST", "$base/api/media/upload?filename=range.mp4&overwrite=true", "ABCDEFGHIJ", token, sessId).first)
            val rangeResp = httpRequestWithHeaders("GET", "$base/api/media/file?name=range.mp4", token, sessId, mapOf("Range" to "bytes=2-5"))
            assertEquals(206, rangeResp.first)
            assertEquals("CDEF", rangeResp.second)
            assertTrue(rangeResp.third["Content-Range"].orEmpty().contains("bytes 2-5/10"))

            // Trusted clients + Audit
            val clientsResp = httpRequest("GET", "$base/api/pair/clients", null, token, sessId)
            assertEquals(200, clientsResp.first)
            assertEquals(1, JSONObject(clientsResp.second).getJSONArray("Clients").length())
            val auditResp = httpRequest("GET", "$base/api/audit?limit=10", null, token, sessId)
            assertEquals(200, auditResp.first)
            assertTrue(JSONObject(auditResp.second).getJSONArray("Entries").length() >= 1)

            // Alerts immediate + scheduled + clear
            val alertBody = JSONObject().put("Title", "Aviso").put("Message", "Teste").put("Mode", "fullscreen").put("Severity", "critical").toString()
            assertEquals(200, httpRequest("POST", "$base/api/control/alert", alertBody, token, sessId).first)
            val alertsList = JSONObject(httpRequest("GET", "$base/api/control/alerts", null, token, sessId).second)
            assertEquals("Aviso", alertsList.getJSONObject("ActiveAlert").getString("Title"))
            assertEquals(200, httpRequest("DELETE", "$base/api/control/alert", null, token, sessId).first)

            // Status complete fields
            val statusJson = JSONObject(httpRequest("GET", "$base/api/status", null, token, sessId).second)
            assertEquals("1920x1080", statusJson.getString("DisplayResolution"))
            assertEquals(1, statusJson.getInt("DisplayCount"))

            // Media order, toggle, schedule
            assertEquals(200, httpRequest("POST", "$base/api/media/order", JSONObject().put("Order", org.json.JSONArray().put("range.mp4")).toString(), token, sessId).first)
            assertEquals(200, httpRequest("POST", "$base/api/media/toggle", JSONObject().put("FileName", "range.mp4").put("Disabled", true).toString(), token, sessId).first)
            assertEquals(200, httpRequest("POST", "$base/api/media/schedule", JSONObject().put("FileName", "range.mp4").put("Schedule", JSONObject().put("Enabled", true).put("StartTime", "08:00").put("EndTime", "18:00")).toString(), token, sessId).first)

            // Restart endpoint
            assertEquals(200, httpRequest("POST", "$base/api/control/restart", "{}", token, sessId).first)
            assertTrue(restarted)

            // Lockout HTTP 429 + Retry-After
            repeat(5) {
                httpRequest("POST", "$base/api/pair", JSONObject().put("Pin", "0000").toString(), null, null)
            }
            val lockedResp = httpRequestWithHeaders("POST", "$base/api/pair", null, null, emptyMap(), JSONObject().put("Pin", "0000").toString())
            assertEquals(429, lockedResp.first)
            assertEquals("120", lockedResp.third["Retry-After"])
        } finally {
            server.stop()
            tempDir.deleteRecursively()
        }
    }

    @Test
    fun stage2ScreenshotAndOtaUpdateEndpoints() {
        val tempDir = Files.createTempDirectory("vks_tv_stage2_http").toFile()
        val mediaDir = tempDir.resolve("media").apply { mkdirs() }
        val cfg = PlayerConfig(tempDir, mediaDir)
        val pairing = PairingService(cfg)
        val sm = SessionManager()
        val pl = PlaylistManager(mediaDir.absolutePath)

        val kpg = java.security.KeyPairGenerator.getInstance("RSA").apply { initialize(2048) }
        val kp = kpg.generateKeyPair()
        val otaManager = com.wjr.videokiosksync.playertv.core.OtaUpdateManager(publicKeyOverride = kp.public)

        var screenshotBytes: ByteArray? = null
        var stagedVersion: String? = null
        val ctrl = object : PlayerController {
            override fun getPlaybackSnapshot() = PlaybackSnapshot(false, "", "", 0.0, 0.0, false)
            override fun play() {}
            override fun pause() {}
            override fun stop() {}
            override fun playNext() {}
            override fun playPrevious() {}
            override fun playFile(filePath: String) {}
            override fun setMuted(muted: Boolean) {}
            override fun closeKiosk() {}
            override fun applyLoopMode(playlistMode: Boolean) {}
            override fun applyStartupMode(startupMode: String) {}
            override fun onFolderChanged(newFolderPath: String) {}
            override fun onTotemRenamed(newName: String) {}
            override fun onUploadProgress(fileName: String, percent: Int, completed: Boolean, error: String?) {}
            override fun captureScreenshot(): ByteArray? = screenshotBytes
            override fun onOtaUpdateStaged(version: String, apkFile: File) { stagedVersion = version }
        }
        val router = ApiRouter(cfg, pairing, sm, pl, ctrl, otaUpdateManager = otaManager)
        val server = EmbeddedHttpServer(router)

        try {
            val (port, err) = server.startWithFallback(0, 0)
            assertTrue("Server failed: $err", port > 0)
            val base = "http://127.0.0.1:$port"

            val pairResp = httpRequest("POST", "$base/api/pair", JSONObject().put("Pin", pairing.getCurrentPin()).put("ClientName", "Op1").toString(), null, null)
            val token = JSONObject(pairResp.second).getString("Token")
            val sessId = JSONObject(httpRequest("POST", "$base/api/session/acquire", "{}", token, null).second).getString("SessionId")

            // Screenshot 503 when null
            val emptyShot = httpRequest("GET", "$base/api/control/screenshot", null, token, sessId)
            assertEquals(503, emptyShot.first)

            // Screenshot 200 JPEG when available
            screenshotBytes = byteArrayOf(0xFF.toByte(), 0xD8.toByte(), 0xFF.toByte(), 0xE0.toByte())
            val okShot = httpRequestWithHeaders("GET", "$base/api/control/screenshot", token, sessId, emptyMap())
            assertEquals(200, okShot.first)
            assertEquals("image/jpeg", okShot.third["Content-Type"])
            assertEquals("no-store", okShot.third["Cache-Control"])

            // OTA upload signed
            val payload = "SIGNED_APK_PAYLOAD".toByteArray(Charsets.UTF_8)
            val tmp = File(tempDir, "pkg.apk").apply { writeBytes(payload) }
            val sha = com.wjr.videokiosksync.playertv.core.OtaUpdateManager.computeSha256Hex(tmp)
            val signer = java.security.Signature.getInstance("SHA256withRSA").apply {
                initSign(kp.private)
                update(payload)
            }
            val sigB64 = java.util.Base64.getEncoder().encodeToString(signer.sign())

            val badOta = httpRequestWithHeaders(
                "POST", "$base/api/system/update", token, sessId,
                mapOf("X-Update-Sha256" to "0".repeat(64), "X-Update-Version" to "1.2.0", "X-Update-Signature" to sigB64),
                String(payload, Charsets.UTF_8)
            )
            assertEquals(400, badOta.first)

            val okOta = httpRequestWithHeaders(
                "POST", "$base/api/system/update", token, sessId,
                mapOf("X-Update-Sha256" to sha, "X-Update-Version" to "1.2.0.271226", "X-Update-Signature" to sigB64),
                String(payload, Charsets.UTF_8)
            )
            assertEquals(200, okOta.first)
            assertEquals("1.2.0.271226", stagedVersion)
        } finally {
            server.stop()
            tempDir.deleteRecursively()
        }
    }

    private fun httpRequestWithHeaders(
        method: String,
        urlStr: String,
        token: String?,
        sessionId: String?,
        extraHeaders: Map<String, String>,
        body: String? = null
    ): Triple<Int, String, Map<String, String>> {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = 4000
            readTimeout = 4000
            if (!token.isNullOrBlank()) setRequestProperty("Authorization", "Bearer $token")
            if (!sessionId.isNullOrBlank()) setRequestProperty("X-Session-Id", sessionId)
            extraHeaders.forEach { (k, v) -> setRequestProperty(k, v) }
            if (body != null) {
                doOutput = true
                val bytes = body.toByteArray(Charsets.UTF_8)
                setFixedLengthStreamingMode(bytes.size)
                outputStream.use { it.write(bytes) }
            }
        }
        val code = conn.responseCode
        val stream = if (code in 200..299) conn.inputStream else conn.errorStream
        val respBody = stream?.bufferedReader()?.readText().orEmpty()
        val respHeaders = mutableMapOf<String, String>()
        conn.headerFields.forEach { (k, v) -> if (k != null && v.isNotEmpty()) respHeaders[k] = v.first() }
        return Triple(code, respBody, respHeaders)
    }

    private fun httpRequest(
        method: String,
        urlStr: String,
        body: String?,
        token: String?,
        sessionId: String?
    ): Pair<Int, String> {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = 4000
            readTimeout = 4000
            if (!token.isNullOrBlank()) setRequestProperty("Authorization", "Bearer $token")
            if (!sessionId.isNullOrBlank()) setRequestProperty("X-Session-Id", sessionId)
            if (body != null) {
                doOutput = true
                val bytes = body.toByteArray(Charsets.UTF_8)
                setFixedLengthStreamingMode(bytes.size)
                outputStream.use { it.write(bytes) }
            }
        }
        val code = conn.responseCode
        val stream = if (code in 200..299) conn.inputStream else conn.errorStream
        val respBody = stream?.bufferedReader()?.readText().orEmpty()
        return code to respBody
    }
}
