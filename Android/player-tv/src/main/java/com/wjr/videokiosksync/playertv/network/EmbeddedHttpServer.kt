package com.wjr.videokiosksync.playertv.network

import com.wjr.videokiosksync.playertv.AppInfo
import java.io.BufferedInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.FileInputStream
import java.io.InputStream
import java.io.OutputStream
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.URLDecoder
import java.util.concurrent.ArrayBlockingQueue
import java.util.concurrent.ThreadPoolExecutor
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLServerSocket
import javax.net.ssl.SSLServerSocketFactory
import javax.net.ssl.SSLSocket

data class HttpRequestContext(
    val method: String,
    val path: String,
    val queryParams: Map<String, String>,
    val headers: Map<String, String>,
    val contentLength: Long,
    val remoteIp: String,
    val bodyStream: InputStream
) {
    fun header(name: String): String? = headers[name.lowercase()]

    fun readBodyAsString(maxBytes: Int = 1024 * 1024): String {
        if (contentLength <= 0L) return ""
        val toRead = minOf(contentLength, maxBytes.toLong()).toInt()
        val buf = ByteArray(toRead)
        var offset = 0
        while (offset < toRead) {
            val n = bodyStream.read(buf, offset, toRead - offset)
            if (n <= 0) break
            offset += n
        }
        return String(buf, 0, offset, Charsets.UTF_8)
    }
}

class EmbeddedHttpServer(
    private val router: ApiRouter,
    private val sslServerSocketFactory: SSLServerSocketFactory? = null
) {
    private val lock = Any()
    private var executor: ThreadPoolExecutor? = null
    private var serverSocket: ServerSocket? = null
    @Volatile private var running = false
    @Volatile var port: Int = 0
        private set

    fun startWithFallback(preferredPort: Int, maxFallbackSteps: Int = 10): Pair<Int, String?> {
        val basePort = if (preferredPort > 0) preferredPort else AppInfo.DEFAULT_HTTP_PORT
        var lastErr: String? = null
        for (i in 0..maxFallbackSteps.coerceAtLeast(0)) {
            val candidate = basePort + i
            if (candidate > 65535) break
            val (ok, err) = start(candidate)
            if (ok) return candidate to null
            lastErr = err
        }
        val (okAny, errAny) = start(0)
        if (okAny) return port to null
        return 0 to (errAny ?: lastErr ?: "Não foi possível abrir porta HTTP.")
    }

    fun start(bindPort: Int): Pair<Boolean, String?> {
        synchronized(lock) {
            if (running) return true to null
            return try {
                val ss = if (sslServerSocketFactory != null) {
                    (sslServerSocketFactory.createServerSocket() as SSLServerSocket).apply {
                        reuseAddress = true
                        val allowed = supportedProtocols.filter { it == "TLSv1.2" || it == "TLSv1.3" }
                        if (allowed.isNotEmpty()) {
                            enabledProtocols = allowed.toTypedArray()
                        }
                        bind(InetSocketAddress(InetAddress.getByName("0.0.0.0"), bindPort))
                    }
                } else {
                    ServerSocket().apply {
                        reuseAddress = true
                        bind(InetSocketAddress(InetAddress.getByName("0.0.0.0"), bindPort))
                    }
                }
                serverSocket = ss
                port = ss.localPort
                executor = ThreadPoolExecutor(
                    4,
                    24,
                    60L,
                    TimeUnit.SECONDS,
                    ArrayBlockingQueue(64)
                )
                running = true
                Thread({ acceptLoop(ss) }, "VKS_TV_HttpAccept").apply {
                    isDaemon = true
                    start()
                }
                true to null
            } catch (ex: Exception) {
                false to (ex.message ?: "Erro ao iniciar HTTP")
            }
        }
    }

    fun stop() {
        synchronized(lock) {
            running = false
            try { serverSocket?.close() } catch (_: Exception) {}
            serverSocket = null
            try { executor?.shutdownNow() } catch (_: Exception) {}
            executor = null
        }
    }

    private fun acceptLoop(ss: ServerSocket) {
        while (running && !ss.isClosed) {
            try {
                val client = ss.accept()
                val pool = executor
                if (pool != null && !pool.isShutdown) {
                    try {
                        pool.execute { handleClient(client) }
                    } catch (_: Exception) {
                        try { client.close() } catch (_: Exception) {}
                    }
                } else {
                    try { client.close() } catch (_: Exception) {}
                }
            } catch (_: Exception) {
                if (!running) break
            }
        }
    }

    private fun handleClient(socket: Socket) {
        try {
            socket.soTimeout = 15_000
            if (socket is SSLSocket) {
                socket.startHandshake()
            }
            val input = BufferedInputStream(socket.getInputStream(), 65536)
            val output = socket.getOutputStream()

            val requestLine = readAsciiLine(input) ?: return
            val parts = requestLine.split(' ')
            if (parts.size < 2) return
            val method = parts[0].trim().uppercase()
            val rawTarget = parts[1].trim()

            val qIdx = rawTarget.indexOf('?')
            val path = if (qIdx >= 0) rawTarget.substring(0, qIdx) else rawTarget
            val queryStr = if (qIdx >= 0) rawTarget.substring(qIdx + 1) else ""
            val queryParams = parseQuery(queryStr)

            val headers = HashMap<String, String>()
            while (true) {
                val line = readAsciiLine(input) ?: break
                if (line.isEmpty()) break
                val colon = line.indexOf(':')
                if (colon > 0) {
                    val k = line.substring(0, colon).trim().lowercase()
                    val v = line.substring(colon + 1).trim()
                    headers[k] = v
                }
            }

            if (path.startsWith("/api/media/upload") || path.startsWith("/api/media/file")) {
                socket.soTimeout = 300_000
            }

            val isChunked = headers["transfer-encoding"]?.contains("chunked", ignoreCase = true) == true
            val contentLength = if (isChunked) -1L else (headers["content-length"]?.toLongOrNull() ?: 0L)
            val remoteIp = socket.inetAddress?.hostAddress ?: ""
            val bodyStream: InputStream = if (isChunked) ChunkedInputStream(input) else input

            val req = HttpRequestContext(
                method = method,
                path = path,
                queryParams = queryParams,
                headers = headers,
                contentLength = contentLength,
                remoteIp = remoteIp,
                bodyStream = bodyStream
            )

            router.handle(
                req = req,
                respond = { statusCode, jsonBody ->
                    writeJsonResponse(output, statusCode, jsonBody)
                },
                respondFile = { file, mimeType ->
                    val rangeHeader = req.header("range")
                    if (!rangeHeader.isNullOrBlank()) {
                        writeRangeFileResponse(output, file, mimeType, rangeHeader)
                    } else {
                        writeFileResponse(output, file, mimeType, acceptRanges = true)
                    }
                },
                respondWithHeaders = { statusCode, jsonBody, extraHeaders ->
                    writeJsonResponse(output, statusCode, jsonBody, extraHeaders)
                },
                respondBytes = { statusCode, bytes, contentType, extraHeaders ->
                    writeBytesResponse(output, statusCode, bytes, contentType, extraHeaders)
                }
            )
        } catch (ex: Exception) {
            try {
                android.util.Log.w("VksHttp", "Client error (${socket.inetAddress?.hostAddress}): ${ex.javaClass.simpleName}: ${ex.message}")
            } catch (_: Exception) {}
        } finally {
            try { socket.close() } catch (_: Exception) {}
        }
    }

    private fun readAsciiLine(input: BufferedInputStream): String? {
        val baos = ByteArrayOutputStream(128)
        var prev = -1
        while (true) {
            val b = input.read()
            if (b < 0) {
                return if (baos.size() == 0) null else baos.toString("UTF-8")
            }
            if (b == '\n'.code) {
                val raw = baos.toByteArray()
                val len = if (prev == '\r'.code && raw.isNotEmpty()) raw.size - 1 else raw.size
                return String(raw, 0, len, Charsets.UTF_8)
            }
            baos.write(b)
            prev = b
        }
    }

    private fun parseQuery(query: String): Map<String, String> {
        if (query.isEmpty()) return emptyMap()
        val map = LinkedHashMap<String, String>()
        for (pair in query.split('&')) {
            if (pair.isEmpty()) continue
            val eq = pair.indexOf('=')
            val k = if (eq >= 0) decodeUrl(pair.substring(0, eq)) else decodeUrl(pair)
            val v = if (eq >= 0) decodeUrl(pair.substring(eq + 1)) else ""
            map[k] = v
        }
        return map
    }

    private fun decodeUrl(s: String): String = try {
        URLDecoder.decode(s, "UTF-8")
    } catch (_: Exception) {
        s
    }

    private fun writeJsonResponse(
        output: OutputStream,
        statusCode: Int,
        jsonBody: String,
        extraHeaders: Map<String, String> = emptyMap()
    ) {
        val bytes = jsonBody.toByteArray(Charsets.UTF_8)
        val reason = when (statusCode) {
            200 -> "OK"
            206 -> "Partial Content"
            400 -> "Bad Request"
            401 -> "Unauthorized"
            403 -> "Forbidden"
            404 -> "Not Found"
            409 -> "Conflict"
            416 -> "Range Not Satisfiable"
            423 -> "Locked"
            429 -> "Too Many Requests"
            503 -> "Service Unavailable"
            507 -> "Insufficient Storage"
            else -> "Internal Server Error"
        }
        val header = buildString {
            append("HTTP/1.1 ").append(statusCode).append(' ').append(reason).append("\r\n")
            append("Content-Type: application/json; charset=utf-8\r\n")
            append("Content-Length: ").append(bytes.size).append("\r\n")
            for ((k, v) in extraHeaders) {
                append(k).append(": ").append(v).append("\r\n")
            }
            append("Connection: close\r\n\r\n")
        }.toByteArray(Charsets.US_ASCII)
        output.write(header)
        output.write(bytes)
        output.flush()
    }

    private fun writeBytesResponse(
        output: OutputStream,
        statusCode: Int,
        bytes: ByteArray,
        contentType: String,
        extraHeaders: Map<String, String> = emptyMap()
    ) {
        val reason = when (statusCode) {
            200 -> "OK"
            503 -> "Service Unavailable"
            else -> "OK"
        }
        val header = buildString {
            append("HTTP/1.1 ").append(statusCode).append(' ').append(reason).append("\r\n")
            append("Content-Type: ").append(contentType).append("\r\n")
            append("Content-Length: ").append(bytes.size).append("\r\n")
            for ((k, v) in extraHeaders) {
                append(k).append(": ").append(v).append("\r\n")
            }
            append("Connection: close\r\n\r\n")
        }.toByteArray(Charsets.US_ASCII)
        output.write(header)
        output.write(bytes)
        output.flush()
    }

    private fun writeFileResponse(
        output: OutputStream,
        file: File,
        mimeType: String,
        acceptRanges: Boolean = false
    ) {
        val len = file.length()
        val header = buildString {
            append("HTTP/1.1 200 OK\r\n")
            append("Content-Type: ").append(mimeType).append("\r\n")
            append("Content-Length: ").append(len).append("\r\n")
            if (acceptRanges) append("Accept-Ranges: bytes\r\n")
            append("Connection: close\r\n\r\n")
        }.toByteArray(Charsets.US_ASCII)
        output.write(header)
        FileInputStream(file).use { fis ->
            val buf = ByteArray(65536)
            while (true) {
                val read = fis.read(buf)
                if (read <= 0) break
                output.write(buf, 0, read)
            }
        }
        output.flush()
    }

    private fun writeRangeFileResponse(
        output: OutputStream,
        file: File,
        mimeType: String,
        rangeHeader: String
    ) {
        val totalLen = file.length()
        if (totalLen <= 0L) {
            writeFileResponse(output, file, mimeType, acceptRanges = true)
            return
        }
        val trimmed = rangeHeader.trim()
        if (!trimmed.startsWith("bytes=", ignoreCase = true)) {
            writeFileResponse(output, file, mimeType, acceptRanges = true)
            return
        }
        val spec = trimmed.substring(6).substringBefore(',').trim()
        val dash = spec.indexOf('-')
        if (dash < 0) {
            writeFileResponse(output, file, mimeType, acceptRanges = true)
            return
        }
        val startStr = spec.substring(0, dash).trim()
        val endStr = spec.substring(dash + 1).trim()
        val start: Long
        val end: Long
        if (startStr.isEmpty() && endStr.isNotEmpty()) {
            val suffix = endStr.toLongOrNull() ?: return writeRangeNotSatisfiable(output, totalLen)
            start = (totalLen - suffix).coerceAtLeast(0L)
            end = totalLen - 1L
        } else {
            start = startStr.toLongOrNull() ?: return writeRangeNotSatisfiable(output, totalLen)
            end = if (endStr.isEmpty()) totalLen - 1L else (endStr.toLongOrNull() ?: return writeRangeNotSatisfiable(output, totalLen))
        }
        if (start < 0L || start >= totalLen || end < start) {
            writeRangeNotSatisfiable(output, totalLen)
            return
        }
        val effectiveEnd = minOf(end, totalLen - 1L)
        val contentLen = effectiveEnd - start + 1L
        val header = buildString {
            append("HTTP/1.1 206 Partial Content\r\n")
            append("Content-Type: ").append(mimeType).append("\r\n")
            append("Accept-Ranges: bytes\r\n")
            append("Content-Range: bytes ").append(start).append('-').append(effectiveEnd).append('/').append(totalLen).append("\r\n")
            append("Content-Length: ").append(contentLen).append("\r\n")
            append("Connection: close\r\n\r\n")
        }.toByteArray(Charsets.US_ASCII)
        output.write(header)
        FileInputStream(file).use { fis ->
            var skipped = 0L
            while (skipped < start) {
                val n = fis.skip(start - skipped)
                if (n <= 0L) break
                skipped += n
            }
            var remaining = contentLen
            val buf = ByteArray(65536)
            while (remaining > 0L) {
                val toRead = minOf(buf.size.toLong(), remaining).toInt()
                val read = fis.read(buf, 0, toRead)
                if (read <= 0) break
                output.write(buf, 0, read)
                remaining -= read
            }
        }
        output.flush()
    }

    private fun writeRangeNotSatisfiable(output: OutputStream, totalLen: Long) {
        val header = buildString {
            append("HTTP/1.1 416 Range Not Satisfiable\r\n")
            append("Content-Range: bytes */").append(totalLen).append("\r\n")
            append("Content-Length: 0\r\n")
            append("Connection: close\r\n\r\n")
        }.toByteArray(Charsets.US_ASCII)
        output.write(header)
        output.flush()
    }

    private class ChunkedInputStream(private val raw: BufferedInputStream) : InputStream() {
        private var remainingInChunk = 0
        private var eof = false

        override fun read(): Int {
            val single = ByteArray(1)
            val n = read(single, 0, 1)
            return if (n <= 0) -1 else (single[0].toInt() and 0xFF)
        }

        override fun read(b: ByteArray, off: Int, len: Int): Int {
            if (eof || len <= 0) return -1
            if (remainingInChunk <= 0) {
                if (!readNextChunkHeader()) return -1
            }
            val toRead = minOf(len, remainingInChunk)
            val n = raw.read(b, off, toRead)
            if (n <= 0) {
                eof = true
                return -1
            }
            remainingInChunk -= n
            if (remainingInChunk == 0) {
                consumeCrlf()
            }
            return n
        }

        private fun readNextChunkHeader(): Boolean {
            val line = readLine() ?: run {
                eof = true
                return false
            }
            val semi = line.indexOf(';')
            val sizeHex = (if (semi >= 0) line.substring(0, semi) else line).trim()
            val size = sizeHex.toIntOrNull(16) ?: run {
                eof = true
                return false
            }
            if (size <= 0) {
                while (true) {
                    val trailer = readLine() ?: break
                    if (trailer.isEmpty()) break
                }
                eof = true
                return false
            }
            remainingInChunk = size
            return true
        }

        private fun consumeCrlf() {
            val first = raw.read()
            if (first == '\r'.code) {
                raw.read()
            }
        }

        private fun readLine(): String? {
            val baos = ByteArrayOutputStream(64)
            var prev = -1
            while (true) {
                val b = raw.read()
                if (b < 0) return if (baos.size() == 0) null else baos.toString("UTF-8")
                if (b == '\n'.code) {
                    val bytes = baos.toByteArray()
                    val len = if (prev == '\r'.code && bytes.isNotEmpty()) bytes.size - 1 else bytes.size
                    return String(bytes, 0, len, Charsets.US_ASCII)
                }
                baos.write(b)
                prev = b
            }
        }
    }
}
