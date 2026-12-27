package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.PlaylistManager
import com.wjr.videokiosksync.playertv.core.PlaylistRulesStore
import com.wjr.videokiosksync.playertv.model.MediaScheduleRule
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files
import java.time.LocalDateTime

class PlaylistRulesStoreTest {
    @Test
    fun midnightWrapScheduleAndOrderWork() {
        val dir = Files.createTempDirectory("vks_tv_rules").toFile()
        try {
            val store = PlaylistRulesStore(File(dir, "playlist_rules.json"))
            val rule = MediaScheduleRule(
                enabled = true,
                startTime = "22:00",
                endTime = "06:00",
                daysOfWeek = listOf(0, 1, 2, 3, 4, 5, 6)
            )
            assertTrue(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 27, 23, 30)))
            assertTrue(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 27, 4, 0)))
            assertFalse(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 27, 12, 0)))

            File(dir, "a.mp4").apply { writeText("1") }
            File(dir, "b.mp4").apply { writeText("2") }
            store.setOrder(dir.absolutePath, listOf("b.mp4", "a.mp4"))
            store.setDisabled(dir.absolutePath, "a.mp4", true)

            val pm = PlaylistManager(dir.absolutePath, store)
            val items = pm.getMediaItems()
            assertEquals("b.mp4", items[0].fileName)
            assertEquals("a.mp4", items[1].fileName)
            assertTrue(items[1].isDisabled)
            assertEquals("b.mp4", pm.nextPlayable()?.name)
        } finally {
            dir.deleteRecursively()
        }
    }

    @Test
    fun dateRangeAndDayOfWeekFilter() {
        val dir = Files.createTempDirectory("vks_tv_rules_date").toFile()
        try {
            val store = PlaylistRulesStore(File(dir, "playlist_rules.json"))
            // 2026-12-27 is Sunday (DayOfWeek = 0)
            val rule = MediaScheduleRule(
                enabled = true,
                startDate = "2026-12-26",
                endDate = "2026-12-28",
                daysOfWeek = listOf(0)
            )
            assertTrue(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 27, 10, 0)))
            assertFalse(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 28, 10, 0)))
            assertFalse(store.isScheduleActiveAt(rule, LocalDateTime.of(2026, 12, 20, 10, 0)))
        } finally {
            dir.deleteRecursively()
        }
    }
}
