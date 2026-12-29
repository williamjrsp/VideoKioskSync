package com.wjr.videokiosksync.playertv

import android.Manifest
import android.app.UiModeManager
import android.content.Intent
import android.content.pm.PackageManager
import android.content.res.Configuration
import android.graphics.Bitmap
import android.graphics.Canvas
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.os.FileObserver
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.provider.Settings
import android.view.KeyEvent
import android.view.PixelCopy
import android.view.WindowManager
import android.widget.FrameLayout
import java.io.ByteArrayOutputStream
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.content.ContextCompat
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.focusable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.wrapContentHeight
import androidx.compose.foundation.layout.wrapContentWidth
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.VolumeOff
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.Pause
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.SkipNext
import androidx.compose.material.icons.rounded.SkipPrevious
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material.icons.rounded.Visibility
import androidx.compose.material.icons.rounded.VisibilityOff
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.draw.scale
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.media3.common.MediaItem
import androidx.media3.common.PlaybackException
import androidx.media3.common.Player
import androidx.media3.exoplayer.DefaultLoadControl
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.ui.AspectRatioFrameLayout
import androidx.media3.ui.PlayerView
import coil.compose.AsyncImage
import com.wjr.videokiosksync.playertv.core.AlertQueueManager
import com.wjr.videokiosksync.playertv.core.AuditLogger
import com.wjr.videokiosksync.playertv.core.GithubUpdateChecker
import com.wjr.videokiosksync.playertv.core.KioskLauncherHelper
import com.wjr.videokiosksync.playertv.core.OtaUpdateManager
import com.wjr.videokiosksync.playertv.core.PairingService
import com.wjr.videokiosksync.playertv.core.PermissionHelper
import com.wjr.videokiosksync.playertv.core.PermissionStatus
import com.wjr.videokiosksync.playertv.core.PlaybackSnapshot
import com.wjr.videokiosksync.playertv.core.PlayerController
import com.wjr.videokiosksync.playertv.core.PlaylistManager
import com.wjr.videokiosksync.playertv.core.PlaylistRulesStore
import com.wjr.videokiosksync.playertv.core.QrCodeGenerator
import com.wjr.videokiosksync.playertv.core.RssFeedService
import com.wjr.videokiosksync.playertv.core.RssHeadline
import com.wjr.videokiosksync.playertv.core.ScheduledAlertStore
import com.wjr.videokiosksync.playertv.core.SessionManager
import com.wjr.videokiosksync.playertv.core.WeatherData
import com.wjr.videokiosksync.playertv.core.WeatherIconKind
import com.wjr.videokiosksync.playertv.core.WeatherService
import com.wjr.videokiosksync.playertv.core.UpdateCheckResult
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import com.wjr.videokiosksync.playertv.data.normalizeScreenLayout
import com.wjr.videokiosksync.playertv.model.EmergencyAlertRequest
import com.wjr.videokiosksync.playertv.network.ApiRouter
import com.wjr.videokiosksync.playertv.network.DiscoveryService
import com.wjr.videokiosksync.playertv.network.EmbeddedHttpServer
import com.wjr.videokiosksync.playertv.network.TlsCertificateManager
import com.wjr.videokiosksync.playertv.service.PlayerForegroundService
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class MainActivity : ComponentActivity(), PlayerController {

    private lateinit var config: PlayerConfig
    private lateinit var playlist: PlaylistManager
    private lateinit var pairingService: PairingService
    private lateinit var sessionManager: SessionManager
    private lateinit var rulesStore: PlaylistRulesStore
    private lateinit var scheduledAlertStore: ScheduledAlertStore
    private lateinit var alertQueue: AlertQueueManager
    private lateinit var auditLogger: AuditLogger
    private lateinit var otaUpdateManager: OtaUpdateManager
    private lateinit var githubUpdateChecker: GithubUpdateChecker
    private var lastGithubCheckMs = 0L
    private var mediaFileObserver: FileObserver? = null
    private var lastScheduledAlertCheckMs = 0L
    private var wasPlayingBeforeFullscreenAlert = false
    @Volatile private var isActivityInForeground = false
    private var wasPlayingBeforeBackground = false
    private var bootCreateStartMs = 0L
    private var firstPlayLogged = false
    private var activePlayerView: PlayerView? = null
    private var httpServer: EmbeddedHttpServer? = null
    private var discoveryService: DiscoveryService? = null
    private var exoPlayer: ExoPlayer? = null
    private var wakeLock: PowerManager.WakeLock? = null
    private var wifiLock: WifiManager.WifiLock? = null

    private val mainHandler = Handler(Looper.getMainLooper())
    private val clockFmt = SimpleDateFormat("HH:mm", Locale.getDefault())
    private val dateFmt = SimpleDateFormat("dd/MM/yyyy", Locale.getDefault())
    private var lastLanIpCheckMs = 0L
    @Volatile private var cachedLanIp = "127.0.0.1"
    private var imageSlideRunnable: Runnable? = null
    private var statusPollRunnable: Runnable? = null
    private var pinAutoHideRunnable: Runnable? = null
    private var mediaControlsAutoHideRunnable: Runnable? = null
    private var exitHintAutoHideRunnable: Runnable? = null

    // UI State
    private var currentMediaPath by mutableStateOf("")
    private var currentIsImage by mutableStateOf(false)
    private var isPlayingState by mutableStateOf(false)
    private var isMutedState by mutableStateOf(false)
    private var rotationDegrees by mutableFloatStateOf(0f)
    private var showAdminPanel by mutableStateOf(false)
    private var showMediaControls by mutableStateOf(false)
    private var exitHintVisible by mutableStateOf(false)
    private var lastBackPressMs = 0L
    private var hasShownInitialControls = false
    private var showPinOsd by mutableStateOf(true)
    private var pinOsdUserDisabled by mutableStateOf(false)
    private var playbackProgressText by mutableStateOf("00:00 / 00:00")
    private var playbackProgressRatio by mutableFloatStateOf(0f)
    private var currentPinState by mutableStateOf("----")
    private var totemNameState by mutableStateOf("VKS TV")
    private var ipPortState by mutableStateOf("127.0.0.1:${AppInfo.DEFAULT_HTTP_PORT}")
    private var sessionStatusText by mutableStateOf("Sessão Livre (Aguardando Conexão/Pareamento)")
    private var sessionStatusIsWarn by mutableStateOf(false)
    private var playlistModeState by mutableStateOf(false)
    private var startupModeState by mutableStateOf("Normal")
    private var mediaItemsState by mutableStateOf<List<com.wjr.videokiosksync.playertv.model.MediaItem>>(emptyList())
    private var uploadStatusText by mutableStateOf<String?>(null)
    private var uploadPercent by mutableIntStateOf(0)
    private var requestedAllFilesAccess = false
    private var activeAlertState by mutableStateOf<EmergencyAlertRequest?>(null)
    private var clockTextState by mutableStateOf("")
    private var dateTextState by mutableStateOf("")
    private var permissionStatusesState by mutableStateOf<List<PermissionStatus>>(emptyList())
    private var pendingPermissionsCount by mutableIntStateOf(0)
    private var showPermissionsModal by mutableStateOf(false)
    private var showKioskExitModal by mutableStateOf(false)
    private var showKioskDisabledBanner by mutableStateOf(false)
    private var stagedOtaVersion by mutableStateOf<String?>(null)
    private var stagedOtaFile by mutableStateOf<File?>(null)
    private var otaStatusMessage by mutableStateOf<String?>(null)
    private var weatherDataState by mutableStateOf<WeatherData?>(null)
    private var weatherEnabledState by mutableStateOf(true)
    private var weatherShowCityState by mutableStateOf(false)
    private var tickerSpeedState by mutableStateOf("normal")
    private var lastWeatherFetchMs = 0L
    @Volatile private var weatherFetchInFlight = false
    private var rssEnabledState by mutableStateOf(false)
    private var rssAlertPassesState by mutableIntStateOf(1)
    private var rssHeadlinesPerCycleState by mutableIntStateOf(3)
    private var rssHeadlinesState by mutableStateOf<List<RssHeadline>>(emptyList())
    private var lastRssFetchMs = 0L
    @Volatile private var rssFetchInFlight = false
    private var screenLayoutState by mutableStateOf("compact")
    private var rssShowQrCodeState by mutableStateOf(true)
    private var layoutExtraTextState by mutableStateOf("")
    private var layoutAlwaysShowWeatherState by mutableStateOf(false)

    private val storagePermissionLauncher = registerForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions()
    ) {
        syncPublicDownloadsFolderIfWritable()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        bootCreateStartMs = android.os.SystemClock.elapsedRealtime()
        val bootUptimeSec = bootCreateStartMs / 1000L
        android.util.Log.i("VksBoot", "MainActivity.onCreate iniciado (uptime=${bootUptimeSec}s)")
        enableImmersiveFullscreen()
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        acquirePowerAndWifiLocks()

        config = PlayerConfig.fromContext(this)
        rulesStore = PlaylistRulesStore(File(config.getBaseDir(), "playlist_rules.json"))
        scheduledAlertStore = ScheduledAlertStore(File(config.getBaseDir(), "scheduled_alerts.json"))
        alertQueue = AlertQueueManager()
        auditLogger = AuditLogger(File(config.getBaseDir(), "logs"))
        otaUpdateManager = OtaUpdateManager()
        githubUpdateChecker = GithubUpdateChecker(otaUpdateManager = otaUpdateManager)
        playlist = PlaylistManager(config.folderPath, rulesStore)
        pairingService = PairingService(config)
        sessionManager = SessionManager()

        currentPinState = pairingService.getCurrentPin()
        totemNameState = config.totemName
        isMutedState = config.muted
        playlistModeState = config.playlistMode
        startupModeState = config.startupMode
        rotationDegrees = config.rotationDegrees.toFloat()
        weatherEnabledState = config.weatherEnabled
        weatherShowCityState = config.weatherShowCity
        tickerSpeedState = config.tickerSpeed
        rssEnabledState = config.rssEnabled
        rssAlertPassesState = config.rssAlertPasses.coerceIn(1, 10)
        rssHeadlinesPerCycleState = config.rssHeadlinesPerCycle.coerceIn(1, 10)
        screenLayoutState = normalizeScreenLayout(config.screenLayout)
        rssShowQrCodeState = config.rssShowQrCode
        layoutExtraTextState = config.layoutExtraText
        layoutAlwaysShowWeatherState = config.layoutAlwaysShowWeather

        pairingService.addPinChangedListener { newPin ->
            mainHandler.post {
                currentPinState = newPin
                if (!pinOsdUserDisabled && (currentMediaPath.isBlank() || showAdminPanel)) {
                    showPinOsd = true
                } else if (showPinOsd && currentMediaPath.isNotBlank()) {
                    schedulePinOsdAutoHide()
                }
            }
        }
        sessionManager.addSessionStateChangedListener { _, _ ->
            mainHandler.post { refreshSessionStatusUi() }
        }

        // Buffer otimizado para mídia local: reduz tempo até o primeiro quadro em TV Stick/Box
        val loadControl = DefaultLoadControl.Builder()
            .setBufferDurationsMs(
                /* minBufferMs = */ 15_000,
                /* maxBufferMs = */ 30_000,
                /* bufferForPlaybackMs = */ 500,
                /* bufferForPlaybackAfterRebufferMs = */ 1_000
            )
            .setPrioritizeTimeOverSizeThresholds(true)
            .build()

        val player = ExoPlayer.Builder(this)
            .setLoadControl(loadControl)
            .build()
            .apply {
                volume = if (config.muted) 0f else 1f
                repeatMode = if (config.playlistMode) Player.REPEAT_MODE_OFF else Player.REPEAT_MODE_ONE
                addListener(object : Player.Listener {
                    override fun onIsPlayingChanged(isPlaying: Boolean) {
                        isPlayingState = isPlaying
                        if (isPlaying && !firstPlayLogged) {
                            firstPlayLogged = true
                            val elapsed = android.os.SystemClock.elapsedRealtime() - bootCreateStartMs
                            android.util.Log.i(
                                "VksBoot",
                                "Primeiro frame/reprodução ativa em ${elapsed}ms desde onCreate (uptime=${android.os.SystemClock.elapsedRealtime() / 1000L}s)"
                            )
                        }
                    }

                    override fun onPlaybackStateChanged(playbackState: Int) {
                        if (playbackState == Player.STATE_ENDED && config.playlistMode) {
                            playNext()
                        }
                    }

                    override fun onPlayerError(error: PlaybackException) {
                        auditLogger.log(
                            eventType = "MEDIA_PLAY_ERROR",
                            actor = "PlayerTV",
                            ip = "-",
                            detail = "${error.errorCodeName}: ${error.message ?: "Erro ao reproduzir"}",
                            result = "ERROR",
                            target = if (currentMediaPath.isNotBlank()) File(currentMediaPath).name else "-"
                        )
                        mainHandler.postDelayed({
                            if (!isDestroyed && !isFinishing) {
                                playNext()
                            }
                        }, 2_000L)
                    }
                })
            }
        exoPlayer = player

        // Renderiza a UI e prepara o vídeo imediatamente (sem esperar TLS/HTTP/UDP)
        val initialFile = config.lastVideoPath.takeIf { it.isNotBlank() && File(it).exists() }
            ?: playlist.currentFile?.absolutePath
        if (!initialFile.isNullOrBlank()) {
            val file = File(initialFile)
            currentMediaPath = file.absolutePath
            showAdminPanel = false
            if (AppInfo.isImageFile(file.name)) {
                currentIsImage = true
                isPlayingState = true
                scheduleImageSlideIfNeeded()
            } else {
                currentIsImage = false
                player.setMediaItem(MediaItem.fromUri(Uri.fromFile(file)))
                player.prepare()
                player.playWhenReady = true
            }
            hasShownInitialControls = true
            showFullscreenMediaControls(2_500L)
            if (!pinOsdUserDisabled) {
                schedulePinOsdAutoHide()
            }
        } else {
            showAdminPanel = true
        }

        setContent {
            VksTvPlayerRoot(player)
        }
        val uiElapsed = android.os.SystemClock.elapsedRealtime() - bootCreateStartMs
        android.util.Log.i("VksBoot", "UI + preparo inicial concluídos em ${uiElapsed}ms")

        // Inicializa serviços de rede (TLS, HTTPS, UDP e IP LAN) em background para não atrasar o vídeo
        val activityRef = this
        Thread({
            try {
                val netStart = android.os.SystemClock.elapsedRealtime()
                val tlsManager = TlsCertificateManager.loadOrCreate(config.totemId, config.getBaseDir())
                if (isDestroyed || isFinishing) return@Thread
                config.runtimeCertFingerprint = tlsManager.certFingerprintSha256

                val router = ApiRouter(
                    config = config,
                    pairingService = pairingService,
                    sessionManager = sessionManager,
                    playlist = playlist,
                    player = activityRef,
                    rulesStore = rulesStore,
                    scheduledAlertStore = scheduledAlertStore,
                    alertQueue = alertQueue,
                    auditLogger = auditLogger,
                    otaUpdateManager = otaUpdateManager
                )
                val server = EmbeddedHttpServer(router, tlsManager.sslServerSocketFactory)
                val (boundPort, _) = server.startWithFallback(config.httpPort, 10)
                if (isDestroyed || isFinishing) {
                    server.stop()
                    return@Thread
                }
                config.runtimeHttpPort = boundPort
                httpServer = server

                val disc = DiscoveryService(config, activityRef).also { it.start() }
                if (isDestroyed || isFinishing) {
                    disc.stop()
                    return@Thread
                }
                discoveryService = disc

                val ip = AppInfo.getLocalLanIpAddress()
                cachedLanIp = ip
                lastLanIpCheckMs = System.currentTimeMillis()
                val netElapsed = android.os.SystemClock.elapsedRealtime() - netStart
                val totalElapsed = android.os.SystemClock.elapsedRealtime() - bootCreateStartMs
                android.util.Log.i("VksBoot", "Rede (TLS/HTTPS/UDP) pronta em ${netElapsed}ms (total ${totalElapsed}ms desde onCreate)")

                mainHandler.post {
                    if (!isDestroyed && !isFinishing) {
                        ipPortState = "$ip:${config.effectiveHttpPort}"
                    }
                }
            } catch (ex: Exception) {
                android.util.Log.e("VksBoot", "Erro iniciando serviços de rede em background", ex)
            }
        }, "vks-startup-services").apply { isDaemon = true; start() }

        // Tarefas auxiliares pós-primeiro quadro
        mainHandler.post {
            if (isDestroyed || isFinishing) return@post
            mediaItemsState = playlist.getMediaItems()
            KioskLauncherHelper.setKioskHomeEnabled(this, startupModeState.equals("Kiosk", ignoreCase = true))
            refreshPermissionsUi()
            startMediaFileObserver(playlist.getFolderPath())
            if (startupModeState.equals("Kiosk", ignoreCase = true)) {
                PlayerForegroundService.start(this)
            }
            startStatusPollLoop()
            refreshWeatherIfDue(force = true)
            refreshRssIfDue(force = true)
            // Dá tempo da UI aparecer antes de redirecionar para permissão no primeiro boot
            mainHandler.postDelayed({
                if (!isDestroyed && !isFinishing) ensurePublicDownloadsFolderAccess()
            }, 600L)
            if (config.autoCheckUpdates) {
                mainHandler.postDelayed({
                    if (!isDestroyed && !isFinishing) checkGithubUpdatesAsync(userInitiated = false)
                }, 25_000L)
            }
        }
    }

    private fun checkGithubUpdatesAsync(userInitiated: Boolean) {
        if (!::githubUpdateChecker.isInitialized || githubUpdateChecker.isBusy) {
            if (userInitiated) otaStatusMessage = "Verificação de atualização já em andamento..."
            return
        }
        val now = System.currentTimeMillis()
        if (!userInitiated && now - lastGithubCheckMs < 60_000L) return
        lastGithubCheckMs = now
        if (userInitiated) otaStatusMessage = "Verificando atualizações no GitHub..."
        val updatesDir = File(config.getBaseDir(), "updates")
        Thread({
            val res = githubUpdateChecker.checkAndStageIfNewer(
                currentVersion = AppInfo.VERSION,
                updatesDir = updatesDir,
                downloadIfAvailable = true
            )
            mainHandler.post {
                if (isDestroyed || isFinishing) return@post
                when (res) {
                    is UpdateCheckResult.Staged -> {
                        auditLogger.log(
                            eventType = "OTA_STAGED",
                            actor = "GitHub",
                            ip = "-",
                            detail = "Atualização v${res.release.version} baixada e validada",
                            target = res.apkFile.name,
                            sizeBytes = res.apkFile.length()
                        )
                        onOtaUpdateStaged(res.release.version, res.apkFile)
                    }
                    is UpdateCheckResult.UpToDate -> {
                        if (userInitiated) {
                            otaStatusMessage = "Você já está na versão mais recente (${AppInfo.DISPLAY_VERSION})."
                            mainHandler.postDelayed({
                                if (stagedOtaFile == null) otaStatusMessage = null
                            }, 5_000L)
                        }
                    }
                    is UpdateCheckResult.UpdateAvailable -> {
                        otaStatusMessage = "Nova versão v${res.release.version} disponível."
                    }
                    is UpdateCheckResult.Error -> {
                        if (userInitiated) {
                            otaStatusMessage = "Falha ao verificar atualização: ${res.message}"
                            mainHandler.postDelayed({
                                if (stagedOtaFile == null) otaStatusMessage = null
                            }, 6_000L)
                        }
                    }
                }
            }
        }, "vks-github-update").apply { isDaemon = true; start() }
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) enableImmersiveFullscreen()
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (event.action == KeyEvent.ACTION_DOWN) {
            when (event.keyCode) {
                KeyEvent.KEYCODE_MENU, KeyEvent.KEYCODE_INFO -> {
                    if (showPermissionsModal || showKioskExitModal) return true
                    showAdminPanel = !showAdminPanel
                    if (showAdminPanel) hideFullscreenMediaControls()
                    return true
                }
                KeyEvent.KEYCODE_BACK, KeyEvent.KEYCODE_ESCAPE -> {
                    if (event.repeatCount > 0) return true
                    if (showPermissionsModal) {
                        showPermissionsModal = false
                        lastBackPressMs = 0L
                        return true
                    }
                    if (showKioskExitModal) {
                        showKioskExitModal = false
                        lastBackPressMs = 0L
                        return true
                    }
                    if (showAdminPanel) {
                        showAdminPanel = false
                        lastBackPressMs = 0L
                        return true
                    }
                    val now = android.os.SystemClock.elapsedRealtime()
                    if (now - lastBackPressMs <= 2_500L) {
                        lastBackPressMs = 0L
                        val inKiosk = startupModeState.equals("Kiosk", ignoreCase = true) ||
                            KioskLauncherHelper.isDefaultLauncher(this)
                        if (inKiosk) {
                            showKioskExitModal = true
                            return true
                        }
                        PlayerForegroundService.stop(this)
                        finishAndRemoveTask()
                        return true
                    }
                    lastBackPressMs = now
                    showExitHint()
                    return true
                }
                KeyEvent.KEYCODE_DPAD_CENTER, KeyEvent.KEYCODE_ENTER -> {
                    val anyOverlay = showAdminPanel || showPermissionsModal || showKioskExitModal
                    if (!anyOverlay && currentMediaPath.isNotBlank()) {
                        if (!showMediaControls) {
                            showFullscreenMediaControls(5_000L)
                            return true
                        }
                        showFullscreenMediaControls(5_000L)
                    }
                }
                KeyEvent.KEYCODE_DPAD_UP -> {
                    val anyOverlay = showAdminPanel || showPermissionsModal || showKioskExitModal || (stagedOtaFile != null) || (otaStatusMessage != null)
                    if (!anyOverlay && currentMediaPath.isNotBlank()) {
                        showFullscreenMediaControls(5_000L)
                        return true
                    }
                }
                KeyEvent.KEYCODE_DPAD_DOWN -> {
                    val anyOverlay = showAdminPanel || showPermissionsModal || showKioskExitModal || (stagedOtaFile != null) || (otaStatusMessage != null)
                    if (!anyOverlay && currentMediaPath.isNotBlank()) {
                        if (showMediaControls) {
                            hideFullscreenMediaControls()
                        } else {
                            showFullscreenMediaControls(5_000L)
                        }
                        return true
                    }
                }
                KeyEvent.KEYCODE_DPAD_RIGHT -> {
                    val anyOverlay = showAdminPanel || showPermissionsModal || showKioskExitModal || (stagedOtaFile != null) || (otaStatusMessage != null)
                    if (!anyOverlay && currentMediaPath.isNotBlank()) {
                        if (showMediaControls) {
                            showFullscreenMediaControls(5_000L)
                        } else {
                            playNext()
                            return true
                        }
                    }
                }
                KeyEvent.KEYCODE_DPAD_LEFT -> {
                    val anyOverlay = showAdminPanel || showPermissionsModal || showKioskExitModal || (stagedOtaFile != null) || (otaStatusMessage != null)
                    if (!anyOverlay && currentMediaPath.isNotBlank()) {
                        if (showMediaControls) {
                            showFullscreenMediaControls(5_000L)
                        } else {
                            playPrevious()
                            return true
                        }
                    }
                }
                KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE -> {
                    if (isPlayingState) pause() else play()
                    return true
                }
                KeyEvent.KEYCODE_MEDIA_NEXT -> {
                    playNext()
                    return true
                }
                KeyEvent.KEYCODE_MEDIA_PREVIOUS -> {
                    playPrevious()
                    return true
                }
            }
        }
        return super.dispatchKeyEvent(event)
    }

    private fun isTvDevice(): Boolean {
        val uiModeManager = getSystemService(UI_MODE_SERVICE) as? UiModeManager
        return uiModeManager?.currentModeType == Configuration.UI_MODE_TYPE_TELEVISION
    }

    private fun enableImmersiveFullscreen() {
        WindowCompat.setDecorFitsSystemWindows(window, false)
        val controller = WindowInsetsControllerCompat(window, window.decorView)
        controller.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        controller.hide(WindowInsetsCompat.Type.systemBars())
    }

    private fun startStatusPollLoop() {
        val r = object : Runnable {
            override fun run() {
                val nowMs = System.currentTimeMillis()
                if (nowMs - lastLanIpCheckMs >= 10_000L || cachedLanIp == "127.0.0.1") {
                    lastLanIpCheckMs = nowMs
                    Thread {
                        val ip = AppInfo.getLocalLanIpAddress()
                        cachedLanIp = ip
                        val formatted = "$ip:${config.effectiveHttpPort}"
                        mainHandler.post {
                            if (ipPortState != formatted) ipPortState = formatted
                        }
                    }.apply { isDaemon = true; start() }
                } else {
                    val formatted = "$cachedLanIp:${config.effectiveHttpPort}"
                    if (ipPortState != formatted) ipPortState = formatted
                }

                refreshSessionStatusUi()
                val now = Date(nowMs)
                val newClock = clockFmt.format(now)
                val newDate = dateFmt.format(now)
                if (clockTextState != newClock) clockTextState = newClock
                if (dateTextState != newDate) dateTextState = newDate
                refreshWeatherIfDue(force = false)
                refreshRssIfDue(force = false)

                val prevAlert = activeAlertState
                val ticked = alertQueue.tick(nowMs)
                if (ticked != prevAlert) {
                    handleActiveAlertTransition(prevAlert, ticked)
                }
                if (nowMs - lastScheduledAlertCheckMs >= 5_000L) {
                    lastScheduledAlertCheckMs = nowMs
                    val due = scheduledAlertStore.popDueAlerts()
                    if (due.isNotEmpty()) {
                        due.forEach { alertQueue.enqueue(it) }
                        val nextActive = alertQueue.activeAlert
                        if (nextActive != activeAlertState) {
                            handleActiveAlertTransition(activeAlertState, nextActive)
                        }
                    }
                }

                val p = exoPlayer
                if (!currentIsImage && p != null && currentMediaPath.isNotBlank()) {
                    val posSec = (p.currentPosition.coerceAtLeast(0L)) / 1000L
                    val durSec = if (p.duration > 0L) p.duration / 1000L else 0L
                    val newText = "${formatSeconds(posSec)} / ${formatSeconds(durSec)}"
                    val newRatio = if (durSec > 0L) (posSec.toFloat() / durSec.toFloat()).coerceIn(0f, 1f) else 0f
                    if (playbackProgressText != newText) playbackProgressText = newText
                    if (kotlin.math.abs(playbackProgressRatio - newRatio) >= 0.005f) playbackProgressRatio = newRatio
                } else {
                    val newText = if (currentIsImage && currentMediaPath.isNotBlank()) "Imagem" else "00:00 / 00:00"
                    if (playbackProgressText != newText) playbackProgressText = newText
                    if (playbackProgressRatio != 0f) playbackProgressRatio = 0f
                }
                mainHandler.postDelayed(this, 1_500L)
            }
        }
        statusPollRunnable = r
        mainHandler.post(r)
    }

    private fun refreshSessionStatusUi() {
        val active = sessionManager.isSessionActive
        val grace = if (active) 0 else sessionManager.priorityGraceRemainingSeconds
        sessionStatusIsWarn = active || grace > 0
        sessionStatusText = when {
            active -> {
                val name = sessionManager.activeClientName ?: "Usuario1"
                val meta = listOfNotNull(sessionManager.activeClientHostname, sessionManager.activeClientIp)
                    .filter { it.isNotBlank() }
                if (meta.isNotEmpty()) "Conectado: $name (${meta.joinToString(" • ")})" else "Conectado: $name"
            }
            grace > 0 -> "Aguardando reconexão prioritária (${grace}s)"
            else -> "Sessão Livre (Aguardando Conexão/Pareamento)"
        }
    }

    // -------------------------------------------------------------
    // Implementação de PlayerController
    // -------------------------------------------------------------

    override fun getPlaybackSnapshot(): PlaybackSnapshot {
        var playing = false
        var pos = 0.0
        var dur = 0.0
        if (currentIsImage) {
            playing = isPlayingState
        } else {
            val latch = java.util.concurrent.CountDownLatch(1)
            mainHandler.post {
                try {
                    val p = exoPlayer
                    if (p != null) {
                        playing = p.isPlaying
                        pos = (p.currentPosition.coerceAtLeast(0L)) / 1000.0
                        val d = p.duration
                        dur = if (d > 0L) d / 1000.0 else 0.0
                    }
                } finally {
                    latch.countDown()
                }
            }
            try { latch.await(400, java.util.concurrent.TimeUnit.MILLISECONDS) } catch (_: InterruptedException) {}
        }
        val fileName = if (currentMediaPath.isNotBlank()) File(currentMediaPath).name else ""
        return PlaybackSnapshot(
            isPlaying = playing,
            currentFile = currentMediaPath,
            currentFileName = fileName,
            positionSeconds = pos,
            durationSeconds = dur,
            isMuted = isMutedState
        )
    }

    override fun play() {
        mainHandler.post {
            wasPlayingBeforeBackground = false
            bringToForeground()
            if (currentMediaPath.isBlank()) {
                val first = playlist.currentFile?.absolutePath
                if (!first.isNullOrBlank()) {
                    playFile(first)
                    return@post
                }
            }
            if (currentIsImage) {
                isPlayingState = true
                scheduleImageSlideIfNeeded()
            } else {
                exoPlayer?.play()
            }
            if (!pinOsdUserDisabled && currentMediaPath.isNotBlank() && showPinOsd) {
                schedulePinOsdAutoHide()
            }
        }
    }

    override fun pause() {
        mainHandler.post {
            wasPlayingBeforeBackground = false
            if (currentIsImage) {
                isPlayingState = false
                cancelImageSlide()
            } else {
                exoPlayer?.pause()
            }
        }
    }

    override fun stop() {
        mainHandler.post {
            wasPlayingBeforeBackground = false
            cancelImageSlide()
            exoPlayer?.stop()
            exoPlayer?.clearMediaItems()
            isPlayingState = false
            currentMediaPath = ""
            currentIsImage = false
            if (!pinOsdUserDisabled) showPinOsd = true
            cancelPinOsdAutoHide()
        }
    }

    override fun playNext() {
        val next = playlist.nextPlayable() ?: return
        config.lastVideoPath = next.absolutePath
        config.save()
        playFile(next.absolutePath)
    }

    override fun playPrevious() {
        val prev = playlist.previousPlayable() ?: return
        config.lastVideoPath = prev.absolutePath
        config.save()
        playFile(prev.absolutePath)
    }

    override fun playFile(filePath: String) {
        mainHandler.post {
            val file = File(filePath)
            if (!file.exists()) return@post
            wasPlayingBeforeBackground = false
            bringToForeground()
            cancelImageSlide()
            currentMediaPath = file.absolutePath
            mediaItemsState = playlist.getMediaItems()
            showAdminPanel = false

            if (AppInfo.isImageFile(file.name)) {
                exoPlayer?.stop()
                exoPlayer?.clearMediaItems()
                currentIsImage = true
                isPlayingState = true
                scheduleImageSlideIfNeeded()
            } else {
                currentIsImage = false
                val p = exoPlayer ?: return@post
                p.repeatMode = if (config.playlistMode) Player.REPEAT_MODE_OFF else Player.REPEAT_MODE_ONE
                p.volume = if (config.muted) 0f else 1f
                p.setMediaItem(MediaItem.fromUri(Uri.fromFile(file)))
                p.prepare()
                p.playWhenReady = true
            }
            if (!pinOsdUserDisabled) {
                schedulePinOsdAutoHide()
            }
        }
    }

    override fun setMuted(muted: Boolean) {
        mainHandler.post {
            isMutedState = muted
            exoPlayer?.volume = if (muted) 0f else 1f
        }
    }

    override fun closeKiosk() {
        mainHandler.post {
            pause()
            showAdminPanel = true
        }
    }

    override fun openStandby() {
        stop()
        mainHandler.post {
            showAdminPanel = false
            hideFullscreenMediaControls()
        }
    }

    override fun isKioskOpen(): Boolean = isActivityInForeground && currentMediaPath.isNotBlank()

    override fun isInForeground(): Boolean = isActivityInForeground

    private fun bringToForeground() {
        if (isActivityInForeground) return
        try {
            val intent = Intent(this, MainActivity::class.java).apply {
                addFlags(
                    Intent.FLAG_ACTIVITY_NEW_TASK or
                        Intent.FLAG_ACTIVITY_REORDER_TO_FRONT or
                        Intent.FLAG_ACTIVITY_SINGLE_TOP
                )
            }
            startActivity(intent)
        } catch (_: Exception) {
        }
    }

    override fun showEmergencyAlert(alert: EmergencyAlertRequest) {
        mainHandler.post {
            val prev = activeAlertState
            handleActiveAlertTransition(prev, alertQueue.activeAlert ?: alert)
        }
    }

    override fun clearEmergencyAlert() {
        mainHandler.post {
            val prev = activeAlertState
            handleActiveAlertTransition(prev, alertQueue.activeAlert)
        }
    }

    override fun getActiveAlert(): EmergencyAlertRequest? = alertQueue.activeAlert

    override fun getQueuedAlerts(): List<EmergencyAlertRequest> = alertQueue.queuedAlerts()

    override fun reloadPlaylistRules() {
        mainHandler.post {
            mediaItemsState = playlist.getMediaItems()
        }
    }

    override fun getDisplayResolution(): String {
        val dm = resources.displayMetrics
        return "${dm.widthPixels}x${dm.heightPixels}"
    }

    override fun restartApp() {
        mainHandler.postDelayed({
            try {
                stopMediaFileObserver()
                discoveryService?.stop()
                httpServer?.stop()
                exoPlayer?.release()
                exoPlayer = null
                releasePowerAndWifiLocks()
            } catch (_: Exception) {
            }
            val launch = Intent(this, MainActivity::class.java).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TASK)
            }
            startActivity(launch)
            finish()
        }, 400L)
    }

    private fun handleActiveAlertTransition(prev: EmergencyAlertRequest?, next: EmergencyAlertRequest?) {
        val prevFull = prev?.mode.equals("fullscreen", ignoreCase = true)
        val nextFull = next?.mode.equals("fullscreen", ignoreCase = true)
        activeAlertState = next

        if (nextFull && !prevFull) {
            wasPlayingBeforeFullscreenAlert = isPlayingState
            if (currentIsImage) {
                cancelImageSlide()
            } else {
                exoPlayer?.pause()
            }
        } else if (!nextFull && prevFull && wasPlayingBeforeFullscreenAlert) {
            wasPlayingBeforeFullscreenAlert = false
            if (currentIsImage) {
                isPlayingState = true
                scheduleImageSlideIfNeeded()
            } else if (currentMediaPath.isNotBlank()) {
                exoPlayer?.play()
            }
        }
    }

    @Suppress("DEPRECATION")
    private fun startMediaFileObserver(folderPath: String) {
        stopMediaFileObserver()
        val dir = File(folderPath)
        if (!dir.exists()) return
        val events = FileObserver.CREATE or FileObserver.DELETE or FileObserver.MOVED_FROM or FileObserver.MOVED_TO
        val observer = object : FileObserver(dir.absolutePath, events) {
            override fun onEvent(event: Int, path: String?) {
                if (path.isNullOrBlank() || path.endsWith(".part", ignoreCase = true)) return
                mainHandler.post {
                    playlist.refresh()
                    mediaItemsState = playlist.getMediaItems()
                }
            }
        }
        try {
            observer.startWatching()
            mediaFileObserver = observer
        } catch (_: Exception) {
        }
    }

    private fun stopMediaFileObserver() {
        try { mediaFileObserver?.stopWatching() } catch (_: Exception) {}
        mediaFileObserver = null
    }

    override fun applyLoopMode(playlistMode: Boolean) {
        mainHandler.post {
            playlistModeState = playlistMode
            exoPlayer?.repeatMode = if (playlistMode) Player.REPEAT_MODE_OFF else Player.REPEAT_MODE_ONE
            if (currentIsImage && isPlayingState) {
                scheduleImageSlideIfNeeded()
            }
        }
    }

    override fun applyStartupMode(startupMode: String) {
        mainHandler.post {
            val prev = startupModeState
            startupModeState = startupMode
            val isKiosk = startupMode.equals("Kiosk", ignoreCase = true)
            KioskLauncherHelper.setKioskHomeEnabled(this, isKiosk)
            if (isKiosk) {
                PlayerForegroundService.start(this)
            } else {
                PlayerForegroundService.stop(this)
            }
            if (prev.equals("Kiosk", ignoreCase = true) && !isKiosk) {
                showKioskDisabledBanner = true
            } else if (isKiosk) {
                showKioskDisabledBanner = false
            }
            refreshPermissionsUi()
        }
    }

    override fun captureScreenshot(): ByteArray? {
        if (!isActivityInForeground) return null
        val view = window.decorView
        val w = view.width
        val h = view.height
        if (w <= 0 || h <= 0) return null

        val rawBitmap = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
        var captured = false
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val latch = CountDownLatch(1)
            try {
                PixelCopy.request(window, rawBitmap, { result ->
                    captured = (result == PixelCopy.SUCCESS)
                    latch.countDown()
                }, mainHandler)
                latch.await(2, TimeUnit.SECONDS)
            } catch (_: Exception) {
                captured = false
            }
        }
        if (!captured) {
            val latch = CountDownLatch(1)
            mainHandler.post {
                try {
                    val canvas = Canvas(rawBitmap)
                    view.draw(canvas)
                    captured = true
                } catch (_: Exception) {
                } finally {
                    latch.countDown()
                }
            }
            try { latch.await(2, TimeUnit.SECONDS) } catch (_: InterruptedException) {}
        }
        if (!captured) {
            rawBitmap.recycle()
            return null
        }

        // Em TV Box/Stick, SurfaceView do ExoPlayer renderiza em camada separada (sai preto no PixelCopy da window).
        // Captura o frame atual via SurfaceView ou MediaMetadataRetriever e desenha dentro da área do PlayerView.
        if (!currentIsImage &&
            currentMediaPath.isNotBlank() &&
            !showAdminPanel &&
            !showPermissionsModal &&
            !showKioskExitModal &&
            !activeAlertState?.mode.equals("fullscreen", ignoreCase = true)
        ) {
            compositeVideoFrameIfAvailable(rawBitmap)
        }

        val finalBitmap = if (w > 1280) {
            val targetH = ((h.toLong() * 1280L) / w.toLong()).toInt().coerceAtLeast(1)
            Bitmap.createScaledBitmap(rawBitmap, 1280, targetH, true).also {
                if (it !== rawBitmap) rawBitmap.recycle()
            }
        } else rawBitmap

        return try {
            ByteArrayOutputStream().use { baos ->
                finalBitmap.compress(Bitmap.CompressFormat.JPEG, 80, baos)
                baos.toByteArray()
            }
        } finally {
            finalBitmap.recycle()
        }
    }

    private fun isBitmapMostlyBlack(bmp: Bitmap): Boolean {
        val stepX = (bmp.width / 8).coerceAtLeast(1)
        val stepY = (bmp.height / 8).coerceAtLeast(1)
        var nonBlack = 0
        var total = 0
        var y = stepY / 2
        while (y < bmp.height) {
            var x = stepX / 2
            while (x < bmp.width) {
                val px = bmp.getPixel(x, y)
                val r = (px shr 16) and 0xFF
                val g = (px shr 8) and 0xFF
                val b = px and 0xFF
                if (r > 12 || g > 12 || b > 12) nonBlack++
                total++
                x += stepX
            }
            y += stepY
        }
        return total == 0 || nonBlack == 0
    }

    private fun compositeVideoFrameIfAvailable(target: Bitmap) {
        val pv = activePlayerView
        val mediaFile = File(currentMediaPath)
        if (!mediaFile.exists()) return

        var pvLeft = 0
        var pvTop = 0
        var pvW = target.width
        var pvH = target.height
        var surfaceView: android.view.SurfaceView? = null
        var posMs = 0L

        val metaLatch = CountDownLatch(1)
        mainHandler.post {
            try {
                if (pv != null && pv.width > 0 && pv.height > 0) {
                    val loc = IntArray(2)
                    pv.getLocationInWindow(loc)
                    pvLeft = loc[0].coerceAtLeast(0)
                    pvTop = loc[1].coerceAtLeast(0)
                    pvW = pv.width.coerceAtMost(target.width - pvLeft)
                    pvH = pv.height.coerceAtMost(target.height - pvTop)
                    surfaceView = pv.videoSurfaceView as? android.view.SurfaceView
                }
                posMs = exoPlayer?.currentPosition?.coerceAtLeast(0L) ?: 0L
            } finally {
                metaLatch.countDown()
            }
        }
        try { metaLatch.await(500, TimeUnit.MILLISECONDS) } catch (_: InterruptedException) {}
        if (pvW <= 0 || pvH <= 0) return

        var videoFrame: Bitmap? = null
        val sv = surfaceView
        if (sv != null && Build.VERSION.SDK_INT >= Build.VERSION_CODES.N && sv.holder.surface.isValid) {
            try {
                val svBmp = Bitmap.createBitmap(pvW.coerceAtMost(1280), ((pvH.toLong() * pvW.coerceAtMost(1280)) / pvW).toInt().coerceAtLeast(1), Bitmap.Config.ARGB_8888)
                val latch = CountDownLatch(1)
                var ok = false
                PixelCopy.request(sv, svBmp, { res ->
                    ok = (res == PixelCopy.SUCCESS)
                    latch.countDown()
                }, mainHandler)
                latch.await(1200, TimeUnit.MILLISECONDS)
                if (ok && !isBitmapMostlyBlack(svBmp)) {
                    videoFrame = svBmp
                } else {
                    svBmp.recycle()
                }
            } catch (_: Exception) {
            }
        }

        if (videoFrame == null) {
            val mmr = android.media.MediaMetadataRetriever()
            try {
                mmr.setDataSource(mediaFile.absolutePath)
                videoFrame = mmr.getFrameAtTime(posMs * 1000L, android.media.MediaMetadataRetriever.OPTION_CLOSEST_SYNC)
            } catch (_: Exception) {
            } finally {
                try { mmr.release() } catch (_: Exception) {}
            }
        }

        val frame = videoFrame ?: return
        try {
            val canvas = Canvas(target)
            val srcRatio = frame.width.toFloat() / frame.height.toFloat().coerceAtLeast(1f)
            val dstRatio = pvW.toFloat() / pvH.toFloat().coerceAtLeast(1f)
            val drawW: Int
            val drawH: Int
            if (srcRatio > dstRatio) {
                drawW = pvW
                drawH = (pvW / srcRatio).toInt().coerceAtLeast(1)
            } else {
                drawH = pvH
                drawW = (pvH * srcRatio).toInt().coerceAtLeast(1)
            }
            val dstLeft = pvLeft + (pvW - drawW) / 2
            val dstTop = pvTop + (pvH - drawH) / 2
            val dstRect = android.graphics.Rect(dstLeft, dstTop, dstLeft + drawW, dstTop + drawH)
            canvas.drawBitmap(frame, null, dstRect, null)
        } finally {
            frame.recycle()
        }
    }

    override fun onWeatherConfigChanged() {
        lastWeatherFetchMs = 0L
        mainHandler.post {
            weatherEnabledState = config.weatherEnabled
            weatherShowCityState = config.weatherShowCity
            tickerSpeedState = config.tickerSpeed
            if (!config.weatherEnabled) {
                weatherDataState = null
            }
        }
        if (config.weatherEnabled) {
            refreshWeatherIfDue(force = true)
        }
    }

    override fun onRssConfigChanged() {
        lastRssFetchMs = 0L
        mainHandler.post {
            rssEnabledState = config.rssEnabled
            rssAlertPassesState = config.rssAlertPasses.coerceIn(1, 10)
            rssHeadlinesPerCycleState = config.rssHeadlinesPerCycle.coerceIn(1, 10)
        screenLayoutState = normalizeScreenLayout(config.screenLayout)
        rssShowQrCodeState = config.rssShowQrCode
        layoutExtraTextState = config.layoutExtraText
        layoutAlwaysShowWeatherState = config.layoutAlwaysShowWeather
            if (!config.rssEnabled || config.rssFeeds.isEmpty()) {
                rssHeadlinesState = emptyList()
            }
        }
        if (config.rssEnabled && config.rssFeeds.isNotEmpty()) {
            refreshRssIfDue(force = true)
        }
    }

    override fun onLayoutConfigChanged() {
        mainHandler.post {
            screenLayoutState = normalizeScreenLayout(config.screenLayout)
            rssShowQrCodeState = config.rssShowQrCode
            layoutExtraTextState = config.layoutExtraText
            layoutAlwaysShowWeatherState = config.layoutAlwaysShowWeather
        }
    }

    override fun checkGithubUpdateNow() {
        mainHandler.post {
            bringToForeground()
            checkGithubUpdatesAsync(userInitiated = true)
        }
    }

    private fun refreshRssIfDue(force: Boolean) {
        if (!::config.isInitialized || !config.rssEnabled || config.rssFeeds.isEmpty()) {
            if (rssHeadlinesState.isNotEmpty()) mainHandler.post { rssHeadlinesState = emptyList() }
            return
        }
        val now = System.currentTimeMillis()
        val existing = rssHeadlinesState
        if (existing.isNotEmpty() && now - existing[0].fetchedAtMs > RssFeedService.MAX_STALE_MS) {
            mainHandler.post { rssHeadlinesState = emptyList() }
        }
        val intervalMs = config.rssRefreshMinutes.coerceIn(15, 180) * 60_000L
        if (!force && lastRssFetchMs > 0L && now - lastRssFetchMs < intervalMs) return
        if (rssFetchInFlight) return
        rssFetchInFlight = true
        lastRssFetchMs = now

        val feedsCopy = config.rssFeeds.toList()
        val maxItems = config.rssMaxItemsPerFeed.coerceIn(1, 20)
        Thread({
            try {
                val fetched = RssFeedService.fetchAll(feedsCopy, maxItems)
                if (fetched.isNotEmpty()) {
                    mainHandler.post { rssHeadlinesState = fetched }
                }
            } catch (_: Exception) {
            } finally {
                rssFetchInFlight = false
            }
        }, "vks-rss-fetch").apply { isDaemon = true; start() }
    }

    private fun refreshWeatherIfDue(force: Boolean) {
        if (!::config.isInitialized || !config.weatherEnabled) {
            if (weatherDataState != null) mainHandler.post { weatherDataState = null }
            return
        }
        val now = System.currentTimeMillis()
        val existing = weatherDataState
        if (existing != null && now - existing.updatedAtMs > WeatherService.MAX_STALE_MS) {
            mainHandler.post { weatherDataState = null }
        }
        val intervalMs = config.weatherRefreshMinutes.coerceIn(15, 180) * 60_000L
        if (!force && (lastWeatherFetchMs > 0L && now - lastWeatherFetchMs < intervalMs)) return
        if (weatherFetchInFlight) return
        weatherFetchInFlight = true
        lastWeatherFetchMs = now

        Thread({
            try {
                var lat = config.weatherLat
                var lon = config.weatherLon
                var cityLabel = config.weatherCity

                if (config.weatherMode == "manual" && cityLabel.isNotBlank()) {
                    if (lat == 0.0 && lon == 0.0) {
                        val geo = WeatherService.resolveCity(cityLabel)
                        if (geo != null) {
                            lat = geo.first
                            lon = geo.second
                            cityLabel = geo.third
                            config.weatherLat = lat
                            config.weatherLon = lon
                            config.weatherCity = cityLabel
                            config.save()
                        }
                    }
                } else if (lat == 0.0 && lon == 0.0) {
                    val byIp = WeatherService.resolveByIp()
                    if (byIp != null) {
                        lat = byIp.first
                        lon = byIp.second
                        cityLabel = byIp.third
                        config.weatherLat = lat
                        config.weatherLon = lon
                        if (config.weatherCity.isBlank()) config.weatherCity = cityLabel
                        config.save()
                    }
                }

                if (lat != 0.0 || lon != 0.0) {
                    val data = WeatherService.fetchCurrentWeather(lat, lon, cityLabel)
                    if (data != null) {
                        mainHandler.post {
                            if (!isDestroyed && !isFinishing && config.weatherEnabled) {
                                weatherDataState = data
                            }
                        }
                    }
                }
            } catch (_: Exception) {
            } finally {
                weatherFetchInFlight = false
            }
        }, "vks-weather-fetch").apply { isDaemon = true; start() }
    }

    override fun onOtaUpdateProgress(message: String?) {
        mainHandler.post {
            otaStatusMessage = message
        }
    }

    override fun onOtaUpdateStaged(version: String, apkFile: File) {
        mainHandler.post {
            stagedOtaVersion = version
            stagedOtaFile = apkFile
            bringToForeground()
            val canInstall = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                packageManager.canRequestPackageInstalls()
            } else {
                true
            }
            if (OtaUpdateManager.isDeviceOwner(this) || canInstall) {
                val (ok, err) = otaUpdateManager.installApk(this, apkFile)
                otaStatusMessage = if (ok) "Instalando atualização v$version..." else err
            } else {
                otaStatusMessage = "Atualização v$version pronta. Permita 'Instalar apps desconhecidos' e toque em Instalar agora."
            }
        }
    }

    private fun refreshPermissionsUi() {
        val isKiosk = startupModeState.equals("Kiosk", ignoreCase = true)
        val statuses = PermissionHelper.checkAll(this, isKiosk)
        permissionStatusesState = statuses
        pendingPermissionsCount = PermissionHelper.pendingCount(statuses, isKiosk)
    }

    override fun onFolderChanged(newFolderPath: String) {
        mainHandler.post {
            startMediaFileObserver(newFolderPath)
            mediaItemsState = playlist.getMediaItems()
        }
    }

    override fun onTotemRenamed(newName: String) {
        mainHandler.post {
            totemNameState = newName
        }
    }

    override fun onUploadProgress(fileName: String, percent: Int, completed: Boolean, error: String?) {
        mainHandler.post {
            if (!error.isNullOrBlank()) {
                uploadStatusText = "Erro no envio ($fileName): $error"
                mainHandler.postDelayed({ uploadStatusText = null }, 4000L)
            } else if (completed) {
                mediaItemsState = playlist.getMediaItems()
                uploadPercent = 100
                uploadStatusText = "Recebido: $fileName"
                mainHandler.postDelayed({ uploadStatusText = null }, 3000L)
            } else {
                uploadPercent = percent
                uploadStatusText = "Recebendo $fileName ($percent%)..."
            }
        }
    }

    private fun scheduleImageSlideIfNeeded() {
        cancelImageSlide()
        if (!config.playlistMode || playlist.count <= 1) return
        val durationSec = config.getImageDurationSeconds(currentMediaPath)
        val r = Runnable {
            if (currentIsImage && isPlayingState && config.playlistMode && activeAlertState?.mode != "fullscreen") {
                playNext()
            }
        }
        imageSlideRunnable = r
        mainHandler.postDelayed(r, durationSec * 1000L)
    }

    private fun cancelImageSlide() {
        imageSlideRunnable?.let { mainHandler.removeCallbacks(it) }
        imageSlideRunnable = null
    }

    private fun schedulePinOsdAutoHide() {
        cancelPinOsdAutoHide()
        val r = Runnable {
            if (currentMediaPath.isNotBlank() && !showAdminPanel) {
                showPinOsd = false
            }
        }
        pinAutoHideRunnable = r
        mainHandler.postDelayed(r, 30_000L)
    }

    private fun cancelPinOsdAutoHide() {
        pinAutoHideRunnable?.let { mainHandler.removeCallbacks(it) }
        pinAutoHideRunnable = null
    }

    private fun showFullscreenMediaControls(durationMs: Long = 5_000L) {
        mediaControlsAutoHideRunnable?.let { mainHandler.removeCallbacks(it) }
        showMediaControls = true
        val r = Runnable { showMediaControls = false }
        mediaControlsAutoHideRunnable = r
        mainHandler.postDelayed(r, durationMs)
    }

    private fun hideFullscreenMediaControls() {
        mediaControlsAutoHideRunnable?.let { mainHandler.removeCallbacks(it) }
        mediaControlsAutoHideRunnable = null
        showMediaControls = false
    }

    private fun showExitHint() {
        exitHintAutoHideRunnable?.let { mainHandler.removeCallbacks(it) }
        exitHintVisible = true
        val r = Runnable { exitHintVisible = false }
        exitHintAutoHideRunnable = r
        mainHandler.postDelayed(r, 2_000L)
    }

    private fun formatSeconds(sec: Long): String {
        val m = sec / 60L
        val s = sec % 60L
        return String.format(Locale.US, "%02d:%02d", m, s)
    }

    override fun onStart() {
        super.onStart()
        isActivityInForeground = true
    }

    override fun onResume() {
        super.onResume()
        isActivityInForeground = true
        enableImmersiveFullscreen()
        syncPublicDownloadsFolderIfWritable()
        refreshPermissionsUi()
        if (wasPlayingBeforeBackground) {
            wasPlayingBeforeBackground = false
            if (currentMediaPath.isNotBlank() && !activeAlertState?.mode.equals("fullscreen", ignoreCase = true)) {
                if (currentIsImage) {
                    isPlayingState = true
                    scheduleImageSlideIfNeeded()
                } else {
                    exoPlayer?.play()
                }
            }
        }
        if (!pinOsdUserDisabled && currentMediaPath.isNotBlank() && showPinOsd && !showAdminPanel) {
            schedulePinOsdAutoHide()
        }
    }

    override fun onStop() {
        isActivityInForeground = false
        val currentlyPlaying = isPlayingState || (exoPlayer?.isPlaying == true)
        if (!isFinishing && currentlyPlaying) {
            wasPlayingBeforeBackground = true
            if (currentIsImage) {
                cancelImageSlide()
            } else {
                exoPlayer?.pause()
            }
            isPlayingState = false
        }
        if (!isFinishing && !startupModeState.equals("Kiosk", ignoreCase = true)) {
            PlayerForegroundService.stop(this)
        }
        super.onStop()
    }

    private fun ensurePublicDownloadsFolderAccess() {
        val publicDir = PlayerConfig.publicDownloadsMediaDir()
        if (PlayerConfig.isDirWritable(publicDir)) {
            syncPublicDownloadsFolderIfWritable()
            return
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            if (!Environment.isExternalStorageManager() && !requestedAllFilesAccess) {
                requestedAllFilesAccess = true
                val appIntent = Intent(
                    Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION,
                    Uri.parse("package:$packageName")
                )
                val allIntent = Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION)
                try {
                    when {
                        appIntent.resolveActivity(packageManager) != null -> startActivity(appIntent)
                        allIntent.resolveActivity(packageManager) != null -> startActivity(allIntent)
                    }
                } catch (_: Exception) {
                }
            }
        } else {
            val needWrite = ContextCompat.checkSelfPermission(
                this,
                Manifest.permission.WRITE_EXTERNAL_STORAGE
            ) != PackageManager.PERMISSION_GRANTED
            val needRead = ContextCompat.checkSelfPermission(
                this,
                Manifest.permission.READ_EXTERNAL_STORAGE
            ) != PackageManager.PERMISSION_GRANTED
            if (needWrite || needRead) {
                storagePermissionLauncher.launch(
                    arrayOf(
                        Manifest.permission.WRITE_EXTERNAL_STORAGE,
                        Manifest.permission.READ_EXTERNAL_STORAGE
                    )
                )
            }
        }
    }

    private fun syncPublicDownloadsFolderIfWritable() {
        if (!::config.isInitialized || !::playlist.isInitialized) return
        val publicDir = PlayerConfig.publicDownloadsMediaDir()
        if (!PlayerConfig.isDirWritable(publicDir)) return
        val currentPath = playlist.getFolderPath()
        val isFallback = currentPath.contains("/Android/data/", ignoreCase = true) ||
            currentPath.contains("/files/media", ignoreCase = true) ||
            currentPath.isBlank()
        if (isFallback && !currentPath.equals(publicDir.absolutePath, ignoreCase = true)) {
            config.folderPath = publicDir.absolutePath
            config.save()
            playlist.setFolder(publicDir.absolutePath)
            mediaItemsState = playlist.getMediaItems()
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        stopMediaFileObserver()
        cancelImageSlide()
        cancelPinOsdAutoHide()
        hideFullscreenMediaControls()
        exitHintAutoHideRunnable?.let { mainHandler.removeCallbacks(it) }
        statusPollRunnable?.let { mainHandler.removeCallbacks(it) }
        discoveryService?.stop()
        httpServer?.stop()
        exoPlayer?.release()
        exoPlayer = null
        releasePowerAndWifiLocks()
    }

    private fun acquirePowerAndWifiLocks() {
        try {
            val pm = getSystemService(POWER_SERVICE) as? PowerManager
            if (pm != null && wakeLock == null) {
                wakeLock = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "VKS:PlayerWakeLock").apply {
                    setReferenceCounted(false)
                    acquire()
                }
            }
        } catch (_: Exception) {
        }
        try {
            val wm = applicationContext.getSystemService(WIFI_SERVICE) as? WifiManager
            if (wm != null && wifiLock == null) {
                @Suppress("DEPRECATION")
                wifiLock = wm.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "VKS:PlayerWifiLock").apply {
                    setReferenceCounted(false)
                    acquire()
                }
            }
        } catch (_: Exception) {
        }
    }

    private fun releasePowerAndWifiLocks() {
        try {
            if (wakeLock?.isHeld == true) wakeLock?.release()
        } catch (_: Exception) {
        }
        wakeLock = null
        try {
            if (wifiLock?.isHeld == true) wifiLock?.release()
        } catch (_: Exception) {
        }
        wifiLock = null
    }

    // -------------------------------------------------------------
    // UI Compose para Android TV (Fullscreen + OSD + Painel Admin D-Pad)
    // -------------------------------------------------------------

    @Composable
    private fun VksTvPlayerRoot(player: ExoPlayer) {
        val isTv = remember { isTvDevice() }
        val anyOverlayOpen = showAdminPanel || showPermissionsModal || showKioskExitModal
        val standbyOpenFocus = remember { FocusRequester() }
        LaunchedEffect(anyOverlayOpen, currentMediaPath) {
            if (!anyOverlayOpen && currentMediaPath.isBlank()) {
                try { standbyOpenFocus.requestFocus() } catch (_: Exception) {}
            }
        }
        val activeTicker = activeAlertState?.takeIf { !it.mode.equals("fullscreen", ignoreCase = true) }
        val activeFullscreenAlert = activeAlertState?.takeIf { it.mode.equals("fullscreen", ignoreCase = true) }

        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Color.Black)
                .pointerInput(anyOverlayOpen, showMediaControls) {
                    detectTapGestures(
                        onTap = {
                            if (!anyOverlayOpen && currentMediaPath.isNotBlank()) {
                                if (showMediaControls) {
                                    hideFullscreenMediaControls()
                                } else {
                                    showFullscreenMediaControls(5_000L)
                                }
                            }
                        }
                    )
                }
        ) {
            // Garante que a mídia nunca fique atrás dos painéis de layout (zero sobreposição)
            val activeRss = if (rssEnabledState) rssHeadlinesState else emptyList()
            val layoutKey = normalizeScreenLayout(screenLayoutState)
            val hasTickerContent = activeTicker != null || activeRss.isNotEmpty()
            val showIdleWeather = !hasTickerContent && layoutAlwaysShowWeatherState
            val showLayoutPanels = (hasTickerContent || showIdleWeather) && activeFullscreenAlert == null
            val sharedQrUrl = remember(activeTicker?.qrUrl, activeTicker?.title, activeRss, rssShowQrCodeState) {
                when {
                    activeTicker != null && activeTicker.qrUrl.isNotBlank() ->
                        QrCodeGenerator.normalizeUrlForQr(activeTicker.qrUrl, activeTicker.title)
                    activeTicker == null && rssShowQrCodeState && activeRss.isNotEmpty() ->
                        QrCodeGenerator.normalizeUrlForQr(activeRss[0].link, activeRss[0].title)
                    else -> ""
                }
            }
            var activeRssQrUrl by remember { mutableStateOf("") }
            var activeQrCaption by remember { mutableStateOf("LEIA A\nMATÉRIA") }
            var activeAccentColor by remember { mutableStateOf(Color(0xFF0F766E)) }

            val effectiveQrUrl = when {
                !hasTickerContent -> ""
                activeRssQrUrl.isNotBlank() -> activeRssQrUrl
                else -> sharedQrUrl
            }

            Column(modifier = Modifier.fillMaxSize()) {
                if (showLayoutPanels && layoutKey == "top_bottom") {
                    TopLayoutBar(
                        accent = activeAccentColor,
                        clockColor = if (activeAccentColor == Color(0xFFDC2626)) Color(0xFFFECACA) else if (activeAccentColor == Color(0xFFD97706)) Color(0xFFFDE68A) else if (activeAccentColor == Color(0xFF0284C7)) Color(0xFF7DD3FC) else Color(0xFF99F6E4),
                        extraText = layoutExtraTextState,
                        weather = if (weatherEnabledState) weatherDataState else null
                    )
                }

                Row(modifier = Modifier.weight(1f).fillMaxWidth()) {
                    if (showLayoutPanels && layoutKey == "lbar_left") {
                        SideLayoutBar(
                            isLeft = true,
                            accent = activeAccentColor,
                            clockColor = if (activeAccentColor == Color(0xFFDC2626)) Color(0xFFFECACA) else if (activeAccentColor == Color(0xFFD97706)) Color(0xFFFDE68A) else if (activeAccentColor == Color(0xFF0284C7)) Color(0xFF7DD3FC) else Color(0xFF99F6E4),
                            extraText = layoutExtraTextState,
                            weather = if (weatherEnabledState) weatherDataState else null,
                            qrUrl = effectiveQrUrl,
                            qrCaption = activeQrCaption
                        )
                    }

                    Box(modifier = Modifier.weight(1f).fillMaxHeight()) {
                        val useZoomFill = showLayoutPanels && layoutKey == "compact"
                        if (currentMediaPath.isNotBlank()) {
                            if (currentIsImage) {
                                AsyncImage(
                                    model = File(currentMediaPath),
                                    contentDescription = File(currentMediaPath).name,
                                    contentScale = if (useZoomFill) ContentScale.Crop else ContentScale.Fit,
                                    modifier = Modifier
                                        .fillMaxSize()
                                        .rotate(rotationDegrees)
                                )
                            } else {
                                AndroidView(
                                    factory = { ctx ->
                                        PlayerView(ctx).apply {
                                            this.player = player
                                            useController = false
                                            resizeMode = if (useZoomFill) AspectRatioFrameLayout.RESIZE_MODE_ZOOM else AspectRatioFrameLayout.RESIZE_MODE_FIT
                                            layoutParams = FrameLayout.LayoutParams(
                                                FrameLayout.LayoutParams.MATCH_PARENT,
                                                FrameLayout.LayoutParams.MATCH_PARENT
                                            )
                                            activePlayerView = this
                                        }
                                    },
                                    update = { pv ->
                                        activePlayerView = pv
                                        pv.resizeMode = if (useZoomFill) AspectRatioFrameLayout.RESIZE_MODE_ZOOM else AspectRatioFrameLayout.RESIZE_MODE_FIT
                                    },
                                    modifier = Modifier
                                        .fillMaxSize()
                                        .rotate(rotationDegrees)
                                )
                            }
                        }
                    }

                    if (showLayoutPanels && layoutKey == "lbar_right") {
                        SideLayoutBar(
                            isLeft = false,
                            accent = activeAccentColor,
                            clockColor = if (activeAccentColor == Color(0xFFDC2626)) Color(0xFFFECACA) else if (activeAccentColor == Color(0xFFD97706)) Color(0xFFFDE68A) else if (activeAccentColor == Color(0xFF0284C7)) Color(0xFF7DD3FC) else Color(0xFF99F6E4),
                            extraText = layoutExtraTextState,
                            weather = if (weatherEnabledState) weatherDataState else null,
                            qrUrl = effectiveQrUrl,
                            qrCaption = activeQrCaption
                        )
                    }
                }

                if (showLayoutPanels) {
                    if (layoutKey == "bottom_expanded") {
                        ExpandedBottomBar(
                            alert = activeTicker,
                            rssHeadlines = activeRss,
                            isIdle = showIdleWeather,
                            extraText = layoutExtraTextState,
                            weather = if (weatherEnabledState) weatherDataState else null,
                            onMetaChanged = { accent, qr, cap ->
                                activeAccentColor = accent
                                activeRssQrUrl = qr
                                activeQrCaption = cap
                            }
                        )
                    } else if (hasTickerContent || (layoutKey == "compact" && showIdleWeather)) {
                        TickerAlertOverlay(
                            alert = activeTicker,
                            rssHeadlines = activeRss,
                            layoutKey = layoutKey,
                            isIdle = showIdleWeather,
                            extraText = layoutExtraTextState,
                            onMetaChanged = { accent, qr, cap ->
                                activeAccentColor = accent
                                activeRssQrUrl = qr
                                activeQrCaption = cap
                            }
                        )
                    }
                }
            }

            if (currentMediaPath.isBlank() && !anyOverlayOpen) {
                // Tela Standby estilo KioskPlayerWindow (Totem + IP:Porta + PIN + QR Code híbrido)
                val qrUrl = remember(ipPortState, config.totemId, totemNameState, config.runtimeCertFingerprint) {
                    val host = ipPortState.substringBefore(":")
                    val port = ipPortState.substringAfter(":", config.effectiveHttpPort.toString()).toIntOrNull()
                        ?: config.effectiveHttpPort
                    QrCodeGenerator.buildStandbyQrUrl(
                        ip = host,
                        port = port,
                        totemId = config.totemId,
                        totemName = totemNameState,
                        certFingerprint = config.runtimeCertFingerprint
                    )
                }
                val qrBitmap = remember(qrUrl) {
                    QrCodeGenerator.createBitmap(qrUrl, 220)?.asImageBitmap()
                }
                Surface(
                    color = Color(0xFF0F172A),
                    shape = RoundedCornerShape(16.dp),
                    border = BorderStroke(1.dp, Color(0xFF334155)),
                    modifier = Modifier
                        .align(Alignment.Center)
                        .padding(36.dp)
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 36.dp, vertical = 28.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(28.dp)
                    ) {
                        Column(
                            horizontalAlignment = Alignment.CenterHorizontally
                        ) {
                            Text(
                                text = "VKS Player TV — $totemNameState",
                                color = Color(0xFF38BDF8),
                                fontSize = 26.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(Modifier.height(8.dp))
                            Text(
                                text = "LAN: $ipPortState  •  UDP: ${config.discoveryPort}",
                                color = Color(0xFFE2E8F0),
                                fontSize = 15.sp,
                                fontFamily = FontFamily.Monospace
                            )
                            Spacer(Modifier.height(16.dp))
                            Text(
                                text = "PIN: ${currentPinState.chunked(1).joinToString(" ")}",
                                color = Color(0xFF38BDF8),
                                fontSize = 36.sp,
                                fontWeight = FontWeight.Bold,
                                fontFamily = FontFamily.Monospace
                            )
                            Spacer(Modifier.height(14.dp))
                            Text(
                                text = "Toque na tela ou pressione OK / Menu para abrir o painel.",
                                color = Color(0xFF94A3B8),
                                fontSize = 14.sp
                            )
                            Spacer(Modifier.height(16.dp))
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                TvActionButton("Abrir Painel", isPrimary = true, modifier = Modifier.focusRequester(standbyOpenFocus)) {
                                    showAdminPanel = true
                                }
                                if (pendingPermissionsCount > 0) {
                                    TvActionButton("Permissões ($pendingPermissionsCount)") {
                                        refreshPermissionsUi()
                                        showPermissionsModal = true
                                    }
                                }
                            }
                            if (showKioskDisabledBanner) {
                                Spacer(Modifier.height(10.dp))
                                Surface(
                                    color = Color(0xFF451A03),
                                    shape = RoundedCornerShape(8.dp),
                                    border = BorderStroke(1.dp, Color(0xFFD97706))
                                ) {
                                    Row(
                                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp),
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                                    ) {
                                        Text("Modo Kiosk desativado", color = Color(0xFFFDE68A), fontSize = 12.sp)
                                        TvActionButton("Escolher outro Launcher") {
                                            KioskLauncherHelper.openHomeSettings(this@MainActivity)
                                        }
                                    }
                                }
                            }
                            stagedOtaFile?.let { apk ->
                                Spacer(Modifier.height(10.dp))
                                Surface(
                                    color = Color(0xFF0C4A6E),
                                    shape = RoundedCornerShape(8.dp),
                                    border = BorderStroke(1.dp, Color(0xFF38BDF8))
                                ) {
                                    Row(
                                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp),
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                                    ) {
                                        Text(otaStatusMessage ?: "Atualização v${stagedOtaVersion.orEmpty()} pronta", color = Color.White, fontSize = 12.sp)
                                        TvActionButton("Instalar agora", isPrimary = true) {
                                            val (ok, err) = otaUpdateManager.installApk(this@MainActivity, apk)
                                            if (!ok) otaStatusMessage = err
                                        }
                                    }
                                }
                            }
                        }
                        if (qrBitmap != null) {
                            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                Surface(
                                    color = Color.White,
                                    shape = RoundedCornerShape(10.dp),
                                    modifier = Modifier.padding(4.dp)
                                ) {
                                    Image(
                                        bitmap = qrBitmap,
                                        contentDescription = "QR Code de pareamento",
                                        modifier = Modifier.size(160.dp).padding(6.dp)
                                    )
                                }
                                Spacer(Modifier.height(6.dp))
                                Text(
                                    text = "Conexão rápida",
                                    color = Color(0xFF94A3B8),
                                    fontSize = 11.sp
                                )
                            }
                        }
                    }
                }
            }

            // OSD compacto no canto superior direito (números do PIN em destaque, auto-hide após 30s)
            if (showPinOsd && !anyOverlayOpen && currentMediaPath.isNotBlank()) {
                Surface(
                    color = Color(0xB30B111E),
                    shape = RoundedCornerShape(8.dp),
                    border = BorderStroke(1.dp, Color(0x5538BDF8)),
                    modifier = Modifier
                        .align(Alignment.TopEnd)
                        .padding(14.dp)
                ) {
                    Column(
                        modifier = Modifier
                            .widthIn(max = 190.dp)
                            .padding(horizontal = 12.dp, vertical = 7.dp),
                        horizontalAlignment = Alignment.CenterHorizontally
                    ) {
                        Text(
                            text = totemNameState,
                            color = Color(0xFFCBD5E1),
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Medium,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        Text(
                            text = currentPinState.chunked(1).joinToString(" "),
                            color = Color(0xFF38BDF8),
                            fontSize = 30.sp,
                            fontWeight = FontWeight.ExtraBold,
                            fontFamily = FontFamily.Monospace,
                            letterSpacing = 2.sp,
                            maxLines = 1
                        )
                        Text(
                            text = ipPortState,
                            color = Color(0xFF64748B),
                            fontSize = 9.sp,
                            fontFamily = FontFamily.Monospace,
                            maxLines = 1
                        )
                    }
                }
            }

            // Controles de mídia em tela cheia (2.5s na abertura inicial, 5s via OK/Cima/Toque; Baixo oculta)
            if (!anyOverlayOpen && showMediaControls && currentMediaPath.isNotBlank()) {
                FullscreenMediaControlsBar(
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .padding(horizontal = 24.dp, vertical = 24.dp)
                )
            }

            // Banner global de atualização OTA (visível mesmo durante vídeo em tela cheia)
            if (!anyOverlayOpen && (otaStatusMessage != null || stagedOtaFile != null)) {
                val otaPrimaryFocus = remember { FocusRequester() }
                val otaCloseFocus = remember { FocusRequester() }
                LaunchedEffect(stagedOtaFile, otaStatusMessage) {
                    try {
                        if (stagedOtaFile != null) otaPrimaryFocus.requestFocus()
                        else otaCloseFocus.requestFocus()
                    } catch (_: Exception) {}
                }
                Surface(
                    color = Color(0xF00C4A6E),
                    shape = RoundedCornerShape(10.dp),
                    border = BorderStroke(1.5.dp, Color(0xFF38BDF8)),
                    modifier = Modifier
                        .align(Alignment.TopCenter)
                        .padding(top = 20.dp, start = 24.dp, end = 24.dp)
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 16.dp, vertical = 10.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(12.dp)
                    ) {
                        Text(
                            text = otaStatusMessage ?: "Atualização v${stagedOtaVersion.orEmpty()} pronta para instalar.",
                            color = Color.White,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.Medium,
                            modifier = Modifier.widthIn(max = 520.dp)
                        )
                        stagedOtaFile?.let { apk ->
                            TvActionButton(
                                label = "Instalar agora",
                                isPrimary = true,
                                modifier = Modifier.focusRequester(otaPrimaryFocus)
                            ) {
                                val (ok, err) = otaUpdateManager.installApk(this@MainActivity, apk)
                                if (!ok) otaStatusMessage = err
                            }
                        }
                        TvActionButton(
                            label = "Fechar",
                            modifier = Modifier.focusRequester(otaCloseFocus)
                        ) {
                            otaStatusMessage = null
                            stagedOtaFile = null
                            stagedOtaVersion = null
                        }
                    }
                }
            }

            // Overlay de alerta em tela cheia (ticker já fica abaixo da área do vídeo na Column)
            if (activeFullscreenAlert != null) {
                FullscreenAlertOverlay(alert = activeFullscreenAlert)
            }

            // Somente o overlay do topo é montado (evita vazamento de foco D-Pad entre frente e trás)
            when {
                showKioskExitModal -> KioskExitModal()
                showPermissionsModal -> PermissionsModal()
                showAdminPanel -> AdminOverlayPanel(isTv = isTv)
            }

            // Aviso de saída ao pressionar Voltar 1x (2º toque em até 2s fecha o app)
            if (exitHintVisible) {
                Surface(
                    color = Color(0xE60F172A),
                    shape = RoundedCornerShape(20.dp),
                    border = BorderStroke(1.dp, Color(0xFF38BDF8)),
                    modifier = Modifier
                        .align(Alignment.TopCenter)
                        .padding(top = 20.dp)
                ) {
                    Text(
                        text = "Pressione Voltar novamente para sair",
                        color = Color.White,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.padding(horizontal = 18.dp, vertical = 8.dp)
                    )
                }
            }
        }
    }

    @OptIn(ExperimentalLayoutApi::class)
    @Composable
    private fun FullscreenMediaControlsBar(modifier: Modifier = Modifier) {
        val playFocusRequester = remember { FocusRequester() }
        LaunchedEffect(Unit) {
            try {
                playFocusRequester.requestFocus()
            } catch (_: Exception) {
            }
        }

        Surface(
            color = Color(0xDE0F172A),
            shape = RoundedCornerShape(14.dp),
            border = BorderStroke(1.dp, Color(0xFF334155)),
            modifier = modifier
        ) {
            Column(
                modifier = Modifier.padding(horizontal = 18.dp, vertical = 14.dp),
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    TvIconButton(Icons.Rounded.SkipPrevious, "Anterior") {
                        showFullscreenMediaControls(5_000L)
                        playPrevious()
                    }
                    TvIconButton(
                        icon = if (isPlayingState) Icons.Rounded.Pause else Icons.Rounded.PlayArrow,
                        contentDescription = if (isPlayingState) "Pausar" else "Play",
                        isPrimary = true,
                        modifier = Modifier.focusRequester(playFocusRequester)
                    ) {
                        showFullscreenMediaControls(5_000L)
                        if (isPlayingState) pause() else play()
                    }
                    TvIconButton(Icons.Rounded.Stop, "Parar") {
                        hideFullscreenMediaControls()
                        stop()
                    }
                    TvIconButton(Icons.Rounded.SkipNext, "Próximo") {
                        showFullscreenMediaControls(5_000L)
                        playNext()
                    }
                    TvIconButton(
                        icon = if (isMutedState) Icons.AutoMirrored.Rounded.VolumeOff else Icons.AutoMirrored.Rounded.VolumeUp,
                        contentDescription = if (isMutedState) "Ativar Som" else "Mudo"
                    ) {
                        showFullscreenMediaControls(5_000L)
                        config.muted = !isMutedState
                        config.save()
                        setMuted(config.muted)
                    }
                    TvIconButton(
                        icon = if (showPinOsd && !pinOsdUserDisabled) Icons.Rounded.VisibilityOff else Icons.Rounded.Visibility,
                        contentDescription = if (showPinOsd && !pinOsdUserDisabled) "Ocultar PIN" else "Exibir PIN"
                    ) {
                        showFullscreenMediaControls(5_000L)
                        val currentlyVisible = showPinOsd && !pinOsdUserDisabled
                        if (currentlyVisible) {
                            pinOsdUserDisabled = true
                            showPinOsd = false
                            cancelPinOsdAutoHide()
                        } else {
                            pinOsdUserDisabled = false
                            showPinOsd = true
                            schedulePinOsdAutoHide()
                        }
                    }
                    TvIconButton(Icons.Rounded.Settings, "Painel") {
                        hideFullscreenMediaControls()
                        showAdminPanel = true
                    }
                }
                if (currentMediaPath.isNotBlank() && !currentIsImage) {
                    Spacer(Modifier.height(10.dp))
                    Row(
                        modifier = Modifier.width(420.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        LinearProgressIndicator(
                            progress = { playbackProgressRatio },
                            modifier = Modifier.weight(1f).height(5.dp),
                            color = Color(0xFF38BDF8),
                            trackColor = Color(0xFF1E293B)
                        )
                        Text(
                            text = playbackProgressText,
                            color = Color(0xFFCBD5E1),
                            fontSize = 12.sp,
                            fontFamily = FontFamily.Monospace
                        )
                    }
                }
            }
        }
    }

    @OptIn(ExperimentalLayoutApi::class)
    @Composable
    private fun AdminOverlayPanel(isTv: Boolean) {
        val initialFocusRequester = remember { FocusRequester() }
        LaunchedEffect(isTv) {
            if (isTv) {
                try {
                    initialFocusRequester.requestFocus()
                } catch (_: Exception) {
                }
            }
        }

        BoxWithConstraints(
            modifier = Modifier
                .fillMaxSize()
                .background(Color(0xD9020617))
        ) {
            val isCompact = maxWidth < 600.dp
            val outerH = if (isCompact) 12.dp else if (isTv) 40.dp else 20.dp
            val outerV = if (isCompact) 14.dp else if (isTv) 28.dp else 18.dp
            val innerPad = if (isCompact) 16.dp else 24.dp

            Surface(
                color = Color(0xFF0F172A),
                shape = RoundedCornerShape(14.dp),
                border = BorderStroke(1.dp, Color(0xFF334155)),
                modifier = Modifier
                    .fillMaxSize()
                    .padding(horizontal = outerH, vertical = outerV)
            ) {
                val rootModifier = if (isCompact) {
                    Modifier
                        .padding(innerPad)
                        .fillMaxSize()
                        .verticalScroll(rememberScrollState())
                } else {
                    Modifier
                        .padding(innerPad)
                        .fillMaxSize()
                }

                Column(modifier = rootModifier) {
                    if (isCompact) {
                        Column(
                            modifier = Modifier.fillMaxWidth(),
                            verticalArrangement = Arrangement.spacedBy(10.dp)
                        ) {
                            Column {
                                Text(
                                    text = "VKS Player TV — $totemNameState",
                                    color = Color.White,
                                    fontSize = 18.sp,
                                    fontWeight = FontWeight.Bold
                                )
                                Text(
                                    text = "LAN: $ipPortState  •  UDP: ${config.discoveryPort}",
                                    color = Color(0xFF94A3B8),
                                    fontSize = 12.sp
                                )
                            }
                            FlowRow(
                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                                verticalArrangement = Arrangement.spacedBy(8.dp)
                            ) {
                                TvActionButton("OSD PIN: ${if (pinOsdUserDisabled) "Oculto" else "Auto"}") {
                                    pinOsdUserDisabled = !pinOsdUserDisabled
                                    showPinOsd = !pinOsdUserDisabled
                                    if (!pinOsdUserDisabled) schedulePinOsdAutoHide()
                                }
                                TvActionButton(
                                    label = "Fechar Painel",
                                    isPrimary = true,
                                    modifier = Modifier.focusRequester(initialFocusRequester)
                                ) {
                                    showAdminPanel = false
                                    if (!hasShownInitialControls && currentMediaPath.isNotBlank()) {
                                        hasShownInitialControls = true
                                        showFullscreenMediaControls(2_500L)
                                    }
                                }
                            }
                        }
                    } else {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(
                                    text = "VKS Player TV — $totemNameState",
                                    color = Color.White,
                                    fontSize = 22.sp,
                                    fontWeight = FontWeight.Bold
                                )
                                Text(
                                    text = "LAN: $ipPortState  •  UDP: ${config.discoveryPort}",
                                    color = Color(0xFF94A3B8),
                                    fontSize = 13.sp
                                )
                            }
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                TvActionButton("OSD PIN: ${if (pinOsdUserDisabled) "Oculto" else "Auto"}") {
                                    pinOsdUserDisabled = !pinOsdUserDisabled
                                    showPinOsd = !pinOsdUserDisabled
                                    if (!pinOsdUserDisabled) schedulePinOsdAutoHide()
                                }
                                TvActionButton(
                                    label = "Fechar Painel (Voltar)",
                                    isPrimary = true,
                                    modifier = Modifier.focusRequester(initialFocusRequester)
                                ) {
                                    showAdminPanel = false
                                    if (!hasShownInitialControls && currentMediaPath.isNotBlank()) {
                                        hasShownInitialControls = true
                                        showFullscreenMediaControls(2_500L)
                                    }
                                }
                            }
                        }
                    }

                    Spacer(Modifier.height(14.dp))

                    if (showKioskDisabledBanner) {
                        Surface(
                            color = Color(0xFF451A03),
                            shape = RoundedCornerShape(10.dp),
                            border = BorderStroke(1.dp, Color(0xFFD97706)),
                            modifier = Modifier.fillMaxWidth().padding(bottom = 10.dp)
                        ) {
                            Row(
                                modifier = Modifier.padding(12.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.SpaceBetween
                            ) {
                                Text("Modo Kiosk desativado — boot automático interrompido.", color = Color(0xFFFDE68A), fontSize = 12.sp, modifier = Modifier.weight(1f))
                                Spacer(Modifier.width(10.dp))
                                TvActionButton("Escolher outro Launcher") {
                                    KioskLauncherHelper.openHomeSettings(this@MainActivity)
                                }
                            }
                        }
                    }

                    stagedOtaFile?.let { apk ->
                        Surface(
                            color = Color(0xFF0C4A6E),
                            shape = RoundedCornerShape(10.dp),
                            border = BorderStroke(1.dp, Color(0xFF38BDF8)),
                            modifier = Modifier.fillMaxWidth().padding(bottom = 10.dp)
                        ) {
                            Row(
                                modifier = Modifier.padding(12.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.SpaceBetween
                            ) {
                                Text(otaStatusMessage ?: "Atualização v${stagedOtaVersion.orEmpty()} pronta", color = Color.White, fontSize = 12.sp, modifier = Modifier.weight(1f))
                                Spacer(Modifier.width(10.dp))
                                TvActionButton("Instalar agora", isPrimary = true) {
                                    val (ok, err) = otaUpdateManager.installApk(this@MainActivity, apk)
                                    if (!ok) otaStatusMessage = err
                                }
                            }
                        }
                    }

                    // Barra de progresso de recebimento de mídia (somente na interface do app, nunca em tela cheia)
                    uploadStatusText?.let { msg ->
                        Surface(
                            color = Color(0xFF1E293B),
                            shape = RoundedCornerShape(10.dp),
                            border = BorderStroke(1.dp, Color(0xFF0284C7)),
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(bottom = 12.dp)
                        ) {
                            Column(modifier = Modifier.padding(12.dp)) {
                                Text(text = msg, color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.Medium)
                                Spacer(Modifier.height(6.dp))
                                LinearProgressIndicator(
                                    progress = { uploadPercent / 100f },
                                    modifier = Modifier.fillMaxWidth().height(5.dp),
                                    color = Color(0xFF38BDF8),
                                    trackColor = Color(0xFF0F172A)
                                )
                            }
                        }
                    }

                    // Status da Sessão e PIN (empilhado em celular retrato, lado a lado em TV/tablet)
                    if (isCompact) {
                        Column(
                            modifier = Modifier.fillMaxWidth(),
                            verticalArrangement = Arrangement.spacedBy(12.dp)
                        ) {
                            SessionStatusCard(modifier = Modifier.fillMaxWidth())
                            PairingPinCard(modifier = Modifier.fillMaxWidth())
                        }
                    } else {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(16.dp)
                        ) {
                            SessionStatusCard(modifier = Modifier.weight(1f))
                            PairingPinCard(modifier = Modifier.width(270.dp))
                        }
                    }

                    Spacer(Modifier.height(16.dp))

                    // Controles rápidos (ícones) + Configurações (FlowRow para caber em qualquer resolução TV)
                    FlowRow(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(10.dp),
                        verticalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        TvIconButton(Icons.Rounded.SkipPrevious, "Anterior") { playPrevious() }
                        TvIconButton(
                            icon = if (isPlayingState) Icons.Rounded.Pause else Icons.Rounded.PlayArrow,
                            contentDescription = if (isPlayingState) "Pausar" else "Play",
                            isPrimary = true
                        ) {
                            if (isPlayingState) pause() else play()
                        }
                        TvIconButton(Icons.Rounded.Stop, "Parar") { stop() }
                        TvIconButton(Icons.Rounded.SkipNext, "Próximo") { playNext() }
                        TvIconButton(
                            icon = if (isMutedState) Icons.AutoMirrored.Rounded.VolumeOff else Icons.AutoMirrored.Rounded.VolumeUp,
                            contentDescription = if (isMutedState) "Ativar Som" else "Mudo"
                        ) {
                            config.muted = !isMutedState
                            config.save()
                            setMuted(config.muted)
                        }
                        TvActionButton("Girar (${rotationDegrees.toInt()}°)") {
                            val nextRot = (rotationDegrees.toInt() + 90) % 360
                            rotationDegrees = nextRot.toFloat()
                            config.rotationDegrees = nextRot
                            config.save()
                        }
                        if (activeAlertState != null) {
                            TvActionButton("Dispensar Alerta", isDanger = true) {
                                alertQueue.clearActive()
                                handleActiveAlertTransition(activeAlertState, alertQueue.activeAlert)
                            }
                        }
                        TvActionButton("Loop: ${if (playlistModeState) "Pasta" else "Único"}") {
                            config.playlistMode = !playlistModeState
                            config.loopSingle = !config.playlistMode
                            config.save()
                            applyLoopMode(config.playlistMode)
                        }
                        TvActionButton("Boot: $startupModeState") {
                            val nextMode = if (startupModeState == "Kiosk") "Normal" else "Kiosk"
                            config.startupMode = nextMode
                            config.save()
                            applyStartupMode(nextMode)
                            if (nextMode == "Kiosk" && !KioskLauncherHelper.isDefaultLauncher(this@MainActivity)) {
                                KioskLauncherHelper.openHomeSettings(this@MainActivity)
                            }
                        }
                        TvActionButton(
                            if (pendingPermissionsCount > 0) "Permissões ($pendingPermissionsCount)" else "Permissões"
                        ) {
                            refreshPermissionsUi()
                            showPermissionsModal = true
                        }
                        TvActionButton("Atualizar") {
                            checkGithubUpdatesAsync(userInitiated = true)
                        }
                    }

                    if (currentMediaPath.isNotBlank()) {
                        Spacer(Modifier.height(12.dp))
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text(
                                text = "Em exibição: ${File(currentMediaPath).name}",
                                color = Color(0xFF38BDF8),
                                fontSize = 12.sp,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                                modifier = Modifier.weight(1f)
                            )
                            Spacer(Modifier.width(12.dp))
                            Text(
                                text = playbackProgressText,
                                color = Color(0xFFCBD5E1),
                                fontSize = 12.sp,
                                fontFamily = FontFamily.Monospace
                            )
                        }
                        if (!currentIsImage) {
                            Spacer(Modifier.height(4.dp))
                            LinearProgressIndicator(
                                progress = { playbackProgressRatio },
                                modifier = Modifier.fillMaxWidth().height(4.dp),
                                color = Color(0xFF38BDF8),
                                trackColor = Color(0xFF1E293B)
                            )
                        }
                    }

                    Spacer(Modifier.height(16.dp))
                    Text(
                        text = "MÍDIAS LOCAIS (${mediaItemsState.size}) — ${playlist.getFolderPath()}",
                        color = Color(0xFF94A3B8),
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                    Spacer(Modifier.height(8.dp))

                    val listModifier = if (isCompact) {
                        Modifier
                            .fillMaxWidth()
                            .heightIn(min = 180.dp, max = 320.dp)
                            .background(Color(0xFF0B1120), RoundedCornerShape(8.dp))
                            .padding(8.dp)
                    } else {
                        Modifier
                            .fillMaxWidth()
                            .weight(1f)
                            .background(Color(0xFF0B1120), RoundedCornerShape(8.dp))
                            .padding(8.dp)
                    }

                    LazyColumn(
                        modifier = listModifier,
                        verticalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        items(mediaItemsState) { item ->
                            val isCurrent = currentMediaPath.equals(item.filePath, true)
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .background(
                                        if (isCurrent) Color(0xFF0C4A6E) else Color(0xFF1E293B),
                                        RoundedCornerShape(6.dp)
                                    )
                                    .padding(horizontal = 12.dp, vertical = 8.dp),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Text(
                                    text = "${item.fileName}  (${item.sizeFormatted})",
                                    color = Color.White,
                                    fontSize = 13.sp,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                    modifier = Modifier.weight(1f)
                                )
                                Spacer(Modifier.width(12.dp))
                                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                    TvActionButton("Reproduzir", isPrimary = true) {
                                        config.lastVideoPath = item.filePath
                                        config.save()
                                        playlist.selectByName(item.fileName)
                                        playFile(item.filePath)
                                    }
                                    TvActionButton("Apagar", isDanger = true) {
                                        if (isCurrent) stop()
                                        val f = File(item.filePath)
                                        if (f.exists()) f.delete()
                                        playlist.refresh()
                                        mediaItemsState = playlist.getMediaItems()
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    @Composable
    private fun SessionStatusCard(modifier: Modifier = Modifier) {
        Box(
            modifier = modifier
                .background(Color(0xFF1E293B), RoundedCornerShape(10.dp))
                .border(
                    1.dp,
                    if (sessionStatusIsWarn) Color(0xFFF59E0B) else Color(0xFF10B981),
                    RoundedCornerShape(10.dp)
                )
                .padding(14.dp)
        ) {
            Column {
                Text("STATUS DA SESSÃO", color = Color(0xFF94A3B8), fontSize = 11.sp)
                Spacer(Modifier.height(4.dp))
                Text(
                    text = sessionStatusText,
                    color = if (sessionStatusIsWarn) Color(0xFFFBBF24) else Color(0xFF34D399),
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold
                )
                Spacer(Modifier.height(10.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TvActionButton("Liberar Sessão") { sessionManager.forceUnlock() }
                    TvActionButton("Desparear Todos", isDanger = true) {
                        sessionManager.releaseSession(null)
                        pairingService.revokeAllTokens()
                    }
                }
            }
        }
    }

    @Composable
    private fun PairingPinCard(modifier: Modifier = Modifier) {
        Box(
            modifier = modifier
                .background(Color(0xFF1E293B), RoundedCornerShape(10.dp))
                .border(1.dp, Color(0xFF334155), RoundedCornerShape(10.dp))
                .padding(14.dp)
        ) {
            Column {
                Text("PIN DE PAREAMENTO", color = Color(0xFF94A3B8), fontSize = 11.sp)
                Spacer(Modifier.height(4.dp))
                Text(
                    text = currentPinState.chunked(1).joinToString(" "),
                    color = Color(0xFF38BDF8),
                    fontSize = 26.sp,
                    fontWeight = FontWeight.Bold,
                    fontFamily = FontFamily.Monospace
                )
                Spacer(Modifier.height(8.dp))
                TvActionButton("Gerar Novo PIN") { pairingService.generateNewPin() }
            }
        }
    }

    @Composable
    private fun TvIconButton(
        icon: ImageVector,
        contentDescription: String,
        isPrimary: Boolean = false,
        modifier: Modifier = Modifier,
        onClick: () -> Unit
    ) {
        var isFocused by remember { mutableStateOf(false) }
        val bg = when {
            isPrimary && isFocused -> Color(0xFF0EA5E9)
            isPrimary -> Color(0xFF0284C7)
            isFocused -> Color(0xFF475569)
            else -> Color(0xFF334155)
        }
        Button(
            onClick = onClick,
            colors = ButtonDefaults.buttonColors(containerColor = bg, contentColor = Color.White),
            border = if (isFocused) BorderStroke(3.dp, Color.White) else null,
            shape = RoundedCornerShape(8.dp),
            contentPadding = PaddingValues(0.dp),
            modifier = modifier
                .height(42.dp)
                .width(50.dp)
                .scale(if (isFocused) 1.09f else 1f)
                .onFocusChanged { isFocused = it.isFocused || it.hasFocus }
        ) {
            Icon(
                imageVector = icon,
                contentDescription = contentDescription,
                tint = Color.White,
                modifier = Modifier.size(22.dp)
            )
        }
    }

    @Composable
    private fun TvActionButton(
        label: String,
        isPrimary: Boolean = false,
        isDanger: Boolean = false,
        modifier: Modifier = Modifier,
        onClick: () -> Unit
    ) {
        var isFocused by remember { mutableStateOf(false) }
        val bg = when {
            isDanger && isFocused -> Color(0xFFDC2626)
            isDanger -> Color(0xFF991B1B)
            isPrimary && isFocused -> Color(0xFF0EA5E9)
            isPrimary -> Color(0xFF0284C7)
            isFocused -> Color(0xFF475569)
            else -> Color(0xFF334155)
        }
        Button(
            onClick = onClick,
            colors = ButtonDefaults.buttonColors(containerColor = bg, contentColor = Color.White),
            border = if (isFocused) BorderStroke(3.dp, Color.White) else null,
            shape = RoundedCornerShape(6.dp),
            modifier = modifier
                .height(38.dp)
                .scale(if (isFocused) 1.07f else 1f)
                .onFocusChanged { isFocused = it.isFocused || it.hasFocus }
        ) {
            Text(text = label, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
        }
    }

    @Composable
    private fun TickerAlertOverlay(
        alert: EmergencyAlertRequest?,
        rssHeadlines: List<RssHeadline> = emptyList(),
        layoutKey: String = "compact",
        isIdle: Boolean = false,
        extraText: String = "",
        onMetaChanged: (Color, String, String) -> Unit = { _, _, _ -> },
        modifier: Modifier = Modifier
    ) {
        val isCriticalAlert = alert != null && alert.severity.equals("critical", ignoreCase = true)
        var cycleStep by remember(alert?.title, alert?.message) { mutableIntStateOf(0) }
        var rssCursor by remember { mutableIntStateOf(0) }

        val alertPasses = rssAlertPassesState.coerceIn(1, 10)
        val rssPerCycle = rssHeadlinesPerCycleState.coerceIn(1, 10)
        val totalCycle = alertPasses + rssPerCycle
        val showRssNow = when {
            isIdle -> false
            isCriticalAlert -> false
            alert == null && rssHeadlines.isNotEmpty() -> true
            alert != null && rssHeadlines.isNotEmpty() -> (cycleStep % totalCycle) >= alertPasses
            else -> false
        }
        val activeRssItem = if (showRssNow && rssHeadlines.isNotEmpty()) {
            rssHeadlines[rssCursor % rssHeadlines.size]
        } else null

        val sev = alert?.severity?.lowercase().orEmpty()
        val accent = if (isIdle || activeRssItem != null) {
            Color(0xFF0F766E) // Teal/slate para RSS Notícias / Info
        } else when (sev) {
            "critical" -> Color(0xFFDC2626)
            "warning" -> Color(0xFFD97706)
            else -> Color(0xFF0284C7)
        }
        val clockColor = if (isIdle || activeRssItem != null) {
            Color(0xFF99F6E4)
        } else when (sev) {
            "critical" -> Color(0xFFFECACA)
            "warning" -> Color(0xFFFDE68A)
            else -> Color(0xFF7DD3FC)
        }
        val badgeLabel = when {
            isIdle -> "INFORMAÇÕES"
            activeRssItem != null -> "NOTÍCIAS"
            sev == "critical" -> "URGENTE"
            sev == "warning" -> "AVISO"
            else -> "INFORMATIVO"
        }
        val rawQrUrl = when {
            isIdle -> ""
            activeRssItem != null && rssShowQrCodeState ->
                QrCodeGenerator.normalizeUrlForQr(activeRssItem.link, activeRssItem.title)
            activeRssItem == null && alert != null ->
                QrCodeGenerator.normalizeUrlForQr(alert.qrUrl, alert.title)
            else -> ""
        }
        val qrCaption = if (activeRssItem != null) "LEIA A\nMATÉRIA" else "ACESSE\nO LINK"
        LaunchedEffect(accent, rawQrUrl, qrCaption) {
            onMetaChanged(accent, rawQrUrl, qrCaption)
        }
        val showInlineQr = (layoutKey == "compact" || layoutKey == "top_bottom") && rawQrUrl.isNotBlank()
        val qrBitmap = remember(rawQrUrl, showInlineQr) {
            if (showInlineQr && rawQrUrl.isNotBlank()) QrCodeGenerator.createBitmap(rawQrUrl, 120)?.asImageBitmap() else null
        }

        val pulseTransition = rememberInfiniteTransition(label = "ticker_live_dot")
        val dotAlpha by pulseTransition.animateFloat(
            initialValue = 1f,
            targetValue = 0.25f,
            animationSpec = infiniteRepeatable(
                animation = tween(durationMillis = 700, easing = LinearEasing),
                repeatMode = RepeatMode.Reverse
            ),
            label = "ticker_dot_alpha"
        )

        val tickerText = remember(isIdle, extraText, alert?.title, alert?.message, activeRssItem?.feedName, activeRssItem?.title, activeRssItem?.description) {
            if (isIdle) {
                buildAnnotatedString {
                    withStyle(SpanStyle(color = Color.White, fontWeight = FontWeight.SemiBold)) {
                        append(extraText.trim().ifBlank { weatherDataState?.cityName.orEmpty().ifBlank { "VKS TV" } })
                    }
                }
            } else if (activeRssItem != null) {
                buildAnnotatedString {
                    withStyle(SpanStyle(color = Color.White, fontWeight = FontWeight.SemiBold)) {
                        append(activeRssItem.title)
                    }
                    if (activeRssItem.description.isNotBlank()) {
                        withStyle(SpanStyle(color = Color(0xFF64748B), fontWeight = FontWeight.Normal)) {
                            append("   —   ")
                        }
                        withStyle(SpanStyle(color = Color(0xFFE2E8F0), fontWeight = FontWeight.Normal)) {
                            append(activeRssItem.description)
                        }
                    }
                }
            } else {
                buildAnnotatedString {
                    val t = alert?.title.orEmpty()
                    val m = alert?.message.orEmpty()
                    if (t.isNotBlank()) {
                        withStyle(SpanStyle(color = Color.White, fontWeight = FontWeight.Bold)) {
                            append(t)
                        }
                    }
                    if (t.isNotBlank() && m.isNotBlank()) {
                        withStyle(SpanStyle(color = Color(0xFF94A3B8), fontWeight = FontWeight.Normal)) {
                            append("   |   ")
                        }
                    }
                    if (m.isNotBlank()) {
                        withStyle(SpanStyle(color = Color.White, fontWeight = FontWeight.Medium)) {
                            append(m)
                        }
                    }
                }
            }
        }

        var containerWidthPx by remember { mutableIntStateOf(0) }
        var itemWidthPx by remember { mutableIntStateOf(0) }
        val offsetX = remember { Animatable(0f) }
        val speedDp = when (tickerSpeedState.lowercase()) {
            "slow" -> 70.dp
            "fast" -> 155.dp
            else -> 105.dp
        }
        val speedPxPerSec = with(LocalDensity.current) { speedDp.toPx() }.coerceAtLeast(60f)

        LaunchedEffect(tickerText, cycleStep, containerWidthPx, itemWidthPx, speedPxPerSec, isCriticalAlert, rssHeadlines.size) {
            if (containerWidthPx > 0 && itemWidthPx > 0) {
                val startX = containerWidthPx.toFloat()
                val endX = -itemWidthPx.toFloat()
                val distance = startX - endX
                val durationMs = ((distance / speedPxPerSec) * 1000f).toInt().coerceIn(3_000, 60_000)
                if (!isCriticalAlert && rssHeadlines.isNotEmpty()) {
                    offsetX.snapTo(startX)
                    offsetX.animateTo(
                        targetValue = endX,
                        animationSpec = tween(durationMillis = durationMs, easing = LinearEasing)
                    )
                    if (activeRssItem != null) {
                        rssCursor = (rssCursor + 1) % rssHeadlines.size
                    }
                    cycleStep++
                } else {
                    while (true) {
                        offsetX.snapTo(startX)
                        offsetX.animateTo(
                            targetValue = endX,
                            animationSpec = tween(durationMillis = durationMs, easing = LinearEasing)
                        )
                    }
                }
            }
        }

        // Estilo Broadcast Slim: linha fina 36.dp com selo NOTÍCIAS/AVISO elevado 44.dp (+8.dp acima da linha)
        val barHeight = if (layoutKey == "top_bottom") 40.dp else 36.dp
        val badgeHeight = if (layoutKey == "top_bottom") 48.dp else 44.dp
        var badgeWidthPx by remember { mutableIntStateOf(0) }
        val badgeSpacerDp = with(LocalDensity.current) {
            if (badgeWidthPx > 0) (badgeWidthPx.toDp() - 10.dp).coerceAtLeast(110.dp) else 132.dp
        }

        Box(
            modifier = modifier
                .fillMaxWidth()
                .height(barHeight),
            contentAlignment = Alignment.BottomStart
        ) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(barHeight)
                    .background(Color(0xFF0B111E))
                    .clipToBounds()
            ) {
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(2.dp)
                        .background(accent)
                )
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .weight(1f),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Spacer(modifier = Modifier.width(badgeSpacerDp))

                    // Coluna 1: Trilha central — 1 mensagem por vez, entra à direita e conclui à esquerda antes de repetir
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .fillMaxHeight()
                            .clipToBounds()
                            .onSizeChanged { containerWidthPx = it.width },
                        contentAlignment = Alignment.CenterStart
                    ) {
                        Text(
                            text = tickerText,
                            fontSize = 15.5.sp,
                            maxLines = 1,
                            softWrap = false,
                            modifier = Modifier
                                .wrapContentWidth(align = Alignment.Start, unbounded = true)
                                .onSizeChanged { itemWidthPx = it.width }
                                .graphicsLayer { translationX = offsetX.value }
                        )
                    }

                    // Coluna 2: QR Code opcional (compacto em "compact" e com legenda em "top_bottom")
                    if (qrBitmap != null) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.padding(horizontal = 6.dp)
                        ) {
                            Surface(
                                color = Color.White,
                                shape = RoundedCornerShape(3.dp)
                            ) {
                                Image(
                                    bitmap = qrBitmap,
                                    contentDescription = "QR Code",
                                    modifier = Modifier
                                        .size(if (layoutKey == "top_bottom") 32.dp else 28.dp)
                                        .padding(1.5.dp)
                                )
                            }
                            if (layoutKey == "top_bottom") {
                                Text(
                                    text = qrCaption,
                                    color = Color(0xFF99F6E4),
                                    fontSize = 7.5.sp,
                                    lineHeight = 9.sp,
                                    fontWeight = FontWeight.Bold,
                                    modifier = Modifier.padding(start = 5.dp)
                                )
                            }
                        }
                    }

                    // Coluna 3: Bloco diagonal direito com Hora | Data (exibido apenas no layout "compact")
                    if (layoutKey == "compact") {
                    Box(
                    modifier = Modifier.fillMaxHeight(),
                    contentAlignment = Alignment.CenterEnd
                ) {
                    Canvas(modifier = Modifier.matchParentSize()) {
                        val path = Path().apply {
                            moveTo(size.width * 0.10f, 0f)
                            lineTo(size.width, 0f)
                            lineTo(size.width, size.height)
                            lineTo(0f, size.height)
                            close()
                        }
                        drawPath(path, color = Color(0xFF111A2E))
                    }
                    Row(
                        modifier = Modifier.padding(start = 22.dp, end = 14.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        val wData = if (weatherEnabledState) weatherDataState else null
                        if (wData != null) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(6.dp)
                            ) {
                                WeatherVectorIcon(kind = wData.iconKind, modifier = Modifier.size(26.dp))
                                Column(
                                    verticalArrangement = Arrangement.Center,
                                    horizontalAlignment = Alignment.Start
                                ) {
                                    Text(
                                        text = "${wData.temperatureC}°",
                                        color = Color(0xFFF8FAFC),
                                        fontSize = 14.sp,
                                        lineHeight = 15.sp,
                                        fontWeight = FontWeight.ExtraBold,
                                        fontFamily = FontFamily.Monospace,
                                        maxLines = 1
                                    )
                                    if (weatherShowCityState && wData.cityName.isNotBlank()) {
                                        Text(
                                            text = wData.cityName,
                                            color = Color(0xFF94A3B8),
                                            fontSize = 9.5.sp,
                                            lineHeight = 11.sp,
                                            fontWeight = FontWeight.Medium,
                                            maxLines = 1,
                                            overflow = TextOverflow.Ellipsis,
                                            modifier = Modifier.widthIn(max = 86.dp)
                                        )
                                    }
                                }
                            }
                            Box(
                                modifier = Modifier
                                    .padding(horizontal = 9.dp)
                                    .width(1.dp)
                                    .height(24.dp)
                                    .background(Color(0x2BFFFFFF))
                            )
                        }
                        Column(
                            verticalArrangement = Arrangement.Center,
                            horizontalAlignment = Alignment.End
                        ) {
                            Text(
                                text = clockTextState,
                                color = clockColor,
                                fontSize = 15.sp,
                                lineHeight = 16.sp,
                                fontWeight = FontWeight.ExtraBold,
                                fontFamily = FontFamily.Monospace,
                                maxLines = 1
                            )
                            Text(
                                text = dateTextState.take(5),
                                color = Color(0xFF94A3B8),
                                fontSize = 8.5.sp,
                                lineHeight = 10.sp,
                                fontFamily = FontFamily.Monospace,
                                maxLines = 1
                            )
                        }
                    }
                }
                }
            }
            }

            // Selo elevado esquerdo (44.dp sobre linha de 36.dp — sobe 8.dp para o estilo broadcast moderno)
            Box(
                modifier = Modifier
                    .align(Alignment.BottomStart)
                    .wrapContentHeight(align = Alignment.Bottom, unbounded = true)
                    .height(badgeHeight)
                    .onSizeChanged { badgeWidthPx = it.width },
                contentAlignment = Alignment.CenterStart
            ) {
                Canvas(modifier = Modifier.matchParentSize()) {
                    val path = Path().apply {
                        moveTo(0f, 0f)
                        lineTo(size.width, 0f)
                        lineTo(size.width * 0.89f, size.height)
                        lineTo(0f, size.height)
                        close()
                    }
                    drawPath(path, color = accent)
                }
                Row(
                    modifier = Modifier.padding(start = 14.dp, end = 24.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(7.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(7.5.dp)
                            .graphicsLayer { alpha = dotAlpha }
                            .clip(CircleShape)
                            .background(Color.White)
                    )
                    Text(
                        text = badgeLabel,
                        color = Color.White,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.ExtraBold,
                        maxLines = 1
                    )
                }
            }
        }
    }

    @Composable
    private fun TopLayoutBar(
        accent: Color,
        clockColor: Color,
        extraText: String,
        weather: WeatherData?
    ) {
        Column(modifier = Modifier.fillMaxWidth().background(Color(0xFF0B111E))) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(42.dp)
                    .padding(horizontal = 14.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                if (extraText.isNotBlank()) {
                    Surface(
                        color = Color(0x2414B8A6),
                        shape = RoundedCornerShape(999.dp),
                        border = androidx.compose.foundation.BorderStroke(1.dp, Color(0x7314B8A6))
                    ) {
                        Text(
                            text = extraText.trim(),
                            color = Color(0xFF99F6E4),
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 3.dp).widthIn(max = 280.dp)
                        )
                    }
                }
                Spacer(modifier = Modifier.weight(1f))
                if (weather != null) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                        WeatherVectorIcon(kind = weather.iconKind, modifier = Modifier.size(20.dp))
                        Text(
                            text = "${weather.temperatureC}°C",
                            color = Color(0xFFF8FAFC),
                            fontSize = 13.sp,
                            fontWeight = FontWeight.ExtraBold
                        )
                        if (weather.cityName.isNotBlank()) {
                            Text(
                                text = weather.cityName,
                                color = Color(0xFF94A3B8),
                                fontSize = 10.sp,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                                modifier = Modifier.widthIn(max = 96.dp)
                            )
                        }
                    }
                    if (weather.forecastDays.isNotEmpty()) {
                        Spacer(modifier = Modifier.width(10.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(5.dp), verticalAlignment = Alignment.CenterVertically) {
                            weather.forecastDays.take(3).forEach { d ->
                                Surface(
                                    color = Color(0xA61E293B),
                                    shape = RoundedCornerShape(5.dp),
                                    border = androidx.compose.foundation.BorderStroke(1.dp, Color(0xFF1E293B))
                                ) {
                                    Row(
                                        modifier = Modifier.padding(horizontal = 6.dp, vertical = 2.dp),
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                                    ) {
                                        Text(d.dayLabel, color = Color(0xFF94A3B8), fontSize = 9.sp, fontWeight = FontWeight.Bold)
                                        WeatherVectorIcon(kind = d.iconKind, modifier = Modifier.size(13.dp))
                                        Text("${d.maxTempC}°/${d.minTempC}°", color = Color(0xFFF8FAFC), fontSize = 9.sp, fontWeight = FontWeight.Bold)
                                    }
                                }
                            }
                        }
                    }
                    Box(modifier = Modifier.padding(horizontal = 10.dp).width(1.dp).height(18.dp).background(Color(0xFF1E293B)))
                }
                Text(
                    text = clockTextState,
                    color = clockColor,
                    fontSize = 15.sp,
                    fontWeight = FontWeight.ExtraBold,
                    fontFamily = FontFamily.Monospace
                )
                Spacer(modifier = Modifier.width(6.dp))
                Text(
                    text = dateTextState.take(5),
                    color = Color(0xFF94A3B8),
                    fontSize = 10.sp,
                    fontWeight = FontWeight.SemiBold,
                    fontFamily = FontFamily.Monospace
                )
            }
            Box(modifier = Modifier.fillMaxWidth().height(2.dp).background(accent))
        }
    }

    @Composable
    private fun SideLayoutBar(
        isLeft: Boolean,
        accent: Color,
        clockColor: Color,
        extraText: String,
        weather: WeatherData?,
        qrUrl: String,
        qrCaption: String
    ) {
        val qrBitmap = remember(qrUrl) {
            if (qrUrl.isNotBlank()) QrCodeGenerator.createBitmap(qrUrl, 160)?.asImageBitmap() else null
        }
        Row(modifier = Modifier.width(224.dp).fillMaxHeight().background(Color(0xFF0B111E))) {
            if (!isLeft) {
                Box(modifier = Modifier.width(2.dp).fillMaxHeight().background(accent))
            }
            Column(
                modifier = Modifier.weight(1f).fillMaxHeight().padding(10.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                // Clock card
                Surface(
                    color = Color(0xE00F172A),
                    shape = RoundedCornerShape(8.dp),
                    border = androidx.compose.foundation.BorderStroke(1.dp, Color(0xFF1E293B)),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 9.dp, vertical = 8.dp),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.Bottom
                    ) {
                        Text(
                            text = clockTextState,
                            color = clockColor,
                            fontSize = 22.sp,
                            fontWeight = FontWeight.ExtraBold,
                            fontFamily = FontFamily.Monospace
                        )
                        Text(
                            text = dateTextState.take(5),
                            color = Color(0xFF94A3B8),
                            fontSize = 10.sp,
                            fontWeight = FontWeight.SemiBold,
                            fontFamily = FontFamily.Monospace
                        )
                    }
                }

                // Weather + 3 days
                if (weather != null) {
                    Surface(
                        color = Color(0xE00F172A),
                        shape = RoundedCornerShape(8.dp),
                        border = androidx.compose.foundation.BorderStroke(1.dp, Color(0xFF1E293B)),
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Column(modifier = Modifier.padding(horizontal = 9.dp, vertical = 8.dp)) {
                            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                                Text("CLIMA & 3 DIAS", color = Color(0xFF64748B), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                                if (weather.cityName.isNotBlank()) {
                                    Text(
                                        weather.cityName,
                                        color = Color(0xFF99F6E4),
                                        fontSize = 8.5.sp,
                                        fontWeight = FontWeight.Bold,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                        modifier = Modifier.widthIn(max = 90.dp)
                                    )
                                }
                            }
                            Spacer(modifier = Modifier.height(6.dp))
                            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                WeatherVectorIcon(kind = weather.iconKind, modifier = Modifier.size(30.dp))
                                Column {
                                    Text("${weather.temperatureC}°C", color = Color(0xFFF8FAFC), fontSize = 20.sp, fontWeight = FontWeight.ExtraBold)
                                    Text(weather.conditionLabel, color = Color(0xFF94A3B8), fontSize = 9.sp, maxLines = 1)
                                }
                            }
                            if (weather.forecastDays.isNotEmpty()) {
                                Spacer(modifier = Modifier.height(7.dp))
                                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                                    weather.forecastDays.take(3).forEach { d ->
                                        Surface(
                                            color = Color(0xA61E293B),
                                            shape = RoundedCornerShape(6.dp),
                                            border = androidx.compose.foundation.BorderStroke(1.dp, Color(0xFF1E293B)),
                                            modifier = Modifier.weight(1f)
                                        ) {
                                            Column(
                                                modifier = Modifier.padding(vertical = 5.dp, horizontal = 2.dp),
                                                horizontalAlignment = Alignment.CenterHorizontally
                                            ) {
                                                Text(d.dayLabel, color = Color(0xFF94A3B8), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                                                WeatherVectorIcon(kind = d.iconKind, modifier = Modifier.size(18.dp).padding(vertical = 2.dp))
                                                Text("${d.maxTempC}°/${d.minTempC}°", color = Color(0xFFF8FAFC), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                // QR Card
                if (qrBitmap != null) {
                    Surface(
                        color = Color(0xE00F172A),
                        shape = RoundedCornerShape(8.dp),
                        border = androidx.compose.foundation.BorderStroke(1.dp, Color(0x7814B8A6)),
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Column(
                            modifier = Modifier.padding(8.dp),
                            horizontalAlignment = Alignment.CenterHorizontally
                        ) {
                            Text(
                                if (qrCaption.contains("MATÉRIA")) "QR DA NOTÍCIA" else "QR DO AVISO",
                                color = Color(0xFF64748B),
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(modifier = Modifier.height(5.dp))
                            Surface(color = Color.White, shape = RoundedCornerShape(6.dp)) {
                                Image(
                                    bitmap = qrBitmap,
                                    contentDescription = "QR Code",
                                    modifier = Modifier.size(102.dp).padding(5.dp)
                                )
                            }
                            Spacer(modifier = Modifier.height(5.dp))
                            Text(
                                qrCaption.replace("\n", " "),
                                color = Color(0xFF99F6E4),
                                fontSize = 9.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Text("Aponte a câmera do celular", color = Color(0xFF94A3B8), fontSize = 8.sp)
                        }
                    }
                }

                Spacer(modifier = Modifier.weight(1f))

                // Extra card
                if (extraText.isNotBlank()) {
                    Surface(
                        color = Color(0x240F766E),
                        shape = RoundedCornerShape(8.dp),
                        border = androidx.compose.foundation.BorderStroke(1.dp, Color(0x6914B8A6)),
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Column(modifier = Modifier.padding(horizontal = 9.dp, vertical = 7.dp)) {
                            Text("INFORMAÇÃO", color = Color(0xFF64748B), fontSize = 8.sp, fontWeight = FontWeight.Bold)
                            Spacer(modifier = Modifier.height(2.dp))
                            Text(extraText.trim(), color = Color(0xFFE2E8F0), fontSize = 10.5.sp, fontWeight = FontWeight.SemiBold, maxLines = 3, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            }
            if (isLeft) {
                Box(modifier = Modifier.width(2.dp).fillMaxHeight().background(accent))
            }
        }
    }

    @Composable
    private fun ExpandedBottomBar(
        alert: EmergencyAlertRequest?,
        rssHeadlines: List<RssHeadline>,
        isIdle: Boolean,
        extraText: String,
        weather: WeatherData?,
        onMetaChanged: (Color, String, String) -> Unit
    ) {
        val isCriticalAlert = alert != null && alert.severity.equals("critical", ignoreCase = true)
        var cycleStep by remember(alert?.title, alert?.message) { mutableIntStateOf(0) }
        var rssCursor by remember { mutableIntStateOf(0) }

        val alertPasses = rssAlertPassesState.coerceIn(1, 10)
        val rssPerCycle = rssHeadlinesPerCycleState.coerceIn(1, 10)
        val totalCycle = alertPasses + rssPerCycle
        val showRssNow = when {
            isIdle -> false
            isCriticalAlert -> false
            alert == null && rssHeadlines.isNotEmpty() -> true
            alert != null && rssHeadlines.isNotEmpty() -> (cycleStep % totalCycle) >= alertPasses
            else -> false
        }
        val activeRssItem = if (showRssNow && rssHeadlines.isNotEmpty()) {
            rssHeadlines[rssCursor % rssHeadlines.size]
        } else null

        val sev = alert?.severity?.lowercase().orEmpty()
        val accent = if (isIdle || activeRssItem != null) Color(0xFF0F766E) else when (sev) {
            "critical" -> Color(0xFFDC2626)
            "warning" -> Color(0xFFD97706)
            else -> Color(0xFF0284C7)
        }
        val badgeLabel = when {
            isIdle -> "INFORMAÇÕES"
            activeRssItem != null -> "NOTÍCIAS"
            sev == "critical" -> "URGENTE"
            sev == "warning" -> "AVISO"
            else -> "INFORMATIVO"
        }
        val titleText = when {
            isIdle -> extraText.trim().ifBlank { weather?.cityName.orEmpty().ifBlank { "VKS TV" } }
            activeRssItem != null -> activeRssItem.title
            else -> alert?.title.orEmpty().ifBlank { badgeLabel }
        }
        val descText = when {
            isIdle -> dateTextState
            activeRssItem != null -> activeRssItem.description
            else -> alert?.message.orEmpty()
        }
        val rawQrUrl = when {
            isIdle -> ""
            activeRssItem != null && rssShowQrCodeState ->
                QrCodeGenerator.normalizeUrlForQr(activeRssItem.link, activeRssItem.title)
            activeRssItem == null && alert != null ->
                QrCodeGenerator.normalizeUrlForQr(alert.qrUrl, alert.title)
            else -> ""
        }
        val qrCaption = if (activeRssItem != null) "LEIA A\nMATÉRIA" else "ACESSE\nO LINK"
        LaunchedEffect(accent, rawQrUrl, qrCaption) {
            onMetaChanged(accent, rawQrUrl, qrCaption)
        }
        val cycleDelayMs = when (tickerSpeedState.lowercase()) {
            "slow" -> 14_000L
            "fast" -> 7_000L
            else -> 10_000L
        }
        LaunchedEffect(isIdle, isCriticalAlert, rssHeadlines.size, cycleDelayMs) {
            if (!isIdle && !isCriticalAlert && rssHeadlines.isNotEmpty()) {
                while (true) {
                    kotlinx.coroutines.delay(cycleDelayMs)
                    if (showRssNow) {
                        rssCursor = (rssCursor + 1) % rssHeadlines.size
                    }
                    cycleStep++
                }
            }
        }
        val qrBitmap = remember(rawQrUrl) {
            if (rawQrUrl.isNotBlank()) QrCodeGenerator.createBitmap(rawQrUrl, 128)?.asImageBitmap() else null
        }

        Column(modifier = Modifier.fillMaxWidth().background(Color(0xFF0B111E))) {
            Box(modifier = Modifier.fillMaxWidth().height(3.dp).background(accent))
            Row(modifier = Modifier.fillMaxWidth().height(91.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(
                    modifier = Modifier.weight(1f).padding(horizontal = 14.dp, vertical = 6.dp),
                    verticalArrangement = Arrangement.Center
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Surface(color = accent, shape = RoundedCornerShape(4.dp)) {
                            Text(badgeLabel, color = Color.White, fontSize = 9.5.sp, fontWeight = FontWeight.ExtraBold, modifier = Modifier.padding(horizontal = 7.dp, vertical = 2.dp))
                        }
                        Text("Atualizado · $clockTextState · ${dateTextState.take(5)}", color = Color(0xFF94A3B8), fontSize = 10.sp)
                    }
                    Spacer(modifier = Modifier.height(4.dp))
                    Text(titleText, color = Color(0xFFF8FAFC), fontSize = 14.5.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (descText.isNotBlank()) {
                        Spacer(modifier = Modifier.height(2.dp))
                        Text(descText, color = Color(0xFFCBD5E1), fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }

                if (weather != null) {
                    Row(
                        modifier = Modifier.fillMaxHeight().background(Color(0x8C0F172A)).padding(horizontal = 12.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        WeatherVectorIcon(kind = weather.iconKind, modifier = Modifier.size(26.dp))
                        Column {
                            Text("${weather.temperatureC}°C", color = Color(0xFFF8FAFC), fontSize = 15.sp, fontWeight = FontWeight.ExtraBold)
                            if (weather.cityName.isNotBlank()) {
                                Text(weather.cityName, color = Color(0xFF94A3B8), fontSize = 9.sp, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.widthIn(max = 80.dp))
                            }
                        }
                        weather.forecastDays.take(3).forEach { d ->
                            Surface(
                                color = Color(0xB31E293B),
                                shape = RoundedCornerShape(6.dp),
                                border = androidx.compose.foundation.BorderStroke(1.dp, Color(0xFF1E293B))
                            ) {
                                Column(modifier = Modifier.padding(horizontal = 6.dp, vertical = 4.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                                    Text(d.dayLabel, color = Color(0xFF94A3B8), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                                    WeatherVectorIcon(kind = d.iconKind, modifier = Modifier.size(16.dp))
                                    Text("${d.maxTempC}°/${d.minTempC}°", color = Color(0xFFF8FAFC), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                                }
                            }
                        }
                    }
                }

                if (qrBitmap != null) {
                    Row(
                        modifier = Modifier.fillMaxHeight().background(Color(0xE00F172A)).padding(horizontal = 12.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Surface(color = Color.White, shape = RoundedCornerShape(5.dp)) {
                            Image(bitmap = qrBitmap, contentDescription = "QR Code", modifier = Modifier.size(66.dp).padding(3.dp))
                        }
                        Text(qrCaption, color = Color(0xFF99F6E4), fontSize = 9.sp, lineHeight = 11.sp, fontWeight = FontWeight.Bold)
                    }
                }
            }
        }
    }

    @Composable
    private fun WeatherVectorIcon(kind: WeatherIconKind, modifier: Modifier = Modifier) {
        val transition = rememberInfiniteTransition(label = "meteocon_${kind.name}")
        val rot by transition.animateFloat(
            initialValue = 0f,
            targetValue = 360f,
            animationSpec = infiniteRepeatable(
                animation = tween(durationMillis = 12_000, easing = LinearEasing),
                repeatMode = RepeatMode.Restart
            ),
            label = "meteocon_rot"
        )
        val drift by transition.animateFloat(
            initialValue = -1f,
            targetValue = 1f,
            animationSpec = infiniteRepeatable(
                animation = tween(durationMillis = 2_400, easing = LinearEasing),
                repeatMode = RepeatMode.Reverse
            ),
            label = "meteocon_drift"
        )
        val fall by transition.animateFloat(
            initialValue = 0f,
            targetValue = 1f,
            animationSpec = infiniteRepeatable(
                animation = tween(durationMillis = 1_100, easing = LinearEasing),
                repeatMode = RepeatMode.Restart
            ),
            label = "meteocon_fall"
        )
        val pulse by transition.animateFloat(
            initialValue = 0.25f,
            targetValue = 1f,
            animationSpec = infiniteRepeatable(
                animation = tween(durationMillis = 900, easing = LinearEasing),
                repeatMode = RepeatMode.Reverse
            ),
            label = "meteocon_pulse"
        )

        Canvas(modifier = modifier) {
            val w = size.width
            val h = size.height
            val sw = (w * 0.085f).coerceAtLeast(1.4f)
            when (kind) {
                WeatherIconKind.SUN -> {
                    val c = Offset(w * 0.5f, h * 0.5f)
                    drawCircle(
                        brush = Brush.radialGradient(
                            colors = listOf(Color(0x88FDE047), Color(0x00F59E0B)),
                            center = c,
                            radius = w * 0.52f
                        ),
                        radius = w * 0.52f,
                        center = c
                    )
                    rotate(degrees = rot, pivot = c) {
                        for (i in 0 until 8) {
                            val a = Math.toRadians((i * 45).toDouble())
                            val cos = Math.cos(a).toFloat()
                            val sin = Math.sin(a).toFloat()
                            drawLine(
                                color = Color(0xFFFBBF24),
                                start = Offset(c.x + cos * (w * 0.30f), c.y + sin * (h * 0.30f)),
                                end = Offset(c.x + cos * (w * 0.44f), c.y + sin * (h * 0.44f)),
                                strokeWidth = sw,
                                cap = StrokeCap.Round
                            )
                        }
                    }
                    drawCircle(
                        brush = Brush.linearGradient(
                            colors = listOf(Color(0xFFFEF08A), Color(0xFFF59E0B)),
                            start = Offset(w * 0.28f, h * 0.28f),
                            end = Offset(w * 0.72f, h * 0.72f)
                        ),
                        radius = w * 0.22f,
                        center = c
                    )
                    drawCircle(Color(0xFFD97706), radius = w * 0.22f, center = c, style = Stroke(sw * 0.6f))
                }
                WeatherIconKind.MOON -> {
                    val c = Offset(w * 0.46f, h * 0.52f)
                    rotate(degrees = drift * 6f, pivot = c) {
                        drawCircle(
                            brush = Brush.radialGradient(
                                colors = listOf(Color(0x6693C5FD), Color(0x00111A2E)),
                                center = c,
                                radius = w * 0.48f
                            ),
                            radius = w * 0.48f,
                            center = c
                        )
                        drawCircle(
                            brush = Brush.linearGradient(
                                colors = listOf(Color(0xFFDBEAFE), Color(0xFF60A5FA)),
                                start = Offset(w * 0.2f, h * 0.2f),
                                end = Offset(w * 0.75f, h * 0.85f)
                            ),
                            radius = w * 0.30f,
                            center = c
                        )
                        drawCircle(Color(0xFF111A2E), radius = w * 0.25f, center = Offset(w * 0.60f, h * 0.40f))
                    }
                    drawCircle(Color(0xFFFEF08A).copy(alpha = pulse), radius = w * 0.06f, center = Offset(w * 0.78f, h * 0.24f))
                    drawCircle(Color(0xFFBAE6FD).copy(alpha = 1f - pulse * 0.6f), radius = w * 0.04f, center = Offset(w * 0.86f, h * 0.46f))
                }
                WeatherIconKind.CLOUD -> {
                    val dxBack = -drift * (w * 0.04f)
                    val dxFront = drift * (w * 0.05f)
                    drawRoundRect(
                        brush = Brush.verticalGradient(listOf(Color(0xFFCBD5E1), Color(0xFF94A3B8))),
                        topLeft = Offset(w * 0.26f + dxBack, h * 0.34f),
                        size = Size(w * 0.60f, h * 0.30f),
                        cornerRadius = CornerRadius(h * 0.16f, h * 0.16f)
                    )
                    drawCircle(Color(0xFFCBD5E1), radius = w * 0.15f, center = Offset(w * 0.56f + dxBack, h * 0.34f))
                    drawRoundRect(
                        brush = Brush.verticalGradient(listOf(Color(0xFFFFFFFF), Color(0xFFCBD5E1))),
                        topLeft = Offset(w * 0.10f + dxFront, h * 0.48f),
                        size = Size(w * 0.74f, h * 0.32f),
                        cornerRadius = CornerRadius(h * 0.17f, h * 0.17f)
                    )
                    drawCircle(Color(0xFFF8FAFC), radius = w * 0.20f, center = Offset(w * 0.36f + dxFront, h * 0.46f))
                    drawCircle(Color(0xFFE2E8F0), radius = w * 0.15f, center = Offset(w * 0.59f + dxFront, h * 0.50f))
                }
                WeatherIconKind.FOG -> {
                    drawRoundRect(
                        brush = Brush.verticalGradient(listOf(Color(0xFFE2E8F0), Color(0xFF94A3B8))),
                        topLeft = Offset(w * 0.14f, h * 0.26f),
                        size = Size(w * 0.72f, h * 0.28f),
                        cornerRadius = CornerRadius(h * 0.14f, h * 0.14f)
                    )
                    drawCircle(Color(0xFFE2E8F0), radius = w * 0.16f, center = Offset(w * 0.42f, h * 0.26f))
                    drawLine(
                        Color(0xFFCBD5E1),
                        Offset(w * 0.16f + drift * w * 0.05f, h * 0.64f),
                        Offset(w * 0.84f + drift * w * 0.05f, h * 0.64f),
                        sw,
                        StrokeCap.Round
                    )
                    drawLine(
                        Color(0xFF94A3B8),
                        Offset(w * 0.12f - drift * w * 0.05f, h * 0.78f),
                        Offset(w * 0.88f - drift * w * 0.05f, h * 0.78f),
                        sw,
                        StrokeCap.Round
                    )
                    drawLine(
                        Color(0xFF64748B),
                        Offset(w * 0.24f + drift * w * 0.04f, h * 0.90f),
                        Offset(w * 0.76f + drift * w * 0.04f, h * 0.90f),
                        sw,
                        StrokeCap.Round
                    )
                }
                WeatherIconKind.RAIN -> {
                    val drops = listOf(0.30f to 0f, 0.52f to 0.33f, 0.72f to 0.66f)
                    for ((bx, phase) in drops) {
                        val t = (fall + phase) % 1f
                        val yTop = h * (0.56f + t * 0.26f)
                        val alpha = (1f - t).coerceIn(0.15f, 1f)
                        drawLine(
                            color = Color(0xFF38BDF8).copy(alpha = alpha),
                            start = Offset(w * bx, yTop),
                            end = Offset(w * (bx - 0.05f), yTop + h * 0.16f),
                            strokeWidth = sw,
                            cap = StrokeCap.Round
                        )
                    }
                    drawRoundRect(
                        brush = Brush.verticalGradient(listOf(Color(0xFFE2E8F0), Color(0xFF64748B))),
                        topLeft = Offset(w * 0.12f + drift * w * 0.02f, h * 0.28f),
                        size = Size(w * 0.76f, h * 0.30f),
                        cornerRadius = CornerRadius(h * 0.15f, h * 0.15f)
                    )
                    drawCircle(Color(0xFFCBD5E1), radius = w * 0.19f, center = Offset(w * 0.38f + drift * w * 0.02f, h * 0.27f))
                    drawCircle(Color(0xFF94A3B8), radius = w * 0.14f, center = Offset(w * 0.62f + drift * w * 0.02f, h * 0.31f))
                }
                WeatherIconKind.STORM -> {
                    val bolt = Path().apply {
                        moveTo(w * 0.56f, h * 0.46f)
                        lineTo(w * 0.38f, h * 0.72f)
                        lineTo(w * 0.52f, h * 0.72f)
                        lineTo(w * 0.42f, h * 0.96f)
                        lineTo(w * 0.64f, h * 0.66f)
                        lineTo(w * 0.50f, h * 0.66f)
                        close()
                    }
                    drawPath(
                        path = bolt,
                        brush = Brush.verticalGradient(listOf(Color(0xFFFEF08A), Color(0xFFF59E0B))),
                        alpha = 0.35f + pulse * 0.65f
                    )
                    drawRoundRect(
                        brush = Brush.verticalGradient(listOf(Color(0xFF94A3B8), Color(0xFF475569))),
                        topLeft = Offset(w * 0.12f, h * 0.24f),
                        size = Size(w * 0.76f, h * 0.30f),
                        cornerRadius = CornerRadius(h * 0.15f, h * 0.15f)
                    )
                    drawCircle(Color(0xFF94A3B8), radius = w * 0.19f, center = Offset(w * 0.38f, h * 0.24f))
                    drawCircle(Color(0xFF64748B), radius = w * 0.14f, center = Offset(w * 0.62f, h * 0.28f))
                }
            }
        }
    }

    @Composable
    private fun FullscreenAlertOverlay(alert: EmergencyAlertRequest) {
        val accent = when (alert.severity.lowercase()) {
            "critical" -> Color(0xFFDC2626)
            "warning" -> Color(0xFFD97706)
            else -> Color(0xFF0284C7)
        }
        val bg = when (alert.severity.lowercase()) {
            "critical" -> Color(0xF5450A0A)
            "warning" -> Color(0xF5451A03)
            else -> Color(0xF5082F49)
        }
        val qrBitmap = remember(alert.qrUrl) {
            if (alert.qrUrl.isNotBlank()) QrCodeGenerator.createBitmap(alert.qrUrl, 240)?.asImageBitmap() else null
        }

        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(bg)
                .padding(horizontal = 48.dp, vertical = 32.dp)
        ) {
            Text(
                text = "$dateTextState  •  $clockTextState",
                color = Color(0xFFE2E8F0),
                fontSize = 16.sp,
                fontFamily = FontFamily.Monospace,
                modifier = Modifier.align(Alignment.TopEnd)
            )
            Column(
                modifier = Modifier.align(Alignment.Center),
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                Surface(color = accent, shape = RoundedCornerShape(8.dp)) {
                    Text(
                        text = when (alert.severity.lowercase()) {
                            "critical" -> "ALERTA CRÍTICO"
                            "warning" -> "AVISO IMPORTANTE"
                            else -> "COMUNICADO"
                        },
                        color = Color.White,
                        fontSize = 16.sp,
                        fontWeight = FontWeight.Bold,
                        modifier = Modifier.padding(horizontal = 18.dp, vertical = 6.dp)
                    )
                }
                Spacer(Modifier.height(22.dp))
                if (alert.title.isNotBlank()) {
                    Text(
                        text = alert.title,
                        color = Color.White,
                        fontSize = 36.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 3,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                if (alert.message.isNotBlank()) {
                    Spacer(Modifier.height(14.dp))
                    Text(
                        text = alert.message,
                        color = Color(0xFFF1F5F9),
                        fontSize = 24.sp,
                        lineHeight = 32.sp,
                        maxLines = 8,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                if (qrBitmap != null) {
                    Spacer(Modifier.height(24.dp))
                    Surface(color = Color.White, shape = RoundedCornerShape(12.dp)) {
                        Image(
                            bitmap = qrBitmap,
                            contentDescription = "QR Code do alerta",
                            modifier = Modifier.size(180.dp).padding(8.dp)
                        )
                    }
                }
            }
        }
    }

    @Composable
    private fun PermissionsModal() {
        val closeFocus = remember { FocusRequester() }
        val scrollState = rememberScrollState()
        LaunchedEffect(Unit) {
            try { closeFocus.requestFocus() } catch (_: Exception) {}
        }

        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Color(0xCC020617))
                .padding(32.dp)
        ) {
            Surface(
                color = Color(0xFF0F172A),
                shape = RoundedCornerShape(14.dp),
                border = BorderStroke(1.dp, Color(0xFF334155)),
                modifier = Modifier
                    .align(Alignment.Center)
                    .fillMaxWidth(0.88f)
            ) {
                Column(
                    modifier = Modifier
                        .padding(24.dp)
                        .verticalScroll(scrollState),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Central de Permissões", color = Color.White, fontSize = 20.sp, fontWeight = FontWeight.Bold)
                            Text("Use as setas do controle para navegar e OK para abrir.", color = Color(0xFF94A3B8), fontSize = 12.sp)
                        }
                        Spacer(Modifier.width(12.dp))
                        TvActionButton("Fechar", modifier = Modifier.focusRequester(closeFocus)) {
                            showPermissionsModal = false
                        }
                    }
                    Spacer(Modifier.height(4.dp))
                    permissionStatusesState.forEach { item ->
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .background(Color(0xFF1E293B), RoundedCornerShape(8.dp))
                                .padding(horizontal = 14.dp, vertical = 10.dp),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(
                                    text = "${if (item.granted) "✓" else "⚠"} ${item.title}",
                                    color = if (item.granted) Color(0xFF34D399) else Color(0xFFFBBF24),
                                    fontSize = 14.sp,
                                    fontWeight = FontWeight.SemiBold
                                )
                                Text(item.description, color = Color(0xFFCBD5E1), fontSize = 11.sp)
                            }
                            Spacer(Modifier.width(12.dp))
                            if (!item.granted) {
                                TvActionButton("Conceder", isPrimary = true) {
                                    if (item.id == com.wjr.videokiosksync.playertv.core.PermissionItemId.DEFAULT_LAUNCHER) {
                                        config.startupMode = "Kiosk"
                                        config.save()
                                        startupModeState = "Kiosk"
                                        KioskLauncherHelper.setKioskHomeEnabled(this@MainActivity, true)
                                    }
                                    PermissionHelper.openPermissionSettings(this@MainActivity, item.id)
                                }
                            } else {
                                TvActionButton("Abrir") {
                                    if (item.id == com.wjr.videokiosksync.playertv.core.PermissionItemId.DEFAULT_LAUNCHER) {
                                        KioskLauncherHelper.setKioskHomeEnabled(this@MainActivity, true)
                                    }
                                    PermissionHelper.openPermissionSettings(this@MainActivity, item.id)
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    @Composable
    private fun KioskExitModal() {
        val firstFocus = remember { FocusRequester() }
        LaunchedEffect(Unit) {
            try { firstFocus.requestFocus() } catch (_: Exception) {}
        }

        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Color(0xD9020617))
                .padding(32.dp)
        ) {
            Surface(
                color = Color(0xFF0F172A),
                shape = RoundedCornerShape(14.dp),
                border = BorderStroke(1.dp, Color(0xFF38BDF8)),
                modifier = Modifier
                    .align(Alignment.Center)
                    .width(460.dp)
            ) {
                Column(
                    modifier = Modifier.padding(24.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Text("Sair do Modo Kiosk", color = Color.White, fontSize = 20.sp, fontWeight = FontWeight.Bold)
                    Text(
                        "Escolha como deseja sair da tela inicial do VKS Player:",
                        color = Color(0xFFCBD5E1),
                        fontSize = 13.sp
                    )
                    Spacer(Modifier.height(4.dp))
                    TvActionButton("Abrir outra Launcher", isPrimary = true, modifier = Modifier.focusRequester(firstFocus)) {
                        showKioskExitModal = false
                        KioskLauncherHelper.launchAlternativeHome(this@MainActivity)
                    }
                    TvActionButton("Configurações do Android") {
                        showKioskExitModal = false
                        try {
                            startActivity(Intent(Settings.ACTION_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                        } catch (_: Exception) {
                        }
                    }
                    TvActionButton("Voltar ao modo Normal", isDanger = true) {
                        showKioskExitModal = false
                        config.startupMode = "Normal"
                        config.save()
                        applyStartupMode("Normal")
                    }
                    TvActionButton("Cancelar") {
                        showKioskExitModal = false
                    }
                }
            }
        }
    }
}
