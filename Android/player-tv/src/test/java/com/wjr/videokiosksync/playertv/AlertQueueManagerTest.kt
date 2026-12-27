package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.AlertQueueManager
import com.wjr.videokiosksync.playertv.model.EmergencyAlertRequest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AlertQueueManagerTest {
    @Test
    fun fifoOrderCriticalPreemptionAndDurationExpiry() {
        var now = 1_000L
        val q = AlertQueueManager { now }

        q.enqueue(EmergencyAlertRequest(alertId = "i1", title = "Info 1", severity = "info", durationSeconds = 10))
        q.enqueue(EmergencyAlertRequest(alertId = "i2", title = "Info 2", severity = "warning", durationSeconds = 5))
        assertEquals("i1", q.activeAlert?.alertId)
        assertEquals(1, q.queuedAlerts().size)

        // Critical preempts info 1 immediately and puts info 1 back at front
        q.enqueue(EmergencyAlertRequest(alertId = "c1", title = "Critical", severity = "critical", durationSeconds = 3))
        assertEquals("c1", q.activeAlert?.alertId)
        assertEquals("i1", q.queuedAlerts().first().alertId)

        now += 3_000L
        val afterCrit = q.tick(now)
        assertEquals("i1", afterCrit?.alertId)

        now += 10_000L
        assertEquals("i2", q.tick(now)?.alertId)

        now += 5_000L
        assertNull(q.tick(now))
    }
}
