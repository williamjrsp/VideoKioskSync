package com.wjr.videokiosksync.client.unit

import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.network.DiscoveryClient
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.net.SocketException
import java.nio.charset.StandardCharsets
import java.util.UUID
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicBoolean

class DiscoveryClientTest {

    private val responders = mutableListOf<LocalUdpResponder>()

    @After
    fun tearDown() {
        responders.forEach { it.close() }
        responders.clear()
    }

    @Test
    fun parseDiscoveryResponse_parsesValidResponseAndBeaconAndAppliesFallbacks() {
        val responseJson = """{"Type":"DISCOVER_RESPONSE","TotemId":"id-1","TotemName":"Totem A","HttpPort":8905,"Version":"1.0.0"}"""
        val parsed = DiscoveryClient.parseDiscoveryResponse(responseJson, "192.168.1.20")
        assertNotNull(parsed)
        assertEquals("id-1", parsed!!.totemId)
        assertEquals("Totem A", parsed.totemName)
        assertEquals("192.168.1.20", parsed.ipAddress)
        assertEquals(8905, parsed.httpPort)
        assertEquals("1.0.0", parsed.version)

        val beaconFallbackJson = """{"Type":"DISCOVER_BEACON","TotemId":"id-2","TotemName":"","HttpPort":0}"""
        val beacon = DiscoveryClient.parseDiscoveryResponse(beaconFallbackJson, "192.168.1.30")
        assertNotNull(beacon)
        assertEquals("192.168.1.30", beacon!!.totemName)
        assertEquals(AppInfo.DEFAULT_HTTP_PORT, beacon.httpPort)
        assertEquals("", beacon.version)
    }

    @Test
    fun parseDiscoveryResponse_rejectsMalformedOrMissingTotemId() {
        assertNull(DiscoveryClient.parseDiscoveryResponse("", "192.168.1.10"))
        assertNull(DiscoveryClient.parseDiscoveryResponse("{invalid-json", "192.168.1.10"))
        assertNull(DiscoveryClient.parseDiscoveryResponse("""{"Type":"DISCOVER_RESPONSE"}""", "192.168.1.10"))
        assertNull(DiscoveryClient.parseDiscoveryResponse("""{"Type":"DISCOVER_RESPONSE","TotemId":"  "}""", "192.168.1.10"))
    }

    @Test
    fun getBroadcastAddresses_includesBroadcastAndOptionalLoopback() {
        val withLoopback = DiscoveryClient.getBroadcastAddresses(includeLoopback = true).map { it.hostAddress }
        assertTrue(withLoopback.contains("255.255.255.255"))
        assertTrue(withLoopback.contains("127.0.0.1"))

        val withoutLoopback = DiscoveryClient.getBroadcastAddresses(includeLoopback = false).map { it.hostAddress }
        assertTrue(withoutLoopback.contains("255.255.255.255"))
        assertTrue(!withoutLoopback.contains("127.0.0.1"))
    }

    @Test
    fun discoverTotems_withoutContext_receivesLocalUdpResponseAndVerifiesProbe() = runBlocking {
        val id = UUID.randomUUID().toString()
        val responder = track(LocalUdpResponder(totemId = id, totemName = "KIOSK UDP", httpPort = 8911))

        val found = DiscoveryClient.discoverTotems(timeoutMs = 1200, discoveryPort = responder.port)

        assertEquals(1, found.size)
        val item = found.single()
        assertEquals(id, item.totemId)
        assertEquals("KIOSK UDP", item.totemName)
        assertEquals(8911, item.httpPort)
        assertEquals("1.0.0", item.version)
        assertTrue(responder.receivedPayloads.any { it == "DISCOVER_VIDEOKIOSK" })
    }

    @Test
    fun discoverTotems_recoversFromMalformedFirstReplyVia700msRetryBurst() = runBlocking {
        val id = UUID.randomUUID().toString()
        val responder = track(LocalUdpResponder(totemId = id, totemName = "KIOSK RETRY", httpPort = 8912))
        responder.malformedFirstReply = true

        val found = DiscoveryClient.discoverTotems(timeoutMs = 1500, discoveryPort = responder.port)

        assertEquals(1, found.size)
        assertEquals(id, found.single().totemId)
        assertTrue("Expected retry burst after 700ms", responder.receivedPayloads.size >= 2)
    }

    @Test
    fun discoverTotems_deduplicatesCaseInsensitiveTotemId() = runBlocking {
        val lowerId = "ab12cd34-ef56-4789-abcd-001122334455"
        val responder = track(LocalUdpResponder(totemId = lowerId, totemName = "KIOSK DUP", httpPort = 8913))
        responder.alternateCaseEveryReply = true

        val found = DiscoveryClient.discoverTotems(timeoutMs = 1200, discoveryPort = responder.port)

        assertEquals(1, found.size)
    }

    @Test
    fun findTotemByUuid_matchesCaseInsensitivelyAndReturnsNullOnMismatch() = runBlocking {
        val mixedId = "A1b2C3d4-E5f6-4789-AbCd-1234567890Ef"
        val responder = track(LocalUdpResponder(totemId = mixedId, totemName = "KIOSK UUID", httpPort = 8914))

        val matched = DiscoveryClient.findTotemByUuid(
            totemId = mixedId.lowercase(),
            timeoutMs = 1200,
            discoveryPort = responder.port
        )
        assertNotNull(matched)
        assertEquals(mixedId, matched!!.totemId)
        assertEquals(8914, matched.httpPort)

        val missing = DiscoveryClient.findTotemByUuid(
            totemId = UUID.randomUUID().toString(),
            timeoutMs = 450,
            discoveryPort = responder.port
        )
        assertNull(missing)
    }

    @Test
    fun discoverTotems_silentResponder_returnsEmptyListWithoutThrowing() = runBlocking {
        val responder = track(LocalUdpResponder(totemId = UUID.randomUUID().toString(), totemName = "SILENT", httpPort = 48899))
        responder.silent = true

        val found = DiscoveryClient.discoverTotems(timeoutMs = 450, discoveryPort = responder.port)

        assertTrue(found.isEmpty())
    }

    private fun track(responder: LocalUdpResponder): LocalUdpResponder {
        responders.add(responder)
        return responder
    }

    private class LocalUdpResponder(
        private val totemId: String,
        private val totemName: String,
        private val httpPort: Int
    ) : AutoCloseable {
        private val closed = AtomicBoolean(false)
        private val socket = DatagramSocket(null).apply {
            reuseAddress = true
            broadcast = true
            bind(InetSocketAddress("127.0.0.1", 0))
        }
        val port: Int = socket.localPort
        val receivedPayloads = CopyOnWriteArrayList<String>()

        @Volatile
        var silent: Boolean = false

        @Volatile
        var malformedFirstReply: Boolean = false

        @Volatile
        var alternateCaseEveryReply: Boolean = false

        private var replyCounter = 0

        private val thread = Thread({
            val buf = ByteArray(1024)
            while (!closed.get() && !socket.isClosed) {
                try {
                    val packet = DatagramPacket(buf, buf.size)
                    socket.receive(packet)
                    val msg = String(packet.data, 0, packet.length, StandardCharsets.UTF_8)
                    receivedPayloads.add(msg)
                    if (silent) continue

                    val body = if (malformedFirstReply) {
                        malformedFirstReply = false
                        "{bad-json"
                    } else {
                        val idToSend = if (alternateCaseEveryReply && (replyCounter % 2 == 1)) {
                            totemId.uppercase()
                        } else {
                            totemId
                        }
                        replyCounter++
                        """{"Type":"DISCOVER_RESPONSE","TotemId":"$idToSend","TotemName":"$totemName","HttpPort":$httpPort,"Version":"1.0.0"}"""
                    }
                    val bytes = body.toByteArray(StandardCharsets.UTF_8)
                    socket.send(DatagramPacket(bytes, bytes.size, packet.socketAddress))
                } catch (_: SocketException) {
                    if (closed.get() || socket.isClosed) break
                } catch (_: Exception) {
                    if (closed.get() || socket.isClosed) break
                }
            }
        }, "LocalUdpResponder-$port").apply {
            isDaemon = true
            start()
        }

        override fun close() {
            if (closed.compareAndSet(false, true)) {
                try {
                    socket.close()
                } catch (_: Exception) {
                }
                thread.interrupt()
                try {
                    thread.join(500)
                } catch (_: InterruptedException) {
                    Thread.currentThread().interrupt()
                }
            }
        }
    }
}
