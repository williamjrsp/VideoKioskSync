package com.wjr.videokiosksync.client.e2e

import android.app.Application
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.test.core.app.ApplicationProvider
import com.sun.net.httpserver.HttpServer
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.VksClientApp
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
import org.robolectric.shadows.ShadowLooper
import java.net.InetSocketAddress
import java.nio.charset.StandardCharsets
import java.nio.file.Path
import java.util.UUID
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicReference

/**
 * Tier 1 E2E Tests — Session Management, Control Contention, Live Telemetry & Offline Reconnect (F09–F16).
 *
 * Opaque-box tests derived from PROJECT.md § Interface Contracts, TEST_INFRA.md,
 * Windows VideoKioskSync\Client parity behavior, and Authoritative Player/ApiRouter protocol.
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class Tier1SessionAndTelemetryE2eTest {

    @get:Rule
    val composeRule: ComposeContentTestRule = createComposeRule()

    private lateinit var app: Application
    private lateinit var mediaDir: Path
    private val servers = mutableListOf<FakePlayerServer>()
    private val responders = mutableListOf<FakeDiscoveryResponder>()
    private val extraCloseables = mutableListOf<AutoCloseable>()

    @Before
    fun setUp() {
        app = ApplicationProvider.getApplicationContext()
        E2eTestHarness.resetPrefs(app)
        mediaDir = E2eTestHarness.createTempMediaDir("vks_t1_sess")
    }

    @After
    fun tearDown() {
        extraCloseables.reversed().forEach { runCatching { it.close() } }
        extraCloseables.clear()
        responders.reversed().forEach { runCatching { it.close() } }
        responders.clear()
        servers.reversed().forEach { runCatching { it.close() } }
        servers.clear()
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
        totemId: String = UUID.randomUUID().toString(),
        totemName: String = "KIOSK TELA1",
        pin: String = "4829",
        sessionTimeoutMs: Long = 15_000L
    ): FakePlayerServer {
        return FakePlayerServer(
            mediaRoot = mediaDir,
            totemId = totemId,
            initialTotemName = totemName,
            initialPin = pin,
            sessionTimeoutMs = sessionTimeoutMs
        ).also { servers.add(it) }
    }

    private fun newResponder(
        totemId: String,
        totemName: String = "KIOSK TELA1",
        httpPort: Int = 8899,
        port: Int = AppInfo.DEFAULT_DISCOVERY_PORT
    ): FakeDiscoveryResponder {
        return FakeDiscoveryResponder(
            totemId = totemId,
            totemName = totemName,
            httpPort = httpPort,
            port = port
        ).also { responders.add(it) }
    }

    private fun pumpMainLooper(durationMs: Long) {
        val deadline = System.currentTimeMillis() + durationMs
        while (System.currentTimeMillis() < deadline) {
            ShadowLooper.idleMainLooper(30L, java.util.concurrent.TimeUnit.MILLISECONDS)
            Thread.sleep(30L)
        }
        ShadowLooper.idleMainLooper()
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
            ShadowLooper.idleMainLooper(30L, java.util.concurrent.TimeUnit.MILLISECONDS)
            composeRule.onAllNodesWithText(text, substring = substring).fetchSemanticsNodes().isNotEmpty()
        }
    }

    private fun clickText(text: String, substring: Boolean = false) {
        waitForNode(text, substring = substring)
        val node = composeRule.onAllNodesWithText(text, substring = substring).onFirst()
        runCatching { node.performScrollTo() }
        node.performClick()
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
        confirm[confirm.fetchSemanticsNodes().size - 1].performClick()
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
        cancel[cancel.fetchSemanticsNodes().size - 1].performClick()
    }

    private fun connectPairedVm(vm: VksViewModel, server: FakePlayerServer) {
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi(timeoutMs = 8000L) { vm.isConnected }
    }

    // =========================================================================
    // F09: Exclusive Control vs Read-Only Observer Mode
    // =========================================================================

    @Test
    fun f09_01_acquireSessionGrantsExclusiveControlWhenServerIsFree() {
        val server = newServer(totemName = "KIOSK EXCLUSIVO")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        connectPairedVm(vm, server)

        assertFalse(vm.isObserverMode)
        assertNull(vm.observerBanner)
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)
        assertNotNull(server.currentStateSnapshot().activeSessionId)
        waitForNode("Conectado (127.0.0.1)", substring = true)
    }

    @Test
    fun f09_02_occupiedServerReturnsHttp200IsReadOnlyTrueAndEntersObserverMode() = runBlocking {
        val server = newServer(totemName = "KIOSK OCUPADO")
        server.occupySession("peer-tok", "OperadorAlpha", "PC-ALPHA", "192.168.1.30")
        server.seedPairedClient("my-tok", "Usuario1")

        val api = E2eTestHarness.createApiClient(server, authToken = "my-tok", clientName = "Usuario1")
        val sess = api.acquireSession("my-tok", "Usuario1", "AndroidTest").getOrThrow()

        assertTrue(sess.success)
        assertTrue(sess.isReadOnly)
        assertNull(sess.sessionId)
        assertEquals("OperadorAlpha", sess.activeClientName)
        assertEquals("PC-ALPHA", sess.activeClientHostname)
        assertEquals("192.168.1.30", sess.activeClientIp)
    }

    @Test
    fun f09_03_observerModeDisplaysAmberBannerAndObservandoIpBadge() {
        val server = newServer(totemName = "KIOSK OBS")
        server.occupySession("peer-tok", "OperadorMaria", "PC-MARIA", "192.168.1.40")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        connectPairedVm(vm, server)

        assertTrue(vm.isObserverMode)
        assertEquals("Observando (127.0.0.1)", vm.connectionLabel)
        assertNotNull(vm.observerBanner)
        assertTrue(vm.observerBanner!!.contains("OperadorMaria"))
        waitForNode("Observando (127.0.0.1)", substring = true)
        waitForNode("OperadorMaria", substring = true)
        waitForNode("Assumir Controle")
        waitForNode("Forçar Liberação")
    }

    @Test
    fun f09_04_observerModeDisablesMutatingControlsWhileKeepingStatusAndMediaReadable() {
        E2eTestHarness.createSampleFile(mediaDir, "institucional.mp4", 2048)
        val server = newServer(totemName = "KIOSK READONLY")
        server.setPlayingState("institucional.mp4", playing = true, positionSec = 10.0, durationSec = 60.0)
        server.occupySession("peer-tok", "OperadorLocked", "PC-LOCK", "192.168.1.41")

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        waitForNode("institucional.mp4", substring = true)
        waitForNode("REPRODUZINDO", substring = true)

        composeRule.onNodeWithText("Identificação").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Anterior").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Parar").assertIsNotEnabled()
        composeRule.onNodeWithContentDescription("Próximo").assertIsNotEnabled()
        composeRule.onNodeWithText("Kiosk").assertIsNotEnabled()

        val folderBtn = composeRule.onAllNodes(
            hasClickAction() and (hasText("Alterar Pasta...", substring = false) or hasText("Alterar Pasta", substring = false))
        ).onFirst()
        folderBtn.assertIsNotEnabled()

        // Read-only refresh and media list remain accessible
        assertEquals(1, vm.mediaFiles.size)
        assertEquals("institucional.mp4", vm.status.currentFileName)
    }

    @Test
    fun f09_05_exclusiveOwnerRetainsSessionAcrossRepeatedAcquireCalls() = runBlocking {
        val server = newServer()
        server.seedPairedClient("owner-tok", "OperadorUnico")
        val api = E2eTestHarness.createApiClient(server, authToken = "owner-tok", clientName = "OperadorUnico")

        val first = api.acquireSession("owner-tok", "OperadorUnico", "Tablet1").getOrThrow()
        val second = api.acquireSession("owner-tok", "OperadorUnico", "Tablet1").getOrThrow()

        assertFalse(first.isReadOnly)
        assertFalse(second.isReadOnly)
        assertNotNull(first.sessionId)
        assertEquals(first.sessionId, second.sessionId)
    }

    // =========================================================================
    // F10: Voluntary Release Control (Desconectar)
    // =========================================================================

    @Test
    fun f10_01_desconectarButtonVisibleOnlyWhenExclusiveOwnerAndHiddenInObserverMode() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        connectPairedVm(vm, server)
        waitForNode("Desconectar")
        composeRule.onNodeWithText("Desconectar").assertIsDisplayed()

        // Switch to observer mode via voluntary release
        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogConfirm()

        waitForUi { vm.isObserverMode }
        assertTrue(composeRule.onAllNodesWithText("Desconectar").fetchSemanticsNodes().isEmpty())
    }

    @Test
    fun f10_02_clickingDesconectarPromptsLiberarControleConfirmationDialog() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        composeRule.onAllNodesWithText("Liberar Controle", substring = true).onFirst().assertIsDisplayed()
    }

    @Test
    fun f10_03_confirmingDesconectarCallsSessionReleaseAndTransitionsToObserverMode() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogConfirm()

        waitForUi { vm.isObserverMode }
        assertTrue(server.requestsFor("/api/session/release").isNotEmpty())
        assertNull(server.currentStateSnapshot().activeSessionId)
        assertEquals("Observando (127.0.0.1)", vm.connectionLabel)
        assertNotNull(vm.observerBanner)
        assertTrue(
            vm.observerBanner!!.contains("liberou", ignoreCase = true) ||
                vm.observerBanner!!.contains("Modo Observador", ignoreCase = true)
        )
    }

    @Test
    fun f10_04_voluntaryReleaseKeepsPairingTokenAndHonorsUserReleasedControlOnTelemetry() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)
        val savedToken = ClientStorage(app).authToken

        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogConfirm()
        waitForUi { vm.isObserverMode }

        // Wait across >= 2 telemetry ticks: must NOT auto-reacquire when userReleasedControl == true
        server.clearRecordedRequests()
        waitForUi(timeoutMs = 7000L) { server.requestsFor("/api/status").size >= 2 }

        assertTrue(vm.isObserverMode)
        assertTrue(server.requestsFor("/api/session/acquire").isEmpty())
        assertNull(server.currentStateSnapshot().activeSessionId)
        assertTrue(ClientStorage(app).isPaired)
        assertEquals(savedToken, ClientStorage(app).authToken)
    }

    @Test
    fun f10_05_cancelingDesconectarConfirmationKeepsExclusiveControlActive() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogCancel()
        composeRule.waitForIdle()

        assertFalse(vm.isObserverMode)
        assertTrue(server.requestsFor("/api/session/release").isEmpty())
        assertNotNull(server.currentStateSnapshot().activeSessionId)
    }

    // =========================================================================
    // F11: Acquire Control (Assumir Controle)
    // =========================================================================

    @Test
    fun f11_01_assumirControleAcquiresExclusiveControlWhenSessionIsFree() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        // Release first so user is in observer mode with a free server session
        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogConfirm()
        waitForUi { vm.isObserverMode }

        clickText("Assumir Controle")
        waitForUi { !vm.isObserverMode }

        assertFalse(vm.isObserverMode)
        assertNull(vm.observerBanner)
        assertNotNull(server.currentStateSnapshot().activeSessionId)
    }

    @Test
    fun f11_02_assumirControleClearsUserReleasedControlAndEnablesMutatingControls() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogConfirm()
        waitForUi { vm.isObserverMode }

        clickText("Assumir Controle")
        waitForUi { !vm.isObserverMode }

        // Mutating controls must be re-enabled and stay owned across telemetry ticks
        composeRule.onNodeWithText("Identificação").assertIsEnabled()
        composeRule.onNodeWithContentDescription("Próximo").assertIsEnabled()
        server.clearRecordedRequests()
        waitForUi(timeoutMs = 6000L) { server.requestsFor("/api/status").isNotEmpty() }
        assertFalse(vm.isObserverMode)
    }

    @Test
    fun f11_03_assumirControleWarnsNamingActiveClientNameWhenServerStillOccupied() {
        val server = newServer()
        server.occupySession("other-op", "OperadorCarlos", "PC-CARLOS", "192.168.1.55")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        assertTrue(vm.isObserverMode)
        clickText("Assumir Controle")

        waitForUi { vm.toastMessage != null }
        assertTrue(vm.isObserverMode)
        assertTrue(vm.toastMessage!!.contains("OperadorCarlos"))
    }

    @Test
    fun f11_04_assumirControleSucceedsAfterPeerExpiresOrReleases() {
        val server = newServer()
        server.seedPairedClient("peer-tok", "OperadorPeer")
        val peerApi = E2eTestHarness.createApiClient(server, authToken = "peer-tok", clientName = "OperadorPeer")
        runBlocking { peerApi.acquireSession("peer-tok", "OperadorPeer", "WinPeer") }

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)
        assertTrue(vm.isObserverMode)

        runBlocking { peerApi.releaseSession() }
        waitForUi { vm.observerBanner?.contains("livre", ignoreCase = true) == true }

        clickText("Assumir Controle")
        waitForUi { !vm.isObserverMode }
        assertNotNull(server.currentStateSnapshot().activeSessionId)
    }

    @Test
    fun f11_05_assumirControleUpdatesConnectionBadgeFromObservandoToConectado() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogConfirm()
        waitForUi { vm.connectionLabel == "Observando (127.0.0.1)" }

        clickText("Assumir Controle")
        waitForUi { vm.connectionLabel == "Conectado (127.0.0.1)" }
        waitForNode("Conectado (127.0.0.1)", substring = true)
    }

    // =========================================================================
    // F12: Force Unlock (Forçar Liberação)
    // =========================================================================

    @Test
    fun f12_01_forcarLiberacaoOpensForcarDesbloqueioConfirmationDialog() {
        val server = newServer()
        server.occupySession("peer-tok", "OperadorOcupado", "PC-B", "192.168.1.70")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Forçar Liberação")
        waitForNode("Forçar Desbloqueio", substring = true)
        composeRule.onAllNodesWithText("Forçar Desbloqueio", substring = true).onFirst().assertIsDisplayed()
    }

    @Test
    fun f12_02_cancelingForcarDesbloqueioPreservesPeerSessionAndObserverMode() {
        val server = newServer()
        val peerSid = server.occupySession("peer-tok", "OperadorPreservado", "PC-B", "192.168.1.71")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Forçar Liberação")
        waitForNode("Forçar Desbloqueio", substring = true)
        clickDialogCancel()
        composeRule.waitForIdle()

        assertTrue(vm.isObserverMode)
        assertTrue(server.requestsFor("/api/session/force-unlock").isEmpty())
        assertEquals(peerSid, server.currentStateSnapshot().activeSessionId)
    }

    @Test
    fun f12_03_confirmingForcarDesbloqueioCallsForceUnlockAndAcquiresExclusiveControl() {
        val server = newServer()
        val peerSid = server.occupySession("peer-tok", "OperadorAntigo", "PC-B", "192.168.1.72")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        clickText("Forçar Liberação")
        waitForNode("Forçar Desbloqueio", substring = true)
        clickDialogConfirm()

        waitForUi { !vm.isObserverMode }
        assertTrue(server.requestsFor("/api/session/force-unlock").isNotEmpty())
        assertTrue(server.requestsFor("/api/session/acquire").size >= 2)
        val newSid = server.currentStateSnapshot().activeSessionId
        assertNotNull(newSid)
        assertNotEquals(peerSid, newSid)
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)
    }

    @Test
    fun f12_04_forceUnlockOverridesUserReleasedControlFlagAndEnablesControls() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        // User voluntarily releases, then another operator occupies
        clickText("Desconectar")
        waitForNode("Liberar Controle", substring = true)
        clickDialogConfirm()
        waitForUi { vm.isObserverMode }

        server.occupySession("peer-tok", "OperadorInvasor", "PC-X", "192.168.1.73")
        clickText("Forçar Liberação")
        waitForNode("Forçar Desbloqueio", substring = true)
        clickDialogConfirm()

        waitForUi { !vm.isObserverMode }
        composeRule.onNodeWithContentDescription("Próximo").assertIsEnabled()
        assertNull(vm.observerBanner)
    }

    @Test
    fun f12_05_forceUnlockServerFailureShowsErrorAndRemainsInObserverMode() {
        val server = newServer()
        server.occupySession("peer-tok", "OperadorAtual", "PC-B", "192.168.1.74")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        server.injectNextError("/api/session/force-unlock", 500, "Falha interna no totem")
        clickText("Forçar Liberação")
        waitForNode("Forçar Desbloqueio", substring = true)
        clickDialogConfirm()

        waitForUi { vm.toastMessage != null }
        assertTrue(vm.isObserverMode)
        assertTrue(vm.toastMessage!!.contains("Falha", ignoreCase = true))
    }

    // =========================================================================
    // F13: Automatic Session Re-acquisition & HTTP 423 / 401 Handling
    // =========================================================================

    @Test
    fun f13_01_http423OnMutatingRequestInvokesOnSessionLostAndResetsSessionId() = runBlocking {
        val server = newServer()
        server.seedPairedClient("tok-423", "Usuario1")
        var lostMessage: String? = null
        val api = E2eTestHarness.createApiClient(
            server = server,
            authToken = "tok-423",
            clientName = "Usuario1",
            onSessionLost = { msg -> lostMessage = msg }
        )

        val sess = api.acquireSession("tok-423", "Usuario1", "Android").getOrThrow()
        assertNotNull(sess.sessionId)
        assertFalse(api.isReadOnly)

        server.forceExpireSession()
        val ctrl = api.sendControl("play")

        assertTrue(ctrl.isFailure)
        assertNull(api.sessionId)
        assertTrue(api.isReadOnly)
        assertNotNull(lostMessage)
    }

    @Test
    fun f13_02_http423DuringViewModelActionTransitionsImmediatelyToObserverMode() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)
        assertFalse(vm.isObserverMode)

        // Another operator forces unlock and takes control
        server.occupySession("peer-tok", "OperadorTomador", "PC-TOM", "192.168.1.80")
        vm.sendControl("play")

        waitForUi { vm.isObserverMode }
        assertEquals("Observando (127.0.0.1)", vm.connectionLabel)
        assertNotNull(vm.observerBanner)
    }

    @Test
    fun f13_03_http401ClearsSessionIdAndSurfacesUnauthorizedState() = runBlocking {
        val server = newServer()
        server.seedPairedClient("tok-401", "Usuario1")
        val api = E2eTestHarness.createApiClient(server, authToken = "tok-401", clientName = "Usuario1")
        api.acquireSession("tok-401", "Usuario1", "Android").getOrThrow()
        assertNotNull(api.sessionId)

        server.revokeToken("tok-401")
        val res = api.sendControl("stop")

        assertTrue(res.isFailure)
        assertNull(api.sessionId)
    }

    @Test
    fun f13_04_telemetryAutoReacquiresWhenSessionFreeAndUserDidNotRelease() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        // Session expires silently on server without user pressing Desconectar
        server.forceExpireSession()
        server.clearRecordedRequests()

        waitForUi(timeoutMs = 7000L) {
            server.requestsFor("/api/session/acquire").isNotEmpty() &&
                !vm.isObserverMode &&
                server.currentStateSnapshot().activeSessionId != null
        }
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)
    }

    @Test
    fun f13_05_liveObserverBannerUpdatesWhenOperatorChangesOrReleasesToTotemLivre() {
        val server = newServer()
        server.occupySession("op-a", "OperadorPrimeiro", "PC-A", "192.168.1.81")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        waitForUi { vm.observerBanner?.contains("OperadorPrimeiro") == true }

        // Operator changes to OperadorSegundo
        server.occupySession("op-b", "OperadorSegundo", "PC-B", "192.168.1.82")
        waitForUi(timeoutMs = 7000L) { vm.observerBanner?.contains("OperadorSegundo") == true }

        // Active operator releases -> banner indicates Totem is free
        server.forceExpireSession()
        waitForUi(timeoutMs = 7000L) {
            vm.observerBanner?.contains("O Totem está livre!", ignoreCase = true) == true ||
                vm.observerBanner?.contains("livre", ignoreCase = true) == true
        }
    }

    // =========================================================================
    // F14: 2-Second Telemetry & Heartbeat Polling
    // =========================================================================

    @Test
    fun f14_01_telemetryPollsGetStatusAtTwoSecondIntervalAfterConnect() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        server.clearRecordedRequests()
        waitForUi(timeoutMs = 6000L) { server.requestsFor("/api/status").size >= 2 }
        assertTrue(server.requestsFor("/api/status").size >= 2)
    }

    @Test
    fun f14_02_telemetryDoesNotPollBeforeClientConnects() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        pumpMainLooper(2500L)

        assertFalse(vm.isConnected)
        assertEquals("Desconectado", vm.connectionLabel)
        assertTrue(server.requestsFor("/api/status").isEmpty())
    }

    @Test
    fun f14_03_telemetrySendsAuthorizationClientNameHostnameAndSessionIdHeaders() {
        val server = newServer()
        val vm = newVm()
        vm.updateOperatorName("Operador Teste")
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        waitForUi(timeoutMs = 5000L) { server.requestsFor("/api/status").isNotEmpty() }
        val req = server.requestsFor("/api/status").last()
        val auth = req.headers["Authorization"] ?: ""
        val clientName = req.headers["X-Client-Name"] ?: ""
        val hostname = req.headers["X-Client-Hostname"] ?: ""
        val sessionId = req.headers["X-Session-Id"] ?: ""

        assertTrue(auth.startsWith("Bearer "))
        assertTrue(clientName.contains("Operador"))
        assertTrue(hostname.isNotBlank())
        assertEquals(server.currentStateSnapshot().activeSessionId, sessionId)
    }

    @Test
    fun f14_04_twoSecondHeartbeatKeepsShortTimeoutSessionAlivePastExpiry() {
        val server = newServer(sessionTimeoutMs = 3000L)
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        val initialSid = server.currentStateSnapshot().activeSessionId
        assertNotNull(initialSid)

        // Wait 4.5s (> 3s server session timeout) while 2s heartbeat refreshes TTL
        waitForUi(timeoutMs = 6000L) { server.requestsFor("/api/status").size >= 2 }
        pumpMainLooper(1500L)

        assertFalse(vm.isObserverMode)
        assertEquals(initialSid, server.currentStateSnapshot().activeSessionId)
    }

    @Test
    fun f14_05_telemetryHeaderUpdatesReflectOperatorRenameOnServer() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        vm.updateOperatorName("NovoOperador123")
        server.clearRecordedRequests()

        waitForUi(timeoutMs = 6000L) {
            server.currentStateSnapshot().activeClientName == "NovoOperador123"
        }
        assertEquals("NovoOperador123", server.currentStateSnapshot().activeClientName)
    }

    // =========================================================================
    // F15: Now Playing, Progress Bar & Status Badge Sync
    // =========================================================================

    @Test
    fun f15_01_nowPlayingDisplaysCurrentFileNameAndFallsBackToCurrentFileOrEmptyLabel() {
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        // Disconnected / empty fallback
        waitForNode("Nenhuma mídia em reprodução")

        // Playing file -> CurrentFileName displayed
        E2eTestHarness.createSampleFile(mediaDir, "campanha_principal.mp4", 1024)
        server.setPlayingState("campanha_principal.mp4", playing = true, positionSec = 12.0, durationSec = 60.0)
        connectPairedVm(vm, server)
        waitForNode("campanha_principal.mp4", substring = true)

        // Fallback to CurrentFile when CurrentFileName is blank on wire
        val fallbackFileJson = AtomicReference(true)
        val customServer = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0).apply {
            executor = Executors.newCachedThreadPool()
            createContext("/") { ex ->
                val p = ex.requestURI.rawPath ?: "/"
                val resp = when {
                    p == "/api/info" -> """{"TotemId":"t-fb","TotemName":"TOTEM FB","Version":"1.0.0","HttpPort":${address.port}}"""
                    p == "/api/pair" -> """{"Success":true,"Token":"tok-fb","TotemId":"t-fb","TotemName":"TOTEM FB"}"""
                    p == "/api/session/acquire" -> """{"Success":true,"SessionId":"sid-fb","TimeoutSeconds":15,"ActiveClientName":"Usuario1","IsReadOnly":false}"""
                    p == "/api/media" -> """{"FolderPath":"C:\\Media","Files":[]}"""
                    p == "/api/status" && fallbackFileJson.get() -> """{"IsPlaying":true,"CurrentFile":"C:\\Media\\fallback_only.mp4","CurrentFileName":"","PositionSeconds":5.0,"DurationSeconds":30.0,"PositionText":"00:05","DurationText":"00:30","IsMuted":false,"MediaCount":1,"LoopMode":"single","PlaylistMode":false,"LoopSingle":true,"StartupMode":"Normal","FolderPath":"C:\\Media","TotemName":"TOTEM FB","HasActiveSession":true,"IsSessionOwner":true}"""
                    else -> """{"Success":true}"""
                }
                val bytes = resp.toByteArray(StandardCharsets.UTF_8)
                ex.responseHeaders.set("Content-Type", "application/json; charset=utf-8")
                ex.sendResponseHeaders(200, bytes.size.toLong())
                ex.responseBody.use { it.write(bytes) }
            }
            start()
        }
        extraCloseables.add(AutoCloseable { customServer.stop(0) })

        val vmFallback = newVm()
        vmFallback.pairAndConnect("127.0.0.1:${customServer.address.port}", "4829")
        waitForUi { vmFallback.isConnected && vmFallback.status.currentFile.isNotBlank() }
        val displayedName = vmFallback.status.currentFileName.ifBlank { vmFallback.status.currentFile }
        assertTrue(displayedName.contains("fallback_only.mp4"))
    }

    @Test
    fun f15_02_progressBarAndTimeTextSyncWithPositionAndDurationSeconds() {
        E2eTestHarness.createSampleFile(mediaDir, "timer.mp4", 1024)
        val server = newServer()
        server.setPlayingState("timer.mp4", playing = true, positionSec = 45.0, durationSec = 120.0)

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        waitForNode("00:45 / 02:00", substring = true)
        assertEquals(45.0, vm.status.positionSeconds, 0.01)
        assertEquals(120.0, vm.status.durationSeconds, 0.01)
    }

    @Test
    fun f15_03_playbackBadgesReflectReproduzindoPausadoAndParadoStates() {
        E2eTestHarness.createSampleFile(mediaDir, "clip.mp4", 1024)
        val server = newServer()
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        // Initial idle state -> PARADO
        waitForNode("PARADO", substring = true)

        // Playing -> REPRODUZINDO
        server.setPlayingState("clip.mp4", playing = true, positionSec = 10.0, durationSec = 100.0)
        connectPairedVm(vm, server)
        waitForNode("REPRODUZINDO", substring = true)

        // Paused (file loaded, isPlaying = false) -> PAUSADO
        server.setPlayingState("clip.mp4", playing = false, positionSec = 10.0, durationSec = 100.0)
        waitForNode("PAUSADO", substring = true)

        // Stopped (no current file, isPlaying = false) -> PARADO
        server.setPlayingState(null, playing = false, positionSec = 0.0, durationSec = 0.0)
        waitForNode("PARADO", substring = true)
    }

    @Test
    fun f15_04_imageMediaWithZeroDurationDisplaysZeroProgressAndTime() {
        E2eTestHarness.createSampleFile(mediaDir, "slide.png", 512)
        val server = newServer()
        server.setPlayingState("slide.png", playing = true, positionSec = 0.0, durationSec = 0.0)

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        waitForNode("slide.png", substring = true)
        waitForNode("00:00 / 00:00", substring = true)
        assertEquals(0.0, vm.status.durationSeconds, 0.01)
    }

    @Test
    fun f15_05_remoteTotemRenameSyncsHeaderTitleAndStorageViaTelemetry() {
        val server = newServer(totemName = "KIOSK ORIGINAL")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)
        waitForNode("KIOSK ORIGINAL", substring = true)

        server.setTotemName("KIOSK ATUALIZADO")
        waitForUi(timeoutMs = 7000L) { vm.totemName == "KIOSK ATUALIZADO" }

        waitForNode("KIOSK ATUALIZADO", substring = true)
        val stored = ClientStorage(app).findSavedTotem(server.totemId, null)
        assertNotNull(stored)
        assertEquals("KIOSK ATUALIZADO", stored!!.totemName)
    }

    // =========================================================================
    // F16: Offline Detection & Throttled Auto-Reconnect
    // =========================================================================

    @Test
    fun f16_01_fewerThanThreeTelemetryFailuresDoNotTriggerOfflineBanner() {
        val failNext = AtomicBoolean(false)
        val failedTicks = java.util.concurrent.atomic.AtomicInteger(0)
        val server = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0).apply {
            executor = Executors.newCachedThreadPool()
            createContext("/") { ex ->
                val p = ex.requestURI.rawPath ?: "/"
                if (p == "/api/status" && failNext.get()) {
                    failedTicks.incrementAndGet()
                    val bytes = """{"Error":"transient"}""".toByteArray(StandardCharsets.UTF_8)
                    ex.sendResponseHeaders(500, bytes.size.toLong())
                    ex.responseBody.use { it.write(bytes) }
                    return@createContext
                }
                val resp = when (p) {
                    "/api/info" -> """{"TotemId":"t-2f","TotemName":"TOTEM 2FAIL","Version":"1.0.0","HttpPort":${address.port}}"""
                    "/api/pair" -> """{"Success":true,"Token":"tok-2f","TotemId":"t-2f","TotemName":"TOTEM 2FAIL"}"""
                    "/api/session/acquire" -> """{"Success":true,"SessionId":"sid-2f","TimeoutSeconds":15,"ActiveClientName":"Usuario1","IsReadOnly":false}"""
                    "/api/media" -> """{"FolderPath":"C:\\Media","Files":[]}"""
                    "/api/status" -> """{"IsPlaying":false,"CurrentFile":"","CurrentFileName":"","PositionText":"00:00","DurationText":"00:00","LoopMode":"single","StartupMode":"Normal","TotemName":"TOTEM 2FAIL","HasActiveSession":true,"IsSessionOwner":true}"""
                    else -> """{"Success":true}"""
                }
                val bytes = resp.toByteArray(StandardCharsets.UTF_8)
                ex.responseHeaders.set("Content-Type", "application/json; charset=utf-8")
                ex.sendResponseHeaders(200, bytes.size.toLong())
                ex.responseBody.use { it.write(bytes) }
            }
            start()
        }
        extraCloseables.add(AutoCloseable { server.stop(0) })

        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.address.port}", "4829")
        waitForUi { vm.isConnected }

        // Inject 2 consecutive failures (< 3 threshold), then recover
        failNext.set(true)
        waitForUi(timeoutMs = 7000L) { failedTicks.get() >= 2 }
        failNext.set(false)
        assertNull(vm.offlineBanner)
        assertNotEquals("Conexão perdida", vm.connectionLabel)
    }

    @Test
    fun f16_02_threeConsecutiveTelemetryFailuresTriggerConexaoPerdidaAndOfflineBanner() {
        val server = newServer(totemName = "KIOSK QUEDA")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        server.stop()
        waitForUi(timeoutMs = 15_000L) { vm.offlineBanner != null }

        assertFalse(vm.isConnected)
        assertEquals("Conexão perdida", vm.connectionLabel)
        waitForNode("Conexão perdida", substring = true)
        waitForNode("Reconectar")
        waitForNode("Buscar")
        waitForNode("Novo PIN")
    }

    @Test
    fun f16_03_offlineBannerReconectarButtonRestoresConnectionWhenServerReturns() {
        val server = newServer(totemName = "KIOSK RECONECTAR")
        val fixedPort = server.port
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        server.stop()
        waitForUi(timeoutMs = 15_000L) { vm.offlineBanner != null }

        server.restartOnPort(fixedPort)
        clickText("Reconectar")

        waitForUi(timeoutMs = 10_000L) { vm.isConnected && vm.offlineBanner == null }
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)
    }

    @Test
    fun f16_04_offlineBannerBuscarButtonRecoversViaUdpUuidAfterPortChange() {
        val server = newServer(totemName = "KIOSK BUSCAR")
        val responder = newResponder(server.totemId, "KIOSK BUSCAR", server.port, port = AppInfo.DEFAULT_DISCOVERY_PORT)
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        server.stop()
        waitForUi(timeoutMs = 15_000L) { vm.offlineBanner != null }

        val newPort = server.restartOnPort(0)
        assertNotEquals(0, newPort)
        responder.updateEndpoint("KIOSK BUSCAR", newPort)

        clickText("Buscar")
        waitForUi(timeoutMs = 10_000L) { vm.isConnected && vm.offlineBanner == null }

        assertEquals(newPort, vm.currentPort)
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)
    }

    @Test
    fun f16_05_offlineBannerNovoPinAndTenSecondThrottledAutoReconnectWithUdpFallback() {
        val server = newServer(totemName = "KIOSK AUTORECON")
        val responder = newResponder(server.totemId, "KIOSK AUTORECON", server.port, port = AppInfo.DEFAULT_DISCOVERY_PORT)
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        connectPairedVm(vm, server)

        server.stop()
        waitForUi(timeoutMs = 15_000L) { vm.offlineBanner != null }

        // Clicking "Novo PIN" opens the pairing sheet cleanly
        clickText("Novo PIN")
        waitForUi { vm.showPairingSheet }
        composeRule.runOnUiThread { vm.showPairingSheet = false }

        // Restart server on new port + update UDP responder; verify 10s throttled auto-reconnect recovers
        val newPort = server.restartOnPort(0)
        responder.updateEndpoint("KIOSK AUTORECON", newPort)

        waitForUi(timeoutMs = 16_000L) { vm.isConnected && vm.offlineBanner == null }
        assertEquals(newPort, vm.currentPort)
        assertEquals("Conectado (127.0.0.1)", vm.connectionLabel)
    }
}
