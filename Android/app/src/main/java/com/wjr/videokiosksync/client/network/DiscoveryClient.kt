package com.wjr.videokiosksync.client.network

import android.content.Context
import android.net.wifi.WifiManager
import com.wjr.videokiosksync.client.model.DiscoveredTotem
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.NetworkInterface
import java.net.SocketTimeoutException

object DiscoveryClient {
    const val DEFAULT_DISCOVERY_PORT = 8898
    const val DEFAULT_HTTP_PORT = 8899

    suspend fun discoverTotems(
        context: Context,
        timeoutMs: Int = 2500,
        discoveryPort: Int = DEFAULT_DISCOVERY_PORT
    ): List<DiscoveredTotem> = withContext(Dispatchers.IO) {
        val results = linkedMapOf<String, DiscoveredTotem>()
        val wifi = context.applicationContext.getSystemService(Context.WIFI_SERVICE) as? WifiManager
        val lock = wifi?.createMulticastLock("VksDiscoveryLock")?.apply {
            setReferenceCounted(false)
            try {
                acquire()
            } catch (_: Exception) {
            }
        }

        var socket: DatagramSocket? = null
        try {
            socket = DatagramSocket().apply {
                broadcast = true
                soTimeout = 350
            }

            val probe = "DISCOVER_VIDEOKIOSK".toByteArray(Charsets.UTF_8)
            val targets = getBroadcastAddresses()

            fun sendProbes() {
                for (addr in targets) {
                    try {
                        socket.send(DatagramPacket(probe, probe.size, addr, discoveryPort))
                    } catch (_: Exception) {
                    }
                }
            }

            sendProbes()
            var resent = false
            val start = System.currentTimeMillis()
            val buf = ByteArray(2048)

            while (System.currentTimeMillis() - start < timeoutMs) {
                if (!resent && System.currentTimeMillis() - start >= 700) {
                    resent = true
                    sendProbes()
                }
                try {
                    val packet = DatagramPacket(buf, buf.size)
                    socket.receive(packet)
                    val jsonStr = String(packet.data, 0, packet.length, Charsets.UTF_8)
                    val json = JSONObject(jsonStr)
                    val totemId = json.optString("TotemId")
                    if (totemId.isNotBlank()) {
                        val ip = packet.address?.hostAddress ?: continue
                        val existing = results[totemId]
                        if (existing == null || (existing.ipAddress == "127.0.0.1" && ip != "127.0.0.1")) {
                            results[totemId] = DiscoveredTotem(
                                totemId = totemId,
                                totemName = json.optString("TotemName", ip),
                                ipAddress = ip,
                                httpPort = json.optInt("HttpPort", DEFAULT_HTTP_PORT).let { if (it <= 0) DEFAULT_HTTP_PORT else it },
                                version = json.optString("Version", "")
                            )
                        }
                    }
                } catch (_: SocketTimeoutException) {
                } catch (_: Exception) {
                }
            }
        } catch (_: Exception) {
        } finally {
            try {
                socket?.close()
            } catch (_: Exception) {
            }
            try {
                if (lock?.isHeld == true) lock.release()
            } catch (_: Exception) {
            }
        }

        results.values.toList()
    }

    private fun getBroadcastAddresses(): List<InetAddress> {
        val list = linkedSetOf<InetAddress>()
        try {
            val interfaces = NetworkInterface.getNetworkInterfaces()
            while (interfaces.hasMoreElements()) {
                val ni = interfaces.nextElement()
                if (!ni.isUp || ni.isLoopback) continue
                for (ifAddr in ni.interfaceAddresses) {
                    if (ifAddr.address is Inet4Address) {
                        ifAddr.broadcast?.let { list.add(it) }
                    }
                }
            }
        } catch (_: Exception) {
        }
        try {
            list.add(InetAddress.getByName("255.255.255.255"))
        } catch (_: Exception) {
        }
        return list.toList()
    }
}
