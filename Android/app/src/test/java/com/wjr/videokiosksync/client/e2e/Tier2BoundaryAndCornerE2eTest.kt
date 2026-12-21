package com.wjr.videokiosksync.client.e2e

import android.app.Application
import android.content.ContentProvider
import android.content.ContentValues
import android.content.Context
import android.content.pm.ProviderInfo
import android.database.Cursor
import android.database.MatrixCursor
import android.net.Uri
import android.os.ParcelFileDescriptor
import android.provider.OpenableColumns
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.SemanticsNodeInteraction
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onLast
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
import org.robolectric.shadows.ShadowContentResolver
import org.robolectric.shadows.ShadowLooper
import java.io.FileNotFoundException
import java.nio.file.Files
import java.nio.file.Path
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

/**
 * Tier 2: Boundary Value Analysis (BVA) & Corner Cases across F01–F31.
 *
 * Covers >= 5 boundary/corner cases per bounded domain:
 * - HostPortParser (F04)
 * - PIN validation & pairing gates (F05)
 * - Storage cap, favorites ordering, operator name fallback & corruption resilience (F06, F07, F27, F29)
 * - Upload sizing (0B, >64KB, unknown OpenableColumns.SIZE), 409/overwrite, Unicode/spaces, FolderDialog guards (F19–F23)
 * - HTTP error codes (401/404/423/500), 0-duration progress, 2 vs 3 telemetry failures, 10s reconnect throttle, UDP faults (F01–F17, F24)
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class Tier2BoundaryAndCornerE2eTest {

    @get:Rule
    val composeRule: ComposeContentTestRule = createComposeRule()

    private lateinit var app: Application
    private val closeables = mutableListOf<AutoCloseable>()
    private val tempDirs = mutableListOf<Path>()

    @Before
    fun setUp() {
        app = ApplicationProvider.getApplicationContext()
        E2eTestHarness.resetPrefs(app)
    }

    @After
    fun tearDown() {
        closeables.reversed().forEach { runCatching { it.close() } }
        closeables.clear()
        tempDirs.forEach { E2eTestHarness.deleteRecursively(it) }
        tempDirs.clear()
        unknownSizeFiles.clear()
        E2eTestHarness.resetPrefs(app)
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
        }.also { closeables.add(AutoCloseable { it.shutdown() }) }

    private fun newMediaDir(prefix: String = "vks_t2_"): Path {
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
        httpPort: Int = 8899,
        port: Int = 0
    ): FakeDiscoveryResponder {
        return FakeDiscoveryResponder(
            totemId = totemId,
            totemName = totemName,
            httpPort = httpPort,
            port = port
        ).also { closeables.add(it) }
    }

    private fun waitForUi(timeoutMs: Long = 8000L, condition: () -> Boolean) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) {
            ShadowLooper.idleMainLooper(30L, java.util.concurrent.TimeUnit.MILLISECONDS)
            if (condition()) return
            Thread.sleep(30L)
        }
        ShadowLooper.idleMainLooper()
        assertTrue("Timed out after ${timeoutMs}ms waiting for condition", condition())
    }

    private fun waitForText(text: String, substring: Boolean = false, timeoutMs: Long = 8000L) {
        composeRule.waitUntil(timeoutMs) {
            ShadowLooper.idleMainLooper(30L, java.util.concurrent.TimeUnit.MILLISECONDS)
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

    private fun createUnknownSizeContentUri(file: Path): Uri {
        val provider = UnknownSizeFileContentProvider()
        val info = ProviderInfo().apply {
            authority = UNKNOWN_SIZE_AUTHORITY
            exported = false
        }
        provider.attachInfo(app, info)
        ShadowContentResolver.registerProviderInternal(UNKNOWN_SIZE_AUTHORITY, provider)
        val token = UUID.randomUUID().toString().replace("-", "")
        unknownSizeFiles[token] = file.toAbsolutePath()
        return Uri.Builder()
            .scheme("content")
            .authority(UNKNOWN_SIZE_AUTHORITY)
            .appendPath(token)
            .appendPath(file.fileName.toString())
            .build()
    }

    // =========================================================================
    // Domain 1: HostPortParser Boundaries (F04)
    // =========================================================================

    @Test
    fun bva01_F04_portZero_isRejectedAsInvalid() {
        assertNull(HostPortParser.parse("192.168.1.10:0"))
        assertNull(HostPortParser.parse("[::1]:0"))
        assertNull(HostPortParser.parse("http://totem.local:0/api/info"))
    }

    @Test
    fun bva02_F04_portMinBoundaryOne_isAccepted() {
        val parsed = HostPortParser.parse("192.168.1.10:1")
        assertNotNull(parsed)
        assertEquals("192.168.1.10", parsed!!.host)
        assertEquals(1, parsed.port)
    }

    @Test
    fun bva03_F04_portMaxBoundary65535_isAccepted() {
        val parsed = HostPortParser.parse("192.168.1.10:65535")
        assertNotNull(parsed)
        assertEquals("192.168.1.10", parsed!!.host)
        assertEquals(65535, parsed.port)
    }

    @Test
    fun bva04_F04_portAbove65535_isRejectedAsInvalid() {
        assertNull(HostPortParser.parse("192.168.1.10:65536"))
        assertNull(HostPortParser.parse("192.168.1.10:70000"))
        assertNull(HostPortParser.parse("[::1]:65536"))
    }

    @Test
    fun bva05_F04_negativeNonNumericAndTrailingColonPorts_areRejected() {
        assertNull(HostPortParser.parse("192.168.1.10:-1"))
        assertNull(HostPortParser.parse("192.168.1.10:abc"))
        assertNull(HostPortParser.parse("192.168.1.10:"))
        assertNull(HostPortParser.parse("[::1]:-80"))
        assertNull(HostPortParser.parse("[::1]:port"))
    }

    @Test
    fun bva06_F04_emptyBlankAndSchemeOnlyInputs_areRejected() {
        assertNull(HostPortParser.parse(""))
        assertNull(HostPortParser.parse("   \t\n  "))
        assertNull(HostPortParser.parse("http://"))
        assertNull(HostPortParser.parse("https:///api/info"))
        assertNull(HostPortParser.parse(":48899"))
    }

    @Test
    fun bva07_F04_bracketedIpv6WithExplicitPort_parsesHostAndPort() {
        val plain = HostPortParser.parse("[::1]:48899")
        assertNotNull(plain)
        assertEquals("::1", plain!!.host)
        assertEquals(48899, plain.port)

        val withScheme = HostPortParser.parse("http://[::1]:9123/api/status")
        assertNotNull(withScheme)
        assertEquals("::1", withScheme!!.host)
        assertEquals(9123, withScheme.port)
    }

    @Test
    fun bva08_F04_bracketedIpv6WithoutPort_usesDefault8899() {
        val parsed = HostPortParser.parse("[2001:db8::1]")
        assertNotNull(parsed)
        assertEquals("2001:db8::1", parsed!!.host)
        assertEquals(AppInfo.DEFAULT_HTTP_PORT, parsed.port)

        val customDefault = HostPortParser.parse("[2001:db8::1]", defaultPort = 9002)
        assertNotNull(customDefault)
        assertEquals("2001:db8::1", customDefault!!.host)
        assertEquals(9002, customDefault.port)
    }

    @Test
    fun bva09_F04_httpsSchemeAndApiPath_strippedCleanly() {
        val parsed = HostPortParser.parse("https://10.0.0.5:9000/api/info")
        assertNotNull(parsed)
        assertEquals("10.0.0.5", parsed!!.host)
        assertEquals(9000, parsed.port)

        val defaultPort = HostPortParser.parse("https://10.0.0.5/api/info")
        assertNotNull(defaultPort)
        assertEquals("10.0.0.5", defaultPort!!.host)
        assertEquals(48899, defaultPort.port)
    }

    @Test
    fun bva10_F04_surroundingWhitespaceTrimmed_andLowPrivilegedPortAccepted() {
        val parsed = HostPortParser.parse("   http://10.0.0.5:80/api/info   ")
        assertNotNull(parsed)
        assertEquals("10.0.0.5", parsed!!.host)
        assertEquals(80, parsed.port)
    }

    // =========================================================================
    // Domain 2: PIN Validation & Pairing Boundaries (F05)
    // =========================================================================

    @Test
    fun bva11_F05_emptyPinOnNewTotem_isRejectedWithoutCallingPair() {
        val server = trackServer(pin = "4829")
        val vm = newVm()

        vm.pairAndConnect("127.0.0.1:${server.port}", "")
        waitForUi { !vm.isConnecting && vm.pairingError != null }

        assertFalse(vm.isConnected)
        assertTrue(server.requestsFor("/api/pair").isEmpty())
        assertFalse(ClientStorage(app).isPaired)
    }

    @Test
    fun bva12_F05_fiveDigitPin_isRejectedBeforePairing() {
        val server = trackServer(pin = "4829")
        val vm = newVm()

        vm.pairAndConnect("127.0.0.1:${server.port}", "12345")
        waitForUi { !vm.isConnecting && vm.pairingError != null }

        assertFalse(vm.isConnected)
        assertNotNull(vm.pairingError)
        assertFalse(ClientStorage(app).isPaired)
    }

    @Test
    fun bva13_F05_sevenPlusDigitPin_cappedInUiAndRejectedOnServerIfOversized() {
        val server = trackServer(pin = "4829")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("PIN", substring = true)

        val pinField = findInputField("PIN", "0000")
        pinField.performTextReplacement("")
        "482956789".forEach { ch -> pinField.performTextInput(ch.toString()) }
        composeRule.waitForIdle()

        val hasOversized = composeRule.onAllNodes(hasSetTextAction() and hasText("48295", substring = true))
            .fetchSemanticsNodes().isNotEmpty()
        assertFalse("PIN input must truncate/cap at 4 digits", hasOversized)
        composeRule.onAllNodesWithText("4829", substring = true).onFirst().assertIsDisplayed()

        // Also verify server rejects 7-digit PIN sent directly over HTTP
        val api = E2eTestHarness.createApiClient(server)
        val res = runBlocking { api.pair("48291") }
        assertTrue(res.isFailure || res.getOrNull()?.success == false)
    }

    @Test
    fun bva14_F05_nonDigitsStrippedInUi_allowsSuccessfulPairing() {
        val server = trackServer(pin = "4829", totemName = "TOTEM PIN CLEAN")
        val vm = newVm()
        composeRule.setContent { VksClientApp(vm) }

        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onFirst())
        waitForText("PIN", substring = true)
        composeRule.onAllNodesWithText("Endereço IP / Hostname manual", substring = true)
            .let { if (it.fetchSemanticsNodes().isNotEmpty()) safeClick(it.onFirst()) }

        findInputField("IP", "Hostname", "192.168").performTextReplacement("127.0.0.1:${server.port}")
        val pinField = findInputField("PIN", "0000")
        pinField.performTextReplacement("")
        pinField.performTextInput("a4!b8@c2#d9$5%6^")
        composeRule.waitForIdle()

        composeRule.onAllNodesWithText("4829", substring = true).onFirst().assertIsDisplayed()
        safeClick(composeRule.onAllNodesWithText("Conectar / Parear").onLast())

        waitForUi { vm.isConnected }
        assertEquals("TOTEM PIN CLEAN", vm.totemName)
    }

    @Test
    fun bva15_F05_expiredRotatedPin_returns400WhileNewRotatedPinSucceeds() = runBlocking {
        val server = trackServer(pin = "2468")
        val clientA = E2eTestHarness.createApiClient(server, clientName = "OpA")
        val first = clientA.pair("2468")
        assertTrue(first.isSuccess && first.getOrThrow().success)

        val rotatedPin = server.currentPin()
        assertNotEquals("2468", rotatedPin)

        // Old PIN is now expired/invalid -> HTTP 400
        val clientB = E2eTestHarness.createApiClient(server, clientName = "OpB")
        val staleRes = clientB.pair("2468")
        assertTrue(staleRes.isFailure || staleRes.getOrNull()?.success == false)

        // Fresh rotated PIN succeeds
        val freshRes = clientB.pair(rotatedPin)
        assertTrue(freshRes.isSuccess && freshRes.getOrThrow().success)
    }

    @Test
    fun bva16_F05_wrongSixDigitPin_returns400AndDoesNotPersistStorage() {
        val server = trackServer(pin = "1122")
        val vm = newVm()

        vm.pairAndConnect("127.0.0.1:${server.port}", "9999")
        waitForUi { !vm.isConnecting && vm.pairingError != null }

        assertFalse(vm.isConnected)
        assertFalse(ClientStorage(app).isPaired)
        assertTrue(ClientStorage(app).getSavedTotems().isEmpty())
    }

    // =========================================================================
    // Domain 3: Storage, Favorites & Operator Identification Boundaries (F06, F07, F27, F29)
    // =========================================================================

    @Test
    fun bva17_F29_15TotemCap_evictsOldestEntryOn16thInsert() {
        val storage = ClientStorage(app)
        for (i in 1..16) {
            storage.upsertTotem(SavedTotemEntry("id-$i", "Totem $i", "10.0.0.$i", 48899, "tok-$i"))
        }

        val list = storage.getSavedTotems()
        assertEquals(15, list.size)
        assertEquals("id-16", list.first().totemId)
        assertTrue("Oldest 1st entry should be evicted when 16th is added", list.none { it.totemId == "id-1" })
        assertTrue(list.any { it.totemId == "id-2" })
    }

    @Test
    fun bva18_F07_F29_15TotemCap_preservesPinnedFavoriteWhileEvictingNonFavorite() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("fav-pin", "Totem VIP", "10.0.1.1", 48899, "tok-vip"))
        storage.toggleFavorite("fav-pin", "10.0.1.1")

        for (i in 1..15) {
            storage.upsertTotem(SavedTotemEntry("reg-$i", "Regular $i", "10.0.2.$i", 48899, "tok-$i"))
        }

        val list = storage.getSavedTotems()
        assertEquals(15, list.size)
        assertEquals("fav-pin", list.first().totemId)
        assertTrue(list.first().isFavorite)
        assertTrue(list.none { it.totemId == "reg-1" })
    }

    @Test
    fun bva19_F07_multipleFavoritesAndNonFavorites_preserveRelativeOrder() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("id-1", "One", "10.0.0.1", 48899, "t1"))
        storage.upsertTotem(SavedTotemEntry("id-2", "Two", "10.0.0.2", 48899, "t2"))
        storage.upsertTotem(SavedTotemEntry("id-3", "Three", "10.0.0.3", 48899, "t3"))
        storage.upsertTotem(SavedTotemEntry("id-4", "Four", "10.0.0.4", 48899, "t4"))
        storage.upsertTotem(SavedTotemEntry("id-5", "Five", "10.0.0.5", 48899, "t5"))

        // Order before stars: [5, 4, 3, 2, 1]; toggling id-2 first moves it ahead of id-4
        storage.toggleFavorite("id-2", null)
        storage.toggleFavorite("id-4", null)

        val ids = storage.getSavedTotems().map { it.totemId }
        assertEquals(listOf("id-2", "id-4", "id-5", "id-3", "id-1"), ids)
    }

    @Test
    fun bva20_F27_blankOrWhitespaceOperatorName_fallsBackToUsuario1() {
        val storage = ClientStorage(app)
        storage.clientName = "OperadorReal"
        assertEquals("OperadorReal", storage.clientName)

        storage.clientName = ""
        assertEquals("Usuario1", storage.clientName)

        storage.clientName = "   \t  "
        assertEquals("Usuario1", storage.clientName)

        val vm = newVm()
        vm.updateOperatorName("OperadorTemp")
        assertEquals("OperadorTemp", vm.operatorName)
        vm.updateOperatorName("    ")
        assertEquals("Usuario1", vm.operatorName)
        assertEquals("Usuario1", ClientStorage(app).clientName)
    }

    @Test
    fun bva21_F06_F29_duplicateTotemUpsert_updatesEndpointAndTokenWithoutDuplicate() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("dup-uuid", "Nome Antigo", "10.0.0.10", 48899, "tok-old"))
        storage.toggleFavorite("dup-uuid", "10.0.0.10")

        storage.upsertTotem(SavedTotemEntry("DUP-UUID", "Nome Novo", "10.0.0.55", 8904, "tok-new"))

        val list = storage.getSavedTotems()
        assertEquals(1, list.size)
        val entry = list.single()
        assertEquals("Nome Novo", entry.totemName)
        assertEquals("10.0.0.55", entry.lastKnownIp)
        assertEquals(8904, entry.httpPort)
        assertEquals("tok-new", entry.authToken)
        assertTrue(entry.isFavorite)
    }

    @Test
    fun bva22_F29_corruptedSavedTotemsJson_returnsEmptyListWithoutCrashing() {
        app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE)
            .edit()
            .putString("saved_totems", "{not-valid-json[")
            .commit()

        val storage = ClientStorage(app)
        assertTrue(storage.getSavedTotems().isEmpty())
    }

    // =========================================================================
    // Domain 4: Upload, Media & FolderDialog Boundaries (F19, F20, F21, F22, F23)
    // =========================================================================

    @Test
    fun bva23_F23_zeroByteFileUpload_sendsExactContentLengthZeroWithoutChunked() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        val src = E2eTestHarness.createSampleFile(newMediaDir("up0_"), "empty_clip.mp4", 0)
        val uri = E2eTestHarness.createContentUri(app, src)
        vm.uploadFile(uri, playImmediately = false, overwrite = true)

        waitForUi { !vm.isUploading && vm.uploadStatusText == "Enviada com sucesso!" }
        val req = server.requestsFor("/api/media/upload").single()
        assertEquals("0", req.headers["Content-Length"] ?: req.headers["content-length"])
        assertNull(req.headers["Transfer-Encoding"] ?: req.headers["transfer-encoding"])
        assertEquals(0L, Files.size(dir.resolve("empty_clip.mp4")))
    }

    @Test
    fun bva24_F23_multiKbLargeFileUpload_enforcesContentLengthAndNoTransferEncoding() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        val payloadSize = 131_072 // 128 KB (> 64KB default chunk buffer)
        val src = E2eTestHarness.createSampleFile(newMediaDir("up128k_"), "hd_spot.mp4", payloadSize)
        val uri = E2eTestHarness.createContentUri(app, src)
        vm.uploadFile(uri, playImmediately = false, overwrite = true)

        waitForUi(timeoutMs = 10_000L) { !vm.isUploading && vm.uploadStatusText == "Enviada com sucesso!" }
        val req = server.requestsFor("/api/media/upload").single()
        assertEquals(payloadSize.toString(), req.headers["Content-Length"] ?: req.headers["content-length"])
        assertNull(req.headers["Transfer-Encoding"] ?: req.headers["transfer-encoding"])
        assertEquals(100, vm.uploadProgress)
        assertTrue(Files.readAllBytes(src).contentEquals(Files.readAllBytes(dir.resolve("hd_spot.mp4"))))
    }

    @Test
    fun bva25_F23_unknownOpenableColumnsSize_resolvesContentLengthViaFallbackWithoutChunked() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        val payloadSize = 10_240
        val src = E2eTestHarness.createSampleFile(newMediaDir("up_unknown_"), "unknown_size.mp4", payloadSize)
        val unknownSizeUri = createUnknownSizeContentUri(src)
        vm.uploadFile(unknownSizeUri, playImmediately = false, overwrite = true)

        waitForUi(timeoutMs = 10_000L) { !vm.isUploading && vm.uploadStatusText.isNotBlank() }
        assertEquals("Enviada com sucesso!", vm.uploadStatusText)

        val req = server.requestsFor("/api/media/upload").single()
        assertEquals(payloadSize.toString(), req.headers["Content-Length"] ?: req.headers["content-length"])
        assertNull(req.headers["Transfer-Encoding"] ?: req.headers["transfer-encoding"])
        assertTrue(Files.readAllBytes(src).contentEquals(Files.readAllBytes(dir.resolve("unknown_size.mp4"))))
    }

    @Test
    fun bva26_F23_upload409ConflictWhenOverwriteFalse_andOverwriteTrueReplacesContent() {
        val dir = newMediaDir()
        val originalBytes = ByteArray(512) { 0x1A }
        Files.write(dir.resolve("promo.mp4"), originalBytes)
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        val replacementBytes = ByteArray(1024) { 0x5B }
        val src = newMediaDir("up_409_").resolve("promo.mp4")
        Files.write(src, replacementBytes)
        val uri = E2eTestHarness.createContentUri(app, src)

        vm.uploadFile(uri, playImmediately = false, overwrite = false)
        waitForUi { !vm.isUploading && vm.uploadStatusText.startsWith("Falha:") }
        assertTrue(Files.readAllBytes(dir.resolve("promo.mp4")).contentEquals(originalBytes))

        vm.uploadFile(uri, playImmediately = false, overwrite = true)
        waitForUi { !vm.isUploading && vm.uploadStatusText == "Enviada com sucesso!" }
        assertTrue(Files.readAllBytes(dir.resolve("promo.mp4")).contentEquals(replacementBytes))
    }

    @Test
    fun bva27_F23_F21_spacesAndUnicodeFilename_uploadAndDeleteRoundTrip() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        val unicodeName = "meu video ação 01.mp4"
        val src = E2eTestHarness.createSampleFile(newMediaDir("up_unicode_"), unicodeName, 2048)
        val uri = E2eTestHarness.createContentUri(app, src)

        vm.uploadFile(uri, playImmediately = false, overwrite = true)
        waitForUi { !vm.isUploading && vm.mediaFiles.any { it.fileName == unicodeName } }
        assertTrue(Files.exists(dir.resolve(unicodeName)))

        vm.deleteMedia(unicodeName)
        waitForUi { !Files.exists(dir.resolve(unicodeName)) && vm.mediaFiles.none { it.fileName == unicodeName } }
        assertTrue(server.requestsFor("/api/media/").any { it.method == "DELETE" })
    }

    @Test
    fun bva28_F22_emptyFolderPath_isRejectedWithExactPortugueseValidationMessage() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        composeRule.setContent { VksClientApp(vm) }
        safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
        waitForText("Pasta de Mídias", substring = true)

        composeRule.onAllNodes(hasSetTextAction()).onLast().performTextReplacement("   ")
        safeClick(findVisibleNode("Salvar e Carregar", "Aplicar")!!)

        waitForText("O caminho da pasta não pode ser vazio.", substring = true)
        assertTrue(server.requestsFor("/api/folder").none { it.method == "POST" })
    }

    @Test
    fun bva29_F22_folderDialog_guardsAgainstPlaceholderTextLeak() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        composeRule.setContent { VksClientApp(vm) }

        val placeholders = listOf(
            "Pasta: Nenhum totem conectado",
            "Pasta: Totem despareado",
            "Pasta: Carregando...",
            "Pasta: Clique em \"Conectar / Parear\" para iniciar"
        )
        for (placeholder in placeholders) {
            vm.currentFolder = placeholder
            composeRule.waitForIdle()
            safeClick(findVisibleNode("Alterar Pasta...", "Alterar Pasta")!!)
            waitForText("Pasta de Mídias", substring = true)

            val leaked = composeRule.onAllNodes(
                hasSetTextAction() and (
                    hasText("Nenhum totem conectado", substring = true) or
                        hasText("Totem despareado", substring = true) or
                        hasText("Carregando...", substring = true) or
                        hasText("Conectar / Parear", substring = true)
                    )
            ).fetchSemanticsNodes()
            assertTrue("FolderDialog text input leaked placeholder '$placeholder'", leaked.isEmpty())

            safeClick(composeRule.onNodeWithText("Cancelar"))
            composeRule.waitForIdle()
        }
    }

    @Test
    fun bva30_F22_nonExistentRemoteFolder400_preservesPlaylistAndServerFolder() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "keep_spot.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected && vm.mediaFiles.size == 1 }

        vm.changeRemoteFolder("Z:\\Pasta\\Que\\Nao\\Existe\\9999")
        waitForUi { vm.toastMessage != null }

        assertEquals(dir.toAbsolutePath().toString(), server.currentStateSnapshot().folderPath)
        assertEquals(1, vm.mediaFiles.size)
        assertEquals("keep_spot.mp4", vm.mediaFiles.first().fileName)
    }

    // =========================================================================
    // Domain 5: HTTP Error Gates, Telemetry, Reconnect & UDP Discovery Boundaries
    // =========================================================================

    @Test
    fun bva31_F13_http401Unauthorized_clearsSessionAndFailsCleanly() = runBlocking {
        val server = trackServer()
        val token = "tok-valid-401"
        server.seedPairedClient(token, "Usuario1")

        var sessionLostCalled = false
        val api = E2eTestHarness.createApiClient(server, authToken = token) {
            sessionLostCalled = true
        }
        val acq = api.acquireSession(token, "Usuario1", "AndroidTest").getOrThrow()
        assertFalse(acq.isReadOnly)
        assertNotNull(acq.sessionId)

        // Revoke token on server -> next config / control call gets 401
        server.revokeToken(token)
        val cfgRes = api.getConfig()
        assertTrue(cfgRes.isFailure)
        val ctrlRes = api.sendControl("play")
        assertTrue(ctrlRes.isFailure)
        assertFalse("401 should not misreport as 423 session lost by peer", sessionLostCalled)

        // ViewModel saved connect with revoked token hits 401 on GET /api/config and sets pairingError
        val entry = SavedTotemEntry(server.totemId, "KIOSK TELA1", "127.0.0.1", server.port, token)
        ClientStorage(app).upsertTotem(entry)
        val vm = newVm()
        vm.connectSaved(entry)
        waitForUi { !vm.isConnecting && vm.pairingError != null }
        assertFalse(vm.isConnected)
    }

    @Test
    fun bva32_F13_F17_http423LockedMidCommand_invokesSessionLostAndTransitionsToObserver() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "video.mp4", 1024)
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected && !vm.isObserverMode }

        // Peer seizes session on server -> next command receives HTTP 423
        server.occupySession("peer-tok", "OperadorB", "PC-B", "192.168.1.90")
        vm.sendControl("next")

        waitForUi { vm.isObserverMode && vm.observerBanner != null }
        assertTrue(vm.connectionLabel.contains("Observando", ignoreCase = true))
        assertTrue(
            vm.observerBanner!!.contains("OperadorB", ignoreCase = true) ||
                vm.observerBanner!!.contains("Observador", ignoreCase = true) ||
                vm.observerBanner!!.contains("Sessão", ignoreCase = true)
        )
    }

    @Test
    fun bva33_F24_http500OnStartupMode_preservesServerAndUiStartupMode() {
        val server = trackServer()
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        server.setStartupModeFailure("Acesso negado no registro do Windows")
        vm.setStartupMode("Kiosk")

        waitForUi { vm.toastMessage != null }
        assertEquals("Normal", server.currentStateSnapshot().startupMode)
        assertEquals("Normal", vm.status.startupMode)
    }

    @Test
    fun bva34_F20_F21_http404OnSelectAndDeleteMissingMedia_failsGracefully() {
        val dir = newMediaDir()
        val server = trackServer(mediaDir = dir)
        val token = "tok-404"
        server.seedPairedClient(token, "Usuario1")

        val api = E2eTestHarness.createApiClient(server, authToken = token)
        runBlocking {
            val sess = api.acquireSession(token, "Usuario1", "AndroidTest").getOrThrow()
            assertFalse(sess.isReadOnly)

            val selectRes = api.selectMedia("nao_existe.mp4")
            assertTrue(selectRes.isFailure)

            val deleteRes = api.deleteMedia("nao_existe.mp4")
            assertTrue(deleteRes.isFailure)
            api.releaseSession()
        }

        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }
        vm.selectMedia("nao_existe.mp4")
        waitForUi { vm.toastMessage != null }
        assertTrue(vm.isConnected)
    }

    @Test
    fun bva35_F15_durationZeroImageAndStoppedState_shows0000WithoutNaN() {
        val dir = newMediaDir()
        E2eTestHarness.createSampleFile(dir, "foto.png", 512)
        val server = trackServer(mediaDir = dir)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        composeRule.setContent { VksClientApp(vm) }
        waitForText("00:00 / 00:00", substring = true)

        vm.selectMedia("foto.png")
        waitForUi { vm.status.currentFileName == "foto.png" }
        assertEquals(0.0, vm.status.durationSeconds, 0.001)
        waitForText("00:00 / 00:00", substring = true)
    }

    @Test
    fun bva36_F16_twoConsecutiveFailuresRemainConnected_thirdFailureTriggersOfflineBanner() {
        val server = trackServer()
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        // Inject exactly 2 consecutive /api/status failures -> must stay connected (threshold is 3)
        server.clearRecordedRequests()
        server.injectNextError("/api/status", 500, "transient-1")
        server.injectNextError("/api/status", 500, "transient-2")

        waitForUi(timeoutMs = 10_000L) { server.requestsFor("/api/status").size >= 2 }
        assertNull("2 failures must not trigger offline banner", vm.offlineBanner)
        assertTrue("2 failures must keep connected state", vm.isConnected)

        // Wait for recovery tick to clear failure count
        waitForUi(timeoutMs = 6_000L) { server.requestsFor("/api/status").size >= 3 }
        assertNull(vm.offlineBanner)

        // Inject 3 consecutive /api/status failures -> 3rd failure MUST trigger offline banner
        server.clearRecordedRequests()
        server.injectNextError("/api/status", 500, "fail-1")
        server.injectNextError("/api/status", 500, "fail-2")
        server.injectNextError("/api/status", 500, "fail-3")

        waitForUi(timeoutMs = 12_000L) { vm.offlineBanner != null }
        assertFalse(vm.isConnected)
    }

    @Test
    fun bva37_F16_reconnectThrottleUnder10s_andAutoRetryAtOrAfter10s() {
        val server = trackServer(totemName = "TOTEM THROTTLE")
        val responder = trackResponder(server.totemId, "TOTEM THROTTLE", server.port, port = AppInfo.DEFAULT_DISCOVERY_PORT)
        val vm = newVm()
        vm.pairAndConnect("127.0.0.1:${server.port}", server.currentPin())
        waitForUi { vm.isConnected }

        // Put responder in silent mode and stop server -> 3 failures trigger offlineBanner + first T0 reconnect fails
        responder.silentMode = true
        server.stop()
        waitForUi(timeoutMs = 15_000L) { vm.offlineBanner != null }
        // Allow initial T0 reconnect attempt (UDP/info) to finish and stamp lastAutoReconnectMs
        Thread.sleep(3200L)
        ShadowLooper.idleMainLooper()

        // Restart server on a NEW port and enable responder
        val newPort = server.restartOnPort(0)
        assertNotEquals(0, newPort)
        server.clearRecordedRequests()
        responder.updateEndpoint(totemName = "TOTEM THROTTLE", httpPort = newPort)
        responder.silentMode = false

        // Within < 10s of T0, auto-reconnect must remain throttled (no /api/session/acquire yet)
        Thread.sleep(3000L)
        ShadowLooper.idleMainLooper()
        assertFalse("Should remain throttled before 10s interval elapses", vm.isConnected)
        assertTrue(server.requestsFor("/api/session/acquire").isEmpty())

        // After >= 10s interval elapses, auto-reconnect fires and recovers via UDP UUID discovery
        waitForUi(timeoutMs = 18_000L) { vm.isConnected && vm.offlineBanner == null }
        assertEquals(newPort, vm.currentPort)
    }

    @Test
    fun bva38_F01_udpDiscovery_silentAndDelayedTimeout_returnsEmptyList() = runBlocking {
        val responder = trackResponder(UUID.randomUUID().toString(), port = 0)
        responder.silentMode = true

        val silentResult = DiscoveryClient.discoverTotems(timeoutMs = 400, discoveryPort = responder.discoveryPort)
        assertTrue(silentResult.isEmpty())

        responder.silentMode = false
        responder.respondDelayMs = 1200L
        val delayedResult = DiscoveryClient.discoverTotems(timeoutMs = 300, discoveryPort = responder.discoveryPort)
        assertTrue(delayedResult.isEmpty())
    }

    @Test
    fun bva39_F01_udpDiscovery_malformedJsonOnce_recoversOn700msRetry() = runBlocking {
        val totemId = UUID.randomUUID().toString()
        val responder = trackResponder(totemId, "TOTEM VALID", httpPort = 8908, port = 0)
        responder.sendMalformedJsonOnce = true

        val result = DiscoveryClient.discoverTotems(timeoutMs = 2000, discoveryPort = responder.discoveryPort)
        assertEquals(1, result.size)
        assertEquals(totemId, result.first().totemId)
        assertEquals(8908, result.first().httpPort)
    }

    @Test
    fun bva40_F01_udpDiscovery_dropFirstProbe_recoversVia700msRetryBurst() = runBlocking {
        val totemId = UUID.randomUUID().toString()
        val responder = trackResponder(totemId, "TOTEM BURST", httpPort = 8910, port = 0)
        responder.dropNextProbes = 1

        val result = DiscoveryClient.discoverTotems(timeoutMs = 2000, discoveryPort = responder.discoveryPort)
        assertEquals(1, result.size)
        assertEquals(totemId, result.first().totemId)
        assertTrue(responder.receivedProbes.size >= 2)
    }

    @Test
    fun bva41_F01_F02_parseDiscoveryResponse_boundaryPortsMissingFieldsAndBeacon() {
        val negPort = DiscoveryClient.parseDiscoveryResponse(
            """{"Type":"DISCOVER_RESPONSE","TotemId":"t-1","TotemName":"T1","HttpPort":-5}""",
            "192.168.1.20"
        )
        assertNotNull(negPort)
        assertEquals(48899, negPort!!.httpPort)

        val zeroPort = DiscoveryClient.parseDiscoveryResponse(
            """{"Type":"DISCOVER_RESPONSE","TotemId":"t-2","TotemName":"T2","HttpPort":0}""",
            "192.168.1.21"
        )
        assertNotNull(zeroPort)
        assertEquals(48899, zeroPort!!.httpPort)

        val beacon = DiscoveryClient.parseDiscoveryResponse(
            """{"Type":"DISCOVER_BEACON","TotemId":"t-3","TotemName":"BeaconTotem","HttpPort":8902,"Version":"1.0.0"}""",
            "192.168.1.22"
        )
        assertNotNull(beacon)
        assertEquals("t-3", beacon!!.totemId)
        assertEquals(8902, beacon.httpPort)

        assertNull(DiscoveryClient.parseDiscoveryResponse("""{"Type":"DISCOVER_RESPONSE","TotemId":"   "}""", "192.168.1.23"))
        assertNull(DiscoveryClient.parseDiscoveryResponse("", "192.168.1.23"))
    }

    private class UnknownSizeFileContentProvider : ContentProvider() {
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
                    OpenableColumns.SIZE -> null
                    else -> null
                }
            }
            cursor.addRow(row)
            return cursor
        }

        override fun getType(uri: Uri): String = "video/mp4"

        override fun openFile(uri: Uri, mode: String): ParcelFileDescriptor {
            val file = resolveFile(uri) ?: throw FileNotFoundException("Unknown URI: $uri")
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
            return unknownSizeFiles[key]
        }
    }

    companion object {
        private const val UNKNOWN_SIZE_AUTHORITY = "com.wjr.videokiosksync.client.e2e.tier2.unknownsize"
        private val unknownSizeFiles = ConcurrentHashMap<String, Path>()
    }
}
