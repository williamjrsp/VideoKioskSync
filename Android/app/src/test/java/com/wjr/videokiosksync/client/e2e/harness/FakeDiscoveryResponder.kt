package com.wjr.videokiosksync.client.e2e.harness

import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.net.SocketException
import java.nio.charset.StandardCharsets
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicBoolean

class FakeDiscoveryResponder(
    val totemId: String,
    @Volatile var totemName: String = "KIOSK TELA1",
    @Volatile var httpPort: Int = 8899,
    val version: String = "1.0.0",
    port: Int = 0
) : AutoCloseable {

    private val lock = Any()
    private val closed = AtomicBoolean(false)
    private val socket: DatagramSocket = DatagramSocket(null).apply {
        reuseAddress = true
        broadcast = true
        bind(InetSocketAddress("0.0.0.0", port))
    }

    val discoveryPort: Int = socket.localPort

    @Volatile
    var respondDelayMs: Long = 0L

    @Volatile
    var dropNextProbes: Int = 0

    @Volatile
    var silentMode: Boolean = false

    @Volatile
    var sendMalformedJsonOnce: Boolean = false

    val receivedProbes: CopyOnWriteArrayList<String> = CopyOnWriteArrayList()

    private val listenerThread: Thread = Thread({ listenLoop() }, "FakeDiscoveryResponder-$discoveryPort").apply {
        isDaemon = true
        start()
    }

    fun updateEndpoint(totemName: String = this.totemName, httpPort: Int = this.httpPort) {
        synchronized(lock) {
            this.totemName = totemName
            this.httpPort = httpPort
        }
    }

    private fun listenLoop() {
        val buf = ByteArray(2048)
        while (!closed.get() && !socket.isClosed) {
            try {
                val packet = DatagramPacket(buf, buf.size)
                socket.receive(packet)
                val payload = String(packet.data, 0, packet.length, StandardCharsets.UTF_8)
                if (!payload.contains("DISCOVER_VIDEOKIOSK", ignoreCase = true)) {
                    continue
                }
                receivedProbes.add(payload)

                if (silentMode) {
                    continue
                }

                val shouldDrop = synchronized(lock) {
                    if (dropNextProbes > 0) {
                        dropNextProbes -= 1
                        true
                    } else {
                        false
                    }
                }
                if (shouldDrop) {
                    continue
                }

                val delay = respondDelayMs
                if (delay > 0L) {
                    Thread.sleep(delay)
                }

                val responseBody = synchronized(lock) {
                    if (sendMalformedJsonOnce) {
                        sendMalformedJsonOnce = false
                        "{malformed_json_payload"
                    } else {
                        buildDiscoveryResponseJson(
                            totemId = totemId,
                            totemName = totemName,
                            httpPort = httpPort,
                            version = version
                        )
                    }
                }
                val bytes = responseBody.toByteArray(StandardCharsets.UTF_8)
                val reply = DatagramPacket(bytes, bytes.size, packet.socketAddress)
                socket.send(reply)
            } catch (_: SocketException) {
                if (closed.get() || socket.isClosed) break
            } catch (_: InterruptedException) {
                break
            } catch (_: Exception) {
                if (closed.get() || socket.isClosed) break
            }
        }
    }

    override fun close() {
        if (closed.compareAndSet(false, true)) {
            try {
                socket.close()
            } catch (_: Exception) {
            }
            listenerThread.interrupt()
            try {
                listenerThread.join(1000)
            } catch (_: InterruptedException) {
                Thread.currentThread().interrupt()
            }
        }
    }

    private fun buildDiscoveryResponseJson(
        totemId: String,
        totemName: String,
        httpPort: Int,
        version: String
    ): String {
        return buildString {
            append('{')
            append("\"Type\":\"DISCOVER_RESPONSE\",")
            append("\"TotemId\":").append(jsonString(totemId)).append(',')
            append("\"TotemName\":").append(jsonString(totemName)).append(',')
            append("\"HttpPort\":").append(httpPort).append(',')
            append("\"Version\":").append(jsonString(version))
            append('}')
        }
    }

    private fun jsonString(value: String): String {
        val sb = StringBuilder(value.length + 2)
        sb.append('"')
        for (ch in value) {
            when (ch) {
                '"' -> sb.append("\\\"")
                '\\' -> sb.append("\\\\")
                '\b' -> sb.append("\\b")
                '\u000C' -> sb.append("\\f")
                '\n' -> sb.append("\\n")
                '\r' -> sb.append("\\r")
                '\t' -> sb.append("\\t")
                else -> {
                    if (ch < ' ') {
                        sb.append(String.format("\\u%04x", ch.code))
                    } else {
                        sb.append(ch)
                    }
                }
            }
        }
        sb.append('"')
        return sb.toString()
    }
}
