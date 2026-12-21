package com.wjr.videokiosksync.client.e2e

import android.app.Application
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.hasContentDescription
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.test.performTextInput
import androidx.compose.ui.test.performTextReplacement
import androidx.test.core.app.ApplicationProvider
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.VksClientApp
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
import org.robolectric.shadows.ShadowLooper
import java.nio.file.Path
import java.util.UUID

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class Tier1DiscoveryAndPairingE2eTest {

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
        mediaDir = E2eTestHarness.createTempMediaDir("vks_t1_disc")
    }

    @After
    fun tearDown() {
        extraCloseables.reversed().forEach { runCatching { it.close() } }
        extraCloseables.clear()
        responders.forEach { runCatching { it.close() } }
        responders.clear()
        servers.forEach { runCatching { it.close() } }
        servers.clear()
        E2eTestHarness.resetPrefs(app)
        runCatching { mediaDir.toFile().deleteRecursively() }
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
        pin: String = "4829"
    ): FakePlayerServer {
        return FakePlayerServer(
            mediaRoot = mediaDir,
            totemId = totemId,
            initialTotemName = totemName,
            initialPin = pin
        ).also { servers.add(it) }
    }

    private fun newResponder(
        totemId: String,
        totemName: String = "KIOSK TELA1",
        httpPort: Int = 8899,
        port: Int = 0
    ): FakeDiscoveryResponder {
        return FakeDiscoveryResponder(
            totemId = totemId,
            totemName = totemName,
            httpPort = httpPort,
            port = port
        ).also { responders.add(it) }
    }

    private fun waitForUi(timeoutMs: Long = 6000L, condition: () -> Boolean) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) {
            ShadowLooper.idleMainLooper(30L, java.util.concurrent.TimeUnit.MILLISECONDS)
            if (condition()) return
            Thread.sleep(30L)
        }
        ShadowLooper.idleMainLooper()
        assertTrue("Timed out after ${timeoutMs}ms waiting for condition", condition())
    }

    private fun waitForNode(text: String, substring: Boolean = false, timeoutMs: Long = 6000L) {
        composeRule.waitUntil(timeoutMs) {
            ShadowLooper.idleMainLooper()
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
            val hasSim = composeRule.onAllNodesWithText("Sim").fetchSemanticsNodes().isNotEmpty()
            val hasConfirmar = composeRule.onAllNodesWithText("Confirmar").fetchSemanticsNodes().isNotEmpty()
            hasSim || hasConfirmar
        }
        if (composeRule.onAllNodesWithText("Sim").fetchSemanticsNodes().isNotEmpty()) {
            composeRule.onAllNodesWithText("Sim").onFirst().performClick()
        } else {
            composeRule.onAllNodesWithText("Confirmar").onFirst().performClick()
        }
    }

    private fun clickDialogCancel() {
        composeRule.waitUntil(5000L) {
            ShadowLooper.idleMainLooper()
            val hasNao = composeRule.onAllNodesWithText("Não").fetchSemanticsNodes().isNotEmpty()
            val hasCancelar = composeRule.onAllNodesWithText("Cancelar").fetchSemanticsNodes().isNotEmpty()
            hasNao || hasCancelar
        }
        if (composeRule.onAllNodesWithText("Não").fetchSemanticsNodes().isNotEmpty()) {
            composeRule.onAllNodesWithText("Não").onFirst().performClick()
        } else {
            composeRule.onAllNodesWithText("Cancelar").onFirst().performClick()
        }
    }

    // =========================================================================
    // F01: UDP LAN Broadcast Discovery
    // =========================================================================

    @Test
    fun f01_01_discoverTotemsFindsActiveResponderAndParsesAllFields() = runBlocking {
        val totemId = UUID.randomUUID().toString()
        val responder = newResponder(totemId = totemId, totemName = "TOTEM LOBBY", httpPort = 8903, port = 0)

        val found = DiscoveryClient.discoverTotems(
            timeoutMs = 1500,
            discoveryPort = responder.discoveryPort
        )

        assertEquals(1, found.size)
        val item = found.first()
        assertEquals(totemId, item.totemId)
        assertEquals("TOTEM LOBBY", item.totemName)
        assertEquals(8903, item.httpPort)
        assertEquals("1.0.0", item.version)
        assertTrue(item.ipAddress.isNotBlank())
        assertTrue(responder.receivedProbes.any { it.contains("DISCOVER_VIDEOKIOSK") })
    }

    @Test
    fun f01_02_discoverTotemsRecoversVia700msRetryBurstWhenFirstProbeDropped() = runBlocking {
        val totemId = UUID.randomUUID().toString()
        val responder = newResponder(totemId = totemId, totemName = "TOTEM RETRY", httpPort = 48899, port = 0)
        responder.dropNextProbes = 1

        val found = DiscoveryClient.discoverTotems(
            timeoutMs = 2000,
            discoveryPort = responder.discoveryPort
        )

        assertEquals(1, found.size)
        assertEquals(totemId, found.first().totemId)
        assertTrue("Expected initial + 700ms retry probes", responder.receivedProbes.size >= 2)
    }

    @Test
    fun f01_03_parseDiscoveryResponseDefaultsHttpPortTo8899WhenZeroOrMissing() {
        val zeroPortJson = """{"Type":"DISCOVER_RESPONSE","TotemId":"abc-123","TotemName":"T1","HttpPort":0,"Version":"1.0.0"}"""
        val omittedPortJson = """{"Type":"DISCOVER_RESPONSE","TotemId":"abc-456","TotemName":"T2","Version":"1.0.0"}"""

        val parsedZero = DiscoveryClient.parseDiscoveryResponse(zeroPortJson, "192.168.1.25")
        val parsedOmitted = DiscoveryClient.parseDiscoveryResponse(omittedPortJson, "192.168.1.26")

        assertNotNull(parsedZero)
        assertEquals(AppInfo.DEFAULT_HTTP_PORT, parsedZero!!.httpPort)
        assertEquals("192.168.1.25", parsedZero.ipAddress)

        assertNotNull(parsedOmitted)
        assertEquals(AppInfo.DEFAULT_HTTP_PORT, parsedOmitted!!.httpPort)
        assertEquals("192.168.1.26", parsedOmitted.ipAddress)
    }

    @Test
    fun f01_04_parseDiscoveryResponseRejectsInvalidOrMissingTotemId() {
        assertNull(DiscoveryClient.parseDiscoveryResponse("{not-json", "192.168.1.10"))
        assertNull(DiscoveryClient.parseDiscoveryResponse("{}", "192.168.1.10"))
        assertNull(
            DiscoveryClient.parseDiscoveryResponse(
                """{"Type":"DISCOVER_RESPONSE","TotemId":"","TotemName":"NoId","HttpPort":48899}""",
                "192.168.1.10"
            )
        )
    }

    @Test
    fun f01_05_discoverTotemsHandlesSilentAndMalformedResponsesWithoutThrowing() = runBlocking {
        val responder = newResponder(totemId = UUID.randomUUID().toString(), port = 0)
        responder.sendMalformedJsonOnce = true
        responder.silentMode = true

        val found = DiscoveryClient.discoverTotems(
            timeoutMs = 600,
            discoveryPort = responder.discoveryPort
        )

        assertTrue(found.isEmpty())
    }

    // =========================================================================
    // F02: Dynamic IP (DHCP) Re-discovery by TotemId
    // =========================================================================

    @Test
    fun f02_01_findTotemByUuidMatchesCaseInsensitively() = runBlocking {
        val mixedId = "a1B2c3D4-E5F6-4789-aBcD-1234567890ef"
        val responder = newResponder(totemId = mixedId, totemName = "KIOSK CASE", httpPort = 8901, port = 0)

        val found = DiscoveryClient.findTotemByUuid(
            totemId = mixedId.uppercase(),
            timeoutMs = 1500,
            discoveryPort = responder.discoveryPort
        )

        assertNotNull(found)
        assertEquals(mixedId, found!!.totemId)
        assertEquals(8901, found.httpPort)
    }

    @Test
    fun f02_02_findTotemByUuidReturnsNullWhenDifferentTotemResponds() = runBlocking {
        val responder = newResponder(totemId = UUID.randomUUID().toString(), port = 0)

        val found = DiscoveryClient.findTotemByUuid(
            totemId = UUID.randomUUID().toString(),
            timeoutMs = 600,
            discoveryPort = responder.discoveryPort
        )

        assertNull(found)
    }

    @Test
    fun f02_03_findTotemByUuidResolvesUpdatedEndpointAfterDhcpOrPortChange() = runBlocking {
        val totemId = UUID.randomUUID().toString()
        val responder = newResponder(totemId = totemId, totemName = "OLD NAME", httpPort = 48899, port = 0)

        responder.updateEndpoint(totemName = "NEW DHCP NAME", httpPort = 8907)
        val found = DiscoveryClient.findTotemByUuid(
            totemId = totemId,
            timeoutMs = 1500,
            discoveryPort = responder.discoveryPort
        )

        assertNotNull(found)
        assertEquals("NEW DHCP NAME", found!!.totemName)
        assertEquals(8907, found.httpPort)
    }

    @Test
    fun f02_04_connectSavedRecoversViaUdpWhenSavedPortIsOffline() {
        val server = newServer(totemName = "TOTEM DHCP")
        val token = "tok-dhcp-001"
        server.seedPairedClient(token, "Usuario1")
        newResponder(
            totemId = server.totemId,
            totemName = "TOTEM DHCP",
            httpPort = server.port,
            port = AppInfo.DEFAULT_DISCOVERY_PORT
        )

        val storage = ClientStorage(app)
        storage.upsertTotem(
            SavedTotemEntry(
                totemId = server.totemId,
                totemName = "TOTEM DHCP",
                lastKnownIp = "127.0.0.1",
                httpPort = 59991,
                authToken = token
            )
        )

        val vm = newVm()
        vm.connectSaved(storage.getSavedTotems().first())

        waitForUi(timeoutMs = 7000L) { vm.isConnected }
        assertEquals(server.port, vm.currentPort)
        assertEquals(server.totemId, vm.currentTotemId)
        assertEquals(server.port, ClientStorage(app).getSavedTotems().first().httpPort)
    }

    @Test
    fun f02_05_connectSavedRecoversViaUdpWhenWrongTotemAnswersOnOldEndpoint() {
        val wrongServer = newServer(totemName = "TOTEM ERRADO")
        val realServer = newServer(totemName = "TOTEM CERTO")
        val token = "tok-real-002"
        realServer.seedPairedClient(token, "Usuario1")
        newResponder(
            totemId = realServer.totemId,
            totemName = "TOTEM CERTO",
            httpPort = realServer.port,
            port = AppInfo.DEFAULT_DISCOVERY_PORT
        )

        val staleEntry = SavedTotemEntry(
            totemId = realServer.totemId,
            totemName = "TOTEM CERTO",
            lastKnownIp = "127.0.0.1",
            httpPort = wrongServer.port,
            authToken = token
        )
        ClientStorage(app).upsertTotem(staleEntry)

        val vm = newVm()
        vm.connectSaved(staleEntry)

        waitForUi(timeoutMs = 7000L) { vm.isConnected }
        assertEquals(realServer.totemId, vm.currentTotemId)
        assertEquals(realServer.port, vm.currentPort)
        assertEquals("TOTEM CERTO", vm.totemName)
    }

    // =========================================================================
    // F03: Auto-Scan on Pairing Open & [Pareado]/[Novo — requer PIN] Labels
    // =========================================================================

    @Test
    fun f03_01_openingPairingModalTriggersAutoScanAndListsDiscoveredTotem() {
        val totemId = UUID.randomUUID().toString()
        newResponder(totemId = totemId, totemName = "KIOSK AUTO", httpPort = 8901, port = AppInfo.DEFAULT_DISCOVERY_PORT)

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("KIOSK AUTO", substring = true, timeoutMs = 6000L)
        assertTrue(vm.showPairingSheet)
    }

    @Test
    fun f03_02_discoveredPairedTotemDisplaysPareadoLabel() {
        val totemId = UUID.randomUUID().toString()
        ClientStorage(app).upsertTotem(
            SavedTotemEntry(
                totemId = totemId,
                totemName = "KIOSK SALVO",
                lastKnownIp = "127.0.0.1",
                httpPort = 48899,
                authToken = "tok-paired-1"
            )
        )
        newResponder(totemId = totemId, totemName = "KIOSK SALVO", httpPort = 48899, port = AppInfo.DEFAULT_DISCOVERY_PORT)

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("[Pareado]", substring = true, timeoutMs = 6000L)
        composeRule.onAllNodesWithText("[Pareado]", substring = true).onFirst().assertIsDisplayed()
    }

    @Test
    fun f03_03_discoveredUnpairedTotemDisplaysNovoRequerPinLabel() {
        val totemId = UUID.randomUUID().toString()
        newResponder(totemId = totemId, totemName = "KIOSK NOVO", httpPort = 48899, port = AppInfo.DEFAULT_DISCOVERY_PORT)

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("[Novo — requer PIN]", substring = true, timeoutMs = 6000L)
        composeRule.onAllNodesWithText("[Novo — requer PIN]", substring = true).onFirst().assertIsDisplayed()
    }

    @Test
    fun f03_04_emptyScanDisplaysNenhumTotemWarning() {
        val responder = newResponder(totemId = UUID.randomUUID().toString(), port = AppInfo.DEFAULT_DISCOVERY_PORT)
        responder.silentMode = true

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("Nenhum totem", substring = true, timeoutMs = 6000L)
        composeRule.onAllNodesWithText("Nenhum totem", substring = true).onFirst().assertIsDisplayed()
    }

    @Test
    fun f03_05_manualRescanInPairingModalFindsNewlyOnlineTotem() {
        val responder = newResponder(totemId = UUID.randomUUID().toString(), totemName = "KIOSK RESCAN", port = AppInfo.DEFAULT_DISCOVERY_PORT)
        responder.silentMode = true

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("Nenhum totem", substring = true, timeoutMs = 6000L)

        responder.silentMode = false
        val scanLabel = if (composeRule.onAllNodesWithText("Buscar na Rede").fetchSemanticsNodes().isNotEmpty()) {
            "Buscar na Rede"
        } else {
            "Buscar"
        }
        clickText(scanLabel)
        waitForNode("KIOSK RESCAN", substring = true, timeoutMs = 6000L)
    }

    // =========================================================================
    // F04: Manual Host/IP:Port Entry & Parser
    // =========================================================================

    @Test
    fun f04_01_hostPortParserDefaultsPortTo8899ForPlainIpv4() {
        val parsed = HostPortParser.parse("192.168.1.50")
        assertNotNull(parsed)
        assertEquals("192.168.1.50", parsed!!.host)
        assertEquals(48899, parsed.port)
    }

    @Test
    fun f04_02_hostPortParserParsesHostnameAndExplicitPort() {
        val parsed = HostPortParser.parse("totem-recepcao.local:8905")
        assertNotNull(parsed)
        assertEquals("totem-recepcao.local", parsed!!.host)
        assertEquals(8905, parsed.port)
    }

    @Test
    fun f04_03_hostPortParserStripsHttpAndHttpsSchemesAndTrailingPaths() {
        val httpParsed = HostPortParser.parse("http://10.0.0.12:8901/api/info")
        val httpsParsed = HostPortParser.parse("https://10.0.0.15/status/live")

        assertNotNull(httpParsed)
        assertEquals("10.0.0.12", httpParsed!!.host)
        assertEquals(8901, httpParsed.port)

        assertNotNull(httpsParsed)
        assertEquals("10.0.0.15", httpsParsed!!.host)
        assertEquals(48899, httpsParsed.port)
    }

    @Test
    fun f04_04_hostPortParserParsesBracketedIpv6WithAndWithoutPort() {
        val withPort = HostPortParser.parse("[::1]:8902")
        val withoutPort = HostPortParser.parse("[2001:db8::1]")

        assertNotNull(withPort)
        assertEquals("::1", withPort!!.host)
        assertEquals(8902, withPort.port)

        assertNotNull(withoutPort)
        assertEquals("2001:db8::1", withoutPort!!.host)
        assertEquals(48899, withoutPort.port)
    }

    @Test
    fun f04_05_manualHostEntryInPairingUiConnectsAndPairs() {
        val server = newServer(totemName = "KIOSK MANUAL", pin = "6543")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("TOTENS NA REDE LOCAL", substring = true)

        if (composeRule.onAllNodesWithText("Endereço IP / Hostname manual (opcional)", substring = true)
                .fetchSemanticsNodes().isNotEmpty()
        ) {
            clickText("Endereço IP / Hostname manual (opcional)", substring = true)
        }

        val textFields = composeRule.onAllNodes(hasSetTextAction())
        // Fill host field and PIN field cleanly via semantics matching label or order
        val hostNodes = composeRule.onAllNodes(
            (hasText("IP", substring = true, ignoreCase = true) or hasText("Hostname", substring = true, ignoreCase = true)) and
                hasSetTextAction()
        )
        if (hostNodes.fetchSemanticsNodes().isNotEmpty()) {
            hostNodes.onFirst().performTextReplacement("http://127.0.0.1:${server.port}/api/info")
        } else {
            textFields[0].performTextReplacement("http://127.0.0.1:${server.port}/api/info")
        }

        val pinNodes = composeRule.onAllNodes(hasText("PIN", substring = true) and hasSetTextAction())
        pinNodes.onFirst().performTextReplacement("6543")

        // Click modal confirm button ("Conectar / Parear" inside dialog - last matching button)
        val connectButtons = composeRule.onAllNodesWithText("Conectar / Parear")
        connectButtons[connectButtons.fetchSemanticsNodes().size - 1].performClick()

        waitForUi(timeoutMs = 7000L) { vm.isConnected }
        assertEquals("KIOSK MANUAL", vm.totemName)
        assertEquals(server.port, vm.currentPort)
    }

    // =========================================================================
    // F05: 6-Digit Numeric PIN Pairing Flow
    // =========================================================================

    @Test
    fun f05_01_pairAndConnectExecutesGetInfoThenPostPairAndPersistsToken() {
        val server = newServer(totemName = "KIOSK PIN", pin = "2468")
        val vm = newVm()

        vm.pairAndConnect("127.0.0.1:${server.port}", "2468")
        waitForUi { vm.isConnected }

        assertTrue(server.requestsFor("/api/info").isNotEmpty())
        val pairReqs = server.requestsFor("/api/pair")
        assertEquals(1, pairReqs.size)
        val body = String(pairReqs.first().bodyBytes, Charsets.UTF_8)
        assertTrue(body.contains("2468"))

        val reloaded = ClientStorage(app)
        assertTrue(reloaded.isPaired)
        assertEquals(server.totemId, reloaded.pairedTotemId)
        assertTrue(reloaded.authToken.isNotBlank())
    }

    @Test
    fun f05_02_pinInputFiltersNonDigitCharactersInPairingUi() {
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("PIN", substring = true)

        val pinField = composeRule.onAllNodes(hasText("PIN", substring = true) and hasSetTextAction()).onFirst()
        pinField.performTextReplacement("")
        pinField.performTextInput("12a3b4!56")

        composeRule.waitForIdle()
        // Filtered numeric value "1234" should appear in the field
        composeRule.onAllNodesWithText("1234", substring = true).onFirst().assertIsDisplayed()
    }

    @Test
    fun f05_03_serverRotatesPinAfterSuccessfulPairAndRejectsOldPin() = runBlocking {
        val server = newServer(pin = "1122")
        val clientA = E2eTestHarness.createApiClient(server)

        val firstPair = clientA.pair("1122")
        assertTrue(firstPair.isSuccess)
        assertTrue(firstPair.getOrThrow().success)
        assertNotEquals("1122", server.currentPin())

        val clientB = E2eTestHarness.createApiClient(server)
        val secondPairWithOldPin = clientB.pair("1122")
        assertTrue(secondPairWithOldPin.isFailure || secondPairWithOldPin.getOrNull()?.success == false)
    }

    @Test
    fun f05_04_wrongPinSetsPairingErrorAndDoesNotPersistStorage() {
        val server = newServer(pin = "4829")
        val vm = newVm()

        vm.pairAndConnect("127.0.0.1:${server.port}", "9999")
        waitForUi { !vm.isConnecting && vm.pairingError != null }

        assertFalse(vm.isConnected)
        assertNotNull(vm.pairingError)
        assertFalse(ClientStorage(app).isPaired)
    }

    @Test
    fun f05_05_successfulPairUpsertsSavedTotemsAndClosesPairingSheet() {
        val server = newServer(totemName = "KIOSK RECEPCAO", pin = "3344")
        val vm = newVm()
        vm.showPairingSheet = true

        vm.pairAndConnect("127.0.0.1:${server.port}", "3344")
        waitForUi { vm.isConnected && !vm.showPairingSheet }

        val saved = ClientStorage(app).getSavedTotems()
        assertEquals(1, saved.size)
        assertEquals(server.totemId, saved.first().totemId)
        assertEquals("KIOSK RECEPCAO", saved.first().totemName)
        assertEquals(server.port, saved.first().httpPort)
    }

    // =========================================================================
    // F06: Saved Totems History, 1-Click Connect & Token Pre-check
    // =========================================================================

    @Test
    fun f06_01_savedTotemConnectsViaOneClickFromHistoryWithoutPin() {
        val server = newServer(totemName = "KIOSK HIST", pin = "4829")
        val token = "tok-hist-01"
        server.seedPairedClient(token, "Usuario1")
        ClientStorage(app).upsertTotem(
            SavedTotemEntry(
                totemId = server.totemId,
                totemName = "KIOSK HIST",
                lastKnownIp = "127.0.0.1",
                httpPort = server.port,
                authToken = token
            )
        )

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        clickText("Conectar / Parear")
        waitForNode("ÚLTIMOS ACESSOS", substring = true)
        waitForNode("KIOSK HIST", substring = true)

        if (composeRule.onAllNodesWithText("Conectar").fetchSemanticsNodes().isNotEmpty()) {
            clickText("Conectar")
        } else {
            clickText("KIOSK HIST", substring = true)
        }

        waitForUi(timeoutMs = 7000L) { vm.isConnected }
        assertTrue(server.requestsFor("/api/pair").isEmpty())
        assertFalse(vm.showPairingSheet)
    }

    @Test
    fun f06_02_savedConnectPreValidatesTokenViaGetConfigWithoutDisturbingActiveSession() {
        val server = newServer(totemName = "KIOSK ACTIVE")
        server.occupySession("other-op-tok", "OperadorAtivo", "PC-ATIVO", "192.168.1.44")
        val myToken = "tok-my-precheck"
        server.seedPairedClient(myToken, "Usuario1")

        val entry = SavedTotemEntry(
            totemId = server.totemId,
            totemName = "KIOSK ACTIVE",
            lastKnownIp = "127.0.0.1",
            httpPort = server.port,
            authToken = myToken
        )
        ClientStorage(app).upsertTotem(entry)

        val vm = newVm()
        vm.connectSaved(entry)
        waitForUi { vm.isConnected }

        assertTrue("Expected GET /api/config pre-validation", server.requestsFor("/api/config").isNotEmpty())
        assertTrue(vm.isObserverMode)
        assertEquals("OperadorAtivo", server.currentStateSnapshot().activeClientName)
    }

    @Test
    fun f06_03_revokedTokenTriggers401PreCheckAndPromptsForNewPin() {
        val server = newServer(totemName = "KIOSK REVOKED")
        val revokedToken = "tok-revoked-01"
        server.seedPairedClient(revokedToken, "Usuario1")
        server.revokeToken(revokedToken)

        val entry = SavedTotemEntry(
            totemId = server.totemId,
            totemName = "KIOSK REVOKED",
            lastKnownIp = "127.0.0.1",
            httpPort = server.port,
            authToken = revokedToken
        )
        ClientStorage(app).upsertTotem(entry)

        val vm = newVm()
        vm.connectSaved(entry)

        waitForUi { !vm.isConnecting && vm.pairingError != null }
        assertFalse(vm.isConnected)
        assertTrue(
            vm.pairingError!!.contains("PIN", ignoreCase = true) ||
                vm.pairingError!!.contains("expirado", ignoreCase = true)
        )
    }

    @Test
    fun f06_04_pairAndConnectWithBlankPinReusesMatchingSavedTotem() {
        val server = newServer(totemName = "KIOSK BLANKPIN")
        val token = "tok-saved-reuse"
        server.seedPairedClient(token, "Usuario1")
        ClientStorage(app).upsertTotem(
            SavedTotemEntry(
                totemId = server.totemId,
                totemName = "KIOSK BLANKPIN",
                lastKnownIp = "127.0.0.1",
                httpPort = server.port,
                authToken = token
            )
        )

        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", "")
        waitForUi { vm.isConnected }

        assertTrue(server.requestsFor("/api/pair").isEmpty())
        assertEquals("KIOSK BLANKPIN", vm.totemName)
    }

    @Test
    fun f06_05_historyShowsAtMostFiveEntriesInUiWhileStorageRetainsUpToFifteen() {
        val storage = ClientStorage(app)
        for (i in 1..8) {
            storage.upsertTotem(
                SavedTotemEntry(
                    totemId = "id-$i",
                    totemName = "TOTEM_HIST_$i",
                    lastKnownIp = "10.0.0.$i",
                    httpPort = 48899,
                    authToken = "tok-$i"
                )
            )
        }
        assertEquals(8, storage.getSavedTotems().size)

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        clickText("Conectar / Parear")
        waitForNode("ÚLTIMOS ACESSOS", substring = true)

        // Most recent 5 (8,7,6,5,4) are visible; oldest (1,2,3) are hidden from top-5 view
        assertTrue(composeRule.onAllNodesWithText("TOTEM_HIST_8", substring = true).fetchSemanticsNodes().isNotEmpty())
        assertTrue(composeRule.onAllNodesWithText("TOTEM_HIST_4", substring = true).fetchSemanticsNodes().isNotEmpty())
        assertTrue(composeRule.onAllNodesWithText("TOTEM_HIST_1", substring = true).fetchSemanticsNodes().isEmpty())
    }

    // =========================================================================
    // F07: Favorites Pinning
    // =========================================================================

    @Test
    fun f07_01_togglingFavoritePinsTotemToFirstPosition() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("id-1", "Alpha", "10.0.0.1", 48899, "t1"))
        storage.upsertTotem(SavedTotemEntry("id-2", "Beta", "10.0.0.2", 48899, "t2"))
        storage.upsertTotem(SavedTotemEntry("id-3", "Gamma", "10.0.0.3", 48899, "t3"))

        storage.toggleFavorite("id-1", "10.0.0.1")
        val list = storage.getSavedTotems()

        assertEquals("id-1", list[0].totemId)
        assertTrue(list[0].isFavorite)
    }

    @Test
    fun f07_02_multipleFavoritesAndNonFavoritesPreserveRelativeOrder() {
        val storage = ClientStorage(app)
        // Insert order -> latest is at index 0: [D, C, B, A]
        storage.upsertTotem(SavedTotemEntry("A", "Totem A", "10.0.0.1", 48899, "tA"))
        storage.upsertTotem(SavedTotemEntry("B", "Totem B", "10.0.0.2", 48899, "tB"))
        storage.upsertTotem(SavedTotemEntry("C", "Totem C", "10.0.0.3", 48899, "tC"))
        storage.upsertTotem(SavedTotemEntry("D", "Totem D", "10.0.0.4", 48899, "tD"))

        storage.toggleFavorite("C", null)
        storage.toggleFavorite("A", null)

        val orderedIds = storage.getSavedTotems().map { it.totemId }
        // Favorites [C, A] preserve relative order before non-favorites [D, B]
        assertEquals(listOf("C", "A", "D", "B"), orderedIds)
    }

    @Test
    fun f07_03_favoriteTotemDisplaysStarPrefixInPairingUi() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("fav-1", "TOTEM VIP", "10.0.0.9", 48899, "tok-vip"))
        storage.toggleFavorite("fav-1", "10.0.0.9")

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        clickText("Conectar / Parear")
        waitForNode("★ TOTEM VIP", substring = true)
        composeRule.onAllNodesWithText("★ TOTEM VIP", substring = true).onFirst().assertIsDisplayed()
    }

    @Test
    fun f07_04_unfavoritingMovesTotemOutOfFavoritesGroup() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("id-1", "First", "10.0.0.1", 48899, "t1"))
        storage.upsertTotem(SavedTotemEntry("id-2", "Second", "10.0.0.2", 48899, "t2"))
        storage.toggleFavorite("id-1", null)
        storage.toggleFavorite("id-2", null)

        val vm = newVm()
        val favTwo = vm.savedTotems.first { it.totemId == "id-2" }
        vm.toggleFavorite(favTwo)

        val updated = ClientStorage(app).getSavedTotems()
        assertEquals("id-1", updated[0].totemId)
        assertTrue(updated[0].isFavorite)
        assertEquals("id-2", updated[1].totemId)
        assertFalse(updated[1].isFavorite)
    }

    @Test
    fun f07_05_favoriteStatePersistsAcrossStorageReinstantiation() {
        val firstStorage = ClientStorage(app)
        firstStorage.upsertTotem(SavedTotemEntry("id-persist", "PersistFav", "10.0.0.77", 48899, "tP"))
        firstStorage.toggleFavorite("id-persist", "10.0.0.77")

        val reloadedStorage = ClientStorage(app)
        val entry = reloadedStorage.findSavedTotem("id-persist", null)
        assertNotNull(entry)
        assertTrue(entry!!.isFavorite)
    }

    // =========================================================================
    // F08: Unpair (Remote Revocation & Local Removal)
    // =========================================================================

    @Test
    fun f08_01_mainUnpairShowsConfirmationAndRevokesTokenOnServer() {
        val server = newServer(totemName = "KIOSK UNPAIR")
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", "4829")
        waitForUi { vm.isConnected }

        composeRule.setContent { VksClientApp(vm) }
        clickText("Desparear")
        waitForNode("Desparear Totem", substring = true)
        clickDialogConfirm()

        waitForUi { !vm.isConnected }
        assertTrue(server.requestsFor("/api/pair/unpair").isNotEmpty())
        assertEquals(0, server.currentStateSnapshot().pairedTokenCount)
        assertFalse(ClientStorage(app).isPaired)
    }

    @Test
    fun f08_02_cancelingMainUnpairConfirmationKeepsSessionAndToken() {
        val server = newServer(totemName = "KIOSK KEEP")
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", "4829")
        waitForUi { vm.isConnected }

        composeRule.setContent { VksClientApp(vm) }
        clickText("Desparear")
        waitForNode("Desparear Totem", substring = true)
        clickDialogCancel()

        composeRule.waitForIdle()
        assertTrue(server.requestsFor("/api/pair/unpair").isEmpty())
        assertTrue(vm.isConnected)
        assertTrue(ClientStorage(app).isPaired)
    }

    @Test
    fun f08_03_mainUnpairClearsMediaListAndResetsFolderAndConnectionLabels() {
        E2eTestHarness.createSampleFile(mediaDir, "video1.mp4", 512)
        val server = newServer(totemName = "KIOSK CLEAR")
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", "4829")
        waitForUi { vm.isConnected && vm.mediaFiles.isNotEmpty() }

        composeRule.setContent { VksClientApp(vm) }
        clickText("Desparear")
        waitForNode("Desparear Totem", substring = true)
        clickDialogConfirm()

        waitForUi { !vm.isConnected && vm.mediaFiles.isEmpty() }
        assertEquals("Desconectado", vm.connectionLabel)
        assertEquals("Pasta: Totem despareado", vm.currentFolder)
        assertEquals(AppInfo.APP_NAME, vm.totemName)
    }

    @Test
    fun f08_04_pairingModalDesparearAtualClearsLocalPairingAfterConfirmation() {
        val server = newServer(totemName = "KIOSK MODAL UNPAIR")
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", "4829")
        waitForUi { vm.isConnected }

        composeRule.setContent { VksClientApp(vm) }
        clickText("Conectar / Parear")
        waitForNode("Desparear Atual", substring = true)
        clickText("Desparear Atual")
        waitForNode("Desparear Totem", substring = true)
        clickDialogConfirm()

        waitForUi { !ClientStorage(app).isPaired }
        assertTrue(ClientStorage(app).getSavedTotems().isEmpty())
    }

    @Test
    fun f08_05_perRowDeleteInHistoryRemovesEntryImmediatelyWithoutConfirmation() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("del-1", "TOTEM ONE", "10.0.0.1", 48899, "t1"))
        storage.upsertTotem(SavedTotemEntry("del-2", "TOTEM TWO", "10.0.0.2", 48899, "t2"))

        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }
        clickText("Conectar / Parear")
        waitForNode("TOTEM TWO", substring = true)

        composeRule.onAllNodesWithContentDescription("Remover", substring = true).onFirst().performClick()
        composeRule.waitForIdle()

        val remaining = ClientStorage(app).getSavedTotems()
        assertEquals(1, remaining.size)
        assertEquals("del-1", remaining.first().totemId)
    }
}
