package com.wjr.videokiosksync.client.e2e.harness

import android.content.ContentProvider
import android.content.ContentValues
import android.content.Context
import android.content.pm.ProviderInfo
import android.database.Cursor
import android.database.MatrixCursor
import android.net.Uri
import android.os.Looper
import android.os.ParcelFileDescriptor
import android.provider.OpenableColumns
import com.wjr.videokiosksync.client.network.SyncApiClient
import org.robolectric.Shadows
import org.robolectric.shadows.ShadowContentResolver
import java.io.FileNotFoundException
import java.nio.file.Files
import java.nio.file.Path
import java.util.Comparator
import java.util.Locale
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

object E2eTestHarness {

    private const val PREFS_NAME = "vks_client_prefs"
    private const val FILE_PROVIDER_AUTHORITY = "com.wjr.videokiosksync.client.e2e.fileprovider"
    private val registeredFiles = ConcurrentHashMap<String, Path>()

    fun resetPrefs(context: Context) {
        context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            .edit()
            .clear()
            .commit()
    }

    fun createTempMediaDir(prefix: String = "vks_e2e_media"): Path {
        return Files.createTempDirectory(prefix)
    }

    fun createSampleFile(dir: Path, name: String, sizeBytes: Int = 1024): Path {
        Files.createDirectories(dir)
        val target = dir.resolve(name)
        val seed = name.hashCode()
        val payload = ByteArray(sizeBytes.coerceAtLeast(0)) { i ->
            ((i * 31 + seed) and 0xFF).toByte()
        }
        Files.write(target, payload)
        return target
    }

    fun createContentUri(context: Context, file: Path): Uri {
        val provider = E2eFileContentProvider()
        val info = ProviderInfo().apply {
            authority = FILE_PROVIDER_AUTHORITY
            exported = false
        }
        provider.attachInfo(context.applicationContext ?: context, info)
        ShadowContentResolver.registerProviderInternal(FILE_PROVIDER_AUTHORITY, provider)

        val token = UUID.randomUUID().toString().replace("-", "")
        registeredFiles[token] = file.toAbsolutePath()
        return Uri.Builder()
            .scheme("content")
            .authority(FILE_PROVIDER_AUTHORITY)
            .appendPath(token)
            .appendPath(file.fileName.toString())
            .build()
    }

    fun waitUntil(
        timeoutMs: Long = 5000L,
        intervalMs: Long = 50L,
        condition: () -> Boolean
    ) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (true) {
            if (Looper.myLooper() == Looper.getMainLooper()) {
                try {
                    Shadows.shadowOf(Looper.getMainLooper()).idle()
                } catch (_: Throwable) {
                }
            }
            if (condition()) {
                return
            }
            if (System.currentTimeMillis() >= deadline) {
                throw AssertionError("Condition was not satisfied within ${timeoutMs}ms")
            }
            Thread.sleep(intervalMs)
        }
    }

    fun createApiClient(
        server: FakePlayerServer,
        authToken: String = "",
        clientName: String = "Usuario1",
        clientHostname: String = "AndroidTest",
        onSessionLost: ((String) -> Unit)? = null
    ): SyncApiClient {
        return SyncApiClient(
            baseUrl = server.baseUrl,
            authToken = authToken,
            clientName = clientName,
            clientHostname = clientHostname,
            onSessionLost = onSessionLost
        )
    }

    fun deleteRecursively(root: Path?) {
        if (root == null || !Files.exists(root)) return
        Files.walk(root).use { stream ->
            stream.sorted(Comparator.reverseOrder()).forEach { path ->
                try {
                    Files.deleteIfExists(path)
                } catch (_: Exception) {
                }
            }
        }
    }

    private class E2eFileContentProvider : ContentProvider() {
        override fun onCreate(): Boolean = true

        override fun query(
            uri: Uri,
            projection: Array<out String>?,
            selection: String?,
            selectionArgs: Array<out String>?,
            sortOrder: String?
        ): Cursor? {
            val file = resolveFile(uri) ?: return null
            val cols = projection ?: arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE)
            val cursor = MatrixCursor(cols, 1)
            val row = Array<Any?>(cols.size) { index ->
                when (cols[index]) {
                    OpenableColumns.DISPLAY_NAME -> file.fileName.toString()
                    OpenableColumns.SIZE -> Files.size(file)
                    else -> null
                }
            }
            cursor.addRow(row)
            return cursor
        }

        override fun getType(uri: Uri): String {
            val name = resolveFile(uri)?.fileName?.toString()?.lowercase(Locale.ROOT) ?: ""
            return when {
                name.endsWith(".mp4") || name.endsWith(".m4v") -> "video/mp4"
                name.endsWith(".mkv") -> "video/x-matroska"
                name.endsWith(".webm") -> "video/webm"
                name.endsWith(".png") -> "image/png"
                name.endsWith(".jpg") || name.endsWith(".jpeg") -> "image/jpeg"
                else -> "application/octet-stream"
            }
        }

        override fun openFile(uri: Uri, mode: String): ParcelFileDescriptor {
            val file = resolveFile(uri) ?: throw FileNotFoundException("Unknown E2E content URI: $uri")
            if (!Files.exists(file)) {
                throw FileNotFoundException("File not found for URI: $uri")
            }
            return ParcelFileDescriptor.open(file.toFile(), ParcelFileDescriptor.MODE_READ_ONLY)
        }

        override fun insert(uri: Uri, values: ContentValues?): Uri? = null

        override fun delete(uri: Uri, selection: String?, selectionArgs: Array<out String>?): Int = 0

        override fun update(
            uri: Uri,
            values: ContentValues?,
            selection: String?,
            selectionArgs: Array<out String>?
        ): Int = 0

        private fun resolveFile(uri: Uri): Path? {
            val key = uri.pathSegments.firstOrNull() ?: return null
            return registeredFiles[key]
        }
    }
}
