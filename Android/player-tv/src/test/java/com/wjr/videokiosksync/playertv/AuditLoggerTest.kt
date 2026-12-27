package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.AuditLogger
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files

class AuditLoggerTest {
    @Test
    fun logsJsonlAndCsvEscapesFormulasAndCleansExpiredFiles() {
        val dir = Files.createTempDirectory("vks_tv_audit").toFile()
        try {
            val logger = AuditLogger(dir, retentionDays = 15)
            logger.log("UPLOAD", "Op1", "10.0.0.2", "=cmd|' /C calc'!A0", target = "demo.mp4", sizeBytes = 42)
            logger.log("ERROR", "Op1", "10.0.0.2", "-dash value")

            val entries = logger.readRecent(10)
            assertEquals(2, entries.size)
            assertEquals("ERROR", entries[0].eventType)
            assertEquals("UPLOAD", entries[1].eventType)

            val csvFile = dir.listFiles()!!.first { it.name.endsWith(".csv") }
            val csvText = csvFile.readText(Charsets.UTF_8)
            assertTrue(csvText.contains("'=cmd"))
            assertTrue(csvText.contains("'-dash value"))

            val oldFile = File(dir, "vks-audit-2020-01-01.jsonl").apply { writeText("{}\n") }
            val removed = logger.cleanupOldLogs()
            assertEquals(1, removed)
            assertFalse(oldFile.exists())
        } finally {
            dir.deleteRecursively()
        }
    }
}
