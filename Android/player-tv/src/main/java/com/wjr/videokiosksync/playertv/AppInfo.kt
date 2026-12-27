package com.wjr.videokiosksync.playertv

import java.net.Inet4Address
import java.net.NetworkInterface

object AppInfo {
    const val PRODUCT_NAME = "VideoKioskSync"
    const val PLAYER_TITLE = "VideoKioskSync Player TV"
    const val VERSION = "1.1.5.271226"
    const val DISPLAY_VERSION = "v1.1.5.1226"

    const val DEFAULT_HTTP_PORT = 48899
    const val DEFAULT_DISCOVERY_PORT = 48898
    const val SESSION_TIMEOUT_SECONDS = 900
    const val OPERATOR_PRIORITY_GRACE_SECONDS = 60
    const val CONNECTION_LIVENESS_TIMEOUT_SECONDS = 30
    const val HEARTBEAT_INTERVAL_SECONDS = 1
    const val PIN_LENGTH = 4
    const val FIXED_PASSWORD_MIN_LENGTH = 6
    const val FIXED_PASSWORD_MAX_LENGTH = 12
    const val FIXED_PASSWORD_LENGTH = FIXED_PASSWORD_MAX_LENGTH
    const val MIN_IMAGE_DURATION_SECONDS = 5
    const val MAX_IMAGE_DURATION_SECONDS = 45
    const val UPLOAD_MIN_FREE_BYTES = 256L * 1024L * 1024L
    const val PIN_TOKEN_VALIDITY_DAYS = 30
    const val FIXED_PASSWORD_TOKEN_VALIDITY_DAYS = 90
    const val TOKEN_VALIDITY_DAYS = FIXED_PASSWORD_TOKEN_VALIDITY_DAYS
    const val MAX_CONCURRENT_CONNECTIONS = 3

    val PROCESS_INSTANCE_ID: String = java.util.UUID.randomUUID().toString().replace("-", "")
    private val processStartMs: Long = System.currentTimeMillis()
    val uptimeSeconds: Long
        get() = ((System.currentTimeMillis() - processStartMs) / 1000L).coerceAtLeast(0L)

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
        if (password.isNullOrEmpty()) {
            return false to "Informe uma senha fixa de $FIXED_PASSWORD_MIN_LENGTH a $FIXED_PASSWORD_MAX_LENGTH caracteres."
        }
        val p = password.trim()
        if (p.length < FIXED_PASSWORD_MIN_LENGTH || p.length > FIXED_PASSWORD_MAX_LENGTH) {
            return false to "A senha deve ter entre $FIXED_PASSWORD_MIN_LENGTH e $FIXED_PASSWORD_MAX_LENGTH caracteres."
        }
        val allowedSymbols = "@#\$%_-=!.*+?&"
        for (c in p) {
            val isAsciiLetter = (c in 'a'..'z') || (c in 'A'..'Z')
            val isDigit = c in '0'..'9'
            val isAllowedSymbol = allowedSymbols.indexOf(c) >= 0
            if (!isAsciiLetter && !isDigit && !isAllowedSymbol) {
                return false to "Use apenas letras, números e caracteres especiais permitidos (@#\$%_-=!.*+?&)."
            }
        }
        if (p.all { it.lowercaseChar() == p[0].lowercaseChar() }) {
            return false to "Senha muito frágil: não use todos os caracteres iguais."
        }
        for (i in 0..p.length - 3) {
            val c0 = p[i].lowercaseChar()
            val c1 = p[i + 1].lowercaseChar()
            val c2 = p[i + 2].lowercaseChar()
            val allDigits = c0.isDigit() && c1.isDigit() && c2.isDigit()
            val allLetters = (c0 in 'a'..'z') && (c1 in 'a'..'z') && (c2 in 'a'..'z')
            if (allDigits || allLetters) {
                if ((c1 == c0 + 1 && c2 == c1 + 1) || (c1 == c0 - 1 && c2 == c1 - 1)) {
                    return false to "A senha não pode conter mais de 2 números ou letras sequenciais (ex.: 123, abc)."
                }
            }
        }
        for (period in 1..p.length / 2) {
            if (p.length % period != 0) continue
            var repeating = true
            for (i in period until p.length) {
                if (p[i].lowercaseChar() != p[i % period].lowercaseChar()) {
                    repeating = false
                    break
                }
            }
            if (repeating) {
                return false to "Senha muito frágil: não use padrões ou blocos repetidos (ex.: 12121212)."
            }
        }
        if (p.length % 2 == 0) {
            var allPairs = true
            var i = 0
            while (i < p.length) {
                if (p[i].lowercaseChar() != p[i + 1].lowercaseChar()) {
                    allPairs = false
                    break
                }
                i += 2
            }
            if (allPairs) {
                return false to "Senha muito frágil: não use apenas pares de caracteres repetidos (ex.: 11223344)."
            }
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
