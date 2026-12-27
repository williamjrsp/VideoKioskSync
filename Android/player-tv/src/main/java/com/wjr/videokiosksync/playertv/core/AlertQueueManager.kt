package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.model.EmergencyAlertRequest
import java.util.ArrayDeque

class AlertQueueManager(
    private val clockMs: () -> Long = { System.currentTimeMillis() }
) {
    private val lock = Any()
    private val queue = ArrayDeque<EmergencyAlertRequest>()
    private var current: EmergencyAlertRequest? = null
    private var currentExpiresAtMs: Long = 0L

    val activeAlert: EmergencyAlertRequest?
        get() = synchronized(lock) { current }

    fun queuedAlerts(): List<EmergencyAlertRequest> = synchronized(lock) { queue.toList() }

    fun enqueue(rawAlert: EmergencyAlertRequest, nowMs: Long = clockMs()): EmergencyAlertRequest {
        val alert = normalize(rawAlert)
        val isCritical = alert.priority > 0 || alert.severity.equals("critical", ignoreCase = true)
        synchronized(lock) {
            if (isCritical) {
                current?.let { prev ->
                    if (prev.priority <= 0 && !prev.severity.equals("critical", ignoreCase = true)) {
                        queue.addFirst(prev)
                    }
                }
                activateLocked(alert, nowMs)
            } else if (current == null) {
                activateLocked(alert, nowMs)
            } else {
                queue.addLast(alert)
            }
            return current!!
        }
    }

    fun clearActive(nowMs: Long = clockMs()): EmergencyAlertRequest? {
        synchronized(lock) {
            val next = if (queue.isNotEmpty()) queue.removeFirst() else null
            if (next != null) {
                activateLocked(next, nowMs)
            } else {
                current = null
                currentExpiresAtMs = 0L
            }
            return current
        }
    }

    fun clearAll() {
        synchronized(lock) {
            queue.clear()
            current = null
            currentExpiresAtMs = 0L
        }
    }

    fun tick(nowMs: Long = clockMs()): EmergencyAlertRequest? {
        synchronized(lock) {
            val active = current ?: return null
            if (active.durationSeconds > 0 && nowMs >= currentExpiresAtMs) {
                return clearActive(nowMs)
            }
            return active
        }
    }

    private fun activateLocked(alert: EmergencyAlertRequest, nowMs: Long) {
        current = alert
        currentExpiresAtMs = if (alert.durationSeconds > 0) {
            nowMs + alert.durationSeconds * 1000L
        } else {
            Long.MAX_VALUE
        }
    }

    private fun normalize(alert: EmergencyAlertRequest): EmergencyAlertRequest {
        val mode = if (alert.mode.equals("fullscreen", ignoreCase = true)) "fullscreen" else "ticker"
        val severity = when (alert.severity.trim().lowercase()) {
            "warning" -> "warning"
            "critical" -> "critical"
            else -> "info"
        }
        val priority = if (alert.priority > 0) alert.priority else if (severity == "critical") 1 else 0
        return alert.copy(
            title = alert.title.trim(),
            message = alert.message.trim(),
            mode = mode,
            severity = severity,
            durationSeconds = alert.durationSeconds.coerceAtLeast(0),
            priority = priority
        )
    }
}
