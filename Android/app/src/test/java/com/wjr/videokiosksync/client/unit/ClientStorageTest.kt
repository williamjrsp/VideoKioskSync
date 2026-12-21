package com.wjr.videokiosksync.client.unit

import android.app.Application
import android.content.Context
import androidx.test.core.app.ApplicationProvider
import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.data.ClientStorage
import com.wjr.videokiosksync.client.model.SavedTotemEntry
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class ClientStorageTest {

    private lateinit var app: Application

    @Before
    fun setUp() {
        app = ApplicationProvider.getApplicationContext()
        app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE)
            .edit()
            .clear()
            .commit()
    }

    @Test
    fun freshDefaults_matchReferenceContract() {
        val storage = ClientStorage(app)
        assertEquals("Usuario1", storage.clientName)
        assertTrue(storage.darkTheme)
        assertFalse(storage.isPaired)
        assertEquals("", storage.pairedTotemId)
        assertEquals("", storage.pairedTotemName)
        assertEquals("", storage.lastKnownIp)
        assertEquals(AppInfo.DEFAULT_HTTP_PORT, storage.httpPort)
        assertEquals("", storage.authToken)
        assertTrue(storage.getSavedTotems().isEmpty())
    }

    @Test
    fun clientName_trimsWhitespaceAndResetsBlankToUsuario1() {
        val storage = ClientStorage(app)
        storage.clientName = "  Operador Recepção  "
        assertEquals("Operador Recepção", ClientStorage(app).clientName)

        storage.clientName = ""
        assertEquals("Usuario1", ClientStorage(app).clientName)

        storage.clientName = "   \t  "
        assertEquals("Usuario1", ClientStorage(app).clientName)
    }

    @Test
    fun darkTheme_persistsAcrossInstances() {
        val storage = ClientStorage(app)
        storage.darkTheme = false
        assertFalse(ClientStorage(app).darkTheme)
        storage.darkTheme = true
        assertTrue(ClientStorage(app).darkTheme)
    }

    @Test
    fun activePairing_andClearPairing_manageFieldsAndSavedEntry() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("t-100", "Totem Hall", "192.168.1.50", 8905, "tok-100"))

        val reloaded = ClientStorage(app)
        assertTrue(reloaded.isPaired)
        assertEquals("t-100", reloaded.pairedTotemId)
        assertEquals("Totem Hall", reloaded.pairedTotemName)
        assertEquals("192.168.1.50", reloaded.lastKnownIp)
        assertEquals(8905, reloaded.httpPort)
        assertEquals("tok-100", reloaded.authToken)

        reloaded.clearPairing()

        val afterClear = ClientStorage(app)
        assertFalse(afterClear.isPaired)
        assertEquals("", afterClear.pairedTotemId)
        assertEquals("", afterClear.pairedTotemName)
        assertEquals("", afterClear.lastKnownIp)
        assertEquals(AppInfo.DEFAULT_HTTP_PORT, afterClear.httpPort)
        assertEquals("", afterClear.authToken)
        assertTrue(afterClear.getSavedTotems().isEmpty())
    }

    @Test
    fun setActivePairing_requiresBothTotemIdAndTokenForIsPaired() {
        val storage = ClientStorage(app)
        storage.setActivePairing("id-1", "Name", "10.0.0.1", 0, "")
        assertFalse(storage.isPaired)
        assertEquals(AppInfo.DEFAULT_HTTP_PORT, storage.httpPort)

        storage.setActivePairing("", "Name", "10.0.0.1", 8900, "tok")
        assertFalse(storage.isPaired)

        storage.setActivePairing("id-1", "Name", "10.0.0.1", 8900, "tok")
        assertTrue(storage.isPaired)
        assertEquals(8900, storage.httpPort)
    }

    @Test
    fun upsertTotem_fiveArgAndEntryOverloads_deduplicateCaseInsensitivelyAndPreserveFavorite() {
        val storage = ClientStorage(app)
        storage.upsertTotem("Uuid-One", "", "10.0.0.10", 0, "tok-1")
        storage.toggleFavorite("uuid-one", null)

        val updated = storage.upsertTotem(
            SavedTotemEntry(
                totemId = "UUID-ONE",
                totemName = "Totem Atualizado",
                lastKnownIp = "10.0.0.99",
                httpPort = 8902,
                authToken = "tok-2"
            )
        )

        assertEquals(1, updated.size)
        val entry = updated.single()
        assertEquals("Totem Atualizado", entry.totemName)
        assertEquals("10.0.0.99", entry.lastKnownIp)
        assertEquals(8902, entry.httpPort)
        assertEquals("tok-2", entry.authToken)
        assertTrue(entry.isFavorite)
        assertTrue(entry.lastConnected.isNotBlank())
        assertEquals("10.0.0.99", storage.lastKnownIp)
        assertEquals("tok-2", storage.authToken)
    }

    @Test
    fun favoritesOrdering_pinsFavoritesFirstPreservingRelativeOrderAndSurvives15Cap() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("id-1", "One", "10.0.0.1", 48899, "t1"))
        storage.upsertTotem(SavedTotemEntry("id-2", "Two", "10.0.0.2", 48899, "t2"))
        storage.upsertTotem(SavedTotemEntry("id-3", "Three", "10.0.0.3", 48899, "t3"))
        storage.upsertTotem(SavedTotemEntry("id-4", "Four", "10.0.0.4", 48899, "t4"))
        storage.upsertTotem(SavedTotemEntry("id-5", "Five", "10.0.0.5", 48899, "t5"))

        storage.toggleFavorite("id-2", null)
        storage.toggleFavorite("id-4", null)

        assertEquals(
            listOf("id-2", "id-4", "id-5", "id-3", "id-1"),
            storage.getSavedTotems().map { it.totemId }
        )

        // Add 12 more non-favorites -> total 17, cap 15 keeps both favorites and evicts oldest non-favorites (id-1, id-3)
        for (i in 6..17) {
            storage.upsertTotem(SavedTotemEntry("id-$i", "Totem $i", "10.0.0.$i", 48899, "t$i"))
        }

        val capped = storage.getSavedTotems()
        assertEquals(15, capped.size)
        assertEquals("id-2", capped[0].totemId)
        assertEquals("id-4", capped[1].totemId)
        assertTrue(capped.none { it.totemId == "id-1" })
        assertTrue(capped.none { it.totemId == "id-3" })
        assertTrue(capped.any { it.totemId == "id-5" })
    }

    @Test
    fun findSavedTotem_matchesByTotemIdThenIpCaseInsensitively() {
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
    fun removeTotem_clearsActivePairingOnlyWhenActiveTotemRemoved() {
        val storage = ClientStorage(app)
        storage.upsertTotem(SavedTotemEntry("id-1", "One", "127.0.0.1", 48899, "t1"))
        storage.upsertTotem(SavedTotemEntry("id-2", "Two", "127.0.0.1", 8900, "t2"))
        // Active pairing is now id-2
        assertEquals("id-2", storage.pairedTotemId)

        // Removing id-1 must NOT remove id-2 or clear active pairing (even with shared IP)
        val afterFirstRemove = storage.removeTotem("id-1", "127.0.0.1")
        assertEquals(1, afterFirstRemove.size)
        assertEquals("id-2", afterFirstRemove.single().totemId)
        assertTrue(storage.isPaired)
        assertEquals("id-2", storage.pairedTotemId)

        // Removing active id-2 clears active pairing
        val afterSecondRemove = storage.removeTotem("ID-2", null)
        assertTrue(afterSecondRemove.isEmpty())
        assertFalse(storage.isPaired)
        assertEquals("", storage.pairedTotemId)
        assertEquals("", storage.authToken)
    }

    @Test
    fun corruptedSavedTotemsJson_returnsEmptyListWithoutThrowing() {
        app.getSharedPreferences("vks_client_prefs", Context.MODE_PRIVATE)
            .edit()
            .putString("saved_totems", "{not-valid-json[")
            .commit()

        val storage = ClientStorage(app)
        assertTrue(storage.getSavedTotems().isEmpty())
    }

    @Test
    fun concurrentUpsertTotem_acrossMultipleInstancesAndThreads_preservesAllEntries() {
        val threadCount = 12
        val readyLatch = CountDownLatch(threadCount)
        val startLatch = CountDownLatch(1)
        val doneLatch = CountDownLatch(threadCount)
        val errors = CopyOnWriteArrayList<Throwable>()

        val threads = (0 until threadCount).map { idx ->
            Thread({
                readyLatch.countDown()
                try {
                    startLatch.await(5, TimeUnit.SECONDS)
                    ClientStorage(app).upsertTotem(
                        SavedTotemEntry(
                            totemId = "conc-$idx",
                            totemName = "Totem $idx",
                            lastKnownIp = "10.0.0.$idx",
                            httpPort = 48899,
                            authToken = "tok-$idx"
                        )
                    )
                } catch (t: Throwable) {
                    errors.add(t)
                } finally {
                    doneLatch.countDown()
                }
            }, "ClientStorageRace-$idx").apply { start() }
        }

        assertTrue(readyLatch.await(5, TimeUnit.SECONDS))
        startLatch.countDown()
        assertTrue(doneLatch.await(10, TimeUnit.SECONDS))
        threads.forEach { it.join(1000) }

        assertTrue("Unexpected thread errors: $errors", errors.isEmpty())
        val saved = ClientStorage(app).getSavedTotems()
        assertEquals(threadCount, saved.size)
        assertEquals(
            (0 until threadCount).map { "conc-$it" }.toSet(),
            saved.map { it.totemId }.toSet()
        )
    }
}
