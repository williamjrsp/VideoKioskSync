package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.PairingService
import com.wjr.videokiosksync.playertv.core.PlaybackSnapshot
import com.wjr.videokiosksync.playertv.core.PlayerController
import com.wjr.videokiosksync.playertv.core.PlaylistManager
import com.wjr.videokiosksync.playertv.core.SessionManager
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.network.ApiRouter
import com.wjr.videokiosksync.playertv.network.EmbeddedHttpServer
import com.wjr.videokiosksync.playertv.network.TlsCertificateManager
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.URL
import java.nio.file.Files
import java.security.SecureRandom
import java.security.cert.X509Certificate
import javax.net.ssl.HttpsURLConnection
import javax.net.ssl.SSLContext
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager

class TlsCertificateManagerTest {
    @Test
    fun generatesPersistentPkcs12CertAndCompletesTls12Handshake() {
        val tempDir = Files.createTempDirectory("vks_tv_tls_test").toFile()
        val cfg = PlayerConfig(tempDir, tempDir.resolve("media"))
        val tls1 = TlsCertificateManager.loadOrCreate(cfg.totemId, tempDir)
        val tls2 = TlsCertificateManager.loadOrCreate(cfg.totemId, tempDir)
        assertEquals(64, tls1.certFingerprintSha256.length)
        assertEquals(tls1.certFingerprintSha256, tls2.certFingerprintSha256)

        val pairing = PairingService(cfg)
        val sm = SessionManager()
        val pl = PlaylistManager(tempDir.resolve("media").absolutePath)
        val ctrl = object : PlayerController {
            override fun getPlaybackSnapshot() = PlaybackSnapshot()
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
        }
        val router = ApiRouter(cfg, pairing, sm, pl, ctrl)
        val server = EmbeddedHttpServer(router, tls1.sslServerSocketFactory)

        try {
            val (port, err) = server.startWithFallback(0, 0)
            assertTrue("TLS server failed: $err", port > 0)

            val trustAll = arrayOf<TrustManager>(object : X509TrustManager {
                override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) {}
                override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {}
                override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
            })
            val clientCtx = SSLContext.getInstance("TLSv1.2").apply {
                init(null, trustAll, SecureRandom())
            }
            val conn = (URL("https://127.0.0.1:$port/api/info").openConnection() as HttpsURLConnection).apply {
                sslSocketFactory = clientCtx.socketFactory
                hostnameVerifier = javax.net.ssl.HostnameVerifier { _, _ -> true }
                connectTimeout = 4000
                readTimeout = 4000
            }
            assertEquals(200, conn.responseCode)
            val json = JSONObject(conn.inputStream.bufferedReader().readText())
            assertEquals(cfg.totemId, json.getString("TotemId"))
        } finally {
            server.stop()
            tempDir.deleteRecursively()
        }
    }
}
