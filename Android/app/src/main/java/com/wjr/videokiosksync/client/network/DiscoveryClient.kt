package com.wjr.videokiosksync.client.network

import android.content.Context
import android.net.wifi.WifiManager
import com.wjr.videokiosksync.client.AppInfo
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
import java.util.Locale

object DiscoveryClient {
    const val DEFAULT_DISCOVERY_PORT = AppInfo.DEFAULT_DISCOVERY_PORT
    const val DEFAULT_HTTP_PORT = AppInfo.DEFAULT_HTTP_PORT

    @Volatile
    private var appContext: Context? = null

    fun init(context: Context?) {
        appContext = context?.applicationContext ?: context
    }

    suspend fun discoverTotems(
        context: Context,
        timeoutMs: Int = 2500,
        discoveryPort: Int = DEFAULT_DISCOVERY_PORT
    ): List<DiscoveredTotem> = discoverTotemsInternal(
        timeoutMs = timeoutMs,
        discoveryPort = discoveryPort,
        context = context
    )

    suspend fun discoverTotems(
        timeoutMs: Int = 2500,
        discoveryPort: Int = DEFAULT_DISCOVERY_PORT,
        context: Context? = appContext
    ): List<DiscoveredTotem> = discoverTotemsInternal(
        timeoutMs = timeoutMs,
        discoveryPort = discoveryPort,
        context = context
    )

    private suspend fun discoverTotemsInternal(
        timeoutMs: Int,
        discoveryPort: Int,
        context: Context?
    ): List<DiscoveredTotem> = withContext(Dispatchers.IO) {
        val results = linkedMapOf<String, DiscoveredTotem>()
        val targetPort = if (discoveryPort > 0) discoveryPort else DEFAULT_DISCOVERY_PORT
        val effectiveTimeoutMs = timeoutMs.coerceAtLeast(100)

        val lock = try {
            val wifi = (context?.applicationContext ?: context)?.getSystemService(Context.WIFI_SERVICE) as? WifiManager
            wifi?.createMulticastLock("VksDiscoveryLock")?.apply {
                setReferenceCounted(false)
                acquire()
            }
        } catch (_: Exception) {
            null
        }

        var socket: DatagramSocket? = null
        try {
            socket = DatagramSocket().apply {
                broadcast = true
                soTimeout = 350
            }

            val probe = "DISCOVER_VIDEOKIOSK".toByteArray(Charsets.UTF_8)
            val targets = getBroadcastAddresses(includeLoopback = true)

            fun sendProbes() {
                for (addr in targets) {
                    try {
                        socket.send(DatagramPacket(probe, probe.size, addr, targetPort))
                    } catch (_: Exception) {
                    }
                }
            }

            sendProbes()
            var resent = false
            val start = System.currentTimeMillis()
            val buf = ByteArray(2048)

            while (System.currentTimeMillis() - start < effectiveTimeoutMs) {
                if (!resent && System.currentTimeMillis() - start >= 700) {
                    resent = true
                    sendProbes()
                }
                try {
                    val packet = DatagramPacket(buf, buf.size)
                    socket.receive(packet)
                    val jsonStr = String(packet.data, 0, packet.length, Charsets.UTF_8)
                    val ip = packet.address?.hostAddress ?: continue
                    val parsed = parseDiscoveryResponse(jsonStr, ip) ?: continue
                    val key = parsed.totemId.lowercase(Locale.ROOT)
                    val existing = results[key]
                    if (existing == null) {
                        results[key] = parsed.copy(candidateIps = listOf(ip))
                    } else {
                        val merged = if (existing.candidateIps.contains(ip)) existing.candidateIps else existing.candidateIps + ip
                        val preferredIp = if (existing.ipAddress == "127.0.0.1" && ip != "127.0.0.1") ip else existing.ipAddress
                        results[key] = existing.copy(ipAddress = preferredIp, candidateIps = merged)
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

        results.values.map { item ->
            if (item.candidateIps.size > 1) {
                val best = selectBestReachableIp(item.candidateIps, item.httpPort)
                if (!best.isNullOrBlank()) item.copy(ipAddress = best) else item
            } else {
                item
            }
        }
    }

    private fun selectBestReachableIp(candidates: List<String>, port: Int): String? {
        if (candidates.isEmpty() || port <= 0) return candidates.firstOrNull()
        val ordered = candidates.filter { it.isNotBlank() && it != "127.0.0.1" } +
            candidates.filter { it == "127.0.0.1" }
        for (ip in ordered) {
            if (canTcpConnect(ip, port, 350)) return ip
        }
        return ordered.firstOrNull()
    }

    private fun canTcpConnect(ip: String, port: Int, timeoutMs: Int): Boolean {
        return try {
            java.net.Socket().use { sock ->
                sock.connect(java.net.InetSocketAddress(ip, port), timeoutMs)
                true
            }
        } catch (_: Exception) {
            false
        }
    }

    suspend fun findTotemByUuid(
        totemId: String,
        timeoutMs: Int = 3000,
        discoveryPort: Int = DEFAULT_DISCOVERY_PORT,
        context: Context? = appContext
    ): DiscoveredTotem? {
        if (totemId.isBlank()) return null
        val found = discoverTotemsInternal(
            timeoutMs = timeoutMs,
            discoveryPort = discoveryPort,
            context = context
        )
        return found.firstOrNull { it.totemId.equals(totemId, ignoreCase = true) }
    }

    fun parseDiscoveryResponse(json: String, senderIp: String): DiscoveredTotem? {
        if (json.isBlank()) return null
        return try {
            val obj = JSONObject(json)
            val totemId = optNonBlank(obj, "TotemId") ?: return null
            val totemName = optNonBlank(obj, "TotemName") ?: senderIp
            val rawPort = obj.optInt("HttpPort", DEFAULT_HTTP_PORT)
            val httpPort = if (rawPort > 0) rawPort else DEFAULT_HTTP_PORT
            val version = optNonBlank(obj, "Version") ?: ""
            DiscoveredTotem(
                totemId = totemId,
                totemName = totemName,
                ipAddress = senderIp,
                httpPort = httpPort,
                version = version
            )
        } catch (_: Exception) {
            null
        }
    }

    fun getBroadcastAddresses(includeLoopback: Boolean = true): List<InetAddress> {
        val list = linkedSetOf<InetAddress>()
        try {
            val interfaces = NetworkInterface.getNetworkInterfaces()
            while (interfaces != null && interfaces.hasMoreElements()) {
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
        if (includeLoopback) {
            try {
                list.add(InetAddress.getByName("127.0.0.1"))
            } catch (_: Exception) {
            }
        }
        return list.toList()
    }

    private fun optNonBlank(obj: JSONObject, key: String): String? {
        if (obj.isNull(key)) return null
        return obj.optString(key, "").trim().takeIf { it.isNotEmpty() }
    }
}
