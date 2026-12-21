package com.wjr.videokiosksync.playertv

import java.net.Inet4Address
import java.net.NetworkInterface

object AppInfo {
    const val PRODUCT_NAME = "VideoKioskSync"
    const val PLAYER_TITLE = "VideoKioskSync Player TV"
    const val VERSION = "1.0.0"
    const val DISPLAY_VERSION = "v1.0"

    const val DEFAULT_HTTP_PORT = 48899
    const val DEFAULT_DISCOVERY_PORT = 48898
    const val SESSION_TIMEOUT_SECONDS = 900
    const val OPERATOR_PRIORITY_GRACE_SECONDS = 60
    const val CONNECTION_LIVENESS_TIMEOUT_SECONDS = 30
    const val HEARTBEAT_INTERVAL_SECONDS = 1
    const val PIN_LENGTH = 4
    const val FIXED_PASSWORD_LENGTH = 8
    const val PIN_TOKEN_VALIDITY_DAYS = 30
    const val FIXED_PASSWORD_TOKEN_VALIDITY_DAYS = 90
    const val TOKEN_VALIDITY_DAYS = FIXED_PASSWORD_TOKEN_VALIDITY_DAYS
    const val MAX_CONCURRENT_CONNECTIONS = 3

    val SUPPORTED_VIDEO_EXTENSIONS = setOf(".mp4", ".m4v", ".wmv", ".avi", ".mov", ".mkv", ".webm")
    val SUPPORTED_IMAGE_EXTENSIONS = setOf(".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp")
    val SUPPORTED_MEDIA_EXTENSIONS = SUPPORTED_VIDEO_EXTENSIONS + SUPPORTED_IMAGE_EXTENSIONS

    fun isImageFile(path: String?): Boolean {
        if (path.isNullOrBlank()) return false
        val dot = path.lastIndexOf('.')
        if (dot < 0) return false
        val ext = path.substring(dot).lowercase()
        return SUPPORTED_IMAGE_EXTENSIONS.contains(ext)
    }

    fun isMediaFile(path: String?): Boolean {
        if (path.isNullOrBlank()) return false
        val dot = path.lastIndexOf('.')
        if (dot < 0) return false
        val ext = path.substring(dot).lowercase()
        return SUPPORTED_MEDIA_EXTENSIONS.contains(ext)
    }

    fun isValidFourDigitPin(pin: String?): Boolean {
        if (pin.isNullOrEmpty() || pin.length != PIN_LENGTH) return false
        if (!pin.all { it.isDigit() }) return false
        if (pin.all { it == pin[0] }) return false

        var asc = true
        var desc = true
        for (i in 1 until pin.length) {
            if (pin[i] - pin[i - 1] != 1) asc = false
            if (pin[i - 1] - pin[i] != 1) desc = false
        }
        return !asc && !desc
    }

    fun isValidFixedPassword(password: String?): Pair<Boolean, String?> {
        if (password.isNullOrBlank()) {
            return false to "A senha fixa deve ter exatamente $FIXED_PASSWORD_LENGTH dígitos numéricos."
        }
        val clean = password.trim()
        if (clean.length != FIXED_PASSWORD_LENGTH || !clean.all { it.isDigit() }) {
            return false to "A senha fixa deve conter exatamente $FIXED_PASSWORD_LENGTH dígitos numéricos (0-9)."
        }
        if (clean.all { it == clean[0] }) {
            return false to "Senha muito fraca: não use todos os dígitos iguais."
        }
        var asc = true
        var desc = true
        for (i in 1 until clean.length) {
            if (clean[i] - clean[i - 1] != 1) asc = false
            if (clean[i - 1] - clean[i] != 1) desc = false
        }
        if (asc || desc) {
            return false to "Senha muito fraca: não use sequências numéricas (ex.: 12345678)."
        }
        if (clean.substring(0, 2) == clean.substring(2, 4) &&
            clean.substring(2, 4) == clean.substring(4, 6) &&
            clean.substring(4, 6) == clean.substring(6, 8)
        ) {
            return false to "Senha muito fraca: não use blocos repetidos (ex.: 12121212)."
        }
        if (clean[0] == clean[1] && clean[2] == clean[3] && clean[4] == clean[5] && clean[6] == clean[7]) {
            return false to "Senha muito fraca: não use pares repetidos (ex.: 11223344)."
        }
        return true to null
    }

    fun getLocalLanIpAddress(): String {
        try {
            val interfaces = NetworkInterface.getNetworkInterfaces() ?: return "127.0.0.1"
            for (ni in interfaces) {
                if (!ni.isUp || ni.isLoopback) continue
                for (addr in ni.inetAddresses) {
                    if (addr is Inet4Address && !addr.isLoopbackAddress) {
                        val ip = addr.hostAddress
                        if (!ip.isNullOrBlank()) return ip
                    }
                }
            }
        } catch (_: Exception) {
        }
        return "127.0.0.1"
    }

    fun getLanBroadcastAddresses(includeLoopback: Boolean = false): List<java.net.InetAddress> {
        val targets = mutableListOf<java.net.InetAddress>()
        val seen = hashSetOf<String>()
        try {
            val interfaces = NetworkInterface.getNetworkInterfaces()
            if (interfaces != null) {
                for (ni in interfaces) {
                    if (!ni.isUp || ni.isLoopback) continue
                    for (ia in ni.interfaceAddresses) {
                        val addr = ia.address
                        val bcast = ia.broadcast
                        if (addr is Inet4Address && !addr.isLoopbackAddress && bcast != null) {
                            val key = bcast.hostAddress ?: continue
                            if (seen.add(key)) targets.add(bcast)
                        }
                    }
                }
            }
            val globalBcast = java.net.InetAddress.getByName("255.255.255.255")
            if (seen.add(globalBcast.hostAddress!!)) targets.add(globalBcast)
            if (includeLoopback) {
                val loop = java.net.InetAddress.getByName("127.0.0.1")
                if (seen.add(loop.hostAddress!!)) targets.add(loop)
            }
        } catch (_: Exception) {
        }
        return targets
    }
}
