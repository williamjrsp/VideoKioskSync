package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.SessionManager
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SessionManagerTest {
    @Test
    fun fifoQueueObserverAndImmediateReleaseWhenEmpty() {
        val sm = SessionManager(
            sessionTimeoutMs = 5000L,
            livenessTimeoutMs = 200L,
            priorityGraceMs = 1500L
        )

        val r1 = sm.tryAcquireQueuedSession("tok1", "Op 1", "PC1", "10.0.0.1", null)
        assertTrue(r1.success)
        assertFalse(r1.isReadOnly)
        assertEquals(1, r1.queuePosition)

        val r2 = sm.tryAcquireQueuedSession("tok2", "Op 2", "PC2", "10.0.0.2", null)
        assertTrue(r2.success)
        assertTrue(r2.isReadOnly)
        assertEquals(2, r2.queuePosition)

        val r3 = sm.tryAcquireQueuedSession("tok3", "Op 3", "PC3", "10.0.0.3", null)
        assertTrue(r3.success)
        assertTrue(r3.isReadOnly)
        assertEquals(3, r3.queuePosition)

        val r4 = sm.tryAcquireQueuedSession("tok4", "Op 4", "PC4", "10.0.0.4", null)
        assertFalse(r4.success)

        // ForceUnlock promove Op 2
        sm.forceUnlock()
        assertFalse(sm.validateSession(r1.sessionId, "tok1"))
        assertTrue(sm.validateSession(r2.sessionId, "tok2"))
        assertFalse(sm.validateSession(r2.sessionId, "wrong-tok"))

        // releaseSession(null, null) nao deve derrubar sessoes ativas
        sm.releaseSession(null, null)
        assertTrue(sm.isSessionActive)

        // releaseSession com token errado nao deve liberar sessao de outro cliente
        sm.releaseSession(r2.sessionId, "wrong-tok")
        assertTrue(sm.validateSession(r2.sessionId, "tok2"))

        // Libera Op 2 e Op 3 -> sem observadores -> proximo assume imediatamente sem grace
        sm.releaseSession(r2.sessionId, "tok2")
        sm.releaseSession(r3.sessionId, "tok3")
        assertFalse(sm.isSessionActive)
        assertEquals(0, sm.priorityGraceRemainingSeconds)

        val rNew = sm.tryAcquireQueuedSession("tokNew", "Op New", "PCN", "10.0.0.9", null)
        assertTrue(rNew.success)
        assertNotNull(rNew.sessionId)
        assertFalse(rNew.isReadOnly)
    }
}
