package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.AppInfo
import java.util.UUID
import java.util.concurrent.CopyOnWriteArrayList
import kotlin.math.ceil
import kotlin.math.max

class SessionManager(
    private val sessionTimeoutMs: Long = AppInfo.SESSION_TIMEOUT_SECONDS * 1000L,
    private val livenessTimeoutMs: Long = AppInfo.CONNECTION_LIVENESS_TIMEOUT_SECONDS * 1000L,
    private val priorityGraceMs: Long = AppInfo.OPERATOR_PRIORITY_GRACE_SECONDS * 1000L
) {
    private data class ClientConnection(
        val sessionId: String,
        val token: String,
        var clientName: String,
        var hostname: String,
        var remoteIp: String,
        var lastSeenMs: Long,
        var lastActivityMs: Long
    )

    data class AcquireResult(
        val success: Boolean,
        val sessionId: String? = null,
        val isReadOnly: Boolean = false,
        val queuePosition: Int = 0,
        val error: String? = null
    )

    data class ConnectionInfo(
        val queuePosition: Int,
        val sessionRemainingSeconds: Int,
        val connectedCount: Int,
        val promotedSessionId: String?
    )

    private val lock = Any()
    private val connections = mutableListOf<ClientConnection>()
    private val listeners = CopyOnWriteArrayList<(Boolean, String?) -> Unit>()

    private var priorityToken: String? = null
    private var priorityHostname: String? = null
    private var priorityRemoteIp: String? = null
    private var priorityExpiresAtMs: Long = 0L

    fun addSessionStateChangedListener(listener: (Boolean, String?) -> Unit) {
        listeners.add(listener)
    }

    fun removeSessionStateChangedListener(listener: (Boolean, String?) -> Unit) {
        listeners.remove(listener)
    }

    val isSessionActive: Boolean
        get() = synchronized(lock) {
            cleanExpiredSessions()
            connections.isNotEmpty() && !hasActivePriorityGrace(System.currentTimeMillis())
        }

    val priorityGraceRemainingSeconds: Int
        get() = synchronized(lock) {
            cleanExpiredSessions()
            val now = System.currentTimeMillis()
            if (!hasActivePriorityGrace(now)) 0
            else max(0, ceil((priorityExpiresAtMs - now) / 1000.0).toInt())
        }

    val connectedCount: Int
        get() = synchronized(lock) {
            cleanExpiredSessions()
            connections.size
        }

    val activeClientName: String?
        get() = synchronized(lock) {
            cleanExpiredSessions()
            if (connections.isNotEmpty() && !hasActivePriorityGrace(System.currentTimeMillis())) connections[0].clientName else null
        }

    val activeClientHostname: String?
        get() = synchronized(lock) {
            cleanExpiredSessions()
            if (connections.isNotEmpty() && !hasActivePriorityGrace(System.currentTimeMillis())) connections[0].hostname else null
        }

    val activeClientIp: String?
        get() = synchronized(lock) {
            cleanExpiredSessions()
            if (connections.isNotEmpty() && !hasActivePriorityGrace(System.currentTimeMillis())) connections[0].remoteIp else null
        }

    val activeToken: String?
        get() = synchronized(lock) {
            cleanExpiredSessions()
            if (connections.isNotEmpty() && !hasActivePriorityGrace(System.currentTimeMillis())) connections[0].token else null
        }

    val sessionRemainingSeconds: Int
        get() = synchronized(lock) {
            cleanExpiredSessions()
            if (connections.isEmpty() || hasActivePriorityGrace(System.currentTimeMillis())) return@synchronized 0
            val rem = (sessionTimeoutMs - (System.currentTimeMillis() - connections[0].lastActivityMs)) / 1000.0
            max(0, rem.toInt())
        }

    fun tryAcquireQueuedSession(
        token: String?,
        clientName: String?,
        hostname: String?,
        remoteIp: String?,
        existingSessionId: String?
    ): AcquireResult {
        if (token.isNullOrBlank()) {
            return AcquireResult(false, error = "Token não fornecido.")
        }
        val cleanName = if (clientName.isNullOrBlank()) "Usuario1" else clientName.trim()
        val cleanHost = hostname?.trim().orEmpty()
        val cleanIp = remoteIp?.trim().orEmpty()
        val now = System.currentTimeMillis()

        synchronized(lock) {
            cleanExpiredSessions()

            var inGrace = hasActivePriorityGrace(now)
            if (inGrace && connections.isEmpty()) {
                clearPriorityGrace()
                inGrace = false
            }

            if (inGrace && isPriorityClient(token, cleanHost, cleanIp)) {
                clearPriorityGrace()
                val it = connections.listIterator(connections.size)
                while (it.hasPrevious()) {
                    val c = it.previous()
                    val matchId = !existingSessionId.isNullOrBlank() && c.sessionId.equals(existingSessionId, true)
                    val matchToken = c.token.equals(token, true) &&
                        (cleanHost.isEmpty() || c.hostname.isEmpty() || c.hostname.equals(cleanHost, true)) &&
                        (cleanIp.isEmpty() || c.remoteIp.isEmpty() || c.remoteIp.equals(cleanIp, true))
                    if (matchId || matchToken) it.remove()
                }
                if (connections.size >= AppInfo.MAX_CONCURRENT_CONNECTIONS) {
                    connections.removeAt(connections.lastIndex)
                }
                val conn = ClientConnection(
                    sessionId = UUID.randomUUID().toString().replace("-", ""),
                    token = token,
                    clientName = cleanName,
                    hostname = cleanHost,
                    remoteIp = cleanIp,
                    lastSeenMs = now,
                    lastActivityMs = now
                )
                connections.add(0, conn)
                notifyListeners(true, conn.clientName)
                return AcquireResult(true, sessionId = conn.sessionId, isReadOnly = false, queuePosition = 1)
            }

            var existingIdx = -1
            if (!existingSessionId.isNullOrBlank()) {
                existingIdx = connections.indexOfFirst {
                    it.sessionId.equals(existingSessionId, true) && it.token.equals(token, true)
                }
            }
            if (existingIdx < 0) {
                existingIdx = connections.indexOfFirst { c ->
                    c.token.equals(token, true) &&
                        (cleanHost.isEmpty() || c.hostname.isEmpty() || c.hostname.equals(cleanHost, true)) &&
                        (cleanIp.isEmpty() || c.remoteIp.isEmpty() || c.remoteIp.equals(cleanIp, true))
                }
            }

            if (existingIdx >= 0) {
                val conn = connections[existingIdx]
                conn.lastSeenMs = now
                val changed = updateMetadata(conn, cleanName, cleanHost, cleanIp)
                val readOnly = !(existingIdx == 0 && !inGrace)
                if (!readOnly) {
                    conn.lastActivityMs = now
                    if (changed) notifyListeners(true, conn.clientName)
                }
                return AcquireResult(true, sessionId = conn.sessionId, isReadOnly = readOnly, queuePosition = existingIdx + 1)
            }

            val effectiveMax = if (inGrace) max(1, AppInfo.MAX_CONCURRENT_CONNECTIONS - 1) else AppInfo.MAX_CONCURRENT_CONNECTIONS
            if (connections.size >= effectiveMax) {
                return AcquireResult(
                    false,
                    error = "Limite de ${AppInfo.MAX_CONCURRENT_CONNECTIONS} conexões simultâneas atingido no Totem. Aguarde outro usuário desconectar."
                )
            }

            val newConn = ClientConnection(
                sessionId = UUID.randomUUID().toString().replace("-", ""),
                token = token,
                clientName = cleanName,
                hostname = cleanHost,
                remoteIp = cleanIp,
                lastSeenMs = now,
                lastActivityMs = now
            )
            connections.add(newConn)
            val qPos = connections.size
            val readOnly = inGrace || qPos > 1
            if (!inGrace && qPos == 1) {
                notifyListeners(true, newConn.clientName)
            }
            return AcquireResult(true, sessionId = newConn.sessionId, isReadOnly = readOnly, queuePosition = qPos)
        }
    }

    fun validateSession(sessionId: String?, token: String?): Boolean {
        if (sessionId.isNullOrBlank() || token.isNullOrBlank()) return false
        synchronized(lock) {
            cleanExpiredSessions()
            if (connections.isEmpty() || hasActivePriorityGrace(System.currentTimeMillis())) return false
            val owner = connections[0]
            if (!owner.sessionId.equals(sessionId, true) || !owner.token.equals(token, true)) return false
            val now = System.currentTimeMillis()
            owner.lastSeenMs = now
            owner.lastActivityMs = now
            return true
        }
    }

    fun heartbeatIfOwner(
        sessionId: String?,
        token: String?,
        clientName: String? = null,
        hostname: String? = null,
        remoteIp: String? = null
    ): Boolean {
        if (sessionId.isNullOrBlank() || token.isNullOrBlank()) return false
        synchronized(lock) {
            cleanExpiredSessions()
            val idx = connections.indexOfFirst {
                it.sessionId.equals(sessionId, true) && it.token.equals(token, true)
            }
            if (idx < 0) return false
            connections[idx].lastSeenMs = System.currentTimeMillis()
            val changed = updateMetadata(connections[idx], clientName, hostname, remoteIp)
            val isOwner = (idx == 0 && !hasActivePriorityGrace(System.currentTimeMillis()))
            if (isOwner && changed) {
                notifyListeners(true, connections[idx].clientName)
            }
            return isOwner
        }
    }

    fun heartbeatConnection(
        sessionId: String?,
        token: String?,
        clientName: String? = null,
        hostname: String? = null,
        remoteIp: String? = null
    ): Boolean {
        if (sessionId.isNullOrBlank() || token.isNullOrBlank()) return false
        synchronized(lock) {
            cleanExpiredSessions()
            val idx = connections.indexOfFirst {
                it.sessionId.equals(sessionId, true) && it.token.equals(token, true)
            }
            if (idx < 0) return false
            connections[idx].lastSeenMs = System.currentTimeMillis()
            val changed = updateMetadata(connections[idx], clientName, hostname, remoteIp)
            val isOwner = (idx == 0 && !hasActivePriorityGrace(System.currentTimeMillis()))
            if (isOwner && changed) {
                notifyListeners(true, connections[idx].clientName)
            }
            return true
        }
    }

    fun getConnectionInfo(sessionId: String?, token: String? = null): ConnectionInfo {
        synchronized(lock) {
            cleanExpiredSessions()
            val now = System.currentTimeMillis()
            var inGrace = hasActivePriorityGrace(now)
            if (inGrace && connections.isEmpty()) {
                clearPriorityGrace()
                inGrace = false
            }
            val count = connections.size
            val remSec = if (connections.isNotEmpty() && !inGrace) {
                max(0, ((sessionTimeoutMs - (now - connections[0].lastActivityMs)) / 1000.0).toInt())
            } else 0
            if (sessionId.isNullOrBlank()) {
                return ConnectionInfo(0, remSec, count, null)
            }
            val idx = connections.indexOfFirst {
                it.sessionId.equals(sessionId, true) && (token.isNullOrBlank() || it.token.equals(token, true))
            }
            val qPos = if (idx >= 0) idx + 1 else 0
            val promoted = if (idx == 0 && !inGrace) connections[0].sessionId else null
            return ConnectionInfo(qPos, remSec, count, promoted)
        }
    }

    fun releaseSession(sessionId: String? = null, token: String? = null) {
        if (sessionId.isNullOrBlank() || token.isNullOrBlank()) return
        synchronized(lock) {
            cleanExpiredSessions()
            if (connections.isEmpty()) return
            val idx = connections.indexOfFirst {
                it.sessionId.equals(sessionId, true) && it.token.equals(token, true)
            }
            if (idx < 0) return
            val wasOperator = (idx == 0 && !hasActivePriorityGrace(System.currentTimeMillis()))
            connections.removeAt(idx)
            if (wasOperator) {
                clearPriorityGrace()
                if (connections.isNotEmpty()) {
                    val now = System.currentTimeMillis()
                    connections[0].lastSeenMs = now
                    connections[0].lastActivityMs = now
                    notifyListeners(true, connections[0].clientName)
                } else {
                    notifyListeners(false, null)
                }
            }
        }
    }

    fun forceUnlock() {
        synchronized(lock) {
            cleanExpiredSessions()
            clearPriorityGrace()
            if (connections.isNotEmpty()) {
                connections.removeAt(0)
            }
            if (connections.isNotEmpty()) {
                val now = System.currentTimeMillis()
                connections[0].lastSeenMs = now
                connections[0].lastActivityMs = now
                notifyListeners(true, connections[0].clientName)
            } else {
                notifyListeners(false, null)
            }
        }
    }

    private fun cleanExpiredSessions() {
        val now = System.currentTimeMillis()
        if (!priorityToken.isNullOrBlank() && now >= priorityExpiresAtMs) {
            clearPriorityGrace()
            if (connections.isNotEmpty()) {
                connections[0].lastActivityMs = now
                connections[0].lastSeenMs = now
                notifyListeners(true, connections[0].clientName)
            }
        }
        if (connections.isEmpty()) return

        val inGrace = hasActivePriorityGrace(now)
        var expiredOp: ClientConnection? = null
        for (i in connections.indices.reversed()) {
            if ((now - connections[i].lastSeenMs) > livenessTimeoutMs) {
                if (i == 0 && !inGrace) expiredOp = connections[0]
                connections.removeAt(i)
            }
        }
        if (!inGrace && expiredOp == null && connections.isNotEmpty() && (now - connections[0].lastActivityMs) > sessionTimeoutMs) {
            expiredOp = connections.removeAt(0)
        }
        if (expiredOp != null) {
            if (connections.isNotEmpty()) {
                priorityToken = expiredOp.token
                priorityHostname = expiredOp.hostname
                priorityRemoteIp = expiredOp.remoteIp
                priorityExpiresAtMs = now + priorityGraceMs
            } else {
                clearPriorityGrace()
            }
            notifyListeners(false, expiredOp.clientName)
        }
    }

    private fun hasActivePriorityGrace(nowMs: Long): Boolean {
        return !priorityToken.isNullOrBlank() && nowMs < priorityExpiresAtMs
    }

    private fun clearPriorityGrace() {
        priorityToken = null
        priorityHostname = null
        priorityRemoteIp = null
        priorityExpiresAtMs = 0L
    }

    private fun isPriorityClient(token: String, host: String, ip: String): Boolean {
        val pTok = priorityToken ?: return false
        if (token.equals(pTok, true)) return true
        if (!priorityHostname.isNullOrBlank() && host.isNotEmpty() && host.equals(priorityHostname, true)) return true
        if (!priorityRemoteIp.isNullOrBlank() && ip.isNotEmpty() && ip.equals(priorityRemoteIp, true)) return true
        return false
    }

    private fun updateMetadata(conn: ClientConnection, name: String?, host: String?, ip: String?): Boolean {
        var changed = false
        if (!name.isNullOrBlank() && conn.clientName != name) {
            conn.clientName = name
            changed = true
        }
        if (!host.isNullOrBlank() && conn.hostname != host) {
            conn.hostname = host
            changed = true
        }
        if (!ip.isNullOrBlank() && conn.remoteIp != ip) {
            conn.remoteIp = ip
            changed = true
        }
        return changed
    }

    private fun notifyListeners(active: Boolean, clientName: String?) {
        for (l in listeners) {
            try {
                l(active, clientName)
            } catch (_: Exception) {
            }
        }
    }
}
