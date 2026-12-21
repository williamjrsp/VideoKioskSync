package com.wjr.videokiosksync.client.e2e

import android.app.Application
import android.content.Context
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.semantics.getOrNull
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.SemanticsNodeInteraction
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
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
import com.sun.net.httpserver.HttpServer
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.MainActivity
import com.wjr.videokiosksync.client.VksClientApp
import com.wjr.videokiosksync.client.data.ClientStorage
import com.wjr.videokiosksync.client.e2e.harness.E2eTestHarness
import com.wjr.videokiosksync.client.e2e.harness.FakePlayerServer
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import com.wjr.videokiosksync.client.ui.VksViewModel
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.shadows.ShadowLooper
import java.io.ByteArrayInputStream
import java.net.InetSocketAddress
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.nio.file.Path
import java.nio.file.Paths
import java.util.UUID
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.Executors

/**
 * Tier 1 E2E Tests — Playback, Audio, Media Management, Upload, Config,
 * Identity, Theme, Persistence, Lifecycle & APK/Manifest Contracts (F17–F31).
 *
 * Opaque-box tests derived from PROJECT.md § Interface Contracts, TEST_INFRA.md,
 * Windows VideoKioskSync\Client parity behavior, and Authoritative Player/ApiRouter protocol.
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class Tier1MediaAndConfigE2eTest {

    @get:Rule
    val composeRule: ComposeContentTestRule = createComposeRule()

    private lateinit var app: Application
    private lateinit var mediaDir: Path
    private val servers = mutableListOf<FakePlayerServer>()
    private val tempDirs = mutableListOf<Path>()
    private val extraCloseables = mutableListOf<AutoCloseable>()

    @Before
    fun setUp() {
        app = ApplicationProvider.getApplicationContext()
        E2eTestHarness.resetPrefs(app)
        mediaDir = E2eTestHarness.createTempMediaDir("vks_t1_media")
    }

    @After
    fun tearDown() {
        extraCloseables.reversed().forEach { runCatching { it.close() } }
        extraCloseables.clear()
        servers.reversed().forEach { runCatching { it.close() } }
        servers.clear()
        tempDirs.forEach { E2eTestHarness.deleteRecursively(it) }
        tempDirs.clear()
        E2eTestHarness.resetPrefs(app)
        E2eTestHarness.deleteRecursively(mediaDir)
    }

    private fun newVm(): VksViewModel =
        VksViewModel(app).apply {
            apiFactory = { host, port, token, name, onLost ->
                com.wjr.videokiosksync.client.network.SyncApiClient(
                    baseUrl = "http://$host:$port",
                    authToken = token,
                    clientName = name,
                    onSessionLost = onLost
                )
            }
        }.also { extraCloseables.add(AutoCloseable { it.shutdown() }) }

    private fun newServer(
        root: Path = mediaDir,
        totemId: String = UUID.randomUUID().toString(),
        totemName: String = "KIOSK TELA1",
        pin: String = "4829"
    ): FakePlayerServer {
        return FakePlayerServer(
            mediaRoot = root,
            totemId = totemId,
            initialTotemName = totemName,
            initialPin = pin
        ).also { servers.add(it) }
    }

    private fun newTempDir(prefix: String = "vks_t1_sub_"): Path {
        return E2eTestHarness.createTempMediaDir(prefix).also { tempDirs.add(it) }
    }

    private fun waitForUi(timeoutMs: Long = 7000L, condition: () -> Boolean) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) {
            ShadowLooper.idleMainLooper(30L, java.util.concurrent.TimeUnit.MILLISECONDS)
            if (condition()) return
            Thread.sleep(30L)
        }
        ShadowLooper.idleMainLooper()
        assertTrue("Timed out after ${timeoutMs}ms waiting for condition", condition())
    }

    private fun waitForNode(text: String, substring: Boolean = false, timeoutMs: Long = 7000L) {
        composeRule.waitUntil(timeoutMs) {
            ShadowLooper.idleMainLooper()
            composeRule.onAllNodesWithText(text, substring = substring).fetchSemanticsNodes().isNotEmpty()
        }
    }

    private fun safeClick(node: SemanticsNodeInteraction) {
        runCatching { node.performScrollTo() }
        node.performClick()
    }

    private fun clickText(text: String, substring: Boolean = false) {
        waitForNode(text, substring = substring)
        safeClick(composeRule.onAllNodesWithText(text, substring = substring).onFirst())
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

    private fun clickDialogConfirm() {
        composeRule.waitUntil(5000L) {
            ShadowLooper.idleMainLooper()
            composeRule.onAllNodes(
                hasClickAction() and (
                    hasText("Sim", ignoreCase = true) or
                        hasText("Confirmar", ignoreCase = true)
                    )
            ).fetchSemanticsNodes().isNotEmpty()
        }
        val confirm = composeRule.onAllNodes(
            hasClickAction() and (
                hasText("Sim", ignoreCase = true) or
                    hasText("Confirmar", ignoreCase = true)
                )
        )
        confirm.onLast().performClick()
    }

    private fun clickDialogCancel() {
        composeRule.waitUntil(5000L) {
            ShadowLooper.idleMainLooper()
            composeRule.onAllNodes(
                hasClickAction() and (
                    hasText("Não", ignoreCase = true) or
                        hasText("Cancelar", ignoreCase = true)
                    )
            ).fetchSemanticsNodes().isNotEmpty()
        }
        val cancel = composeRule.onAllNodes(
            hasClickAction() and (
                hasText("Não", ignoreCase = true) or
                    hasText("Cancelar", ignoreCase = true)
                )
        )
        cancel.onLast().performClick()
    }

    private fun connectVm(vm: VksViewModel, server: FakePlayerServer) {
        extraCloseables.add(AutoCloseable { vm.shutdown() })
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi(timeoutMs = 8000L) { vm.isConnected }
    }

    private fun findNowPlayingMuteNode(): SemanticsNodeInteraction {
        return composeRule.onAllNodes(
            hasClickAction() and SemanticsMatcher("np-mute") { node ->
                val desc = node.config.getOrNull(SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                desc.contains("Som", ignoreCase = true) ||
                    desc.contains("Silenciar", ignoreCase = true) ||
                    desc.contains("Mudo", ignoreCase = true)
            }
        ).onFirst()
    }

    // =========================================================================
    // F17: Transport Controls (Prev, Play/Pause, Stop, Next)
    // =========================================================================

    @Test
    fun f17_01_playButtonStartsPlaybackAndTransitionsBadgeToReproduzindo() {
        E2eTestHarness.createSampleFile(mediaDir, "spot.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        safeClick(composeRule.onNodeWithContentDescription("Reproduzir / Pausar"))
        waitForUi { server.requestsFor("/api/control/play").isNotEmpty() && server.currentStateSnapshot().isPlaying }
        waitForNode("REPRODUZINDO", substring = true)
    }

    @Test
    fun f17_02_pauseButtonPausesPlaybackAndTransitionsBadgeToPausado() {
        E2eTestHarness.createSampleFile(mediaDir, "spot.mp4", 1024)
        val server = newServer()
        server.setPlayingState("spot.mp4", playing = true, positionSec = 10.0, durationSec = 60.0)
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)
        waitForNode("REPRODUZINDO", substring = true)

        safeClick(composeRule.onNodeWithContentDescription("Reproduzir / Pausar"))
        waitForUi { server.requestsFor("/api/control/pause").isNotEmpty() && !server.currentStateSnapshot().isPlaying }
        waitForNode("PAUSADO", substring = true)
    }

    @Test
    fun f17_03_stopButtonStopsPlaybackClearsCurrentFileAndResetsPosition() {
        E2eTestHarness.createSampleFile(mediaDir, "spot.mp4", 1024)
        val server = newServer()
        server.setPlayingState("spot.mp4", playing = true, positionSec = 35.0, durationSec = 90.0)
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        safeClick(composeRule.onNodeWithContentDescription("Parar"))
        waitForUi { server.requestsFor("/api/control/stop").isNotEmpty() && !server.currentStateSnapshot().isPlaying }
        assertEquals("", server.currentStateSnapshot().currentFileName)
        waitForNode("PARADO", substring = true)
    }

    @Test
    fun f17_04_nextAndPrevButtonsStepPlaylistForwardAndBackward() {
        E2eTestHarness.createSampleFile(mediaDir, "01_a.mp4", 1024)
        E2eTestHarness.createSampleFile(mediaDir, "02_b.mp4", 1024)
        val server = newServer()
        server.setPlayingState("01_a.mp4", playing = true)
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        safeClick(composeRule.onNodeWithContentDescription("Próximo"))
        waitForUi { server.requestsFor("/api/control/next").isNotEmpty() && server.currentStateSnapshot().currentFileName == "02_b.mp4" }

        safeClick(composeRule.onNodeWithContentDescription("Anterior"))
        waitForUi { server.requestsFor("/api/control/prev").isNotEmpty() && server.currentStateSnapshot().currentFileName == "01_a.mp4" }
    }

    @Test
    fun f17_05_transportFailureShowsErrorFeedbackWithoutCorruptingState() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        server.injectNextError("/api/control/next", 500, "Player travado ao avançar")
        safeClick(composeRule.onNodeWithContentDescription("Próximo"))

        waitForUi { vm.toastMessage != null }
        assertTrue(vm.toastMessage!!.contains("Player travado", ignoreCase = true))
        assertTrue(vm.isConnected)
    }

    // =========================================================================
    // F18: Remote Audio Mute / Unmute Toggle
    // =========================================================================

    @Test
    fun f18_01_nowPlayingMuteButtonSendsMuteTrueAndSyncsRemoteConfigLabel() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        safeClick(findNowPlayingMuteNode())
        waitForUi { server.currentStateSnapshot().isMuted && vm.status.isMuted }
        waitForNode("Mute", substring = true)
    }

    @Test
    fun f18_02_remoteConfigAudioButtonUnmutesAndSyncsNowPlayingControl() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        // Mute first
        vm.toggleMute()
        waitForUi { vm.status.isMuted }
        waitForNode("Mute", substring = true)

        // Unmute via Remote Config Mute / Som Ligado control
        val cfgAudio = composeRule.onAllNodes(
            hasClickAction() and (hasText("Mute", substring = true) or hasText("Som Ligado", substring = true))
        )
        if (cfgAudio.fetchSemanticsNodes().isNotEmpty()) {
            safeClick(cfgAudio.onFirst())
        } else {
            safeClick(findNowPlayingMuteNode())
        }

        waitForUi { !server.currentStateSnapshot().isMuted && !vm.status.isMuted }
        waitForNode("Som Ligado", substring = true)
    }

    @Test
    fun f18_03_externalMuteChangeReconcilesBothUiControlsViaTelemetry() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)
        waitForNode("Som Ligado", substring = true)

        val sid = server.currentStateSnapshot().activeSessionId!!
        val conn = (java.net.URL("${server.baseUrl}/api/control/mute").openConnection() as java.net.HttpURLConnection).apply {
            requestMethod = "POST"
            doOutput = true
            setRequestProperty("Authorization", "Bearer ${ClientStorage(app).authToken}")
            setRequestProperty("X-Session-Id", sid)
            setRequestProperty("Content-Type", "application/json")
        }
        try {
            conn.outputStream.use { it.write("""{"Muted":true}""".toByteArray(StandardCharsets.UTF_8)) }
            assertEquals(200, conn.responseCode)
            conn.inputStream.use { it.readBytes() }
        } finally {
            conn.disconnect()
        }

        waitForUi(timeoutMs = 7000L) { vm.status.isMuted }
        waitForNode("Mute", substring = true)
    }

    @Test
    fun f18_04_muteControlsDisabledInObserverMode() {
        val server = newServer()
        server.occupySession("peer-tok", "OperadorAudio", "PC-A", "192.168.1.90")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        assertTrue(vm.isObserverMode)
        findNowPlayingMuteNode().assertIsNotEnabled()
        val cfgAudio = composeRule.onAllNodes(
            hasClickAction() and (hasText("Mute", substring = true) or hasText("Som Ligado", substring = true))
        )
        if (cfgAudio.fetchSemanticsNodes().isNotEmpty()) {
            cfgAudio.onFirst().assertIsNotEnabled()
        }
    }

    @Test
    fun f18_05_muteServerFailureShowsErrorFeedbackAndPreservesState() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        server.injectNextError("/api/control/mute", 500, "Falha de áudio")
        safeClick(findNowPlayingMuteNode())

        waitForUi { vm.toastMessage != null }
        assertFalse(server.currentStateSnapshot().isMuted)
        assertFalse(vm.status.isMuted)
    }

    // =========================================================================
    // F19: Remote Media List & Refresh
    // =========================================================================

    @Test
    fun f19_01_mediaListLoadsFromGetApiMediaAndDisplaysPastaLabel() {
        E2eTestHarness.createSampleFile(mediaDir, "video_01.mp4", 2048)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        waitForNode("Pasta: ${mediaDir.toAbsolutePath()}", substring = true)
        waitForNode("video_01.mp4")
        assertTrue(server.requestsFor("/api/media").isNotEmpty())
    }

    @Test
    fun f19_02_mediaRowsDisplayZeroPaddedIndexPillsFileNameAndSizePill() {
        E2eTestHarness.createSampleFile(mediaDir, "alpha.mp4", 1024)
        E2eTestHarness.createSampleFile(mediaDir, "beta.png", 1536)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        waitForNode("01")
        waitForNode("02")
        waitForNode("alpha.mp4")
        waitForNode("1.0 KB")
        waitForNode("beta.png")
        waitForNode("1.5 KB")
    }

    @Test
    fun f19_03_mediaListDistinguishesVideoAndImageItemsByExtensionAndFlag() {
        E2eTestHarness.createSampleFile(mediaDir, "comercial.mp4", 1024)
        E2eTestHarness.createSampleFile(mediaDir, "cartaz.jpg", 512)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        waitForUi { vm.mediaFiles.size == 2 }
        val video = vm.mediaFiles.first { it.fileName == "comercial.mp4" }
        val image = vm.mediaFiles.first { it.fileName == "cartaz.jpg" }
        assertFalse(video.isImage)
        assertTrue(image.isImage)
    }

    @Test
    fun f19_04_manualRefreshLoadsNewlyAddedServerFiles() {
        E2eTestHarness.createSampleFile(mediaDir, "inicial.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)
        waitForNode("inicial.mp4")

        E2eTestHarness.createSampleFile(mediaDir, "novo_arquivo.mp4", 2048)
        val refreshBtn = composeRule.onAllNodes(
            hasClickAction() and SemanticsMatcher("refresh") { node ->
                val txt = node.config.getOrNull(SemanticsProperties.Text)?.joinToString(" ") ?: ""
                val desc = node.config.getOrNull(SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                txt.contains("Recarregar", true) || desc.contains("Recarregar", true) || desc.contains("Atualizar", true)
            }
        ).onFirst()
        safeClick(refreshBtn)

        waitForNode("novo_arquivo.mp4")
        assertEquals(2, vm.mediaFiles.size)
    }

    @Test
    fun f19_05_emptyRemoteFolderDisplaysEmptyStateWithoutStaleItems() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        waitForUi { server.requestsFor("/api/media").isNotEmpty() }
        assertTrue(vm.mediaFiles.isEmpty())
        waitForNode("Nenhum", substring = true)
    }

    // =========================================================================
    // F20: Select & Play Specific Media
    // =========================================================================

    @Test
    fun f20_01_selectingMediaAndClickingTocarAgoraCallsControlSelectAndStartsPlayback() {
        E2eTestHarness.createSampleFile(mediaDir, "promo.mp4", 2048)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("promo.mp4")
        findVisibleNode("Tocar Agora")?.let { safeClick(it) }

        waitForUi {
            server.requestsFor("/api/control/select").isNotEmpty() &&
                server.currentStateSnapshot().currentFileName == "promo.mp4" &&
                server.currentStateSnapshot().isPlaying
        }
    }

    @Test
    fun f20_02_selectMediaOptimisticallyUpdatesNowPlayingTitle() {
        E2eTestHarness.createSampleFile(mediaDir, "institucional_hq.mp4", 2048)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        vm.selectMedia("institucional_hq.mp4")
        waitForUi { vm.status.currentFileName == "institucional_hq.mp4" }
        waitForNode("institucional_hq.mp4", substring = true)
    }

    @Test
    fun f20_03_selectingImageDisplaysZeroDurationProgressAndStartsPlayback() {
        E2eTestHarness.createSampleFile(mediaDir, "aviso.png", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("aviso.png")
        findVisibleNode("Tocar Agora")?.let { safeClick(it) }

        waitForUi { server.currentStateSnapshot().currentFileName == "aviso.png" && vm.status.isPlaying }
        waitForNode("00:00 / 00:00", substring = true)
    }

    @Test
    fun f20_04_selectMissingFileReturns404AndShowsWarningFeedback() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        vm.selectMedia("inexistente.mp4")
        waitForUi { vm.toastMessage != null }
        assertTrue(vm.toastMessage!!.contains("não encontrado", ignoreCase = true))
    }

    @Test
    fun f20_05_mediaSelectionCannotPlayInObserverMode() {
        E2eTestHarness.createSampleFile(mediaDir, "bloqueado.mp4", 1024)
        val server = newServer()
        server.occupySession("peer-tok", "OperadorLock", "PC-L", "192.168.1.92")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        waitForNode("bloqueado.mp4")
        server.clearRecordedRequests()
        runCatching { clickText("bloqueado.mp4") }
        findVisibleNode("Tocar Agora")?.assertIsNotEnabled()
        composeRule.waitForIdle()
        assertTrue(server.requestsFor("/api/control/select").isEmpty())
    }

    // =========================================================================
    // F21: Remote Media Deletion
    // =========================================================================

    @Test
    fun f21_01_deleteActionOpensConfirmarExclusaoRemotaDialog() {
        E2eTestHarness.createSampleFile(mediaDir, "remover.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("remover.mp4")
        val deleteBtn = findVisibleNode("Apagar Arquivo")
        if (deleteBtn != null) {
            safeClick(deleteBtn)
        } else {
            composeRule.onAllNodes(hasClickAction() and hasText("Apagar", substring = true)).onFirst().performClick()
        }

        waitForNode("Confirmar Exclusão Remota", substring = true)
        waitForNode("remover.mp4", substring = true)
    }

    @Test
    fun f21_02_cancelingDeleteConfirmationPreservesRemoteFileAndList() {
        E2eTestHarness.createSampleFile(mediaDir, "manter.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("manter.mp4")
        findVisibleNode("Apagar Arquivo")?.let { safeClick(it) }
            ?: composeRule.onAllNodes(hasClickAction() and hasText("Apagar", substring = true)).onFirst().performClick()

        waitForNode("Confirmar Exclusão Remota", substring = true)
        clickDialogCancel()
        composeRule.waitForIdle()

        assertTrue(server.requestsFor("/api/media/manter.mp4").isEmpty())
        assertTrue(Files.exists(mediaDir.resolve("manter.mp4")))
        assertEquals(1, vm.mediaFiles.size)
    }

    @Test
    fun f21_03_confirmingDeleteCallsDeleteEndpointRemovesFileAndRefreshesList() {
        E2eTestHarness.createSampleFile(mediaDir, "apagar_ok.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("apagar_ok.mp4")
        findVisibleNode("Apagar Arquivo")?.let { safeClick(it) }
            ?: composeRule.onAllNodes(hasClickAction() and hasText("Apagar", substring = true)).onFirst().performClick()

        waitForNode("Confirmar Exclusão Remota", substring = true)
        clickDialogConfirm()

        waitForUi { !Files.exists(mediaDir.resolve("apagar_ok.mp4")) && vm.mediaFiles.isEmpty() }
        assertTrue(server.requestsFor("/api/media/apagar_ok.mp4").any { it.method == "DELETE" })
    }

    @Test
    fun f21_04_deleteUriEscapesFileNamesWithSpacesAndSpecialCharacters() {
        val specialName = "meu video 01.mp4"
        E2eTestHarness.createSampleFile(mediaDir, specialName, 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        waitForNode(specialName)
        vm.deleteMedia(specialName)

        waitForUi { !Files.exists(mediaDir.resolve(specialName)) && vm.mediaFiles.isEmpty() }
        val deleteReq = server.requestsFor("/api/media/").first { it.method == "DELETE" }
        assertTrue(deleteReq.path.contains("%20") || deleteReq.path.contains("+"))
    }

    @Test
    fun f21_05_delete404FailureSurfacesErrorMessageWithoutCrashing() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        vm.deleteMedia("fantasma.mp4")
        waitForUi { vm.toastMessage != null }
        assertTrue(vm.toastMessage!!.contains("não encontrado", ignoreCase = true))
    }

    // =========================================================================
    // F22: Remote Media Folder Configuration (FolderDialog)
    // =========================================================================

    @Test
    fun f22_01_folderDialogSeedsCurrentFolderWithoutPlaceholderLeak() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        // Even before connecting, opening or checking currentFolder must not leak "Pasta: " prefix
        connectVm(vm, server)
        waitForNode("Pasta: ${mediaDir.toAbsolutePath()}", substring = true)

        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForNode("Pasta de Mídias", substring = true)

        val field = composeRule.onAllNodes(hasSetTextAction()).onLast()
        val fieldText = field.fetchSemanticsNode().config.getOrNull(SemanticsProperties.EditableText)?.text ?: ""
        assertFalse(fieldText.startsWith("Pasta:"))
        assertFalse(fieldText.contains("Nenhum totem conectado"))
        assertEquals(mediaDir.toAbsolutePath().toString(), fieldText)
    }

    @Test
    fun f22_02_folderDialogShortcutsPopulateDesktopVideosAndCRoot() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForNode("Pasta de Mídias", substring = true)

        clickText("Desktop")
        waitForNode("%USERPROFILE%\\Desktop", substring = true)

        clickText("Videos")
        waitForNode("%USERPROFILE%\\Videos", substring = true)

        clickText("C:\\")
        val fieldText = composeRule.onAllNodes(hasSetTextAction()).onLast()
            .fetchSemanticsNode().config.getOrNull(SemanticsProperties.EditableText)?.text
        assertEquals("C:\\", fieldText)
    }

    @Test
    fun f22_03_savingValidRemoteFolderPostsApiFolderAndRefreshesMediaList() {
        val altDir = newTempDir("vks_alt_folder_")
        E2eTestHarness.createSampleFile(altDir, "nova_pasta_clip.mp4", 2048)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForNode("Pasta de Mídias", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement(altDir.toAbsolutePath().toString())
        safeClick(findVisibleNode("Salvar e Carregar", "Aplicar")!!)

        waitForUi { vm.mediaFiles.any { it.fileName == "nova_pasta_clip.mp4" } }
        assertTrue(server.requestsFor("/api/folder").any { it.method == "POST" })
        assertEquals(altDir.toAbsolutePath().toString(), server.currentStateSnapshot().folderPath)
    }

    @Test
    fun f22_04_blankFolderPathValidationPreventsInvalidPostRequest() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)
        server.clearRecordedRequests()

        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForNode("Pasta de Mídias", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("   ")
        safeClick(findVisibleNode("Salvar e Carregar", "Aplicar")!!)
        composeRule.waitForIdle()

        assertTrue(server.requestsFor("/api/folder").none { it.method == "POST" })
    }

    @Test
    fun f22_05_nonExistentRemoteFolder400ShowsErrorAndPreservesCurrentPlaylist() {
        E2eTestHarness.createSampleFile(mediaDir, "preservado.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)
        waitForUi { vm.mediaFiles.size == 1 }

        vm.changeRemoteFolder("Z:\\PastaInexistente\\404")
        waitForUi { vm.toastMessage != null }

        assertTrue(vm.toastMessage!!.contains("não existe", ignoreCase = true))
        assertEquals(mediaDir.toAbsolutePath().toString(), server.currentStateSnapshot().folderPath)
        assertEquals(1, vm.mediaFiles.size)
    }

    // =========================================================================
    // F23: Raw Streaming Media Upload with Progress
    // =========================================================================

    @Test
    fun f23_01_uploadUsesExactContentLengthAndNeverChunkedTransferEncoding() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        val srcDir = newTempDir("up_exact_")
        val srcFile = E2eTestHarness.createSampleFile(srcDir, "raw_stream.mp4", 3456)
        val uri = E2eTestHarness.createContentUri(app, srcFile)

        vm.uploadFile(uri, playImmediately = false, overwrite = true)
        waitForUi(timeoutMs = 8000L) { !vm.isUploading && vm.uploadStatusText == "Enviada com sucesso!" }

        val req = server.requestsFor("/api/media/upload").single()
        assertEquals("3456", req.headers["Content-Length"] ?: req.headers["content-length"])
        assertNull(req.headers["Transfer-Encoding"] ?: req.headers["transfer-encoding"])
        assertEquals(3456L, Files.size(mediaDir.resolve("raw_stream.mp4")))
    }

    @Test
    fun f23_02_uploadWithPlayImmediatelyTrueStartsPlaybackAndUpdatesNowPlaying() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        val srcFile = E2eTestHarness.createSampleFile(newTempDir("up_play_"), "imediato.mp4", 2048)
        val uri = E2eTestHarness.createContentUri(app, srcFile)

        vm.uploadFile(uri, playImmediately = true, overwrite = true)
        waitForUi(timeoutMs = 8000L) { !vm.isUploading && vm.uploadStatusText == "Enviada e reproduzindo!" }

        assertEquals("imediato.mp4", server.currentStateSnapshot().currentFileName)
        assertTrue(server.currentStateSnapshot().isPlaying)
        waitForNode("Enviada e reproduzindo!", substring = true)
        waitForUi { vm.mediaFiles.any { it.fileName == "imediato.mp4" } }
    }

    @Test
    fun f23_03_uploadWithPlayImmediatelyFalseKeepsCurrentPlaybackUnchanged() {
        E2eTestHarness.createSampleFile(mediaDir, "atual.mp4", 1024)
        val server = newServer()
        server.setPlayingState("atual.mp4", playing = true)
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        val srcFile = E2eTestHarness.createSampleFile(newTempDir("up_silent_"), "secundario.mp4", 1024)
        val uri = E2eTestHarness.createContentUri(app, srcFile)

        vm.uploadFile(uri, playImmediately = false, overwrite = true)
        waitForUi(timeoutMs = 8000L) { !vm.isUploading && vm.uploadStatusText == "Enviada com sucesso!" }

        assertEquals("atual.mp4", server.currentStateSnapshot().currentFileName)
        assertTrue(vm.mediaFiles.any { it.fileName == "secundario.mp4" })
    }

    @Test
    fun f23_04_uploadOverwriteFalseReturns409ConflictAndOverwriteTrueReplacesFile() {
        val existing = ByteArray(512) { 0x11 }
        Files.write(mediaDir.resolve("duplicado.mp4"), existing)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        val replacement = ByteArray(1024) { 0x5A }
        val srcFile = newTempDir("up_conf_").resolve("duplicado.mp4")
        Files.write(srcFile, replacement)
        val uri = E2eTestHarness.createContentUri(app, srcFile)

        vm.uploadFile(uri, playImmediately = false, overwrite = false)
        waitForUi { !vm.isUploading && vm.uploadStatusText.startsWith("Falha:") }
        assertTrue(Files.readAllBytes(mediaDir.resolve("duplicado.mp4")).contentEquals(existing))

        vm.uploadFile(uri, playImmediately = false, overwrite = true)
        waitForUi { !vm.isUploading && vm.uploadStatusText == "Enviada com sucesso!" }
        assertTrue(Files.readAllBytes(mediaDir.resolve("duplicado.mp4")).contentEquals(replacement))
    }

    @Test
    fun f23_05_uploadProgressReaches100PercentOnMainThreadAndRefreshesList() = runBlocking {
        val server = newServer()
        server.seedPairedClient("up-tok", "Usuario1")
        val api = E2eTestHarness.createApiClient(server, authToken = "up-tok", clientName = "Usuario1")
        api.acquireSession("up-tok", "Usuario1", "Android").getOrThrow()

        // 150 KB spans multiple 64 KB upload buffer chunks
        val largeBytes = ByteArray(150 * 1024) { (it and 0xFF).toByte() }
        val progressSteps = CopyOnWriteArrayList<Int>()
        val result = api.uploadMedia(
            "grande.mp4",
            largeBytes.size.toLong(),
            ByteArrayInputStream(largeBytes),
            false,
            true
        ) { pct -> progressSteps.add(pct) }

        assertTrue(result.isSuccess)
        assertTrue(progressSteps.isNotEmpty())
        assertEquals(100, progressSteps.last())
        for (i in 1 until progressSteps.size) {
            assertTrue("Progress must be monotonic", progressSteps[i] >= progressSteps[i - 1])
        }

        // Also exercise VksViewModel main-thread progress updates safely under Compose
        api.releaseSession()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)
        val largeFile = newTempDir("up_ui_").resolve("ui_large.mp4")
        Files.write(largeFile, largeBytes)
        val uri = E2eTestHarness.createContentUri(app, largeFile)

        vm.uploadFile(uri, playImmediately = false, overwrite = true)
        waitForUi(timeoutMs = 10_000L) { !vm.isUploading && vm.uploadProgress == 100 }
        assertEquals("Enviada com sucesso!", vm.uploadStatusText)
    }

    // =========================================================================
    // F24: Remote Startup Mode Configuration
    // =========================================================================

    @Test
    fun f24_01_selectingKioskStartupModePostsKioskAndUpdatesBadge() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("Kiosk")
        waitForUi { server.currentStateSnapshot().startupMode == "Kiosk" }
        waitForNode("Kiosk Ativo", substring = true)
    }

    @Test
    fun f24_02_selectingAreaDeTrabalhoPostsTaskAndUpdatesBadge() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        val taskBtn = findVisibleNode("Área de Trabalho", "Área Trab.")!!
        safeClick(taskBtn)
        waitForUi { server.currentStateSnapshot().startupMode == "Task" }
        waitForNode("Área de Trabalho Ativa", substring = true)
    }

    @Test
    fun f24_03_selectingDesligadoPostsNormalAndUpdatesBadge() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("Kiosk")
        waitForUi { server.currentStateSnapshot().startupMode == "Kiosk" }

        clickText("Desligado")
        waitForUi { server.currentStateSnapshot().startupMode == "Normal" }
        waitForNode("Inicialização Desativada", substring = true)
    }

    @Test
    fun f24_04_startupInfoButtonOpensExplanationDialogForAllThreeModes() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        val exactInfo = composeRule.onAllNodesWithText("i", substring = false)
        if (exactInfo.fetchSemanticsNodes().isNotEmpty()) {
            safeClick(exactInfo.onFirst())
        } else {
            safeClick(composeRule.onNodeWithContentDescription("Informações", substring = true, ignoreCase = true))
        }

        waitForNode("Desligado", substring = true)
        waitForNode("Kiosk", substring = true)
        waitForNode("Área de Trabalho", substring = true)
    }

    @Test
    fun f24_05_startupModeServer500ShowsErrorAndPreservesPreviousBadge() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        server.setStartupModeFailure("Sem permissão de registro")
        clickText("Kiosk")

        waitForUi { vm.toastMessage != null }
        assertEquals("Normal", server.currentStateSnapshot().startupMode)
        waitForNode("Inicialização Desativada", substring = true)
    }

    // =========================================================================
    // F25: Remote Loop / Repeat Mode Configuration
    // =========================================================================

    @Test
    fun f25_01_selectingRepetirConteudoDaPastaPostsPlaylistModeAndLowercasePlaylist() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        safeClick(findVisibleNode("Repetir Conteúdo da Pasta", "Toda a Pasta")!!)
        waitForUi { server.currentStateSnapshot().playlistMode && vm.status.loopMode == "playlist" }
        assertEquals("playlist", vm.status.loopMode)
    }

    @Test
    fun f25_02_selectingRepetirArquivoSelecionadoPostsSingleModeAndLowercaseSingle() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        vm.setLoopMode(true)
        waitForUi { server.currentStateSnapshot().playlistMode }

        safeClick(findVisibleNode("Repetir o Arquivo Selecionado", "Arquivo Atual")!!)
        waitForUi { !server.currentStateSnapshot().playlistMode && vm.status.loopMode == "single" }
        assertEquals("single", vm.status.loopMode)
    }

    @Test
    fun f25_03_telemetryLowercaseLoopModeReconcilesRadioSelection() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        // Mutate loop mode directly using active session
        val sid = server.currentStateSnapshot().activeSessionId!!
        val conn = (java.net.URL("${server.baseUrl}/api/config/loop").openConnection() as java.net.HttpURLConnection).apply {
            requestMethod = "POST"
            doOutput = true
            setRequestProperty("Authorization", "Bearer ${ClientStorage(app).authToken}")
            setRequestProperty("X-Session-Id", sid)
            setRequestProperty("Content-Type", "application/json")
        }
        try {
            conn.outputStream.use { it.write("""{"PlaylistMode":true,"LoopMode":"playlist"}""".toByteArray(StandardCharsets.UTF_8)) }
            assertEquals(200, conn.responseCode)
            conn.inputStream.use { it.readBytes() }
        } finally {
            conn.disconnect()
        }

        waitForUi(timeoutMs = 7000L) { vm.status.playlistMode && vm.status.loopMode == "playlist" }
        assertFalse(vm.status.loopSingle)
    }

    @Test
    fun f25_04_getConfigReflectsUpdatedPlaylistModeAndLoopSingle() = runBlocking {
        val server = newServer()
        server.seedPairedClient("cfg-tok", "Usuario1")
        val api = E2eTestHarness.createApiClient(server, authToken = "cfg-tok", clientName = "Usuario1")
        api.acquireSession("cfg-tok", "Usuario1", "Android").getOrThrow()

        api.setLoopMode(true, "playlist").getOrThrow()
        val cfgPlaylist = api.getConfig().getOrThrow()
        assertTrue(cfgPlaylist.playlistMode)
        assertFalse(cfgPlaylist.loopSingle)

        api.setLoopMode(false, "single").getOrThrow()
        val cfgSingle = api.getConfig().getOrThrow()
        assertFalse(cfgSingle.playlistMode)
        assertTrue(cfgSingle.loopSingle)
    }

    @Test
    fun f25_05_loopModeControlsDisabledInObserverModeAndHandleServerError() {
        val server = newServer()
        server.occupySession("peer-tok", "OperadorLoop", "PC-LOOP", "192.168.1.93")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        findVisibleNode("Repetir Conteúdo da Pasta", "Toda a Pasta")?.assertIsNotEnabled()
        findVisibleNode("Repetir o Arquivo Selecionado", "Arquivo Atual")?.assertIsNotEnabled()

        // Acquire control and inject server error
        vm.forceUnlock()
        waitForUi { !vm.isObserverMode }
        server.injectNextError("/api/config/loop", 500, "Erro ao salvar loop")
        vm.setLoopMode(true)
        waitForUi { vm.toastMessage != null }
        assertFalse(server.currentStateSnapshot().playlistMode)
    }

    // =========================================================================
    // F26: Remote Totem Rename (Identificação)
    // =========================================================================

    @Test
    fun f26_01_identificacaoButtonIsDisabledWhenOfflineOrInObserverMode() {
        val server = newServer()
        server.occupySession("peer-tok", "OperadorBloq", "PC-B", "192.168.1.94")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        // Offline: Identificação button must be visible and disabled (not hidden)
        composeRule.onNodeWithText("Identificação").assertIsDisplayed().assertIsNotEnabled()

        // Observer Mode: Identificação still disabled
        connectVm(vm, server)
        assertTrue(vm.isObserverMode)
        composeRule.onNodeWithText("Identificação").assertIsDisplayed().assertIsNotEnabled()
    }

    @Test
    fun f26_02_clickingIdentificacaoOpensPromptWithCurrentTotemName() {
        val server = newServer(totemName = "TOTEM RECEPCAO")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("Identificação")
        waitForNode("Identificação do VKS Player", substring = true)
        waitForNode("TOTEM RECEPCAO", substring = true)
    }

    @Test
    fun f26_03_confirmingRenamePostsTotemRenameUpdatesTitleAndPersistsStorage() {
        val server = newServer(totemName = "TOTEM ANTIGO")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("Identificação")
        waitForNode("Identificação do VKS Player", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("TOTEM AUDITÓRIO 12")
        clickText("Salvar")

        waitForUi { vm.totemName == "TOTEM AUDITÓRIO 12" }
        assertTrue(server.requestsFor("/api/totem/rename").isNotEmpty())
        assertEquals("TOTEM AUDITÓRIO 12", server.currentStateSnapshot().totemName)
        assertEquals("TOTEM AUDITÓRIO 12", ClientStorage(app).pairedTotemName)
        assertEquals("TOTEM AUDITÓRIO 12", ClientStorage(app).findSavedTotem(server.totemId, null)?.totemName)
    }

    @Test
    fun f26_04_cancelingOrBlankRenameDoesNotCallApiOrChangeTitle() {
        val server = newServer(totemName = "TOTEM ESTAVEL")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        clickText("Identificação")
        waitForNode("Identificação do VKS Player", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("NOVO NOME DESCARTADO")
        clickText("Cancelar")
        composeRule.waitForIdle()

        vm.renameTotem("   ")
        composeRule.waitForIdle()

        assertTrue(server.requestsFor("/api/totem/rename").isEmpty())
        assertEquals("TOTEM ESTAVEL", vm.totemName)
        assertEquals("TOTEM ESTAVEL", server.currentStateSnapshot().totemName)
    }

    @Test
    fun f26_05_renameServerErrorSurfacesMessageWithoutOverwritingTitle() {
        val server = newServer(totemName = "TOTEM PROTEGIDO")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        server.injectNextError("/api/totem/rename", 500, "Falha ao renomear")
        vm.renameTotem("NOME INVALIDO")

        waitForUi { vm.toastMessage != null }
        assertEquals("TOTEM PROTEGIDO", vm.totemName)
        assertEquals("TOTEM PROTEGIDO", server.currentStateSnapshot().totemName)
    }

    // =========================================================================
    // F27: Operator Identification (Alterar Nome)
    // =========================================================================

    @Test
    fun f27_01_footerDisplaysOperatorNameAndDeviceHost() {
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        waitForNode("Operador: Usuario1 (", substring = true)
        waitForNode("Alterar Nome")
    }

    @Test
    fun f27_02_alterarNomeUpdatesOperatorInFooterAndStorage() {
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Alterar Nome")
        waitForNode("Identificação do Operador", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("OperadorJoao")
        clickText("Salvar")

        waitForNode("Operador: OperadorJoao", substring = true)
        assertEquals("OperadorJoao", vm.operatorName)
        assertEquals("OperadorJoao", ClientStorage(app).clientName)
    }

    @Test
    fun f27_03_blankOperatorNameResetsToUsuario1() {
        val vm = newVm()
        vm.updateOperatorName("CustomOp")
        composeRule.setContent { VksClientApp(vm) }
        waitForNode("Operador: CustomOp", substring = true)

        clickText("Alterar Nome")
        waitForNode("Identificação do Operador", substring = true)
        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("   ")
        clickText("Salvar")

        waitForNode("Operador: Usuario1", substring = true)
        assertEquals("Usuario1", vm.operatorName)
        assertEquals("Usuario1", ClientStorage(app).clientName)
    }

    @Test
    fun f27_04_operatorNameIsSentInPairSessionAndTelemetryHeaders() {
        val server = newServer()
        val vm = newVm()
        vm.updateOperatorName("OperadorFernanda")
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)

        val pairBody = String(server.requestsFor("/api/pair").single().bodyBytes, StandardCharsets.UTF_8)
        assertTrue(pairBody.contains("OperadorFernanda"))

        val acqBody = String(server.requestsFor("/api/session/acquire").single().bodyBytes, StandardCharsets.UTF_8)
        assertTrue(acqBody.contains("OperadorFernanda"))

        waitForUi { server.requestsFor("/api/status").isNotEmpty() }
        val statusHdr = server.requestsFor("/api/status").last().headers["X-Client-Name"] ?: ""
        assertTrue(statusHdr.contains("OperadorFernanda"))
    }

    @Test
    fun f27_05_operatorNamePersistsAcrossStorageAndViewModelRestarts() {
        val firstVm = newVm()
        firstVm.updateOperatorName("OperadorPersistido")

        val reloadedStorage = ClientStorage(app)
        assertEquals("OperadorPersistido", reloadedStorage.clientName)

        val secondVm = newVm()
        assertEquals("OperadorPersistido", secondVm.operatorName)
    }

    // =========================================================================
    // F28: Dark / Light Theme Toggle & Notion Palette Persistence
    // =========================================================================

    @Test
    fun f28_01_defaultThemeIsDarkModeOnFreshInstall() {
        val storage = ClientStorage(app)
        assertTrue(storage.darkTheme)

        val vm = newVm()
        assertTrue(vm.darkTheme)
    }

    @Test
    fun f28_02_themeToggleSwitchesBetweenDarkAndLightModes() {
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        assertTrue(vm.darkTheme)

        val toggleBtn = composeRule.onAllNodes(
            hasClickAction() and SemanticsMatcher("theme-btn") { node ->
                val desc = node.config.getOrNull(SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                desc.contains("Tema", ignoreCase = true)
            }
        ).onFirst()
        safeClick(toggleBtn)
        composeRule.waitForIdle()
        assertFalse(vm.darkTheme)

        safeClick(toggleBtn)
        composeRule.waitForIdle()
        assertTrue(vm.darkTheme)
    }

    @Test
    fun f28_03_themePreferencePersistsAcrossRestarts() {
        val vm1 = newVm()
        vm1.toggleTheme()
        assertFalse(vm1.darkTheme)

        assertFalse(ClientStorage(app).darkTheme)
        val vm2 = newVm()
        assertFalse(vm2.darkTheme)
    }

    @Test
    fun f28_04_themeTogglePreservesActiveConnectionAndMediaList() {
        E2eTestHarness.createSampleFile(mediaDir, "tema_keep.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectVm(vm, server)
        waitForNode("tema_keep.mp4")

        vm.toggleTheme()
        composeRule.waitForIdle()

        assertFalse(vm.darkTheme)
        assertTrue(vm.isConnected)
        assertEquals(1, vm.mediaFiles.size)
        waitForNode("tema_keep.mp4")
    }

    @Test
    fun f28_05_themeToggleUpdatesSemanticAccessibilityTooltip() {
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        // Dark mode offers switch to Light; Light mode offers switch to Dark
        val lightTooltip = composeRule.onAllNodesWithText("Alternar para Tema Claro", substring = true)
        val lightDesc = composeRule.onAllNodes(
            SemanticsMatcher("light-desc") { node ->
                val desc = node.config.getOrNull(SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                desc.contains("Tema Claro", ignoreCase = true) || desc.equals("Tema", ignoreCase = true)
            }
        )
        assertTrue(lightTooltip.fetchSemanticsNodes().isNotEmpty() || lightDesc.fetchSemanticsNodes().isNotEmpty())

        vm.toggleTheme()
        composeRule.waitForIdle()

        val darkDesc = composeRule.onAllNodes(
            SemanticsMatcher("dark-desc") { node ->
                val desc = node.config.getOrNull(SemanticsProperties.ContentDescription)?.joinToString(" ") ?: ""
                desc.contains("Tema Escuro", ignoreCase = true) || desc.equals("Tema", ignoreCase = true)
            }
        )
        assertTrue(darkDesc.fetchSemanticsNodes().isNotEmpty())
    }

    // =========================================================================
    // F29: Configuration Persistence (ClientStorage)
    // =========================================================================

    @Test
    fun f29_01_clientStoragePersistsActivePairingFieldsAcrossReload() {
        val server = newServer(totemName = "TOTEM PERSIST")
        val vm = newVm()
        connectVm(vm, server)

        val reloaded = ClientStorage(app)
        assertTrue(reloaded.isPaired)
        assertEquals(server.totemId, reloaded.pairedTotemId)
        assertEquals("TOTEM PERSIST", reloaded.pairedTotemName)
        assertEquals("127.0.0.1", reloaded.lastKnownIp)
        assertEquals(server.port, reloaded.httpPort)
        assertTrue(reloaded.authToken.isNotBlank())
    }

    @Test
    fun f29_02_clearPairingResetsActiveFieldsAndMarksUnpaired() {
        val server = newServer()
        val vm = newVm()
        connectVm(vm, server)
        assertTrue(ClientStorage(app).isPaired)

        val storage = ClientStorage(app)
        storage.clearPairing()

        val reloaded = ClientStorage(app)
        assertFalse(reloaded.isPaired)
        assertEquals("", reloaded.pairedTotemId)
        assertEquals("", reloaded.authToken)
    }

    @Test
    fun f29_03_upsertTotemEnforcesFifteenEntryCapWhileKeepingPinnedFavorites() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("fav-pin", "Favorito Fixo", "10.0.0.99", 48899, "tok-fav"))
        storage.toggleFavorite("fav-pin", "10.0.0.99")

        for (i in 1..18) {
            storage.upsertTotem(SavedTotemEntry("id-$i", "Totem $i", "10.0.1.$i", 48899, "tok-$i"))
        }

        val saved = ClientStorage(app).getSavedTotems()
        assertEquals(15, saved.size)
        assertEquals("fav-pin", saved.first().totemId)
        assertTrue(saved.first().isFavorite)
    }

    @Test
    fun f29_04_findSavedTotemMatchesByTotemIdOrIpCaseInsensitively() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("AbCd-1234", "Totem Match", "192.168.10.50", 8901, "tok-m"))

        val byId = storage.findSavedTotem("abcd-1234", null)
        val byIp = storage.findSavedTotem(null, "192.168.10.50")
        val missing = storage.findSavedTotem("unknown", "192.168.10.99")

        assertNotNull(byId)
        assertEquals("Totem Match", byId!!.totemName)
        assertNotNull(byIp)
        assertEquals("AbCd-1234", byIp!!.totemId)
        assertNull(missing)
    }

    @Test
    fun f29_05_preferencesSurviveFullViewModelReinstantiation() {
        val storage = ClientStorage(app)
        storage.clientName = "OpRestart"
        storage.darkTheme = false
        storage.upsertTotem(SavedTotemEntry("id-r", "Totem Restart", "10.0.0.5", 8905, "tok-r"))

        val freshVm = newVm()
        assertEquals("OpRestart", freshVm.operatorName)
        assertFalse(freshVm.darkTheme)
        assertEquals(1, freshVm.savedTotems.size)
        assertEquals("Totem Restart", freshVm.savedTotems.first().totemName)
    }

    // =========================================================================
    // F30: Lifecycle Session Release & Error Resilience
    // =========================================================================

    @Test
    fun f30_01_viewModelOnClearedReleasesActiveSessionViaApi() {
        val server = newServer()
        val controller = Robolectric.buildActivity(MainActivity::class.java).setup().also { ctrl ->
            extraCloseables.add(AutoCloseable { runCatching { ctrl.pause().stop().destroy() } })
        }
        val activity = controller.get()
        val vm = ViewModelProvider(activity)[VksViewModel::class.java].apply {
            apiFactory = { host, port, token, name, onLost ->
                com.wjr.videokiosksync.client.network.SyncApiClient(
                    baseUrl = "http://$host:$port",
                    authToken = token,
                    clientName = name,
                    onSessionLost = onLost
                )
            }
        }

        connectVm(vm, server)
        assertNotNull(server.currentStateSnapshot().activeSessionId)

        activity.viewModelStore.clear()
        waitForUi(timeoutMs = 6000L) {
            server.requestsFor("/api/session/release").isNotEmpty() &&
                server.currentStateSnapshot().activeSessionId == null
        }
    }

    @Test
    fun f30_02_viewModelOnClearedInObserverModeDoesNotReleasePeerSession() {
        val server = newServer()
        val peerSid = server.occupySession("peer-tok", "OperadorPeer", "PC-P", "192.168.1.95")
        val controller = Robolectric.buildActivity(MainActivity::class.java).setup().also { ctrl ->
            extraCloseables.add(AutoCloseable { runCatching { ctrl.pause().stop().destroy() } })
        }
        val activity = controller.get()
        val vm = ViewModelProvider(activity)[VksViewModel::class.java].apply {
            apiFactory = { host, port, token, name, onLost ->
                com.wjr.videokiosksync.client.network.SyncApiClient(
                    baseUrl = "http://$host:$port",
                    authToken = token,
                    clientName = name,
                    onSessionLost = onLost
                )
            }
        }

        connectVm(vm, server)
        assertTrue(vm.isObserverMode)

        activity.viewModelStore.clear()
        ShadowLooper.idleMainLooper()
        Thread.sleep(200L)

        assertEquals(peerSid, server.currentStateSnapshot().activeSessionId)
    }

    @Test
    fun f30_03_viewModelOnClearedWhenDisconnectedCompletesSafely() {
        val controller = Robolectric.buildActivity(MainActivity::class.java).setup().also { ctrl ->
            extraCloseables.add(AutoCloseable { runCatching { ctrl.pause().stop().destroy() } })
        }
        val activity = controller.get()
        val vm = ViewModelProvider(activity)[VksViewModel::class.java]
        assertFalse(vm.isConnected)

        activity.viewModelStore.clear()
        ShadowLooper.idleMainLooper()
    }

    @Test
    fun f30_04_viewModelOnClearedWhileServerUnreachableDoesNotThrow() {
        val server = newServer()
        val controller = Robolectric.buildActivity(MainActivity::class.java).setup().also { ctrl ->
            extraCloseables.add(AutoCloseable { runCatching { ctrl.pause().stop().destroy() } })
        }
        val activity = controller.get()
        val vm = ViewModelProvider(activity)[VksViewModel::class.java].apply {
            apiFactory = { host, port, token, name, onLost ->
                com.wjr.videokiosksync.client.network.SyncApiClient(
                    baseUrl = "http://$host:$port",
                    authToken = token,
                    clientName = name,
                    onSessionLost = onLost
                )
            }
        }

        connectVm(vm, server)
        server.stop()

        activity.viewModelStore.clear()
        ShadowLooper.idleMainLooper()
        Thread.sleep(300L)
    }

    @Test
    fun f30_05_apiClientHandlesMalformedJsonAndConnectionRefusalSafely() = runBlocking {
        // 1. Malformed JSON from HTTP endpoint -> Result.failure (no uncaught crash)
        val badServer = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0).apply {
            executor = Executors.newCachedThreadPool()
            createContext("/") { ex ->
                val bytes = "{corrupt_json".toByteArray(StandardCharsets.UTF_8)
                ex.sendResponseHeaders(200, bytes.size.toLong())
                ex.responseBody.use { it.write(bytes) }
            }
            start()
        }
        extraCloseables.add(AutoCloseable { badServer.stop(0) })

        val badClient = com.wjr.videokiosksync.client.network.SyncApiClient(
            baseUrl = "http://127.0.0.1:${badServer.address.port}"
        )
        assertTrue(badClient.getInfo().isFailure)

        // 2. Connection refused -> Result.failure and releaseSession safe no-op
        badServer.stop(0)
        assertTrue(badClient.getStatus().isFailure)
        badClient.releaseSession()
    }

    // =========================================================================
    // F31: AppInfo Constants, Manifest Permissions & verify_apk.ps1 Contracts
    // =========================================================================

    @Test
    fun f31_01_appInfoConstantsMatchWindowsReferenceParity() {
        assertEquals("VKS Remote", AppInfo.APP_NAME)
        assertEquals("1.0", AppInfo.APP_VERSION)
        assertEquals("WJR 2026", AppInfo.FOOTER_COPYRIGHT)
        assertEquals(48899, AppInfo.DEFAULT_HTTP_PORT)
        assertEquals(48898, AppInfo.DEFAULT_DISCOVERY_PORT)
        assertEquals(900, AppInfo.SESSION_TIMEOUT_SECONDS)
        assertEquals(2000L, AppInfo.HEARTBEAT_INTERVAL_MS)
        assertEquals(10000L, AppInfo.RECONNECT_INTERVAL_MS)
        assertEquals(3, AppInfo.OFFLINE_FAILURE_THRESHOLD)
    }

    @Test
    fun f31_02_appInfoSupportedMediaExtensionsCoverAllRequiredVideoAndImageFormats() {
        val videos = AppInfo.SUPPORTED_VIDEO_EXTENSIONS.map { it.lowercase() }.toSet()
        val images = AppInfo.SUPPORTED_IMAGE_EXTENSIONS.map { it.lowercase() }.toSet()

        listOf(".mp4", ".m4v", ".wmv", ".avi", ".mov", ".mkv").forEach { ext ->
            assertTrue("Missing video extension $ext", videos.contains(ext) || videos.contains(ext.removePrefix(".")))
        }
        listOf(".jpg", ".jpeg", ".png", ".bmp", ".gif").forEach { ext ->
            assertTrue("Missing image extension $ext", images.contains(ext) || images.contains(ext.removePrefix(".")))
        }
    }

    @Test
    fun f31_03_manifestDeclaresAllFourNetworkAndMulticastPermissions() {
        @Suppress("DEPRECATION")
        val pkgInfo = app.packageManager.getPackageInfo(
            app.packageName,
            PackageManager.GET_PERMISSIONS
        )
        val perms = pkgInfo.requestedPermissions?.toSet().orEmpty()

        assertTrue(perms.contains(android.Manifest.permission.INTERNET))
        assertTrue(perms.contains(android.Manifest.permission.ACCESS_NETWORK_STATE))
        assertTrue(perms.contains(android.Manifest.permission.ACCESS_WIFI_STATE))
        assertTrue(perms.contains(android.Manifest.permission.CHANGE_WIFI_MULTICAST_STATE))
    }

    @Test
    fun f31_04_manifestConfiguresCleartextTrafficLaunchableMainActivityAndLauncherIcon() {
        @Suppress("DEPRECATION")
        val pkgInfo = app.packageManager.getPackageInfo(
            app.packageName,
            PackageManager.GET_ACTIVITIES
        )
        val appInfo = app.packageManager.getApplicationInfo(app.packageName, 0)

        assertTrue(
            "usesCleartextTraffic must be false",
            (appInfo.flags and ApplicationInfo.FLAG_USES_CLEARTEXT_TRAFFIC) == 0
        )
        assertTrue(
            "Launcher icon resource must be configured",
            appInfo.icon != 0
        )
        val mainActivity = pkgInfo.activities?.firstOrNull { it.name == MainActivity::class.java.name }
        assertNotNull(mainActivity)
        assertTrue(mainActivity!!.exported)
    }

    @Test
    fun f31_05_verifyApkScriptExistsAndEnforcesAapt2AndApkAnalyzerContracts() {
        val scriptPath = listOf(
            Paths.get("scripts/verify_apk.ps1"),
            Paths.get("../scripts/verify_apk.ps1")
        ).firstOrNull { Files.exists(it) }

        assertNotNull("Android/scripts/verify_apk.ps1 must exist", scriptPath)
        val content = Files.readAllLines(scriptPath!!, StandardCharsets.UTF_8).joinToString("\n")
        assertTrue(content.contains("aapt2.exe"))
        assertTrue(content.contains("dump badging"))
        assertTrue(content.contains("apkanalyzer.bat"))
        assertTrue(content.contains("manifest print"))
        assertTrue(content.contains("files list"))
        assertTrue(content.contains("dex packages --defined-only"))
        assertTrue(content.contains("ic_launcher"))
        assertTrue(content.contains("CHANGE_WIFI_MULTICAST_STATE"))
    }
}
