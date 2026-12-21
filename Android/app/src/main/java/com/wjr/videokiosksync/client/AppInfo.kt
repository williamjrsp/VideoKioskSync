package com.wjr.videokiosksync.client

object AppInfo {
    const val APP_NAME = "VKS Remote"
    const val APP_VERSION = "1.0"
    const val PROTOCOL_VERSION = "1.0.0"
    const val FOOTER_COPYRIGHT = "WJR 2026"

    const val DEFAULT_HTTP_PORT = 48899
    const val DEFAULT_DISCOVERY_PORT = 48898
    const val SESSION_TIMEOUT_SECONDS = 900
    const val OPERATOR_PRIORITY_GRACE_SECONDS = 60
    const val HEARTBEAT_INTERVAL_MS = 2000L
    const val AVAILABILITY_REFRESH_INTERVAL_MS = 15_000L
    const val RECONNECT_INTERVAL_MS = 10000L
    const val OFFLINE_FAILURE_THRESHOLD = 3
    const val PIN_LENGTH = 4
    const val FIXED_PASSWORD_LENGTH = 8
    const val PIN_TOKEN_VALIDITY_DAYS = 30
    const val FIXED_PASSWORD_TOKEN_VALIDITY_DAYS = 90
    const val TOKEN_VALIDITY_DAYS = FIXED_PASSWORD_TOKEN_VALIDITY_DAYS

    val SUPPORTED_VIDEO_EXTENSIONS = listOf(".mp4", ".m4v", ".wmv", ".avi", ".mov", ".mkv", ".webm")
    val SUPPORTED_IMAGE_EXTENSIONS = listOf(".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp")
    val SUPPORTED_MEDIA_EXTENSIONS = SUPPORTED_VIDEO_EXTENSIONS + SUPPORTED_IMAGE_EXTENSIONS

    fun isImageFile(nameOrPath: String?): Boolean {
        if (nameOrPath.isNullOrBlank()) return false
        val dot = nameOrPath.lastIndexOf('.')
        if (dot < 0) return false
        return SUPPORTED_IMAGE_EXTENSIONS.contains(nameOrPath.substring(dot).lowercase())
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
}
