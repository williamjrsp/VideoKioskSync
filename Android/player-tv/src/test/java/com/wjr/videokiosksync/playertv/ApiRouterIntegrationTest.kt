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
