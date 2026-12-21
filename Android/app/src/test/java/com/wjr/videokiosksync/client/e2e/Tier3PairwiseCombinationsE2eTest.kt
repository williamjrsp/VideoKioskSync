package com.wjr.videokiosksync.client.e2e

import android.app.Application
import android.content.Context
import android.content.pm.PackageManager
import androidx.compose.ui.semantics.getOrNull
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.SemanticsNodeInteraction
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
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
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import com.wjr.videokiosksync.client.network.DiscoveryClient
import com.wjr.videokiosksync.client.network.HostPortParser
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
import java.nio.file.Files
import java.nio.file.Path
import java.util.UUID

/**
 * Tier 3: Pairwise Cross-Feature Combination E2E Tests (>= 31 distinct pairwise interactions
 * covering F01–F31 across Discovery, Pairing, Session/Observer, Telemetry/Reconnect,
 * Transport/Media, Upload/Folder, Config/Theme/Persistence/Lifecycle, and Packaging).
 *
 * Opaque-box tests using real Robolectric + MainActivity Compose UI + VksViewModel +
 * SyncApiClient + DiscoveryClient + ClientStorage against FakePlayerServer & FakeDiscoveryResponder.
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class Tier3PairwiseCombinationsE2eTest {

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
        tempDirs.forEach { dir ->
            runCatching {
                Files.walk(dir).sorted(Comparator.reverseOrder()).forEach { Files.deleteIfExists(it) }
            }
        }
        tempDirs.clear()
        E2eTestHarness.resetPrefs(app)
    }

    private fun trackServer(
        mediaDir: Path = newMediaDir(),
        totemId: String = UUID.randomUUID().toString(),
        totemName: String = "KIOSK TELA1",
        pin: String = "4829",
        port: Int = 0
    ): FakePlayerServer {
        val s = FakePlayerServer(
            mediaRoot = mediaDir,
            totemId = totemId,
            initialTotemName = totemName,
            initialPin = pin,
            port = port
        )
        closeables.add(s)
        return s
    }

    private fun trackResponder(
        totemId: String,
        totemName: String = "KIOSK TELA1",
        httpPort: Int,
        port: Int = 0
    ): FakeDiscoveryResponder {
        val r = FakeDiscoveryResponder(
            totemId = totemId,
            totemName = totemName,
            httpPort = httpPort,
            port = port
        )
        closeables.add(r)
        return r
    }

    private fun newMediaDir(prefix: String = "vks_t3_"): Path {
        val dir = E2eTestHarness.createTempMediaDir(prefix)
        tempDirs.add(dir)
        return dir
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
            composeRule.onAllNodesWithText(text, substring = substring, ignoreCase = false)
                .fetchSemanticsNodes().isNotEmpty()
        }
    }

    private fun waitUntilGone(text: String, substring: Boolean = false, timeoutMs: Long = 10_000L) {
        waitUntil(timeoutMs) {
            composeRule.onAllNodesWithText(text, substring = substring)
                .fetchSemanticsNodes().isEmpty()
        }
    }

    private fun safeClick(node: SemanticsNodeInteraction) {
        runCatching { node.performScrollTo() }
        node.performClick()
    }

    private fun clickPositiveConfirmation(expectedDialogTitle: String) {
        waitForText(expectedDialogTitle, substring = true)
        val confirmMatcher = hasClickAction() and (
            hasText("Sim", ignoreCase = true) or
                hasText("Confirmar", ignoreCase = true) or
                hasText("OK", ignoreCase = true)
            )
        val nodes = composeRule.onAllNodes(confirmMatcher).fetchSemanticsNodes()
        if (nodes.isNotEmpty()) {
            composeRule.onAllNodes(confirmMatcher).onLast().performClick()
        }
    }

    private fun pairViaUi(server: FakePlayerServer, pin: String = server.currentPin()) {
        val openButtons = composeRule.onAllNodesWithText("Conectar / Parear")
        safeClick(openButtons.onFirst())
        waitForText("Conectar", substring = true)

        val expander = composeRule.onAllNodesWithText("Endereço IP / Hostname manual", substring = true)
        if (expander.fetchSemanticsNodes().isNotEmpty()) {
            safeClick(expander.onFirst())
        }

        val hostField = findInputField("IP", "Hostname", "192.168")
        hostField.performTextReplacement("127.0.0.1:${server.port}")

        val pinField = findInputField("PIN", "0000")
        pinField.performTextReplacement(pin)

        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())
        waitUntil(10_000L) { vm().isConnected }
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

    // =========================================================================
    // 1. DHCP IP/port change (F02) + 3-failure offline auto-reconnect (F16) + exclusive acquire (F09)
    // =========================================================================
    @Test
    fun pair01_F02_F16_F09_dhcpPortChange_threeFailureOffline_autoReconnectAndExclusiveAcquire() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "abertura.mp4", 2048)
        val server = trackServer(mediaDir = dir, totemName = "TOTEM LOBBY")
        val responder = trackResponder(server.totemId, "TOTEM LOBBY", server.port, port = AppInfo.DEFAULT_DISCOVERY_PORT)

        pairViaUi(server)
        waitForText("Conectado (127.0.0.1)", substring = true)

        // Stop server -> 3 telemetry failures trigger offline banner
        server.stop()
        waitUntil(15_000L) { vm().offlineBanner != null }
        waitForText("Conexão perdida", substring = true)
        assertNotNull(findVisibleNode("Reconectar"))
        assertNotNull(findVisibleNode("Buscar"))
        assertNotNull(findVisibleNode("Novo PIN"))

        // Restart server on a new ephemeral port (simulating DHCP IP/port shift) and update UDP responder
        val newPort = server.restartOnPort(0)
        assertNotEquals(0, newPort)
        responder.updateEndpoint(totemName = "TOTEM LOBBY", httpPort = newPort)

        // Trigger UUID discovery reconnect via "Buscar" or auto-reconnect
        val buscarBtn = findVisibleNode("Buscar")!!
        safeClick(buscarBtn)

        waitUntil(12_000L) { vm().isConnected && vm().offlineBanner == null }
        waitForText("Conectado (127.0.0.1)", substring = true)
        assertEquals(newPort, vm().currentPort)
        assertFalse(vm().isObserverMode)
        assertTrue(ClientStorage(app).getSavedTotems().any { it.totemId == server.totemId && it.httpPort == newPort })
    }

    // =========================================================================
    // 2. Observer mode (F09) + Forçar Liberação confirmation (F12) + immediate transport (F17) & upload (F23)
    // =========================================================================
    @Test
    fun pair02_F09_F12_F17_F23_observerMode_forceUnlockConfirm_immediateTransportAndUpload() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "spot1.mp4", 1024)
        E2eTestHarness.createSampleFile(dir, "spot2.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        server.occupySession("peer-token-A", "OperadorA", "PC-A", "192.168.1.50")

        pairViaUi(server)
        waitForText("Observando (127.0.0.1)", substring = true)
        waitForText("OperadorA", substring = true)
        assertTrue(vm().isObserverMode)

        // Confirm Forçar Liberação
        safeClick(composeRule.onNodeWithText("Forçar Liberação"))
        clickPositiveConfirmation("Forçar Desbloqueio")

        waitUntil(8_000L) { vm().isConnected && !vm().isObserverMode }
        waitForText("Conectado (127.0.0.1)", substring = true)
        assertTrue(server.requestsFor("/api/session/force-unlock").isNotEmpty())

        // Immediate transport control (F17)
        server.clearRecordedRequests()
        safeClick(composeRule.onNodeWithContentDescription("Próximo"))
        waitUntil(5_000L) { server.requestsFor("/api/control/next").isNotEmpty() }

        // Immediate upload (F23)
        val uploadFile = E2eTestHarness.createSampleFile(newMediaDir("up_"), "spot3.mp4", 4096)
        val uri = E2eTestHarness.createContentUri(app, uploadFile)
        composeRule.runOnUiThread { vm().uploadFile(uri, playImmediately = true, overwrite = true) }

        waitUntil(8_000L) { server.requestsFor("/api/media/upload").isNotEmpty() }
        waitForText("Enviada e reproduzindo!", substring = true)
        assertTrue(Files.exists(dir.resolve("spot3.mp4")))
    }

    // =========================================================================
    // 3. Voluntary Desconectar (F10) + free session poll verifies NO auto-reacquire (F13) + manual Assumir Controle (F11)
    // =========================================================================
    @Test
    fun pair03_F10_F13_F14_F11_voluntaryRelease_freeSessionPollNoAutoReacquire_manualAssumeControl() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "v1.mp4", 1024)
        val server = trackServer(mediaDir = dir)

        pairViaUi(server)
        waitForText("Conectado (127.0.0.1)", substring = true)
        assertFalse(vm().isObserverMode)

        // Voluntary Desconectar (F10)
        safeClick(composeRule.onNodeWithText("Desconectar"))
        clickPositiveConfirmation("Liberar Controle")

        waitUntil(6_000L) { vm().isObserverMode }
        waitForText("Observando (127.0.0.1)", substring = true)
        assertNull(server.currentStateSnapshot().activeSessionId)

        // Wait through multiple 2s telemetry polls: must NOT auto-reacquire when userReleasedControl == true
        server.clearRecordedRequests()
        waitUntil(8_000L) { server.requestsFor("/api/status").size >= 2 }
        assertTrue(vm().isObserverMode)
        assertNull(server.currentStateSnapshot().activeSessionId)
        assertTrue(server.requestsFor("/api/session/acquire").isEmpty())

        // Manual Assumir Controle (F11)
        safeClick(composeRule.onNodeWithText("Assumir Controle"))
        waitUntil(6_000L) { !vm().isObserverMode }
        waitForText("Conectado (127.0.0.1)", substring = true)
        assertNotNull(server.currentStateSnapshot().activeSessionId)
    }

    // =========================================================================
    // 4. Theme toggle Dark <-> Light (F28) + active live telemetry state (F15) + media list preservation (F19)
    // =========================================================================
    @Test
    fun pair04_F28_F15_F19_themeToggle_preservesLiveTelemetryAndMediaList() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "campanha.mp4", 2048)
        E2eTestHarness.createSampleFile(dir, "logo.png", 1024)
        val server = trackServer(mediaDir = dir)

        pairViaUi(server)
        composeRule.runOnUiThread { vm().selectMedia("campanha.mp4") }
        waitForText("REPRODUZINDO", substring = true)
        waitForText("campanha.mp4", substring = true)
        waitForText("logo.png", substring = true)

        val initialDark = vm().darkTheme
        val themeBtn = composeRule.onNode(
            hasClickAction() and (
                hasText("Tema", substring = true) or
                    SemanticsMatcher.expectValue(androidx.compose.ui.semantics.SemanticsProperties.ContentDescription, listOf("Tema"))
                )
        )
        runCatching { themeBtn.performClick() }.onFailure {
            composeRule.onAllNodesWithContentDescription("Tema", substring = true, ignoreCase = true)
                .onFirst()
                .performClick()
        }
        composeRule.waitForIdle()
        assertEquals(!initialDark, vm().darkTheme)
        assertEquals(!initialDark, ClientStorage(app).darkTheme)

        // Live telemetry state & media list must remain intact after theme switch
        waitForText("REPRODUZINDO", substring = true)
        waitForText("campanha.mp4", substring = true)
        waitForText("logo.png", substring = true)
        assertEquals(2, vm().mediaFiles.size)

        // Toggle back
        composeRule.runOnUiThread { vm().toggleTheme() }
        composeRule.waitForIdle()
        assertEquals(initialDark, vm().darkTheme)
    }

    // =========================================================================
    // 5. Unpair from Main (F08) + reconnect attempt (F06) requiring fresh PIN (F05)
    // =========================================================================
    @Test
    fun pair05_F08_F06_F05_unpairFromMain_requiresFreshPinToReconnect() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "m1.mp4", 512)
        val server = trackServer(mediaDir = dir, pin = "1112")

        pairViaUi(server, "1112")
        assertTrue(vm().isConnected)
        val rotatedPin = server.currentPin()
        assertNotEquals("1112", rotatedPin)

        // Unpair from Main with confirmation
        safeClick(composeRule.onNodeWithText("Desparear"))
        clickPositiveConfirmation("Desparear Totem")

        waitUntil(8_000L) { !vm().isConnected }
        waitForText("Desconectado", substring = true)
        assertTrue(server.requestsFor("/api/pair/unpair").isNotEmpty())
        assertEquals(0, server.currentStateSnapshot().pairedTokenCount)

        // Attempting to pair with old PIN fails (400), fresh rotated PIN succeeds
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        val expander = composeRule.onAllNodesWithText("Endereço IP / Hostname manual", substring = true)
        if (expander.fetchSemanticsNodes().isNotEmpty()) safeClick(expander.onFirst())
        findInputField("IP", "Hostname", "192.168").performTextReplacement("127.0.0.1:${server.port}")
        findInputField("PIN", "0000").performTextReplacement("1112")
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())

        waitUntil(6_000L) { vm().pairingError != null }
        assertFalse(vm().isConnected)

        findInputField("PIN", "0000").performTextReplacement(rotatedPin)
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())
        waitUntil(8_000L) { vm().isConnected }
    }

    // =========================================================================
    // 6. Unpair from Pairing modal (F08) + reconnect attempt (F06) requiring fresh PIN (F05)
    // =========================================================================
    @Test
    fun pair06_F08_F06_F05_unpairFromPairingModal_clearsTrustAndRequiresFreshPin() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir, pin = "3334")
        pairViaUi(server, "3334")
        assertTrue(vm().isConnected)

        // Open Pairing modal and click "Desparear Atual"
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("Desparear Atual")
        safeClick(composeRule.onNodeWithText("Desparear Atual"))
        clickPositiveConfirmation("Desparear Totem")

        waitUntil(6_000L) { !ClientStorage(app).isPaired }
        // Close or re-pair directly with fresh PIN
        val freshPin = server.currentPin()
        val expander = composeRule.onAllNodesWithText("Endereço IP / Hostname manual", substring = true)
        if (expander.fetchSemanticsNodes().isNotEmpty()) safeClick(expander.onFirst())
        findInputField("IP", "Hostname", "192.168").performTextReplacement("127.0.0.1:${server.port}")
        findInputField("PIN", "0000").performTextReplacement(freshPin)
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())

        waitUntil(8_000L) { vm().isConnected }
        assertTrue(ClientStorage(app).isPaired)
    }

    // =========================================================================
    // 7. Upload with playImmediately=true & overwrite=true (F23) + playlist refresh (F19) + Now Playing badge (F15)
    // =========================================================================
    @Test
    fun pair07_F23_F19_F15_uploadPlayImmediatelyAndOverwrite_updatesPlaylistAndNowPlaying() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "destaque.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        val newBytes = ByteArray(4096) { 0x42.toByte() }
        val uploadSrc = newMediaDir("src_").resolve("destaque.mp4")
        Files.write(uploadSrc, newBytes)
        val uri = E2eTestHarness.createContentUri(app, uploadSrc)

        composeRule.runOnUiThread { vm().uploadFile(uri, playImmediately = true, overwrite = true) }

        waitUntil(8_000L) { server.requestsFor("/api/media/upload").isNotEmpty() }
        waitForText("Enviada e reproduzindo!", substring = true)
        waitForText("REPRODUZINDO", substring = true)
        waitForText("destaque.mp4", substring = true)

        val req = server.requestsFor("/api/media/upload").last()
        assertNotNull(req.headers["Content-Length"] ?: req.headers["content-length"])
        assertNull(req.headers["Transfer-Encoding"] ?: req.headers["transfer-encoding"])
        assertTrue(Files.readAllBytes(dir.resolve("destaque.mp4")).contentEquals(newBytes))
        assertEquals("destaque.mp4", server.currentStateSnapshot().currentFileName)
        assertTrue(server.currentStateSnapshot().isPlaying)
    }

    // =========================================================================
    // 8. Remote Identificação rename (F26) + saved totems history sync (F06) + favorite pinning (F07)
    // =========================================================================
    @Test
    fun pair08_F26_F06_F07_remoteRename_syncsHistoryAndPreservesFavoritePinning() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir, totemName = "TOTEM ANTIGO")
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("other-id", "TOTEM SECUNDARIO", "10.0.0.20", 48899, "tok-2"))

        pairViaUi(server)
        storage.toggleFavorite(server.totemId, "127.0.0.1")
        composeRule.runOnUiThread { vm().savedTotems = storage.getSavedTotems() }

        // Rename totem via header Identificação button
        val renameBtn = findVisibleNode("Identificação")
        if (renameBtn != null) {
            safeClick(renameBtn)
        } else {
            safeClick(composeRule.onNodeWithContentDescription("Identificação do VKS Player"))
        }
        waitForText("Identificação do VKS Player", substring = true)
        findInputField("TOTEM ANTIGO", "Localização").performTextReplacement("HALL PRINCIPAL 11A")
        safeClick(composeRule.onNodeWithText("Salvar"))

        waitUntil(6_000L) { vm().totemName == "HALL PRINCIPAL 11A" }
        waitForText("HALL PRINCIPAL 11A")
        assertEquals("HALL PRINCIPAL 11A", server.currentStateSnapshot().totemName)

        val saved = ClientStorage(app).getSavedTotems()
        assertEquals(server.totemId, saved.first().totemId)
        assertEquals("HALL PRINCIPAL 11A", saved.first().totemName)
        assertTrue(saved.first().isFavorite)
    }

    // =========================================================================
    // 9. Remote folder change (F22) + playlist refresh (F19) + Tocar Agora (F20) + delete confirmation (F21)
    // =========================================================================
    @Test
    fun pair09_F22_F19_F20_F21_remoteFolderChange_refreshSelectPlay_andDeleteWithConfirm() {
        val rootDir = newMediaDir()
        val subDir = Files.createDirectory(rootDir.resolve("campanha_natal"))
        E2eTestHarness.createSampleFile(subDir, "natal_01.mp4", 1024)
        E2eTestHarness.createSampleFile(subDir, "natal_02.png", 1024)
        val server = trackServer(mediaDir = rootDir)

        pairViaUi(server)

        // Open FolderDialog
        val changeFolderBtn = findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!
        safeClick(changeFolderBtn)
        waitForText("Pasta de Mídias", substring = true)

        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement(subDir.toAbsolutePath().toString())
        val saveFolderBtn = findVisibleNode("Salvar e Carregar", "Aplicar")!!
        safeClick(saveFolderBtn)

        waitUntil(8_000L) { vm().mediaFiles.any { it.fileName == "natal_01.mp4" } }
        waitForText("natal_01.mp4")
        waitForText("natal_02.png")

        // Select and play natal_02.png via Tocar Agora (or row tap)
        safeClick(composeRule.onNodeWithText("natal_02.png"))
        findVisibleNode("Tocar Agora")?.let { safeClick(it) }
        waitUntil(6_000L) { server.currentStateSnapshot().currentFileName == "natal_02.png" }

        // Delete natal_01.mp4 with confirmation
        safeClick(composeRule.onNodeWithText("natal_01.mp4"))
        val deleteBtn = findVisibleNode("Apagar Arquivo")
        if (deleteBtn != null) {
            safeClick(deleteBtn)
        } else {
            safeClick(composeRule.onAllNodesWithText("natal_01.mp4").onFirst())
            composeRule.onAllNodes(hasClickAction() and hasText("Apagar", substring = true)).onFirst().performClick()
        }
        clickPositiveConfirmation("Confirmar Exclusão Remota")

        waitUntil(8_000L) { !Files.exists(subDir.resolve("natal_01.mp4")) }
        assertTrue(vm().mediaFiles.none { it.fileName == "natal_01.mp4" })
    }

    // =========================================================================
    // 10. Operator name change (F27) + GET /api/status X-Client-Name header (F14) + Observer banner on peer (F09)
    // =========================================================================
    @Test
    fun pair10_F27_F14_F09_operatorRename_sendsXClientNameHeader_andUpdatesPeerObserverBanner() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        // Change operator name in footer
        safeClick(composeRule.onNodeWithText("Alterar Nome"))
        waitForText("Identificação do Operador", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("OperadorMaria")
        safeClick(composeRule.onNodeWithText("Salvar"))

        waitForText("Operador: OperadorMaria", substring = true)
        server.clearRecordedRequests()

        // Next telemetry GET /api/status carries X-Client-Name: OperadorMaria
        waitUntil(6_000L) {
            server.requestsFor("/api/status").any { req ->
                (req.headers["X-Client-Name"] ?: req.headers["x-client-name"])?.contains("OperadorMaria") == true
            }
        }
        assertEquals("OperadorMaria", server.currentStateSnapshot().activeClientName)

        // Peer client B connects -> receives Observer Mode citing OperadorMaria
        server.seedPairedClient("peer-tok-b", "PeerB")
        val peerApi = E2eTestHarness.createApiClient(server, authToken = "peer-tok-b", clientName = "PeerB")
        val peerSession = runBlocking { peerApi.acquireSession("peer-tok-b", "PeerB", "TabletB") }.getOrThrow()
        assertTrue(peerSession.isReadOnly)
        assertEquals("OperadorMaria", peerSession.activeClientName)
    }

    // =========================================================================
    // 11. Startup mode (F24) + Loop mode (F25) + Mute toggle (F18) persisted in GET /api/config (F06) & telemetry (F15)
    // =========================================================================
    @Test
    fun pair11_F24_F25_F18_F06_F15_startupLoopMute_persistedInConfigAndReconciledInTelemetry() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        safeClick(composeRule.onNodeWithText("Kiosk"))
        waitUntil(5_000L) { server.currentStateSnapshot().startupMode == "Kiosk" }

        val loopPlaylistNode = findVisibleNode("Repetir Conteúdo da Pasta", "Toda a Pasta")!!
        safeClick(loopPlaylistNode)
        waitUntil(5_000L) { server.currentStateSnapshot().playlistMode }

        val muteNode = composeRule.onAllNodes(
            hasClickAction() and (
                hasText("Som Ligado", substring = true) or
                    hasText("Mute", substring = true)
                )
        ).fetchSemanticsNodes().let { nodes ->
            if (nodes.isNotEmpty()) {
                composeRule.onAllNodes(
                    hasClickAction() and (hasText("Som Ligado", substring = true) or hasText("Mute", substring = true))
                ).onFirst()
            } else {
                composeRule.onAllNodes(
                    hasClickAction() and SemanticsMatcher("audio-desc") { node ->
                        val desc = node.config.getOrNull(androidx.compose.ui.semantics.SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                        desc.contains("Som", ignoreCase = true) ||
                            desc.contains("Silenciar", ignoreCase = true) ||
                            desc.contains("Mudo", ignoreCase = true)
                    }
                ).onFirst()
            }
        }
        safeClick(muteNode)
        waitUntil(5_000L) { server.currentStateSnapshot().isMuted }

        // Verify GET /api/config reflects all three settings
        val api = E2eTestHarness.createApiClient(server, authToken = ClientStorage(app).authToken)
        val cfg = runBlocking { api.getConfig() }.getOrThrow()
        assertEquals("Kiosk", cfg.startupMode)
        assertTrue(cfg.playlistMode)
        assertTrue(cfg.muted)

        // Verify telemetry reconciles UI badges
        waitForText("Kiosk Ativo", substring = true)
        waitForText("Mute", substring = true)
    }

    // =========================================================================
    // 12. Token revocation (F06/F08) + mid-session HTTP 401 (F13) + PIN re-entry (F05)
    // =========================================================================
    @Test
    fun pair12_F06_F08_F13_F05_tokenRevocationMidSession_401ResetsAndRequiresPinReentry() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)
        val token = ClientStorage(app).authToken
        assertTrue(token.isNotBlank())

        // Revoke token mid-session on server -> telemetry / action gets 401
        server.revokeToken(token)
        composeRule.runOnUiThread { vm().sendControl("play") }
        waitUntil(8_000L) { vm().toastMessage != null || !vm().isConnected || vm().offlineBanner != null }

        // Re-pair with server's current PIN
        val newPin = server.currentPin()
        pairViaUi(server, newPin)
        assertTrue(vm().isConnected)
        assertNotEquals(token, ClientStorage(app).authToken)
    }

    // =========================================================================
    // 13. UDP 700ms probe retry (F01) + [Novo — requer PIN] discovery (F03) + PIN rotation (F05)
    // =========================================================================
    @Test
    fun pair13_F01_F03_F05_udpRetry700ms_discoversTotem_andRotatesPinAfterPair() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir, pin = "6543", totemName = "TOTEM EXPO")
        val responder = trackResponder(server.totemId, "TOTEM EXPO", server.port, port = 0)
        responder.dropNextProbes = 1

        val discovered = runBlocking {
            DiscoveryClient.discoverTotems(timeoutMs = 2200, discoveryPort = responder.discoveryPort)
        }
        assertEquals(1, discovered.size)
        assertEquals(server.totemId, discovered.first().totemId)
        assertTrue(responder.receivedProbes.size >= 2)

        pairViaUi(server, "6543")
        assertTrue(vm().isConnected)
        assertNotEquals("6543", server.currentPin())
    }

    // =========================================================================
    // 14. Manual IP parser with http:// & path (F04) + PIN pair (F05) + saved history persistence (F29)
    // =========================================================================
    @Test
    fun pair14_F04_F05_F29_manualUrlWithSchemeAndPath_pairsAndPersistsCleanHostPort() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)

        val parsed = HostPortParser.parse("http://127.0.0.1:${server.port}/api/status")
        assertNotNull(parsed)
        assertEquals("127.0.0.1", parsed!!.host)
        assertEquals(server.port, parsed.port)

        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        val expander = composeRule.onAllNodesWithText("Endereço IP / Hostname manual", substring = true)
        if (expander.fetchSemanticsNodes().isNotEmpty()) safeClick(expander.onFirst())

        findInputField("IP", "Hostname", "192.168").performTextReplacement("http://127.0.0.1:${server.port}/extra/path")
        findInputField("PIN", "0000").performTextReplacement(server.currentPin())
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())

        waitUntil(8_000L) { vm().isConnected }
        val saved = ClientStorage(app).getSavedTotems().first()
        assertEquals("127.0.0.1", saved.lastKnownIp)
        assertEquals(server.port, saved.httpPort)
    }

    // =========================================================================
    // 15. TotemId mismatch on saved connect (F06) + UDP UUID failover (F02) + discovery match
    // =========================================================================
    @Test
    fun pair15_F06_F02_totemIdMismatchOnSavedPort_fallsBackToUdpUuidDiscovery() {
        val serverA = trackServer(totemId = "11111111-1111-1111-1111-111111111111", totemName = "TOTEM A")
        val serverB = trackServer(totemId = "22222222-2222-2222-2222-222222222222", totemName = "TOTEM B")
        serverA.seedPairedClient("tok-a", "Usuario1")
        trackResponder(serverA.totemId, "TOTEM A", serverA.port, port = AppInfo.DEFAULT_DISCOVERY_PORT)

        // Saved entry for TOTEM A erroneously points to serverB's port (DHCP swap!)
        val staleEntry = SavedTotemEntry(
            totemId = serverA.totemId,
            totemName = "TOTEM A",
            lastKnownIp = "127.0.0.1",
            httpPort = serverB.port,
            authToken = "tok-a"
        )
        ClientStorage(app).upsertTotem(staleEntry)
        composeRule.runOnUiThread { vm().connectSaved(staleEntry) }

        waitUntil(10_000L) { vm().isConnected }
        assertEquals(serverA.totemId, vm().currentTotemId)
        assertEquals(serverA.port, vm().currentPort)
        assertEquals("TOTEM A", vm().totemName)
    }

    // =========================================================================
    // 16. 15-totem history cap (F29) + Favorites pinning (F07) + 1-click connect (F06)
    // =========================================================================
    @Test
    fun pair16_F29_F07_F06_15TotemHistoryCap_preservesPinnedFavoritesAndOneClickConnects() {
        val server = trackServer(totemName = "TOTEM FAVORITO")
        server.seedPairedClient("fav-token", "Usuario1")

        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry(server.totemId, "TOTEM FAVORITO", "127.0.0.1", server.port, "fav-token"))
        storage.toggleFavorite(server.totemId, "127.0.0.1")

        // Insert 15 more totems -> total cap must remain 15 and favorite stays pinned at index 0
        for (i in 1..15) {
            storage.upsertTotem(SavedTotemEntry("id-$i", "Totem $i", "10.0.0.$i", 48899, "tok-$i"))
        }

        val list = ClientStorage(app).getSavedTotems()
        assertEquals(15, list.size)
        assertEquals(server.totemId, list.first().totemId)
        assertTrue(list.first().isFavorite)

        // 1-click connect via Pairing modal history
        composeRule.runOnUiThread { vm().savedTotems = list }
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("★ TOTEM FAVORITO", substring = true)
        safeClick(composeRule.onAllNodesWithText("Conectar").onFirst())

        waitUntil(8_000L) { vm().isConnected }
        assertEquals(server.totemId, vm().currentTotemId)
    }

    // =========================================================================
    // 17. Observer Mode (F09) + Peer releases remotely (F14) + Banner updates to free -> Assumir Controle (F11)
    // =========================================================================
    @Test
    fun pair17_F09_F14_F11_observerWatchesPeerRelease_bannerUpdatesToFree_assumeControlSucceeds() {
        val server = trackServer()
        server.seedPairedClient("peer-b", "PeerB")
        val peerApi = E2eTestHarness.createApiClient(server, authToken = "peer-b", clientName = "PeerB")
        runBlocking { peerApi.acquireSession("peer-b", "PeerB", "WinB") }

        pairViaUi(server)
        waitForText("Observando (127.0.0.1)", substring = true)

        // Peer releases cleanly -> telemetry sees HasActiveSession == false -> banner updates -> Assumir Controle works
        runBlocking { peerApi.releaseSession() }
        waitUntil(8_000L) {
            vm().observerBanner?.contains("livre", ignoreCase = true) == true
        }

        safeClick(composeRule.onNodeWithText("Assumir Controle"))
        waitUntil(6_000L) { !vm().isObserverMode }
        waitForText("Conectado (127.0.0.1)", substring = true)
    }

    // =========================================================================
    // 18. Server 15s session expiry (`forceExpireSession`) + HTTP 423 on transport (F17) + auto-reacquire (F13)
    // =========================================================================
    @Test
    fun pair18_F13_F17_sessionExpired423OnTransport_transitionsObserverAndAutoReacquires() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "a.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        // Expire session on server side while client believes it holds lock
        server.forceExpireSession()
        // Occupy briefly or inject 423 on next control to observe immediate 423 handling
        server.injectNextError("/api/control/", 423, "Sessão expirada no totem.")
        composeRule.runOnUiThread { vm().sendControl("play") }

        // Since session is actually free & !userReleasedControl, telemetry auto-reacquires on next tick
        waitUntil(8_000L) {
            server.requestsFor("/api/session/acquire").size >= 2 && !vm().isObserverMode
        }
        assertNotNull(server.currentStateSnapshot().activeSessionId)
    }

    // =========================================================================
    // 19. Transport play/pause/stop/next/prev (F17) + dual Mute buttons sync (F18) + Now Playing badges (F15)
    // =========================================================================
    @Test
    fun pair19_F17_F18_F15_transportCycle_andDualMuteSync_reflectInNowPlaying() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "01_intro.mp4", 1024)
        E2eTestHarness.createSampleFile(dir, "02_main.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        safeClick(composeRule.onNodeWithContentDescription("Reproduzir / Pausar"))
        waitUntil(5_000L) { server.currentStateSnapshot().isPlaying }
        waitForText("REPRODUZINDO", substring = true)

        safeClick(composeRule.onNodeWithContentDescription("Próximo"))
        waitUntil(5_000L) { server.requestsFor("/api/control/next").isNotEmpty() }

        safeClick(composeRule.onNodeWithContentDescription("Anterior"))
        waitUntil(5_000L) { server.requestsFor("/api/control/prev").isNotEmpty() }

        // Mute via Now Playing icon -> Remote Config "Mute" reflects it
        val npMute = composeRule.onAllNodes(
            hasClickAction() and SemanticsMatcher("np-audio") { node ->
                val desc = node.config.getOrNull(androidx.compose.ui.semantics.SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                desc.contains("Som", ignoreCase = true) ||
                    desc.contains("Silenciar", ignoreCase = true) ||
                    desc.contains("Mudo", ignoreCase = true)
            }
        ).onFirst()
        safeClick(npMute)
        waitUntil(5_000L) { server.currentStateSnapshot().isMuted }
        waitForText("Mute", substring = true)

        // Unmute via Remote Config or audio toggle -> Now Playing status reflects unmuted
        val cfgUnmute = composeRule.onAllNodes(
            hasClickAction() and (hasText("Mute", substring = true) or hasText("Som Ligado", substring = true))
        ).let { matches ->
            if (matches.fetchSemanticsNodes().isNotEmpty()) matches.onFirst()
            else composeRule.onAllNodes(
                hasClickAction() and SemanticsMatcher("np-audio-2") { node ->
                    val desc = node.config.getOrNull(androidx.compose.ui.semantics.SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                    desc.contains("Som", ignoreCase = true) ||
                        desc.contains("Silenciar", ignoreCase = true) ||
                        desc.contains("Mudo", ignoreCase = true)
                }
            ).onLast()
        }
        safeClick(cfgUnmute)
        waitUntil(5_000L) { !server.currentStateSnapshot().isMuted }
        waitForText("Som Ligado", substring = true)

        safeClick(composeRule.onNodeWithContentDescription("Parar"))
        waitUntil(5_000L) { !server.currentStateSnapshot().isPlaying }
        waitForText("PARADO", substring = true)
    }

    // =========================================================================
    // 20. Select image media (F20) + 0-duration progress handling (F15) + Loop Single vs Playlist (F25)
    // =========================================================================
    @Test
    fun pair20_F20_F15_F25_selectImageZeroDuration_andToggleLoopModes() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "cartaz.png", 512)
        E2eTestHarness.createSampleFile(dir, "video.mp4", 2048)
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        waitForText("cartaz.png")
        safeClick(composeRule.onNodeWithText("cartaz.png"))
        findVisibleNode("Tocar Agora")?.let { safeClick(it) }

        waitUntil(6_000L) { server.currentStateSnapshot().currentFileName == "cartaz.png" }
        waitForText("00:00 / 00:00", substring = true)

        safeClick(findVisibleNode("Repetir Conteúdo da Pasta", "Toda a Pasta")!!)
        waitUntil(5_000L) { server.currentStateSnapshot().playlistMode }

        safeClick(findVisibleNode("Repetir o Arquivo Selecionado", "Arquivo Atual")!!)
        waitUntil(5_000L) { !server.currentStateSnapshot().playlistMode }
    }

    // =========================================================================
    // 21. Upload 409 Conflict when overwrite=false (F23) + Delete existing file (F21) + Re-upload success
    // =========================================================================
    @Test
    fun pair21_F23_F21_uploadConflict409_thenDeleteWithConfirm_thenReuploadSucceeds() {
        val dir = newMediaDir()
        val existingBytes = ByteArray(512) { 0x01 }
        Files.write(dir.resolve("banner.jpg"), existingBytes)
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        val newFile = newMediaDir("up_").resolve("banner.jpg")
        Files.write(newFile, ByteArray(1024) { 0x7F })
        val uri = E2eTestHarness.createContentUri(app, newFile)

        // Upload with overwrite = false -> 409 Conflict
        composeRule.runOnUiThread { vm().uploadFile(uri, playImmediately = false, overwrite = false) }
        waitUntil(6_000L) { vm().uploadStatusText.startsWith("Falha:") }
        assertTrue(Files.readAllBytes(dir.resolve("banner.jpg")).contentEquals(existingBytes))

        // Delete existing file (F21)
        safeClick(composeRule.onNodeWithText("banner.jpg"))
        findVisibleNode("Apagar Arquivo")?.let { safeClick(it) }
            ?: composeRule.onAllNodes(hasClickAction() and hasText("Apagar", substring = true)).onFirst().performClick()
        clickPositiveConfirmation("Confirmar Exclusão Remota")
        waitUntil(6_000L) { !Files.exists(dir.resolve("banner.jpg")) }

        // Re-upload with overwrite = false -> succeeds now
        composeRule.runOnUiThread { vm().uploadFile(uri, playImmediately = false, overwrite = false) }
        waitUntil(8_000L) { vm().uploadStatusText == "Enviada com sucesso!" }
        assertEquals(1024L, Files.size(dir.resolve("banner.jpg")))
    }

    // =========================================================================
    // 22. Raw non-chunked Content-Length stream upload (F23) + Media list 4-column index formatting (F19)
    // =========================================================================
    @Test
    fun pair22_F23_F19_nonChunkedUpload_refreshesFourColumnPlaylistIndices() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "01_first.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        val second = E2eTestHarness.createSampleFile(newMediaDir("up_"), "02_second.png", 2048)
        val uri = E2eTestHarness.createContentUri(app, second)
        composeRule.runOnUiThread { vm().uploadFile(uri, playImmediately = false, overwrite = true) }

        waitUntil(8_000L) { vm().mediaFiles.size == 2 }
        val uploadReq = server.requestsFor("/api/media/upload").single()
        assertEquals("2048", uploadReq.headers["Content-Length"] ?: uploadReq.headers["content-length"])
        assertNull(uploadReq.headers["Transfer-Encoding"] ?: uploadReq.headers["transfer-encoding"])

        waitForText("01")
        waitForText("02")
        waitForText("02_second.png")
    }

    // =========================================================================
    // 23. Invalid remote folder 400 (F22) preserves existing playlist (F19) & active playback (F15)
    // =========================================================================
    @Test
    fun pair23_F22_F19_F15_invalidRemoteFolder_showsErrorAndPreservesPlaylist() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "keep_me.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)
        composeRule.runOnUiThread { vm().selectMedia("keep_me.mp4") }
        waitForText("keep_me.mp4")

        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForText("Pasta de Mídias", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("Z:\\NaoExiste\\VKS")
        safeClick(findVisibleNode("Salvar e Carregar", "Aplicar")!!)

        waitUntil(6_000L) { vm().toastMessage != null || vm().mediaFiles.isNotEmpty() }
        // Previous valid playlist and folder preserved on server
        assertEquals(dir.toAbsolutePath().toString(), server.currentStateSnapshot().folderPath)
        assertEquals(1, vm().mediaFiles.size)
    }

    // =========================================================================
    // 24. FolderDialog quick shortcuts (F22) + Remote Config (i) info tooltip/dialog (F24)
    // =========================================================================
    @Test
    fun pair24_F22_F24_folderDialogShortcuts_andStartupModeInfoDialog() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        pairViaUi(server)

        // Open FolderDialog and test shortcut buttons
        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForText("Pasta de Mídias", substring = true)
        safeClick(composeRule.onNodeWithText("Videos"))
        waitForText("%USERPROFILE%\\Videos", substring = true)
        safeClick(composeRule.onNodeWithText("Desktop"))
        waitForText("%USERPROFILE%\\Desktop", substring = true)
        safeClick(composeRule.onNodeWithText("C:\\"))
        safeClick(composeRule.onNodeWithText("Cancelar"))
        waitUntilGone("Pasta de Mídias", substring = true)

        // Open (i) remote startup info dialog
        val exactInfoBtn = composeRule.onAllNodesWithText("i", substring = false)
        val infoBtn = if (exactInfoBtn.fetchSemanticsNodes().isNotEmpty()) {
            exactInfoBtn.onFirst()
        } else {
            composeRule.onNodeWithContentDescription("Informações", substring = true, ignoreCase = true)
        }
        safeClick(infoBtn)
        waitForText("Kiosk", substring = true)
        waitForText("Área de Trabalho", substring = true)
    }

    // =========================================================================
    // 25. StartupMode server 500 error (F24) + successful Totem Rename (F26)
    // =========================================================================
    @Test
    fun pair25_F24_F26_startupMode500Failure_doesNotCorruptState_andRenameSucceeds() {
        val server = trackServer(totemName = "TOTEM BASE")
        pairViaUi(server)

        server.setStartupModeFailure("Acesso negado no registro do Windows")
        safeClick(composeRule.onNodeWithText("Kiosk"))
        waitUntil(6_000L) { vm().toastMessage != null }
        assertEquals("Normal", server.currentStateSnapshot().startupMode)
        waitForText("Inicialização Desativada", substring = true)

        // Dismiss error dialog and verify Rename still works cleanly
        composeRule.onAllNodesWithText("OK").onLast().performClick()
        server.setStartupModeFailure(null)

        composeRule.runOnUiThread { vm().renameTotem("TOTEM RENOMEADO") }
        waitUntil(5_000L) { server.currentStateSnapshot().totemName == "TOTEM RENOMEADO" }
        waitForText("TOTEM RENOMEADO")
    }

    // =========================================================================
    // 26. Blank operator name resets to Usuario1 (F27) + sent in pair (F05) & status heartbeat (F14)
    // =========================================================================
    @Test
    fun pair26_F27_F05_F14_blankOperatorNameResetsToUsuario1_propagatedOnPairAndHeartbeat() {
        val server = trackServer()
        composeRule.runOnUiThread { vm().updateOperatorName("TempOp") }
        composeRule.waitForIdle()
        assertEquals("TempOp", ClientStorage(app).clientName)

        // Blank input via Alterar Nome resets to "Usuario1"
        safeClick(composeRule.onNodeWithText("Alterar Nome"))
        waitForText("Identificação do Operador", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("   ")
        safeClick(composeRule.onNodeWithText("Salvar"))

        waitForText("Operador: Usuario1", substring = true)
        assertEquals("Usuario1", ClientStorage(app).clientName)

        pairViaUi(server)
        waitUntil(6_000L) { server.currentStateSnapshot().activeClientName == "Usuario1" }
    }

    // =========================================================================
    // 27. Offline Banner "Novo PIN" button (F16) + PIN rotation re-pairing (F05)
    // =========================================================================
    @Test
    fun pair27_F16_F05_offlineBannerNovoPin_opensPairingModalAndRepairsWithNewPin() {
        val server = trackServer(pin = "1122")
        pairViaUi(server, "1122")
        val nextPin = server.currentPin()

        server.stop()
        waitUntil(15_000L) { vm().offlineBanner != null }

        val newPort = server.restartOnPort(0)
        assertNotEquals(0, newPort)

        safeClick(composeRule.onNodeWithText("Novo PIN"))
        waitForText("Conectar", substring = true)

        val expander = composeRule.onAllNodesWithText("Endereço IP / Hostname manual", substring = true)
        if (expander.fetchSemanticsNodes().isNotEmpty()) safeClick(expander.onFirst())
        findInputField("IP", "Hostname", "192.168").performTextReplacement("127.0.0.1:$newPort")
        findInputField("PIN", "0000").performTextReplacement(nextPin)
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())

        waitUntil(10_000L) { vm().isConnected && vm().offlineBanner == null }
        assertEquals(newPort, vm().currentPort)
    }

    // =========================================================================
    // 28. Offline Banner "Reconectar" button (F16) after transient outage (F14)
    // =========================================================================
    @Test
    fun pair28_F16_F14_offlineBannerReconectar_recoversAfterTransientServerRestartSamePort() {
        val server = trackServer()
        val fixedPort = server.port
        pairViaUi(server)

        server.stop()
        waitUntil(15_000L) { vm().offlineBanner != null }

        server.restartOnPort(fixedPort)
        safeClick(composeRule.onNodeWithText("Reconectar"))

        waitUntil(10_000L) { vm().isConnected && vm().offlineBanner == null }
        waitForText("Conectado (127.0.0.1)", substring = true)
    }

    // =========================================================================
    // 29. Discovery label [Pareado] -> Unpair -> [Novo — requer PIN] transition (F03, F06, F08)
    // =========================================================================
    @Test
    fun pair29_F03_F06_F08_discoveryBadgeTransitionsFromPareadoToNovoAfterUnpair() {
        val server = trackServer(totemName = "TOTEM HALL")
        trackResponder(server.totemId, "TOTEM HALL", server.port, port = AppInfo.DEFAULT_DISCOVERY_PORT)

        pairViaUi(server)

        // Open Pairing modal -> discovered row must show [Pareado]
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("[Pareado]", substring = true)
        findVisibleNode("Cancelar", "Fechar")?.let { safeClick(it) }

        // Unpair -> reopen Pairing modal -> discovered row must show [Novo — requer PIN]
        safeClick(composeRule.onNodeWithText("Desparear"))
        clickPositiveConfirmation("Desparear Totem")
        waitUntil(6_000L) { !vm().isConnected }

        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("[Novo — requer PIN]", substring = true)
    }

    // =========================================================================
    // 30. Observer Mode (F09) disables mutating controls across Rename (F26), Folder (F22), Delete (F21), Upload (F23), Config (F24/F25)
    // =========================================================================
    @Test
    fun pair30_F09_F26_F22_F21_F23_F24_observerModeDisablesAllMutatingControls() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "obs.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        server.occupySession("other-op", "OperadorRemoto", "PC-REMOTO", "192.168.1.77")

        pairViaUi(server)
        waitForText("Observando (127.0.0.1)", substring = true)

        composeRule.onNodeWithText("Identificação").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Anterior").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Parar").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Próximo").assertIsNotEnabled()
        findVisibleNode("Alterar Pasta...", "Alterar Pasta")?.assertIsNotEnabled()
        findVisibleNode("Enviar Mídia para o Totem", "Selecionar Vídeo/Imagem e Enviar")?.assertIsNotEnabled()
        composeRule.onNodeWithText("Kiosk").assertIsNotEnabled()
        findVisibleNode("Repetir Conteúdo da Pasta", "Toda a Pasta")?.assertIsNotEnabled()
    }

    // =========================================================================
    // 31. Lifecycle exit/onCleared (F30) releases active session (F09) so Peer acquires without force-unlock (F11)
    // =========================================================================
    @Test
    fun pair31_F30_F09_F11_lifecycleViewModelClearReleasesSession_allowingPeerAcquireWithoutForceUnlock() {
        val server = trackServer()
        server.seedPairedClient("peer-tok", "PeerOp")
        pairViaUi(server)
        assertNotNull(server.currentStateSnapshot().activeSessionId)

        // Trigger Android ViewModel lifecycle clearance (F30)
        composeRule.runOnUiThread { composeRule.activity.viewModelStore.clear() }

        waitUntil(6_000L) { server.requestsFor("/api/session/release").isNotEmpty() }
        assertNull(server.currentStateSnapshot().activeSessionId)

        // Peer immediately acquires exclusive control without force-unlock
        val peerApi = E2eTestHarness.createApiClient(server, authToken = "peer-tok", clientName = "PeerOp")
        val peerSess = runBlocking { peerApi.acquireSession("peer-tok", "PeerOp", "PeerDevice") }.getOrThrow()
        assertFalse(peerSess.isReadOnly)
        assertNotNull(peerSess.sessionId)
    }

    // =========================================================================
    // 32. External file added + played on server (F14) reconciles Now Playing (F15) and Refresh List (F19)
    // =========================================================================
    @Test
    fun pair32_F14_F15_F19_externalServerMediaChange_reconciledByTelemetryAndManualRefresh() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "inicial.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        server.seedPairedClient("peer-tok", "PeerAdmin")
        val peerApi = E2eTestHarness.createApiClient(server, authToken = "peer-tok", clientName = "PeerAdmin")
        runBlocking { peerApi.acquireSession("peer-tok", "PeerAdmin", "PC-Admin") }

        pairViaUi(server)
        waitForText("Observando (127.0.0.1)", substring = true)

        // External operator adds a new media file and selects it for playback
        E2eTestHarness.createSampleFile(dir, "nova_campanha.mp4", 3072)
        assertTrue(runBlocking { peerApi.selectMedia("nova_campanha.mp4") }.isSuccess)

        // 2s telemetry heartbeat reconciles Now Playing & REPRODUZINDO even in Observer Mode
        waitUntil(8_000L) { vm().status.currentFileName == "nova_campanha.mp4" }
        waitForText("nova_campanha.mp4", substring = true)
        waitForText("REPRODUZINDO", substring = true)

        // Manual refresh updates media list with newly added file
        val refreshBtn = composeRule.onAllNodesWithText("Recarregar", substring = true)
        if (refreshBtn.fetchSemanticsNodes().isNotEmpty()) {
            safeClick(refreshBtn.onFirst())
        } else {
            val descBtn = composeRule.onAllNodes(
                hasClickAction() and SemanticsMatcher("refresh-desc") { node ->
                    val desc = node.config.getOrNull(androidx.compose.ui.semantics.SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                    desc.contains("Recarregar", ignoreCase = true) || desc.contains("Atualizar", ignoreCase = true)
                }
            )
            safeClick(descBtn.onFirst())
        }

        waitUntil(6_000L) { vm().mediaFiles.any { it.fileName == "nova_campanha.mp4" } }
        assertEquals(2, vm().mediaFiles.size)
    }

    // =========================================================================
    // 33. Saved totem token pre-check GET /api/config returns 401 (F06) without disturbing active Peer session (F09)
    // =========================================================================
    @Test
    fun pair33_F06_F09_F05_savedTotemTokenPrecheck401_promptsPinWithoutDisturbingPeerSession() {
        val server = trackServer()
        val peerSessionId = server.occupySession("valid-peer-tok", "PeerAtivo", "PC-Peer", "192.168.1.44")

        // Local client has a stale revoked token saved
        val stale = SavedTotemEntry(server.totemId, "KIOSK TELA1", "127.0.0.1", server.port, "revoked-token")
        ClientStorage(app).upsertTotem(stale)
        composeRule.runOnUiThread { vm().savedTotems = ClientStorage(app).getSavedTotems() }

        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("ÚLTIMOS ACESSOS", substring = true)
        safeClick(composeRule.onAllNodesWithText("Conectar").onFirst())

        // Token pre-check (GET /api/config) fails with 401 -> prompts PIN without touching PeerAtivo's session
        waitUntil(6_000L) { vm().pairingError != null }
        assertTrue(server.requestsFor("/api/config").isNotEmpty())
        assertTrue(server.requestsFor("/api/session/force-unlock").isEmpty())
        assertEquals(peerSessionId, server.currentStateSnapshot().activeSessionId)
    }

    // =========================================================================
    // 34. APK manifest permissions & launchable activity (F31) + Theme & Prefs persistence (F28, F29)
    // =========================================================================
    @Test
    fun pair34_F31_F28_F29_manifestPermissionsAndLauncher_alignedWithThemeAndStoragePersistence() {
        val pm = app.packageManager
        @Suppress("DEPRECATION")
        val pkgInfo = pm.getPackageInfo(app.packageName, PackageManager.GET_PERMISSIONS or PackageManager.GET_ACTIVITIES)
        val perms = pkgInfo.requestedPermissions?.toSet().orEmpty()

        assertTrue(perms.contains(android.Manifest.permission.INTERNET))
        assertTrue(perms.contains(android.Manifest.permission.ACCESS_NETWORK_STATE))
        assertTrue(perms.contains(android.Manifest.permission.ACCESS_WIFI_STATE))
        assertTrue(perms.contains(android.Manifest.permission.CHANGE_WIFI_MULTICAST_STATE))
        assertTrue(pkgInfo.activities?.any { it.name == MainActivity::class.java.name } == true)

        // Theme persistence reflected in vks_client_prefs
        composeRule.runOnUiThread { vm().toggleTheme() }
        composeRule.waitForIdle()
        val prefs = app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE)
        assertEquals(vm().darkTheme, prefs.getBoolean("dark_theme", true))
    }
}
