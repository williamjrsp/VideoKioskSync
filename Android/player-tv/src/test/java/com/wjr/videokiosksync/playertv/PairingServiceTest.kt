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
}
