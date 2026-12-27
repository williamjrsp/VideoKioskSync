package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.AppInfo
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.model.PairedClientInfo
import com.wjr.videokiosksync.playertv.model.TrustedClientSummary
import java.security.MessageDigest
import java.security.SecureRandom
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone
import java.util.concurrent.CopyOnWriteArrayList
import javax.crypto.Mac
import javax.crypto.SecretKeyFactory
import javax.crypto.spec.PBEKeySpec
import javax.crypto.spec.SecretKeySpec
import kotlin.math.ceil
import kotlin.math.max
import kotlin.math.min

class PairingService(private val config: PlayerConfig) {
    private data class FailureTracker(
        var count: Int = 0,
        var lockedUntilMs: Long = 0L
    )

    companion object {
        private const val PIN_TTL_MS = 10 * 60 * 1000L
        private const val MAX_IP_FAILURES = 5
        private const val MAX_GLOBAL_FAILURES = 30
        private const val LOCKOUT_DURATION_MS = 120_000L
        private const val PBKDF2_ITERATIONS = 100_000
        private const val PBKDF2_KEY_BITS = 256
        private const val PBKDF2_PREFIX = "pbkdf2$"
        private const val TOKEN_HASH_PREFIX = "sha256:"
        private const val DAY_MS = 86_400_000L
    }

    private val lock = Any()
    private val random = SecureRandom()
    private var currentPin: String = ""
    private var pinGeneratedAtMs: Long = 0L
    private val pinListeners = CopyOnWriteArrayList<(String) -> Unit>()

    private val ipFailures = HashMap<String, FailureTracker>()
    private var globalFailureCount = 0
    private var globalLockedUntilMs = 0L

    init {
        generateNewPin()
    }

    fun addPinChangedListener(listener: (String) -> Unit) {
        pinListeners.add(listener)
    }

    fun removePinChangedListener(listener: (String) -> Unit) {
        pinListeners.remove(listener)
    }

    fun getCurrentPin(): String {
        synchronized(lock) {
            val nowMs = System.currentTimeMillis()
            if (!AppInfo.isValidFourDigitPin(currentPin) || (nowMs - pinGeneratedAtMs) >= PIN_TTL_MS) {
                generateNewPin()
            }
            return currentPin
        }
    }

    fun generateNewPin(): String {
        synchronized(lock) {
            var candidate: String
            while (true) {
                val code = random.nextInt(10000)
                val formatted = String.format(Locale.US, "%04d", code)
                if (AppInfo.isValidFourDigitPin(formatted)) {
                    candidate = formatted
                    break
                }
            }
            currentPin = candidate
            pinGeneratedAtMs = System.currentTimeMillis()
            for (listener in pinListeners) {
                try {
                    listener(currentPin)
                } catch (_: Exception) {
                }
            }
            return currentPin
        }
    }

    fun validatePinAndPair(
        pin: String?,
        clientName: String?,
        remoteIp: String = ""
    ): Triple<Boolean, String?, String?> {
        synchronized(lock) {
            val nowMs = System.currentTimeMillis()
            checkRateLimit(remoteIp, nowMs)?.let { return Triple(false, null, it) }

            if (pin.isNullOrBlank()) {
                return Triple(false, null, "PIN não fornecido.")
            }

            val activePin = getCurrentPin()
            if (!constantTimeEqualsAscii(pin.trim(), activePin)) {
                recordFailure(remoteIp, nowMs)
                return Triple(false, null, "PIN inválido ou desatualizado.")
            }

            resetIpFailure(remoteIp)
            val token = issueToken(clientName, pairedViaPin = true, remoteIp = remoteIp)
            generateNewPin()
            return Triple(true, token, null)
        }
    }

    fun setFixedPassword(password: String?): Pair<Boolean, String?> {
        val (ok, err) = AppInfo.isValidFixedPassword(password)
        if (!ok) return false to err
        synchronized(lock) {
            config.fixedPasswordHash = hashPassword(password!!.trim())
            config.save()
            return true to null
        }
    }

    fun validateFixedPasswordAndPair(
        password: String?,
        clientName: String?,
        remoteIp: String = ""
    ): Triple<Boolean, String?, String?> {
        synchronized(lock) {
            val nowMs = System.currentTimeMillis()
            checkRateLimit(remoteIp, nowMs)?.let { return Triple(false, null, it) }

            if (!config.hasFixedPassword) {
                return Triple(false, null, "Nenhuma senha fixa configurada neste Totem. Use o PIN de 4 dígitos.")
            }
            if (password.isNullOrBlank()) {
                return Triple(false, null, "Senha fixa não fornecida.")
            }

            val cleanPassword = password.trim()
            if (!verifyPassword(cleanPassword, config.fixedPasswordHash)) {
                recordFailure(remoteIp, nowMs)
                return Triple(false, null, "Senha fixa incorreta.")
            }

            if (!config.fixedPasswordHash.startsWith(PBKDF2_PREFIX)) {
                config.fixedPasswordHash = hashPassword(cleanPassword)
                config.save()
            }

            resetIpFailure(remoteIp)
            val token = issueToken(clientName, pairedViaPin = false, remoteIp = remoteIp)
            return Triple(true, token, null)
        }
    }

    fun renewTokenWithFixedPassword(
        token: String?,
        password: String?,
        remoteIp: String = ""
    ): Triple<Boolean, String?, String?> {
        synchronized(lock) {
            val nowMs = System.currentTimeMillis()
            checkRateLimit(remoteIp, nowMs)?.let { return Triple(false, null, it) }

            if (token.isNullOrBlank()) {
                return Triple(false, null, "Token não informado.")
            }
            if (!config.hasFixedPassword) {
                return Triple(false, null, "Nenhuma senha fixa configurada neste Totem.")
            }
            if (password.isNullOrBlank()) {
                return Triple(false, null, "Senha fixa não fornecida.")
            }

            val cleanPassword = password.trim()
            if (!verifyPassword(cleanPassword, config.fixedPasswordHash)) {
                recordFailure(remoteIp, nowMs)
                return Triple(false, null, "Senha fixa incorreta.")
            }

            if (!config.fixedPasswordHash.startsWith(PBKDF2_PREFIX)) {
                config.fixedPasswordHash = hashPassword(cleanPassword)
                config.save()
            }

            val list = loadActiveClients(saveIfModified = true)
            val idx = list.indexOfFirst { matchesStoredToken(token, it.token) }
            if (idx < 0) {
                return Triple(false, null, "Dispositivo não encontrado na lista de pareados.")
            }

            resetIpFailure(remoteIp)
            val existing = list[idx]
            val expMs = nowMs + AppInfo.FIXED_PASSWORD_TOKEN_VALIDITY_DAYS * DAY_MS
            list[idx] = existing.copy(expiresAt = utcFormat().format(Date(expMs)))
            config.savePairedClients(list)
            val localFmt = SimpleDateFormat("dd/MM/yyyy", Locale.getDefault())
            return Triple(true, localFmt.format(Date(expMs)), null)
        }
    }

    fun isPinPairedToken(token: String?): Boolean {
        if (token.isNullOrBlank()) return false
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = true)
            return list.any { matchesStoredToken(token, it.token) && it.pairedViaPin }
        }
    }

    fun canTokenSetFixedPassword(token: String?): Boolean = isPinPairedToken(token)

    fun hasPairedClients(): Boolean {
        synchronized(lock) {
            return loadActiveClients(saveIfModified = true).isNotEmpty()
        }
    }

    fun isTokenValid(token: String?): Pair<Boolean, String?> {
        if (token.isNullOrBlank()) return false to null
        if (token.trim().startsWith(TOKEN_HASH_PREFIX, ignoreCase = true)) return false to null
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = true)
            for (item in list) {
                if (matchesStoredToken(token, item.token)) {
                    return true to item.clientName
                }
            }
            return false to null
        }
    }

    fun trySlidingRenewToken(token: String?): Boolean {
        if (token.isNullOrBlank()) return false
        if (token.trim().startsWith(TOKEN_HASH_PREFIX, ignoreCase = true)) return false
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = true)
            val idx = list.indexOfFirst { matchesStoredToken(token, it.token) }
            if (idx < 0) return false
            val item = list[idx]
            val validityDays = validityDaysFor(item.pairedViaPin)
            val totalTtlMs = validityDays * DAY_MS
            val nowMs = System.currentTimeMillis()
            val expMs = getTokenExpirationUtcMs(item) ?: return false
            val remainingMs = expMs - nowMs
            if (remainingMs <= totalTtlMs / 2L) {
                val newExpMs = nowMs + totalTtlMs
                list[idx] = item.copy(expiresAt = utcFormat().format(Date(newExpMs)))
                config.savePairedClients(list)
                return true
            }
            return false
        }
    }

    fun getTokenValidity(token: String?): Pair<Int, String> {
        if (token.isNullOrBlank()) return 0 to ""
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = true)
            for (item in list) {
                if (matchesStoredToken(token, item.token)) {
                    val validityDays = validityDaysFor(item.pairedViaPin)
                    val expMs = getTokenExpirationUtcMs(item)
                        ?: (System.currentTimeMillis() + validityDays * DAY_MS)
                    val days = (expMs - System.currentTimeMillis()).toDouble() / DAY_MS.toDouble()
                    val remDays = max(0, min(validityDays, ceil(days).toInt()))
                    val localFmt = SimpleDateFormat("dd/MM/yyyy", Locale.getDefault())
                    return remDays to localFmt.format(Date(expMs))
                }
            }
            return 0 to ""
        }
    }

    fun revokeToken(token: String?): Boolean {
        if (token.isNullOrBlank()) return false
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = false)
            val before = list.size
            list.removeAll { matchesStoredToken(token, it.token) }
            if (list.size != before) {
                config.savePairedClients(list)
                return true
            }
            return false
        }
    }

    fun isLockoutError(error: String?): Boolean {
        return !error.isNullOrBlank() && error.contains("Muitas tentativas", ignoreCase = true)
    }

    fun computeProofHmac(totemId: String, nonce: String): String {
        val keyBytes = config.discoveryProofKey.toByteArray(Charsets.UTF_8)
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(keyBytes, "HmacSHA256"))
        return mac.doFinal("$totemId:$nonce".toByteArray(Charsets.UTF_8)).toHex()
    }

    fun listPairedClients(currentToken: String?): List<TrustedClientSummary> {
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = true)
            return list.map { item ->
                val isCurrent = !currentToken.isNullOrBlank() && matchesStoredToken(currentToken, item.token)
                TrustedClientSummary(
                    clientId = item.clientId,
                    clientName = item.clientName,
                    pairedAt = item.pairedAt,
                    expiresAt = item.expiresAt,
                    lastSeenAt = item.lastSeenAt,
                    lastIp = item.lastIp,
                    pairedViaPin = item.pairedViaPin,
                    isCurrent = isCurrent
                )
            }
        }
    }

    fun revokeClientById(clientId: String): Pair<Boolean, String?> {
        if (clientId.isBlank()) return false to null
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = false)
            val idx = list.indexOfFirst { it.clientId.equals(clientId.trim(), ignoreCase = true) }
            if (idx < 0) return false to null
            val removed = list.removeAt(idx)
            config.savePairedClients(list)
            return true to removed.clientName
        }
    }

    fun touchClient(token: String?, remoteIp: String?) {
        if (token.isNullOrBlank()) return
        val ip = remoteIp?.trim().orEmpty()
        synchronized(lock) {
            val list = loadActiveClients(saveIfModified = true)
            val idx = list.indexOfFirst { matchesStoredToken(token, it.token) }
            if (idx < 0) return
            val existing = list[idx]
            val nowUtc = utcFormat().format(Date())
            list[idx] = existing.copy(
                lastSeenAt = nowUtc,
                lastIp = ip.ifBlank { existing.lastIp }
            )
            config.savePairedClients(list)
        }
    }

    fun revokeAllTokens() {
        synchronized(lock) {
            config.savePairedClients(emptyList())
            generateNewPin()
        }
    }

    private fun issueToken(clientName: String?, pairedViaPin: Boolean, remoteIp: String = ""): String {
        val rawBytes = ByteArray(32)
        random.nextBytes(rawBytes)
        val rawToken = rawBytes.toHex()
        val storedToken = storeTokenHash(rawToken)
        val name = if (clientName.isNullOrBlank()) "Cliente Remoto" else clientName.trim()
        val nowMs = System.currentTimeMillis()
        val validityDays = validityDaysFor(pairedViaPin)
        val expMs = nowMs + validityDays * DAY_MS
        val fmt = utcFormat()
        val nowStr = fmt.format(Date(nowMs))

        val list = loadActiveClients(saveIfModified = false)
        list.add(
            PairedClientInfo(
                token = storedToken,
                clientName = name,
                pairedAt = nowStr,
                expiresAt = fmt.format(Date(expMs)),
                lastSeenAt = nowStr,
                lastIp = remoteIp.trim(),
                pairedViaPin = pairedViaPin
            )
        )
        config.savePairedClients(list)
        return rawToken
    }

    private fun loadActiveClients(saveIfModified: Boolean): MutableList<PairedClientInfo> {
        val list = config.loadPairedClients()
        val nowMs = System.currentTimeMillis()
        var modified = false
        val result = mutableListOf<PairedClientInfo>()
        for (item in list) {
            val expMs = getTokenExpirationUtcMs(item)
            if (expMs != null && nowMs > expMs) {
                modified = true
                continue
            }
            if (item.token.isBlank()) {
                modified = true
                continue
            }
            if (!item.token.startsWith(TOKEN_HASH_PREFIX, ignoreCase = true)) {
                result.add(item.copy(token = storeTokenHash(item.token.trim())))
                modified = true
            } else {
                result.add(item)
            }
        }
        if (modified && saveIfModified) {
            config.savePairedClients(result)
        }
        return result
    }

    private fun validityDaysFor(pairedViaPin: Boolean): Int {
        return if (pairedViaPin) AppInfo.PIN_TOKEN_VALIDITY_DAYS else AppInfo.FIXED_PASSWORD_TOKEN_VALIDITY_DAYS
    }

    private fun getTokenExpirationUtcMs(item: PairedClientInfo): Long? {
        val fmt = utcFormat()
        if (item.expiresAt.isNotBlank()) {
            try {
                return fmt.parse(item.expiresAt.trim())?.time
            } catch (_: Exception) {
            }
        }
        if (item.pairedAt.isNotBlank()) {
            try {
                val base = fmt.parse(item.pairedAt.trim())?.time
                if (base != null) return base + validityDaysFor(item.pairedViaPin) * DAY_MS
            } catch (_: Exception) {
            }
        }
        return null
    }

    private fun utcFormat(): SimpleDateFormat = SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US).apply {
        timeZone = TimeZone.getTimeZone("UTC")
    }

    private fun checkRateLimit(remoteIp: String, nowMs: Long): String? {
        if (nowMs < globalLockedUntilMs) {
            val remSec = ceil((globalLockedUntilMs - nowMs) / 1000.0).toInt().coerceAtLeast(1)
            return "Muitas tentativas inválidas. Aguarde ${remSec}s."
        }
        val ipKey = remoteIp.trim().ifBlank { "unknown" }
        val tracker = ipFailures[ipKey]
        if (tracker != null && nowMs < tracker.lockedUntilMs) {
            val remSec = ceil((tracker.lockedUntilMs - nowMs) / 1000.0).toInt().coerceAtLeast(1)
            return "Muitas tentativas inválidas deste IP. Aguarde ${remSec}s."
        }
        return null
    }

    private fun recordFailure(remoteIp: String, nowMs: Long) {
        globalFailureCount++
        if (globalFailureCount >= MAX_GLOBAL_FAILURES) {
            globalLockedUntilMs = nowMs + LOCKOUT_DURATION_MS
            globalFailureCount = 0
        }
        val ipKey = remoteIp.trim().ifBlank { "unknown" }
        val tracker = ipFailures.getOrPut(ipKey) { FailureTracker() }
        tracker.count++
        if (tracker.count >= MAX_IP_FAILURES) {
            tracker.lockedUntilMs = nowMs + LOCKOUT_DURATION_MS
            tracker.count = 0
            generateNewPin()
        }
    }

    private fun resetIpFailure(remoteIp: String) {
        val ipKey = remoteIp.trim().ifBlank { "unknown" }
        ipFailures.remove(ipKey)
    }

    private fun hashPassword(password: String): String {
        val salt = ByteArray(16)
        random.nextBytes(salt)
        val spec = PBEKeySpec(password.toCharArray(), salt, PBKDF2_ITERATIONS, PBKDF2_KEY_BITS)
        val derived = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(spec).encoded
        spec.clearPassword()
        return "$PBKDF2_PREFIX$PBKDF2_ITERATIONS$${salt.toHex()}$${derived.toHex()}"
    }

    private fun verifyPassword(password: String, storedHash: String): Boolean {
        if (storedHash.startsWith(PBKDF2_PREFIX)) {
            val parts = storedHash.split('$')
            if (parts.size != 4) return false
            val iterations = parts[1].toIntOrNull() ?: return false
            if (iterations <= 0) return false
            val salt = hexToBytes(parts[2]) ?: return false
            val expected = hexToBytes(parts[3]) ?: return false
            val spec = PBEKeySpec(password.toCharArray(), salt, iterations, expected.size * 8)
            return try {
                val actual = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(spec).encoded
                MessageDigest.isEqual(actual, expected)
            } catch (_: Exception) {
                false
            } finally {
                spec.clearPassword()
            }
        }
        // Legacy "VKS_FIXED_" SHA-256 verification
        val expected = hexToBytes(storedHash.trim()) ?: return false
        val actual = MessageDigest.getInstance("SHA-256")
            .digest(("VKS_FIXED_" + password).toByteArray(Charsets.UTF_8))
        return MessageDigest.isEqual(actual, expected)
    }

    private fun storeTokenHash(rawToken: String): String {
        return TOKEN_HASH_PREFIX + sha256Bytes(rawToken).toHex()
    }

    private fun matchesStoredToken(rawToken: String, storedToken: String): Boolean {
        val cleanRaw = rawToken.trim()
        if (cleanRaw.isEmpty() || cleanRaw.startsWith(TOKEN_HASH_PREFIX, ignoreCase = true)) {
            return false
        }
        val cleanStored = storedToken.trim()
        if (cleanStored.startsWith(TOKEN_HASH_PREFIX, ignoreCase = true)) {
            val expectedBytes = hexToBytes(cleanStored.substring(TOKEN_HASH_PREFIX.length)) ?: return false
            val actualBytes = sha256Bytes(cleanRaw)
            return MessageDigest.isEqual(actualBytes, expectedBytes)
        }
        val a = cleanRaw.lowercase(Locale.US).toByteArray(Charsets.UTF_8)
        val b = cleanStored.lowercase(Locale.US).toByteArray(Charsets.UTF_8)
        return MessageDigest.isEqual(a, b)
    }

    private fun sha256Bytes(value: String): ByteArray {
        return MessageDigest.getInstance("SHA-256").digest(value.toByteArray(Charsets.UTF_8))
    }

    private fun constantTimeEqualsAscii(a: String, b: String): Boolean {
        return MessageDigest.isEqual(a.toByteArray(Charsets.UTF_8), b.toByteArray(Charsets.UTF_8))
    }

    private fun ByteArray.toHex(): String = joinToString("") { "%02x".format(it) }

    private fun hexToBytes(hex: String): ByteArray? {
        if (hex.isEmpty() || hex.length % 2 != 0) return null
        val out = ByteArray(hex.length / 2)
        for (i in out.indices) {
            val hi = Character.digit(hex[i * 2], 16)
            val lo = Character.digit(hex[i * 2 + 1], 16)
            if (hi < 0 || lo < 0) return null
            out[i] = ((hi shl 4) or lo).toByte()
        }
        return out
    }
}
