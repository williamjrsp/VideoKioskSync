package com.wjr.videokiosksync.playertv.core

import android.graphics.Bitmap
import android.graphics.Color
import java.net.URI
import java.net.URLEncoder

/**
 * Pure Kotlin ISO 18004 QR Code generator (versions 1–10, ECC M, Byte mode UTF-8).
 * Ported directly from Shared/QrCodeGenerator.cs with zero external dependencies.
 */
object QrCodeGenerator {
    private val BYTE_CAPACITY_M = intArrayOf(
        0, 14, 26, 42, 62, 84, 106, 122, 152, 180, 213,
        251, 287, 331, 362, 412, 450, 504, 560
    )
    private val DATA_CODEWORDS_M = intArrayOf(
        0, 16, 28, 44, 64, 86, 108, 124, 154, 182, 216,
        254, 290, 334, 365, 415, 453, 507, 563
    )
    private val ECC_PER_BLOCK_M = intArrayOf(
        0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26,
        30, 22, 22, 24, 24, 28, 28, 26
    )
    private val NUM_BLOCKS_1_M = intArrayOf(
        0, 1, 1, 1, 2, 2, 4, 4, 2, 3, 4,
        1, 6, 8, 4, 5, 7, 10, 9
    )
    private val DATA_PER_BLOCK_1_M = intArrayOf(
        0, 16, 28, 44, 32, 43, 27, 31, 38, 36, 43,
        50, 36, 37, 40, 41, 45, 46, 43
    )
    private val NUM_BLOCKS_2_M = intArrayOf(
        0, 0, 0, 0, 0, 0, 0, 0, 2, 2, 1,
        4, 2, 1, 5, 5, 3, 1, 4
    )
    private val DATA_PER_BLOCK_2_M = intArrayOf(
        0, 0, 0, 0, 0, 0, 0, 0, 39, 37, 44,
        51, 37, 38, 41, 42, 46, 47, 44
    )

    private val ALIGNMENT_POSITIONS = arrayOf(
        intArrayOf(),
        intArrayOf(),
        intArrayOf(6, 18),
        intArrayOf(6, 22),
        intArrayOf(6, 26),
        intArrayOf(6, 30),
        intArrayOf(6, 34),
        intArrayOf(6, 22, 38),
        intArrayOf(6, 24, 42),
        intArrayOf(6, 26, 46),
        intArrayOf(6, 28, 50),
        intArrayOf(6, 30, 54),
        intArrayOf(6, 32, 58),
        intArrayOf(6, 34, 62),
        intArrayOf(6, 26, 46, 66),
        intArrayOf(6, 26, 48, 70),
        intArrayOf(6, 26, 50, 74),
        intArrayOf(6, 30, 54, 78),
        intArrayOf(6, 30, 56, 82)
    )

    private val gfExp = IntArray(512)
    private val gfLog = IntArray(256)

    init {
        var x = 1
        for (i in 0 until 255) {
            gfExp[i] = x
            gfLog[x] = i
            x = x shl 1
            if ((x and 0x100) != 0) x = x xor 0x11D
        }
        for (i in 255 until 512) gfExp[i] = gfExp[i - 255]
    }

    fun isSupportedUrl(text: String?): Pair<Boolean, String?> {
        if (text.isNullOrBlank()) return true to null
        val trimmed = text.trim()
        val uri = try { URI(trimmed) } catch (_: Exception) { null }
        val scheme = uri?.scheme?.lowercase()
        if (uri == null || !uri.isAbsolute || (scheme != "http" && scheme != "https")) {
            return false to "Informe uma URL completa iniciando com http:// ou https://."
        }
        val utf8 = trimmed.toByteArray(Charsets.UTF_8)
        if (utf8.size > BYTE_CAPACITY_M[18]) {
            return false to "URL muito longa para o QR Code (máximo ${BYTE_CAPACITY_M[18]} bytes)."
        }
        return true to null
    }

    fun normalizeUrlForQr(rawUrl: String?, fallbackTitle: String? = null): String {
        val trimmed = rawUrl?.trim().orEmpty()
        if (trimmed.isEmpty()) return ""
        val uri = try { URI(trimmed) } catch (_: Exception) { null }
        val scheme = uri?.scheme?.lowercase()
        if (uri == null || !uri.isAbsolute || (scheme != "http" && scheme != "https")) {
            return ""
        }
        val clean = stripTrackingParams(uri)
        if (clean.toByteArray(Charsets.UTF_8).size <= BYTE_CAPACITY_M[18]) {
            return clean
        }
        val title = fallbackTitle?.trim().orEmpty()
        if (title.isNotEmpty()) {
            val truncated = if (title.length > 90) title.substring(0, 90).trimEnd() else title
            return "https://news.google.com/search?q=${URLEncoder.encode(truncated, "UTF-8")}&hl=pt-BR"
        }
        return ""
    }

    private fun stripTrackingParams(uri: URI): String {
        return try {
            val base = uri.toString().substringBefore('#').substringBefore('?')
            val frag = uri.rawFragment?.let { "#$it" }.orEmpty()
            val query = uri.rawQuery
            if (query.isNullOrBlank()) return base + frag
            val drop = setOf("utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "fbclid", "gclid")
            val kept = query.split('&').filter { part ->
                val key = part.substringBefore('=').lowercase()
                part.isNotBlank() && key !in drop
            }
            if (kept.isEmpty()) base + frag else "$base?${kept.joinToString("&")}$frag"
        } catch (_: Exception) {
            uri.toString()
        }
    }

    fun buildStandbyQrUrl(
        ip: String,
        port: Int,
        totemId: String,
        totemName: String,
        certFingerprint: String
    ): String {
        val encId = URLEncoder.encode(totemId, "UTF-8")
        val encName = URLEncoder.encode(totemName, "UTF-8")
        val encFp = URLEncoder.encode(certFingerprint, "UTF-8")
        val base = "https://$ip:$port/pair?totemId=$encId&name=$encName"
        return if (certFingerprint.isNotBlank()) "$base&fp=$encFp" else base
    }

    fun encodeMatrix(text: String): Array<BooleanArray>? {
        if (text.isEmpty()) return null
        val dataBytes = text.toByteArray(Charsets.UTF_8)
        val version = (1..18).firstOrNull { dataBytes.size <= BYTE_CAPACITY_M[it] } ?: return null

        val totalDataCw = DATA_CODEWORDS_M[version]
        val bits = ArrayList<Int>(totalDataCw * 8)
        appendBits(bits, 0x4, 4)
        appendBits(bits, dataBytes.size, if (version <= 9) 8 else 16)
        for (b in dataBytes) appendBits(bits, b.toInt() and 0xFF, 8)

        val maxBits = totalDataCw * 8
        val termLen = minOf(4, maxBits - bits.size)
        appendBits(bits, 0, termLen)
        while (bits.size % 8 != 0) bits.add(0)

        val dataCw = ByteArray(totalDataCw)
        var cwIdx = 0
        var i = 0
        while (i < bits.size) {
            var value = 0
            for (b in 0 until 8) value = (value shl 1) or bits[i + b]
            dataCw[cwIdx++] = value.toByte()
            i += 8
        }
        var altPad = true
        while (cwIdx < totalDataCw) {
            dataCw[cwIdx++] = if (altPad) 0xEC.toByte() else 0x11.toByte()
            altPad = !altPad
        }

        val eccLen = ECC_PER_BLOCK_M[version]
        val nb1 = NUM_BLOCKS_1_M[version]
        val db1 = DATA_PER_BLOCK_1_M[version]
        val nb2 = NUM_BLOCKS_2_M[version]
        val db2 = DATA_PER_BLOCK_2_M[version]
        val totalBlocks = nb1 + nb2
        val dataBlocks = Array(totalBlocks) { ByteArray(0) }
        val eccBlocks = Array(totalBlocks) { ByteArray(0) }
        val genPoly = buildRsGenerator(eccLen)

        var offset = 0
        for (b in 0 until totalBlocks) {
            val bLen = if (b < nb1) db1 else db2
            dataBlocks[b] = dataCw.copyOfRange(offset, offset + bLen)
            offset += bLen
            eccBlocks[b] = computeRsEcc(dataBlocks[b], eccLen, genPoly)
        }

        val finalCw = ArrayList<Byte>(totalDataCw + totalBlocks * eccLen)
        val maxDataLen = maxOf(db1, db2)
        for (pos in 0 until maxDataLen) {
            for (b in 0 until totalBlocks) {
                if (pos < dataBlocks[b].size) finalCw.add(dataBlocks[b][pos])
            }
        }
        for (pos in 0 until eccLen) {
            for (b in 0 until totalBlocks) finalCw.add(eccBlocks[b][pos])
        }

        val size = version * 4 + 17
        var bestMatrix: Array<BooleanArray>? = null
        var bestPenalty = Int.MAX_VALUE
        for (mask in 0 until 8) {
            val modules = Array(size) { BooleanArray(size) }
            val isFunc = Array(size) { BooleanArray(size) }
            drawFunctionPatterns(modules, isFunc, version, size)
            placeDataBits(modules, isFunc, size, finalCw)
            applyMask(modules, isFunc, size, mask)
            drawFormatBits(modules, isFunc, size, mask)
            val penalty = calculatePenalty(modules, size)
            if (penalty < bestPenalty) {
                bestPenalty = penalty
                bestMatrix = modules
            }
        }
        return bestMatrix
    }

    fun createBitmap(text: String, targetSizePx: Int): Bitmap? {
        val matrix = encodeMatrix(text) ?: return null
        val modCount = matrix.size
        val quiet = 4
        val totalMods = modCount + quiet * 2
        val scale = maxOf(1, targetSizePx / totalMods)
        val imgSize = totalMods * scale
        val pixels = IntArray(imgSize * imgSize) { Color.WHITE }

        for (r in 0 until modCount) {
            for (c in 0 until modCount) {
                if (!matrix[r][c]) continue
                val y0 = (r + quiet) * scale
                val x0 = (c + quiet) * scale
                for (dy in 0 until scale) {
                    val rowOff = (y0 + dy) * imgSize + x0
                    for (dx in 0 until scale) {
                        pixels[rowOff + dx] = Color.BLACK
                    }
                }
            }
        }
        return Bitmap.createBitmap(pixels, imgSize, imgSize, Bitmap.Config.ARGB_8888)
    }

    private fun appendBits(bits: MutableList<Int>, value: Int, count: Int) {
        for (i in count - 1 downTo 0) bits.add((value ushr i) and 1)
    }

    private fun buildRsGenerator(degree: Int): ByteArray {
        val poly = ByteArray(degree)
        poly[degree - 1] = 1
        var root = 1
        for (i in 0 until degree) {
            for (j in 0 until degree) {
                var v = gfMul(poly[j].toInt() and 0xFF, root)
                if (j + 1 < degree) v = v xor (poly[j + 1].toInt() and 0xFF)
                poly[j] = v.toByte()
            }
            root = gfMul(root, 2)
        }
        return poly
    }

    private fun computeRsEcc(data: ByteArray, eccLen: Int, gen: ByteArray): ByteArray {
        val rem = ByteArray(eccLen)
        for (b in data) {
            val factor = (b.toInt() xor rem[0].toInt()) and 0xFF
            for (j in 0 until eccLen - 1) rem[j] = rem[j + 1]
            rem[eccLen - 1] = 0
            for (j in 0 until eccLen) {
                rem[j] = (rem[j].toInt() xor gfMul(gen[j].toInt() and 0xFF, factor)).toByte()
            }
        }
        return rem
    }

    private fun gfMul(a: Int, b: Int): Int = if (a == 0 || b == 0) 0 else gfExp[gfLog[a] + gfLog[b]]

    private fun drawFunctionPatterns(modules: Array<BooleanArray>, isFunc: Array<BooleanArray>, version: Int, size: Int) {
        drawFinderPattern(modules, isFunc, size, 0, 0)
        drawFinderPattern(modules, isFunc, size, size - 7, 0)
        drawFinderPattern(modules, isFunc, size, 0, size - 7)

        for (i in 0 until 8) {
            setFunc(modules, isFunc, size, 7, i, false)
            setFunc(modules, isFunc, size, i, 7, false)
            setFunc(modules, isFunc, size, size - 8, i, false)
            setFunc(modules, isFunc, size, size - 1 - i, 7, false)
            setFunc(modules, isFunc, size, 7, size - 1 - i, false)
            setFunc(modules, isFunc, size, i, size - 8, false)
        }

        for (i in 8 until size - 8) {
            val dark = (i % 2) == 0
            setFunc(modules, isFunc, size, 6, i, dark)
            setFunc(modules, isFunc, size, i, 6, dark)
        }

        val pos = ALIGNMENT_POSITIONS[version]
        for (r in pos) {
            for (c in pos) {
                if (isFunc[r][c]) continue
                drawAlignmentPattern(modules, isFunc, r, c)
            }
        }

        setFunc(modules, isFunc, size, size - 8, 8, true)

        for (i in 0 until 9) {
            if (i != 6) {
                isFunc[8][i] = true
                isFunc[i][8] = true
            }
        }
        for (i in 0 until 8) {
            isFunc[8][size - 1 - i] = true
            isFunc[size - 1 - i][8] = true
        }

        if (version >= 7) {
            var rem = version
            for (i in 0 until 12) {
                rem = (rem shl 1) xor (((rem ushr 11) and 1) * 0x1F25)
            }
            val bits = (version shl 12) or rem
            for (i in 0 until 18) {
                val bit = ((bits ushr i) and 1) != 0
                val a = size - 11 + (i % 3)
                val b = i / 3
                setFunc(modules, isFunc, size, a, b, bit)
                setFunc(modules, isFunc, size, b, a, bit)
            }
        }
    }

    private fun drawFinderPattern(modules: Array<BooleanArray>, isFunc: Array<BooleanArray>, size: Int, r0: Int, c0: Int) {
        for (dr in 0 until 7) {
            for (dc in 0 until 7) {
                val dark = dr == 0 || dr == 6 || dc == 0 || dc == 6 || (dr in 2..4 && dc in 2..4)
                setFunc(modules, isFunc, size, r0 + dr, c0 + dc, dark)
            }
        }
    }

    private fun drawAlignmentPattern(modules: Array<BooleanArray>, isFunc: Array<BooleanArray>, rCenter: Int, cCenter: Int) {
        for (dr in -2..2) {
            for (dc in -2..2) {
                val dist = maxOf(kotlin.math.abs(dr), kotlin.math.abs(dc))
                modules[rCenter + dr][cCenter + dc] = dist != 1
                isFunc[rCenter + dr][cCenter + dc] = true
            }
        }
    }

    private fun setFunc(modules: Array<BooleanArray>, isFunc: Array<BooleanArray>, size: Int, r: Int, c: Int, dark: Boolean) {
        if (r !in 0 until size || c !in 0 until size) return
        modules[r][c] = dark
        isFunc[r][c] = true
    }

    private fun placeDataBits(modules: Array<BooleanArray>, isFunc: Array<BooleanArray>, size: Int, data: List<Byte>) {
        var bitIdx = 0
        val totalBits = data.size * 8
        var upward = true
        var right = size - 1
        while (right >= 1) {
            if (right == 6) right = 5
            for (vert in 0 until size) {
                val r = if (upward) size - 1 - vert else vert
                for (lr in 0 until 2) {
                    val c = right - lr
                    if (isFunc[r][c]) continue
                    var dark = false
                    if (bitIdx < totalBits) {
                        dark = (((data[bitIdx ushr 3].toInt() and 0xFF) ushr (7 - (bitIdx and 7))) and 1) != 0
                        bitIdx++
                    }
                    modules[r][c] = dark
                }
            }
            upward = !upward
            right -= 2
        }
    }

    private fun applyMask(modules: Array<BooleanArray>, isFunc: Array<BooleanArray>, size: Int, mask: Int) {
        for (r in 0 until size) {
            for (c in 0 until size) {
                if (isFunc[r][c]) continue
                val invert = when (mask) {
                    0 -> ((r + c) % 2) == 0
                    1 -> (r % 2) == 0
                    2 -> (c % 3) == 0
                    3 -> ((r + c) % 3) == 0
                    4 -> (((r / 2) + (c / 3)) % 2) == 0
                    5 -> ((r * c) % 2 + (r * c) % 3) == 0
                    6 -> ((((r * c) % 2) + ((r * c) % 3)) % 2) == 0
                    else -> ((((r + c) % 2) + ((r * c) % 3)) % 2) == 0
                }
                if (invert) modules[r][c] = !modules[r][c]
            }
        }
    }

    private fun drawFormatBits(modules: Array<BooleanArray>, isFunc: Array<BooleanArray>, size: Int, mask: Int) {
        val data = mask // ECC M = 00
        var rem = data
        for (i in 0 until 10) rem = (rem shl 1) xor (((rem ushr 9) and 1) * 0x537)
        val bits = ((data shl 10) or rem) xor 0x5412

        for (i in 0..5) modules[8][i] = ((bits ushr i) and 1) != 0
        modules[8][7] = ((bits ushr 6) and 1) != 0
        modules[8][8] = ((bits ushr 7) and 1) != 0
        modules[7][8] = ((bits ushr 8) and 1) != 0
        for (i in 9 until 15) modules[14 - i][8] = ((bits ushr i) and 1) != 0
        for (i in 0 until 8) modules[size - 1 - i][8] = ((bits ushr i) and 1) != 0
        for (i in 8 until 15) modules[8][size - 15 + i] = ((bits ushr i) and 1) != 0
    }

    private fun calculatePenalty(modules: Array<BooleanArray>, size: Int): Int {
        var penalty = 0
        for (r in 0 until size) {
            var runH = 1
            var runV = 1
            for (c in 1 until size) {
                if (modules[r][c] == modules[r][c - 1]) runH++
                else {
                    if (runH >= 5) penalty += 3 + (runH - 5)
                    runH = 1
                }
                if (modules[c][r] == modules[c - 1][r]) runV++
                else {
                    if (runV >= 5) penalty += 3 + (runV - 5)
                    runV = 1
                }
            }
            if (runH >= 5) penalty += 3 + (runH - 5)
            if (runV >= 5) penalty += 3 + (runV - 5)
        }
        for (r in 0 until size - 1) {
            for (c in 0 until size - 1) {
                val v = modules[r][c]
                if (modules[r][c + 1] == v && modules[r + 1][c] == v && modules[r + 1][c + 1] == v) penalty += 3
            }
        }
        var darkCount = 0
        for (r in 0 until size) for (c in 0 until size) if (modules[r][c]) darkCount++
        val total = size * size
        val k = kotlin.math.abs((darkCount * 20 - total * 10) / total)
        penalty += k * 10
        return penalty
    }
}
