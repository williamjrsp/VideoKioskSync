package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.QrCodeGenerator
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class QrCodeGeneratorTest {
    @Test
    fun encodesMatrixAndBuildsStandbyUrl() {
        val url = QrCodeGenerator.buildStandbyQrUrl("192.168.1.50", 48899, "id-1", "TV Recepção", "abcd")
        assertTrue(url.startsWith("https://192.168.1.50:48899/pair?"))
        assertTrue(url.contains("totemId=id-1"))
        assertTrue(url.contains("fp=abcd"))

        val matrix = QrCodeGenerator.encodeMatrix(url)
        assertNotNull(matrix)
        assertTrue(matrix!!.size in 21..57)
        assertEquals(matrix.size, matrix[0].size)

        assertFalse(QrCodeGenerator.isSupportedUrl("ftp://invalid").first)
        assertTrue(QrCodeGenerator.isSupportedUrl("https://a.com/" + "x".repeat(300)).first)
        assertFalse(QrCodeGenerator.isSupportedUrl("https://a.com/" + "x".repeat(570)).first)
        assertTrue(QrCodeGenerator.isSupportedUrl("https://example.com").first)
        val norm = QrCodeGenerator.normalizeUrlForQr("https://example.com/art?utm_source=test&id=1", "Titulo")
        assertEquals("https://example.com/art?id=1", norm)
    }
}
