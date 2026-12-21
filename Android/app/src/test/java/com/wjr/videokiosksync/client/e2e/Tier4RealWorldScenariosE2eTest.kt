package com.wjr.videokiosksync.client.e2e

import android.app.Application
import android.content.Context
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.semantics.getOrNull
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.SemanticsNodeInteraction
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onLast
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.test.performTextReplacement
import androidx.lifecycle.ViewModelProvider
import androidx.test.core.app.ApplicationProvider
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.MainActivity
import com.wjr.videokiosksync.client.data.ClientStorage
import com.wjr.videokiosksync.client.e2e.harness.E2eTestHarness
import com.wjr.videokiosksync.client.e2e.harness.FakeDiscoveryResponder
import com.wjr.videokiosksync.client.e2e.harness.FakePlayerServer
import com.wjr.videokiosksync.client.ui.VksViewModel
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.nio.file.Path
import java.nio.file.Paths
import java.util.UUID

/**
 * Tier 4: 6 Realistic Multi-Step Real-World Operator Scenarios (matching TEST_INFRA.md)
 * + APK Verification Readiness & Manifest/AppInfo Contract Check (F31).
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class Tier4RealWorldScenariosE2eTest {

    @get:Rule
    val composeRule = createAndroidComposeRule<MainActivity>()

    private lateinit var app: Application
    private val closeables = mutableListOf<AutoCloseable>()
    private val tempDirs = mutableListOf<Path>()

    @Before
    fun setUp() {
        app = composeRule.activity.application
        E2eTestHarness.resetPrefs(app)
        vm()
    }

    @After
    fun tearDown() {
        runCatching { vm().shutdown() }
        closeables.reversed().forEach { runCatching { it.close() } }
        closeables.clear()
        tempDirs.forEach { E2eTestHarness.deleteRecursively(it) }
        tempDirs.clear()
        E2eTestHarness.resetPrefs(app)
    }

    private fun newMediaDir(prefix: String = "vks_t4_"): Path {
        val dir = E2eTestHarness.createTempMediaDir(prefix)
        tempDirs.add(dir)
        return dir
    }

    private fun trackServer(
        mediaDir: Path = newMediaDir(),
        totemId: String = UUID.randomUUID().toString(),
        totemName: String = "KIOSK TELA1",
        pin: String = "4829",
        port: Int = 0
    ): FakePlayerServer {
        return FakePlayerServer(
            mediaRoot = mediaDir,
            totemId = totemId,
            initialTotemName = totemName,
            initialPin = pin,
            port = port
        ).also { closeables.add(it) }
    }

    private fun trackResponder(
        totemId: String,
        totemName: String = "KIOSK TELA1",
        httpPort: Int,
        port: Int = AppInfo.DEFAULT_DISCOVERY_PORT
    ): FakeDiscoveryResponder {
        return FakeDiscoveryResponder(
            totemId = totemId,
            totemName = totemName,
            httpPort = httpPort,
            port = port
        ).also { closeables.add(it) }
    }

    private fun vm(): VksViewModel =
        ViewModelProvider(composeRule.activity)[VksViewModel::class.java].apply {
            apiFactory = { host, port, token, name, onLost ->
                com.wjr.videokiosksync.client.network.SyncApiClient(
                    baseUrl = "http://$host:$port",
                    authToken = token,
                    clientName = name,
                    onSessionLost = onLost
                )
            }
        }

    private fun waitUntil(timeoutMs: Long = 10_000L, condition: () -> Boolean) {
        composeRule.waitUntil(timeoutMs) {
            org.robolectric.shadows.ShadowLooper.idleMainLooper(30L, java.util.concurrent.TimeUnit.MILLISECONDS)
            val ok = condition()
            if (!ok) Thread.sleep(20L)
            ok
        }
    }

    private fun waitForText(text: String, substring: Boolean = false, timeoutMs: Long = 10_000L) {
        waitUntil(timeoutMs) {
            composeRule.onAllNodesWithText(text, substring = substring).fetchSemanticsNodes().isNotEmpty()
        }
    }

    private fun safeClick(node: SemanticsNodeInteraction) {
        runCatching { node.performScrollTo() }
        node.performClick()
    }

    private fun findVisibleNode(vararg candidates: String): SemanticsNodeInteraction? {
        for (c in candidates) {
            if (composeRule.onAllNodesWithText(c, substring = false).fetchSemanticsNodes().isNotEmpty()) {
                return composeRule.onAllNodesWithText(c, substring = false).onFirst()
            }
        }
        for (c in candidates) {
            if (composeRule.onAllNodesWithText(c, substring = true).fetchSemanticsNodes().isNotEmpty()) {
                return composeRule.onAllNodesWithText(c, substring = true).onFirst()
            }
        }
        return null
    }

    private fun findInputField(vararg hints: String): SemanticsNodeInteraction {
        for (h in hints) {
            val matcher: SemanticsMatcher = hasSetTextAction() and hasText(h, substring = true, ignoreCase = true)
            if (composeRule.onAllNodes(matcher).fetchSemanticsNodes().isNotEmpty()) {
                return composeRule.onAllNodes(matcher).onFirst()
            }
        }
        return composeRule.onAllNodes(hasSetTextAction()).onFirst()
    }

    private fun clickPositiveConfirmation(expectedDialogTitle: String) {
        waitForText(expectedDialogTitle, substring = true)
        val confirmMatcher = hasClickAction() and (
            hasText("Sim", ignoreCase = true) or
                hasText("Confirmar", ignoreCase = true) or
                hasText("OK", ignoreCase = true)
            )
        val nodes = composeRule.onAllNodes(confirmMatcher).fetchSemanticsNodes()
        assertTrue("Expected positive confirmation button for '$expectedDialogTitle'", nodes.isNotEmpty())
        composeRule.onAllNodes(confirmMatcher).onLast().performClick()
    }

    private fun pairViaManualUi(server: FakePlayerServer, pin: String = server.currentPin()) {
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("Conectar", substring = true)
        composeRule.onAllNodesWithText("Endereço IP / Hostname manual", substring = true)
            .let { if (it.fetchSemanticsNodes().isNotEmpty()) safeClick(it.onFirst()) }
        findInputField("IP", "Hostname", "192.168").performTextReplacement("127.0.0.1:${server.port}")
        findInputField("PIN", "0000").performTextReplacement(pin)
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())
        waitUntil(10_000L) { vm().isConnected }
    }

    private fun locateVerifyApkScript(): Path? {
        var dir: Path? = Paths.get("").toAbsolutePath()
        repeat(6) {
            val cur = dir ?: return@repeat
            val direct = cur.resolve("scripts").resolve("verify_apk.ps1")
            if (Files.isRegularFile(direct)) return direct
            val nested = cur.resolve("Android").resolve("scripts").resolve("verify_apk.ps1")
            if (Files.isRegularFile(nested)) return nested
            dir = cur.parent
        }
        return null
    }

    // =========================================================================
    // Scenario 1: First-Time Discovery, PIN Pairing, Upload (playImmediately=true) & Playlist
    // =========================================================================
    @Test
    fun scenario01_firstTimeOperatorDiscoveryPinPairingUploadAndPlayback() {
        val dir = newMediaDir("sc1_")
        E2eTestHarness.createSampleFile(dir, "01_boas_vindas.mp4", 2048)
        val server = trackServer(mediaDir = dir, totemName = "TOTEM RECEPCAO", pin = "4567")
        trackResponder(server.totemId, "TOTEM RECEPCAO", server.port)

        // Initial disconnected state
        waitForText("Desconectado", substring = true)
        waitForText("Nenhuma mídia em reprodução", substring = true)
        waitForText("PARADO", substring = true)

        // Open pairing modal -> auto-discovers [Novo — requer PIN] -> select discovered totem -> pair with 6-digit PIN
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("TOTEM RECEPCAO", substring = true)
        waitForText("[Novo — requer PIN]", substring = true)

        safeClick(composeRule.onAllNodesWithText("TOTEM RECEPCAO", substring = true).onFirst())
        findInputField("PIN", "0000").performTextReplacement("4567")
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())

        waitUntil(10_000L) { vm().isConnected && !vm().isObserverMode }
        waitForText("Conectado (127.0.0.1)", substring = true)
        assertNotNull(server.currentStateSnapshot().activeSessionId)

        // Upload new media with playImmediately = true
        val uploadSrc = E2eTestHarness.createSampleFile(newMediaDir("sc1_up_"), "02_campanha_verao.mp4", 4096)
        val uri = E2eTestHarness.createContentUri(app, uploadSrc)
        composeRule.runOnUiThread { vm().uploadFile(uri, playImmediately = true, overwrite = false) }

        waitUntil(10_000L) { server.requestsFor("/api/media/upload").isNotEmpty() }
        waitForText("Enviada e reproduzindo!", substring = true)
        waitForText("REPRODUZINDO", substring = true)
        waitForText("02_campanha_verao.mp4", substring = true)
        waitForText("01")
        waitForText("02")

        val uploadReq = server.requestsFor("/api/media/upload").single()
        assertEquals("4096", uploadReq.headers["Content-Length"] ?: uploadReq.headers["content-length"])
        assertNull(uploadReq.headers["Transfer-Encoding"] ?: uploadReq.headers["transfer-encoding"])
    }

    // =========================================================================
    // Scenario 2: Multi-Operator Contention, Observer Mode, Force Unlock, Peer 423 & Release
    // =========================================================================
    @Test
    fun scenario02_multiOperatorContentionObserverForceUnlockPeer423AndVoluntaryRelease() {
        val dir = newMediaDir("sc2_")
        E2eTestHarness.createSampleFile(dir, "spot_a.mp4", 1024)
        E2eTestHarness.createSampleFile(dir, "spot_b.mp4", 1024)
        val server = trackServer(mediaDir = dir, pin = "2233")

        // Operator A pairs and acquires exclusive control first
        var operatorASessionLostMsg: String? = null
        val apiA = E2eTestHarness.createApiClient(server, clientName = "OperadorA", clientHostname = "PC-A") { msg ->
            operatorASessionLostMsg = msg
        }
        val pairA = runBlocking { apiA.pair("2233", "OperadorA") }.getOrThrow()
        assertTrue(pairA.success)
        val sessA = runBlocking { apiA.acquireSession(pairA.token, "OperadorA", "PC-A") }.getOrThrow()
        assertFalse(sessA.isReadOnly)
        assertTrue(runBlocking { apiA.selectMedia("spot_a.mp4") }.isSuccess)

        // Operator B (Android UI) connects -> enters Read-Only Observer Mode
        pairViaManualUi(server, server.currentPin())
        waitForText("Observando (127.0.0.1)", substring = true)
        waitForText("OperadorA", substring = true)
        assertTrue(vm().isObserverMode)
        composeRule.onNodeWithContentDescription("Próximo").assertIsNotEnabled()

        // Operator B confirms Forçar Liberação -> acquires exclusive control
        safeClick(composeRule.onNodeWithText("Forçar Liberação"))
        clickPositiveConfirmation("Forçar Desbloqueio")

        waitUntil(8_000L) { vm().isConnected && !vm().isObserverMode }
        waitForText("Conectado (127.0.0.1)", substring = true)

        // Operator B controls playback
        safeClick(composeRule.onNodeWithContentDescription("Próximo"))
        waitUntil(6_000L) { server.currentStateSnapshot().currentFileName == "spot_b.mp4" }
        waitForText("REPRODUZINDO", substring = true)

        // Operator A tries next action -> receives HTTP 423 and transitions to Observer Mode
        val lostRes = runBlocking { apiA.sendControl("pause") }
        assertTrue(lostRes.isFailure)
        assertNotNull("Operator A must receive 423 session-lost notification", operatorASessionLostMsg)
        val statusForA = runBlocking { apiA.getStatus() }.getOrThrow()
        assertFalse(statusForA.isSessionOwner)
        assertTrue(statusForA.hasActiveSession)

        // Operator B voluntarily releases control (Desconectar -> Liberar Controle)
        safeClick(composeRule.onNodeWithText("Desconectar"))
        clickPositiveConfirmation("Liberar Controle")

        waitUntil(6_000L) { vm().isObserverMode }
        waitForText("Observando (127.0.0.1)", substring = true)
        assertNull(server.currentStateSnapshot().activeSessionId)
    }

    // =========================================================================
    // Scenario 3: LAN Outage & DHCP Failover -> Offline Banner -> Seamless UUID Recovery
    // =========================================================================
    @Test
    fun scenario03_lanOutageAndDhcpFailoverOfflineBannerAndUuidAutoRecovery() {
        val dir = newMediaDir("sc3_")
        E2eTestHarness.createSampleFile(dir, "video_loja.mp4", 2048)
        val server = trackServer(mediaDir = dir, totemName = "TOTEM LOJA 03", pin = "7788")
        val responder = trackResponder(server.totemId, "TOTEM LOJA 03", server.port)

        pairViaManualUi(server, "7788")
        composeRule.runOnUiThread { vm().selectMedia("video_loja.mp4") }
        waitForText("REPRODUZINDO", substring = true)
        waitForText("Conectado (127.0.0.1)", substring = true)
        val oldPort = server.port

        // Simulate LAN outage / server stop -> 3 failed ticks trigger red Offline Banner
        responder.silentMode = true
        server.stop()
        waitUntil(15_000L) { vm().offlineBanner != null }
        waitForText("Conexão perdida", substring = true)
        assertNotNull(findVisibleNode("Reconectar"))
        assertNotNull(findVisibleNode("Buscar"))
        assertNotNull(findVisibleNode("Novo PIN"))

        // Server restarts on new DHCP port with same TotemId & updated UDP responder
        val newPort = server.restartOnPort(0)
        assertNotEquals(oldPort, newPort)
        responder.updateEndpoint(totemName = "TOTEM LOJA 03", httpPort = newPort)
        responder.silentMode = false

        // Auto-reconnect / UUID discovery recovers seamlessly without re-entering PIN
        waitUntil(18_000L) { vm().isConnected && vm().offlineBanner == null }
        waitForText("Conectado (127.0.0.1)", substring = true)
        assertEquals(newPort, vm().currentPort)
        assertFalse(vm().isObserverMode)
        assertTrue(ClientStorage(app).getSavedTotems().any { it.totemId == server.totemId && it.httpPort == newPort })
    }

    // =========================================================================
    // Scenario 4: Full Remote Totem Administration (Folder, Select, Delete, Startup, Loop, Mute, Rename)
    // =========================================================================
    @Test
    fun scenario04_fullRemoteTotemAdministration() {
        val rootDir = newMediaDir("sc4_root_")
        val subDir = Files.createDirectory(rootDir.resolve("campanha_outono"))
        E2eTestHarness.createSampleFile(subDir, "outono_01.mp4", 2048)
        E2eTestHarness.createSampleFile(subDir, "outono_old.png", 1024)
        val server = trackServer(mediaDir = rootDir, totemName = "TOTEM ORIGEM")

        pairViaManualUi(server)
        waitForText("Conectado (127.0.0.1)", substring = true)

        // 1. Change remote folder via FolderDialog ("Salvar e Carregar")
        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForText("Pasta de Mídias", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement(subDir.toAbsolutePath().toString())
        safeClick(findVisibleNode("Salvar e Carregar", "Aplicar")!!)

        waitUntil(8_000L) { vm().mediaFiles.any { it.fileName == "outono_01.mp4" } }
        waitForText("outono_01.mp4")
        waitForText("outono_old.png")

        // 2. Select & play media ("Tocar Agora")
        safeClick(composeRule.onNodeWithText("outono_01.mp4"))
        findVisibleNode("Tocar Agora")?.let { safeClick(it) }
        waitUntil(6_000L) { server.currentStateSnapshot().currentFileName == "outono_01.mp4" }
        waitForText("REPRODUZINDO", substring = true)

        // 3. Delete old file with confirmation ("Confirmar Exclusão Remota")
        safeClick(composeRule.onNodeWithText("outono_old.png"))
        findVisibleNode("Apagar Arquivo")?.let { safeClick(it) }
            ?: composeRule.onAllNodes(hasClickAction() and hasText("Apagar", substring = true)).onFirst().performClick()
        clickPositiveConfirmation("Confirmar Exclusão Remota")
        waitUntil(8_000L) { !Files.exists(subDir.resolve("outono_old.png")) }
        assertTrue(vm().mediaFiles.none { it.fileName == "outono_old.png" })

        // 4. Switch Startup Mode to Kiosk -> "Kiosk Ativo"
        safeClick(composeRule.onNodeWithText("Kiosk"))
        waitUntil(6_000L) { server.currentStateSnapshot().startupMode == "Kiosk" }
        waitForText("Kiosk Ativo", substring = true)

        // 5. Switch Loop Mode to "Repetir Conteúdo da Pasta"
        safeClick(findVisibleNode("Repetir Conteúdo da Pasta", "Toda a Pasta")!!)
        waitUntil(6_000L) { server.currentStateSnapshot().playlistMode }

        // 6. Toggle Mute ("Mute" / "Som Ligado")
        val muteToggle = composeRule.onAllNodes(
            hasClickAction() and (hasText("Som Ligado", substring = true) or hasText("Mute", substring = true))
        ).let { matches ->
            if (matches.fetchSemanticsNodes().isNotEmpty()) matches.onFirst()
            else composeRule.onAllNodes(
                hasClickAction() and SemanticsMatcher("audio-btn") { node ->
                    val desc = node.config.getOrNull(SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                    desc.contains("Som", ignoreCase = true) ||
                        desc.contains("Silenciar", ignoreCase = true) ||
                        desc.contains("Mudo", ignoreCase = true)
                }
            ).onFirst()
        }
        safeClick(muteToggle)
        waitUntil(6_000L) { server.currentStateSnapshot().isMuted }
        waitForText("Mute", substring = true)

        // 7. Rename totem ("Identificação")
        val renameBtn = findVisibleNode("Identificação")
        if (renameBtn != null) {
            safeClick(renameBtn)
        } else {
            safeClick(composeRule.onNodeWithContentDescription("Identificação do VKS Player"))
        }
        waitForText("Identificação do VKS Player", substring = true)
        findInputField("TOTEM ORIGEM", "Localização").performTextReplacement("TOTEM VITRINE 01")
        safeClick(composeRule.onNodeWithText("Salvar"))

        waitUntil(6_000L) { server.currentStateSnapshot().totemName == "TOTEM VITRINE 01" }
        waitForText("TOTEM VITRINE 01")
    }

    // =========================================================================
    // Scenario 5: Operator Personalization, Theme, Favorites, Prefs Persistence, Exit Release & Unpair
    // =========================================================================
    @Test
    fun scenario05_operatorPersonalizationThemeFavoritesPersistenceExitReleaseAndUnpair() {
        val dir = newMediaDir("sc5_")
        val server = trackServer(mediaDir = dir, totemName = "TOTEM FAVORITO", pin = "5566")

        // 1. Change operator name ("Alterar Nome")
        safeClick(composeRule.onNodeWithText("Alterar Nome"))
        waitForText("Identificação do Operador", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("OperadorCarlos")
        safeClick(composeRule.onNodeWithText("Salvar"))
        waitForText("Operador: OperadorCarlos", substring = true)

        // 2. Toggle Dark / Light theme (F28)
        val initialDark = vm().darkTheme
        composeRule.runOnUiThread { vm().toggleTheme() }
        composeRule.waitForIdle()
        assertEquals(!initialDark, vm().darkTheme)

        // 3. Pair & star favorite totem (★ ) in Pairing modal
        pairViaManualUi(server, "5566")
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("ÚLTIMOS ACESSOS", substring = true)
        val starBtn = when {
            composeRule.onAllNodesWithText("☆", substring = true).fetchSemanticsNodes().isNotEmpty() ->
                composeRule.onAllNodesWithText("☆", substring = true).onFirst()
            composeRule.onAllNodesWithText("★", substring = true).fetchSemanticsNodes().isNotEmpty() ->
                composeRule.onAllNodesWithText("★", substring = true).onFirst()
            else -> composeRule.onAllNodes(androidx.compose.ui.test.hasContentDescription("Favoritar")).onFirst()
        }
        safeClick(starBtn)
        waitForText("★ TOTEM FAVORITO", substring = true)
        findVisibleNode("Cancelar", "Fechar")?.let { safeClick(it) }

        // 4. Verify vks_client_prefs persistence
        val prefs = app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE)
        assertEquals("OperadorCarlos", prefs.getString("client_name", ""))
        assertEquals(!initialDark, prefs.getBoolean("dark_theme", true))
        val persisted = ClientStorage(app).getSavedTotems()
        assertTrue(persisted.any { it.totemId == server.totemId && it.isFavorite })

        // 5. Trigger lifecycle exit / ViewModel clear (F30) -> POST /api/session/release
        assertNotNull(server.currentStateSnapshot().activeSessionId)
        composeRule.runOnUiThread { composeRule.activity.viewModelStore.clear() }
        waitUntil(6_000L) { server.requestsFor("/api/session/release").isNotEmpty() }
        assertNull(server.currentStateSnapshot().activeSessionId)

        // 6. Recreate activity from persisted prefs, reconnect saved favorite, and unpair cleanly (F08)
        composeRule.activityRule.scenario.recreate()
        val savedEntry = ClientStorage(app).getSavedTotems().first()
        composeRule.runOnUiThread { vm().connectSaved(savedEntry) }
        waitUntil(8_000L) { vm().isConnected }

        safeClick(composeRule.onNodeWithText("Desparear"))
        clickPositiveConfirmation("Desparear Totem")
        waitUntil(8_000L) { !vm().isConnected && !ClientStorage(app).isPaired }
        waitForText("Desconectado", substring = true)
        assertTrue(server.requestsFor("/api/pair/unpair").isNotEmpty())
        assertEquals(0, server.currentStateSnapshot().pairedTokenCount)
    }

    // =========================================================================
    // Scenario 6: APK Verification Readiness Check (F31)
    // =========================================================================
    @Test
    fun scenario06_apkVerificationScriptReadinessAndManifestAppInfoContracts() {
        // 1. Verify Android/scripts/verify_apk.ps1 exists, is non-empty, and covers all F31 checks
        val scriptPath = locateVerifyApkScript()
        assertNotNull("Expected Android/scripts/verify_apk.ps1 to exist", scriptPath)
        val scriptContent = String(Files.readAllBytes(scriptPath!!), StandardCharsets.UTF_8)
        assertTrue("verify_apk.ps1 must not be empty", scriptContent.isNotBlank())

        val requiredScriptTokens = listOf(
            "aapt2.exe",
            "dump badging",
            "apkanalyzer.bat",
            "manifest print",
            "files list",
            "dex packages --defined-only",
            "com.wjr.videokiosksync.client",
            "VideoKioskSync Client",
            "android.permission.INTERNET",
            "android.permission.ACCESS_NETWORK_STATE",
            "android.permission.ACCESS_WIFI_STATE",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE",
            "usesCleartextTraffic",
            "ic_launcher",
            "mipmap",
            "AppInfo",
            "MainActivity",
            "TotemConfigResponse",
            "ApiResponse",
            "ClientStorage",
            "HostPortParser",
            "DiscoveryClient",
            "SyncApiClient",
            "VksViewModel",
            "ui.theme",
            "ui.components"
        )
        for (token in requiredScriptTokens) {
            assertTrue("verify_apk.ps1 missing required assertion token: $token", scriptContent.contains(token))
        }

        // 2. Verify AppInfo constants match Windows Shared/AppInfo.cs parity contract
        assertEquals("VKS Remote", AppInfo.APP_NAME)
        assertEquals("1.0", AppInfo.APP_VERSION)
        assertEquals("WJR 2026", AppInfo.FOOTER_COPYRIGHT)
        assertEquals(48899, AppInfo.DEFAULT_HTTP_PORT)
        assertEquals(48898, AppInfo.DEFAULT_DISCOVERY_PORT)
        assertEquals(900, AppInfo.SESSION_TIMEOUT_SECONDS)
        assertEquals(2000L, AppInfo.HEARTBEAT_INTERVAL_MS)
        assertEquals(10000L, AppInfo.RECONNECT_INTERVAL_MS)
        assertEquals(3, AppInfo.OFFLINE_FAILURE_THRESHOLD)
        assertTrue(AppInfo.SUPPORTED_VIDEO_EXTENSIONS.contains(".mp4"))
        assertTrue(AppInfo.SUPPORTED_IMAGE_EXTENSIONS.contains(".png"))

        // 3. Verify AndroidManifest permissions, launcher activity, cleartext traffic & icon in test context
        val pm = app.packageManager
        @Suppress("DEPRECATION")
        val pkgInfo = pm.getPackageInfo(
            app.packageName,
            PackageManager.GET_PERMISSIONS or PackageManager.GET_ACTIVITIES
        )
        assertEquals("com.wjr.videokiosksync.client", pkgInfo.packageName)
        assertEquals("1.0", pkgInfo.versionName)

        val perms = pkgInfo.requestedPermissions?.toSet().orEmpty()
        assertTrue(perms.contains(android.Manifest.permission.INTERNET))
        assertTrue(perms.contains(android.Manifest.permission.ACCESS_NETWORK_STATE))
        assertTrue(perms.contains(android.Manifest.permission.ACCESS_WIFI_STATE))
        assertTrue(perms.contains(android.Manifest.permission.CHANGE_WIFI_MULTICAST_STATE))

        val mainAct = pkgInfo.activities?.firstOrNull { it.name == MainActivity::class.java.name }
        assertNotNull("MainActivity must be registered in AndroidManifest", mainAct)
        assertTrue("MainActivity must be exported", mainAct!!.exported)

        val appInfo = pkgInfo.applicationInfo!!
        assertTrue(
            "usesCleartextTraffic must be disabled (false) for HTTPS",
            (appInfo.flags and ApplicationInfo.FLAG_USES_CLEARTEXT_TRAFFIC) == 0
        )
        assertTrue("Launcher icon resource must be configured on Application", appInfo.icon != 0)
    }
}
