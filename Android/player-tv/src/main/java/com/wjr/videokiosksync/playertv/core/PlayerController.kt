package com.wjr.videokiosksync.playertv.core

import com.wjr.videokiosksync.playertv.model.EmergencyAlertRequest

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

    // Stage 1 v1.1.5 parity callbacks (default no-ops preserve compatibility with test fakes)
    fun openStandby() {}
    fun isKioskOpen(): Boolean = getPlaybackSnapshot().currentFile.isNotBlank()
    fun isInForeground(): Boolean = true
    fun showEmergencyAlert(alert: EmergencyAlertRequest) {}
    fun clearEmergencyAlert() {}
    fun getActiveAlert(): EmergencyAlertRequest? = null
    fun getQueuedAlerts(): List<EmergencyAlertRequest> = emptyList()
    fun reloadPlaylistRules() {}
    fun restartApp() {}
    fun getDisplayResolution(): String = ""
    fun captureScreenshot(): ByteArray? = null
    fun onOtaUpdateProgress(message: String?) {}
    fun onOtaUpdateStaged(version: String, apkFile: java.io.File) {}
    fun onWeatherConfigChanged() {}
    fun onRssConfigChanged() {}
    fun onLayoutConfigChanged() {}
    fun checkGithubUpdateNow() {}
}
