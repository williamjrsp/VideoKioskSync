package com.wjr.videokiosksync.playertv.core

data class PlaybackSnapshot(
    val isPlaying: Boolean = false,
    val currentFile: String = "",
    val currentFileName: String = "",
    val positionSeconds: Double = 0.0,
    val durationSeconds: Double = 0.0,
    val isMuted: Boolean = false
)

interface PlayerController {
    fun getPlaybackSnapshot(): PlaybackSnapshot
    fun play()
    fun pause()
    fun stop()
    fun playNext()
    fun playPrevious()
    fun playFile(filePath: String)
    fun setMuted(muted: Boolean)
    fun closeKiosk()
    fun applyLoopMode(playlistMode: Boolean)
    fun applyStartupMode(startupMode: String)
    fun onFolderChanged(newFolderPath: String)
    fun onTotemRenamed(newName: String)
    fun onUploadProgress(fileName: String, percent: Int, completed: Boolean, error: String?)
}
