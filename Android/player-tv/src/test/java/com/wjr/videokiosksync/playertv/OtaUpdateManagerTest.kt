package com.wjr.videokiosksync.playertv

import com.wjr.videokiosksync.playertv.core.OtaUpdateManager
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.File
import java.nio.file.Files
import java.security.KeyPairGenerator
import java.security.Signature
import java.util.Base64

class OtaUpdateManagerTest {
    @Test
    fun verifiesSha256AndRsaSignatureAndComparesVersions() {
        val dir = Files.createTempDirectory("vks_tv_ota_test").toFile()
        try {
            val kpg = KeyPairGenerator.getInstance("RSA").apply { initialize(2048) }
            val kp = kpg.generateKeyPair()
            val manager = OtaUpdateManager(publicKeyOverride = kp.public)

            val payload = "FAKE_SIGNED_APK_CONTENT".toByteArray(Charsets.UTF_8)
            val tmp = File(dir, "sample.apk").apply { writeBytes(payload) }
            val sha = OtaUpdateManager.computeSha256Hex(tmp)

            val signer = Signature.getInstance("SHA256withRSA")
            signer.initSign(kp.private)
            signer.update(payload)
            val sigB64 = Base64.getEncoder().encodeToString(signer.sign())

            assertTrue(manager.verifySha256AndSignature(tmp, sha, sigB64).first)
            assertFalse(manager.verifySha256AndSignature(tmp, "0".repeat(64), sigB64).first)
            assertFalse(manager.verifySha256AndSignature(tmp, sha, Base64.getEncoder().encodeToString(ByteArray(256))).first)

            val (stagedOk, stagedFile, err) = manager.stageUploadedApk(
                input = ByteArrayInputStream(payload),
                contentLength = payload.size.toLong(),
                expectedSha256 = sha,
                targetVersion = "1.2.0.271226",
                signatureBase64 = sigB64,
                updatesDir = File(dir, "updates")
            )
            assertTrue("Expected staged ok, got: $err", stagedOk)
            assertNotNull(stagedFile)
            assertTrue(stagedFile!!.exists())

            assertTrue(OtaUpdateManager.compareVersions("1.2.0.271226", "1.1.5.271226") > 0)
            assertEquals(0, OtaUpdateManager.compareVersions("1.1.5.271226", "v1.1.5.271226"))
        } finally {
            dir.deleteRecursively()
        }
    }
}
