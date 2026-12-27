package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.AppInfo
import com.wjr.videokiosksync.playertv.model.MediaItem
import java.io.File
import java.text.SimpleDateFormat
import java.time.LocalDateTime
import java.util.Date
import java.util.Locale

class PlaylistManager(
    initialFolderPath: String,
    private val rulesStore: PlaylistRulesStore? = null
) {
    private val lock = Any()
    private var folderDir = File(initialFolderPath)
    private val files = mutableListOf<File>()
    private var currentIndex: Int = 0

    init {
        refresh()
    }

    fun getFolderPath(): String = synchronized(lock) { folderDir.absolutePath }

    fun setFolder(path: String, preferredFilePath: String? = null) {
        synchronized(lock) {
            folderDir = File(path)
            if (!folderDir.exists()) folderDir.mkdirs()
            refresh(preferredFilePath)
        }
    }

    fun reloadRules() {
        refresh()
    }

    fun refresh(preferredFilePath: String? = null) {
        synchronized(lock) {
            val prevCurrent = preferredFilePath ?: currentFile?.absolutePath
            files.clear()
            if (!folderDir.exists()) folderDir.mkdirs()
            val rawList = folderDir.listFiles()
                ?.filter { it.isFile && AppInfo.isMediaFile(it.name) }
                ?: emptyList()
            val ordered = rulesStore?.applyOrder(folderDir.absolutePath, rawList)
                ?: rawList.sortedBy { it.name.lowercase(Locale.getDefault()) }
            files.addAll(ordered)
            currentIndex = if (files.isEmpty()) {
                0
            } else {
                val idx = if (!prevCurrent.isNullOrBlank()) {
                    files.indexOfFirst { it.absolutePath.equals(prevCurrent, true) || it.name.equals(File(prevCurrent).name, true) }
                } else -1
                if (idx >= 0) idx else 0
            }
        }
    }

    val count: Int
        get() = synchronized(lock) { files.size }

    val currentFile: File?
        get() = synchronized(lock) {
            if (files.isEmpty()) null
            else files[currentIndex.coerceIn(0, files.lastIndex)]
        }

    fun next(): File? = synchronized(lock) {
        if (files.isEmpty()) return@synchronized null
        currentIndex = (currentIndex + 1) % files.size
        files[currentIndex]
    }

    fun previous(): File? = synchronized(lock) {
        if (files.isEmpty()) return@synchronized null
        currentIndex = if (currentIndex - 1 < 0) files.lastIndex else currentIndex - 1
        files[currentIndex]
    }

    fun nextPlayable(localNow: LocalDateTime = LocalDateTime.now()): File? = synchronized(lock) {
        if (files.isEmpty()) return@synchronized null
        val store = rulesStore ?: return@synchronized next()
        val folder = folderDir.absolutePath
        for (step in 1..files.size) {
            val candidateIdx = (currentIndex + step) % files.size
            val candidate = files[candidateIdx]
            if (store.isMediaActiveAt(folder, candidate.name, localNow)) {
                currentIndex = candidateIdx
                return@synchronized candidate
            }
        }
        null
    }

    fun previousPlayable(localNow: LocalDateTime = LocalDateTime.now()): File? = synchronized(lock) {
        if (files.isEmpty()) return@synchronized null
        val store = rulesStore ?: return@synchronized previous()
        val folder = folderDir.absolutePath
        for (step in 1..files.size) {
            val candidateIdx = (currentIndex - step + files.size) % files.size
            val candidate = files[candidateIdx]
            if (store.isMediaActiveAt(folder, candidate.name, localNow)) {
                currentIndex = candidateIdx
                return@synchronized candidate
            }
        }
        null
    }

    fun selectByName(fileName: String): File? = synchronized(lock) {
        val idx = files.indexOfFirst { it.name.equals(fileName, true) || it.absolutePath.equals(fileName, true) }
        if (idx >= 0) {
            currentIndex = idx
            files[idx]
        } else null
    }

    fun getMediaItems(localNow: LocalDateTime = LocalDateTime.now()): List<MediaItem> = synchronized(lock) {
        val fmt = SimpleDateFormat("dd/MM/yyyy HH:mm", Locale.getDefault())
        val folder = folderDir.absolutePath
        files.mapIndexed { idx, f ->
            val disabled = rulesStore?.isDisabled(folder, f.name) ?: false
            val sched = rulesStore?.getSchedule(folder, f.name)
            val scheduledNow = rulesStore?.isScheduleActiveAt(sched, localNow) ?: true
            MediaItem(
                fileName = f.name,
                filePath = f.absolutePath,
                sizeBytes = f.length(),
                sizeFormatted = formatBytes(f.length()),
                lastModified = fmt.format(Date(f.lastModified())),
                isImage = AppInfo.isImageFile(f.name),
                isDisabled = disabled,
                orderIndex = idx,
                schedule = sched,
                isCurrentlyScheduled = scheduledNow
            )
        }
    }

    private fun formatBytes(bytes: Long): String {
        if (bytes >= 1024L * 1024L * 1024L) return String.format(Locale.US, "%.2f GB", bytes / (1024.0 * 1024.0 * 1024.0))
        if (bytes >= 1024L * 1024L) return String.format(Locale.US, "%.1f MB", bytes / (1024.0 * 1024.0))
        if (bytes >= 1024L) return String.format(Locale.US, "%.0f KB", bytes / 1024.0)
        return "$bytes B"
    }
}
