package com.wjr.videokiosksync.client.network

import com.wjr.videokiosksync.client.AppInfo

data class HostPort(
    val host: String,
    val port: Int
)

object HostPortParser {
    fun parse(input: String, defaultPort: Int = AppInfo.DEFAULT_HTTP_PORT): HostPort? {
        val safeDefaultPort = if (defaultPort in 1..65535) defaultPort else AppInfo.DEFAULT_HTTP_PORT

        var cleaned = input.trim()
        if (cleaned.startsWith("http://", ignoreCase = true)) {
            cleaned = cleaned.substring(7)
        } else if (cleaned.startsWith("https://", ignoreCase = true)) {
            cleaned = cleaned.substring(8)
        }

        val cutIdx = cleaned.indexOfAny(charArrayOf('/', '?', '#'))
        if (cutIdx >= 0) {
            cleaned = cleaned.substring(0, cutIdx)
        }
        if (cleaned.isEmpty() || cleaned.any { it.isWhitespace() }) return null

        if (cleaned.startsWith("[")) {
            val closeIdx = cleaned.indexOf(']')
            if (closeIdx <= 1) return null
            val ip6 = cleaned.substring(1, closeIdx)
            if (ip6.isEmpty() || ip6.contains('[')) return null

            val rest = cleaned.substring(closeIdx + 1)
            if (rest.isEmpty()) return HostPort(ip6, safeDefaultPort)
            if (!rest.startsWith(":")) return null

            val port = parsePort(rest.substring(1)) ?: return null
            return HostPort(ip6, port)
        }

        if (cleaned.contains('[') || cleaned.contains(']')) return null

        val firstColon = cleaned.indexOf(':')
        val lastColon = cleaned.lastIndexOf(':')
        if (firstColon >= 0 && firstColon == lastColon) {
            if (firstColon == 0) return null
            val hostPart = cleaned.substring(0, lastColon)
            val portPart = cleaned.substring(lastColon + 1)
            if (hostPart.isEmpty()) return null
            val port = parsePort(portPart) ?: return null
            return HostPort(hostPart, port)
        }

        return HostPort(cleaned, safeDefaultPort)
    }

    private fun parsePort(portStr: String): Int? {
        if (portStr.isEmpty() || !portStr.all { it in '0'..'9' }) return null
        val port = portStr.toIntOrNull() ?: return null
        return if (port in 1..65535) port else null
    }
}
