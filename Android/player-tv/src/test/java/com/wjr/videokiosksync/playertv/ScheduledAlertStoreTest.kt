package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.ScheduledAlertStore
import com.wjr.videokiosksync.playertv.model.EmergencyAlertRequest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files
import java.time.Duration
import java.time.Instant

class ScheduledAlertStoreTest {
    @Test
    fun validatesFourteenDayLimitAndPopsDueAlerts() {
        val dir = Files.createTempDirectory("vks_tv_sched_alerts").toFile()
        try {
            val store = ScheduledAlertStore(File(dir, "scheduled_alerts.json"))
            val now = Instant.parse("2026-12-27T12:00:00Z")

            val tooFar = EmergencyAlertRequest(
                title = "Future",
                message = "Too far",
                scheduledStartUtc = now.plus(Duration.ofDays(15)).toString()
            )
            assertFalse(store.addOrUpdate(tooFar, now).first)

            val dueAlert = EmergencyAlertRequest(
                alertId = "a1",
                title = "Now",
                message = "Fire",
                severity = "critical",
                scheduledStartUtc = now.plus(Duration.ofMinutes(1)).toString()
            )
            val laterAlert = EmergencyAlertRequest(
                alertId = "a2",
                title = "Later",
                message = "Info",
                scheduledStartUtc = now.plus(Duration.ofDays(2)).toString()
            )
            assertTrue(store.addOrUpdate(dueAlert, now).first)
            assertTrue(store.addOrUpdate(laterAlert, now).first)
            assertEquals(2, store.listAll().size)

            val popped = store.popDueAlerts(now.plus(Duration.ofMinutes(5)))
            assertEquals(1, popped.size)
            assertEquals("a1", popped[0].alertId)
            assertEquals(1, store.listAll().size)
            assertEquals("a2", store.listAll()[0].alertId)

            assertTrue(store.remove("a2"))
            assertTrue(store.listAll().isEmpty())
        } finally {
            dir.deleteRecursively()
        }
    }
}
