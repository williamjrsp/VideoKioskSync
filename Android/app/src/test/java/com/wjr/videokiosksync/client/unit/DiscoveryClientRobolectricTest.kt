package com.wjr.videokiosksync.client.unit

import android.app.Application
import android.content.Context
import android.net.wifi.WifiManager
import androidx.test.core.app.ApplicationProvider
import com.wjr.videokiosksync.client.network.DiscoveryClient
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.net.SocketException
import java.nio.charset.StandardCharsets
import java.util.UUID
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class DiscoveryClientRobolectricTest {

    private lateinit var app: Application
    private lateinit var wifiManager: WifiManager
    private val responders = mutableListOf<ProbeObservingUdpResponder>()

    @Before
    fun setUp() {
        app = ApplicationProvider.getApplicationContext()
        wifiManager = app.getSystemService(Context.WIFI_SERVICE) as WifiManager
        DiscoveryClient.init(null)
    }

    @After
    fun tearDown() {
        DiscoveryClient.init(null)
        responders.forEach { it.close() }
        responders.clear()
    }

    @Test
    fun discoverTotems_withNonNullContextOverload_succeedsWithoutStackOverflowAndManagesMulticastLock() = runBlocking {
        val lockCountAtProbeReceipt = AtomicInteger(-1)
        val id = UUID.randomUUID().toString()
        val responder = ProbeObservingUdpResponder(
            totemId = id,
            totemName = "KIOSK ROBO",
            httpPort = 8920,
            onProbeReceived = {
                lockCountAtProbeReceipt.compareAndSet(-1, shadowOf(wifiManager).activeLockCount)
            }
        ).also { responders.add(it) }

        assertEquals(0, shadowOf(wifiManager).activeLockCount)

        val found = DiscoveryClient.discoverTotems(
            context = app,
            timeoutMs = 1200,
            discoveryPort = responder.port
        )

        assertEquals(1, found.size)
        assertEquals(id, found.single().totemId)
        assertEquals("KIOSK ROBO", found.single().totemName)
        assertEquals(8920, found.single().httpPort)
        assertEquals(1, lockCountAtProbeReceipt.get())
        assertEquals(0, shadowOf(wifiManager).activeLockCount)
    }

    @Test
    fun discoverTotems_withNonNullContextAndSilentResponder_releasesMulticastLockInFinally() = runBlocking {
        val lockCountAtProbeReceipt = AtomicInteger(-1)
        val responder = ProbeObservingUdpResponder(
            totemId = UUID.randomUUID().toString(),
            totemName = "SILENT ROBO",
            httpPort = 48899,
            silent = true,
            onProbeReceived = {
                lockCountAtProbeReceipt.compareAndSet(-1, shadowOf(wifiManager).activeLockCount)
            }
        ).also { responders.add(it) }

        val found = DiscoveryClient.discoverTotems(
            context = app,
            timeoutMs = 450,
            discoveryPort = responder.port
        )

        assertTrue(found.isEmpty())
        assertEquals(1, lockCountAtProbeReceipt.get())
        assertEquals(0, shadowOf(wifiManager).activeLockCount)
    }

    @Test
    fun discoverTotems_afterInit_usesAppContextAndReleasesMulticastLock() = runBlocking {
        val lockCountAtProbeReceipt = AtomicInteger(-1)
        val id = UUID.randomUUID().toString()
        val responder = ProbeObservingUdpResponder(
            totemId = id,
            totemName = "KIOSK INIT",
            httpPort = 8921,
            onProbeReceived = {
                lockCountAtProbeReceipt.compareAndSet(-1, shadowOf(wifiManager).activeLockCount)
            }
        ).also { responders.add(it) }

        DiscoveryClient.init(app)
        val found = DiscoveryClient.discoverTotems(
            timeoutMs = 1200,
            discoveryPort = responder.port
        )

        assertEquals(1, found.size)
        assertEquals(1, lockCountAtProbeReceipt.get())
        assertEquals(0, shadowOf(wifiManager).activeLockCount)
    }

    private class ProbeObservingUdpResponder(
        private val totemId: String,
        private val totemName: String,
        private val httpPort: Int,
        private val silent: Boolean = false,
        private val onProbeReceived: () -> Unit
    ) : AutoCloseable {
        private val closed = AtomicBoolean(false)
        private val socket = DatagramSocket(null).apply {
            reuseAddress = true
            broadcast = true
            bind(InetSocketAddress("127.0.0.1", 0))
        }
        val port: Int = socket.localPort

        private val thread = Thread({
            val buf = ByteArray(1024)
            while (!closed.get() && !socket.isClosed) {
                try {
                    val packet = DatagramPacket(buf, buf.size)
                    socket.receive(packet)
                    onProbeReceived()
                    if (silent) continue
                    val body = """{"Type":"DISCOVER_RESPONSE","TotemId":"$totemId","TotemName":"$totemName","HttpPort":$httpPort,"Version":"1.0.0"}"""
                    val bytes = body.toByteArray(StandardCharsets.UTF_8)
                    socket.send(DatagramPacket(bytes, bytes.size, packet.socketAddress))
                } catch (_: SocketException) {
                    if (closed.get() || socket.isClosed) break
                } catch (_: Exception) {
                    if (closed.get() || socket.isClosed) break
                }
            }
        }, "ProbeObservingUdpResponder-$port").apply {
            isDaemon = true
            start()
        }

        override fun close() {
            if (closed.compareAndSet(false, true)) {
                runCatching { socket.close() }
                thread.interrupt()
                runCatching { thread.join(500) }
            }
        }
    }
}
