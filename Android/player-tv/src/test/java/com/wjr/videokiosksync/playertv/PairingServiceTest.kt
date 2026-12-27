package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.PairingService
import com.wjr.videokiosksync.playertv.data.PlayerConfig
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.file.Files

class PairingServiceTest {
    @Test
    fun pinGenerationValidationAndFixedPasswordFlow() {
        val tempDir = Files.createTempDirectory("vks_tv_pair_test").toFile()
        try {
            val cfg = PlayerConfig(tempDir, tempDir.resolve("media"))
            val pairing = PairingService(cfg)

            val pin1 = pairing.getCurrentPin()
            assertEquals(4, pin1.length)
            assertTrue(AppInfo.isValidFourDigitPin(pin1))
            assertFalse(AppInfo.isValidFourDigitPin("1111"))
            assertFalse(AppInfo.isValidFourDigitPin("1234"))

            val (badOk, _, _) = pairing.validatePinAndPair("0000", "Tester")
            assertFalse(badOk)

            val (ok, token, err) = pairing.validatePinAndPair(pin1, "TV Remote")
            assertTrue("Expected pairing success, got: $err", ok)
            assertNotNull(token)
            assertNotEquals(pin1, pairing.getCurrentPin())

            val (valid, clientName) = pairing.isTokenValid(token)
            assertTrue(valid)
            assertEquals("TV Remote", clientName)
            assertTrue(pairing.canTokenSetFixedPassword(token))

            val (weakPwdOk, _) = pairing.setFixedPassword("12345678")
            assertFalse(weakPwdOk)

            val (strongPwdOk, pwdErr) = pairing.setFixedPassword("48291057")
            assertTrue("Expected fixed password success, got: $pwdErr", strongPwdOk)

            val (renewOk, renewToken, _) = pairing.validateFixedPasswordAndPair("48291057", "TV Remote 2")
            assertTrue(renewOk)
            assertNotNull(renewToken)
            assertFalse(pairing.canTokenSetFixedPassword(renewToken))
        } finally {
            tempDir.deleteRecursively()
        }
    }

    @Test
    fun fixedPasswordPolicyAllowsSymbolsAndRejectsWeakPatterns() {
        assertTrue(AppInfo.isValidFixedPassword("Vks@2026").first)
        assertTrue(AppInfo.isValidFixedPassword("48291057").first)
        assertFalse(AppInfo.isValidFixedPassword("12345").first)
        assertFalse(AppInfo.isValidFixedPassword("abc123").first)
        assertFalse(AppInfo.isValidFixedPassword("12121212").first)
        assertFalse(AppInfo.isValidFixedPassword("11223344").first)
        assertFalse(AppInfo.isValidFixedPassword("aaaaaa").first)
        assertFalse(AppInfo.isValidFixedPassword("Vks 2026").first)
    }

    @Test
    fun lockoutAfterFiveInvalidPinsAndTrustedClientManagement() {
        val tempDir = Files.createTempDirectory("vks_tv_lock_test").toFile()
        try {
            val cfg = PlayerConfig(tempDir, tempDir.resolve("media"))
            val pairing = PairingService(cfg)
            repeat(5) {
                val (ok, _, err) = pairing.validatePinAndPair("0000", "Bad", "10.0.0.9")
                assertFalse(ok)
                if (it == 4) assertNotNull(err)
            }
            val (lockedOk, _, lockedErr) = pairing.validatePinAndPair(pairing.getCurrentPin(), "Bad", "10.0.0.9")
            assertFalse(lockedOk)
            assertTrue(pairing.isLockoutError(lockedErr))

            val (ok1, tok1, _) = pairing.validatePinAndPair(pairing.getCurrentPin(), "Op1", "10.0.0.10")
            assertTrue(ok1)
            val clients = pairing.listPairedClients(tok1)
            assertEquals(1, clients.size)
            assertTrue(clients[0].isCurrent)
            assertTrue(pairing.revokeClientById(clients[0].clientId).first)
            assertTrue(pairing.listPairedClients(tok1).isEmpty())

            val hmac = pairing.computeProofHmac(cfg.totemId, "abc123")
            assertEquals(64, hmac.length)
        } finally {
            tempDir.deleteRecursively()
        }
    }
}
