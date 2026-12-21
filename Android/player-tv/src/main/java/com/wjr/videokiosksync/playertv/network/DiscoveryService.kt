package com.wjr.videokiosksync.playertv.network

import android.content.Context
import android.net.wifi.WifiManager
import com.wjr.videokiosksync.playertv.AppInfo
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.util.Timer
import java.util.TimerTask

class DiscoveryService(
    private val config: PlayerConfig,
    private val context: Context? = null
) {
    private val lock = Any()
    @Volatile private var running = false
    private var socket: DatagramSocket? = null
    private var listenThread: Thread? = null
    private var beaconTimer: Timer? = null
    private var multicastLock: WifiManager.MulticastLock? = null

    fun start(): Boolean {
        synchronized(lock) {
            if (running) return true
            try {
                acquireMulticastLock()
                val ds = DatagramSocket(null).apply {
                    reuseAddress = true
                    broadcast = true
                    bind(InetSocketAddress(InetAddress.getByName("0.0.0.0"), config.discoveryPort))
                }
                socket = ds
                running = true

                listenThread = Thread({ listenLoop() }, "VKS_TV_DiscoveryListen").apply {
                    isDaemon = true
                    start()
                }
                beaconTimer = Timer("VKS_TV_DiscoveryBeacon", true).apply {
                    scheduleAtFixedRate(object : TimerTask() {
                        override fun run() {
                            sendBeaconNow()
                        }
                    }, 300L, 15000L)
                }
                return true
            } catch (_: Exception) {
                stop()
                return false
            }
        }
    }

    fun sendBeaconNow() {
        val ds = socket
        if (!running || ds == null) return
        try {
            val payload = buildMessage("DISCOVER_BEACON").toByteArray(Charsets.UTF_8)
            val targets = AppInfo.getLanBroadcastAddresses(includeLoopback = false)
            for (ip in targets) {
                try {
                    ds.send(DatagramPacket(payload, payload.size, ip, config.discoveryPort))
                } catch (_: Exception) {
                }
            }
        } catch (_: Exception) {
        }
    }

    private fun listenLoop() {
        val buf = ByteArray(2048)
        while (running) {
            try {
                val ds = socket ?: break
                val pkt = DatagramPacket(buf, buf.size)
                ds.receive(pkt)
                val msg = String(pkt.data, 0, pkt.length, Charsets.UTF_8)
                if (msg.contains("DISCOVER_VIDEOKIOSK", ignoreCase = true)) {
                    val resp = buildMessage("DISCOVER_RESPONSE").toByteArray(Charsets.UTF_8)
                    ds.send(DatagramPacket(resp, resp.size, pkt.address, pkt.port))
                }
            } catch (_: Exception) {
                if (!running) break
                try {
                    Thread.sleep(150)
                } catch (_: InterruptedException) {
                    break
                }
            }
        }
    }

    private fun buildMessage(type: String): String {
        return JSONObject().apply {
            put("Type", type)
            put("TotemId", config.totemId)
            put("TotemName", config.totemName)
            put("HttpPort", config.effectiveHttpPort)
            put("Version", AppInfo.VERSION)
            if (config.runtimeCertFingerprint.isNotBlank()) {
                put("CertFingerprint", config.runtimeCertFingerprint)
            }
        }.toString()
    }

    private fun acquireMulticastLock() {
        try {
            val wifi = context?.applicationContext?.getSystemService(Context.WIFI_SERVICE) as? WifiManager ?: return
            if (multicastLock == null) {
                multicastLock = wifi.createMulticastLock("VKS_Player_TV_Discovery").apply {
                    setReferenceCounted(false)
                }
            }
            if (multicastLock?.isHeld == false) {
                multicastLock?.acquire()
            }
        } catch (_: Exception) {
        }
    }

    fun stop() {
        synchronized(lock) {
            running = false
            try { beaconTimer?.cancel() } catch (_: Exception) {}
            beaconTimer = null
            try { socket?.close() } catch (_: Exception) {}
            socket = null
            try {
                if (multicastLock?.isHeld == true) multicastLock?.release()
            } catch (_: Exception) {}
            multicastLock = null
        }
    }
}
