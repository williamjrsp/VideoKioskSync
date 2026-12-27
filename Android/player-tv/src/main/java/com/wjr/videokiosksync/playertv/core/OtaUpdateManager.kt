package com.wjr.videokiosksync.playertv.core

import android.app.PendingIntent
import android.app.admin.DevicePolicyManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.net.Uri
import android.os.Build
import androidx.core.content.FileProvider
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.io.InputStream
import java.math.BigInteger
import java.security.KeyFactory
import java.security.MessageDigest
import java.security.PublicKey
import java.security.Signature
import java.security.spec.RSAPublicKeySpec
import java.util.Base64
import java.util.UUID

class OtaUpdateManager(
    private val publicKeyOverride: PublicKey? = null
) {
    companion object {
        const val MAX_APK_BYTES = 100L * 1024L * 1024L
        private const val OTA_MODULUS_B64 =
            "5VNLiXiMqIWhTP+3PCyS9CDgFEOoK+HQtBeZVdDpIBPJLMNURDk+kGMb0gtD3LJaImTnAXlCXuhrsJP1e8YF4P2zaxJpIZfnkNQ49qTzJl6zEPZwr1uzkF9qqw52s1ennIwy9iXbNmLq1GMJxgTKjU+dH9odrqdn8ccLxvPZUaTvZONw6goiRvaV0T7ElKBq3cawy/ml3dqTi9cyAuSL1fdjYOFIb42Mt7ydXelkud7zcQ6QaV9K66qtzac9d0lm0pN3LqEYm3akg2sMFvOUFQF/YMlIxMeTM51oD1AT4Q4fsPOl/vPXDtNdfk/JZRjb6d+ddSOLBoJhuImGvjX35Q=="
        private const val OTA_EXPONENT_B64 = "AQAB"

        fun loadDefaultPublicKey(): PublicKey {
            val modBytes = Base64.getDecoder().decode(OTA_MODULUS_B64)
            val expBytes = Base64.getDecoder().decode(OTA_EXPONENT_B64)
            val spec = RSAPublicKeySpec(BigInteger(1, modBytes), BigInteger(1, expBytes))
            return KeyFactory.getInstance("RSA").generatePublic(spec)
        }

        fun compareVersions(versionA: String, versionB: String): Int {
            val a = parseVersionParts(versionA)
            val b = parseVersionParts(versionB)
            for (i in 0 until 6) {
                if (a[i] != b[i]) return if (a[i] > b[i]) 1 else -1
            }
            return 0
        }

        private fun parseVersionParts(version: String): IntArray {
            val parts = IntArray(6)
            val clean = version.trim().trimStart('v', 'V')
            if (clean.isEmpty()) return parts
            val segs = clean.split('.')
            for (i in 0 until minOf(3, segs.size)) {
                parts[i] = segs[i].trim().toIntOrNull() ?: 0
            }
            if (segs.size >= 4) {
                val d = segs[3].trim()
                if (d.length == 6) {
                    val dd = d.substring(0, 2).toIntOrNull()
                    val mm = d.substring(2, 4).toIntOrNull()
                    val yy = d.substring(4, 6).toIntOrNull()
                    if (dd != null && mm != null && yy != null) {
                        parts[3] = yy
                        parts[4] = mm
                        parts[5] = dd
                    }
                } else if (d.length == 4) {
                    val mm = d.substring(0, 2).toIntOrNull()
                    val yy = d.substring(2, 4).toIntOrNull()
                    if (mm != null && yy != null) {
                        parts[3] = yy
                        parts[4] = mm
                    }
                }
            }
            return parts
        }

        fun computeSha256Hex(file: File): String {
            val md = MessageDigest.getInstance("SHA-256")
            FileInputStream(file).use { fis ->
                val buf = ByteArray(65536)
                while (true) {
                    val n = fis.read(buf)
                    if (n <= 0) break
                    md.update(buf, 0, n)
                }
            }
            return md.digest().joinToString("") { "%02x".format(it) }
        }

        fun isDeviceOwner(context: Context): Boolean {
            return try {
                val dpm = context.getSystemService(Context.DEVICE_POLICY_SERVICE) as? DevicePolicyManager
                dpm?.isDeviceOwnerApp(context.packageName) == true
            } catch (_: Exception) {
                false
            }
        }
    }

    fun verifySha256AndSignature(
        file: File,
        expectedSha256Hex: String,
        signatureBase64: String?
    ): Pair<Boolean, String?> {
        val cleanSha = expectedSha256Hex.trim().lowercase()
        if (cleanSha.length != 64 || !cleanSha.all { it in '0'..'9' || it in 'a'..'f' }) {
            return false to "SHA-256 esperado inválido."
        }
        val actualSha = computeSha256Hex(file)
        if (!actualSha.equals(cleanSha, ignoreCase = true)) {
            return false to "Falha na verificação de integridade SHA-256 do APK."
        }
        if (signatureBase64.isNullOrBlank()) {
            return false to "Assinatura digital RSA ausente."
        }
        return try {
            val sigBytes = Base64.getDecoder().decode(signatureBase64.trim())
            val pubKey = publicKeyOverride ?: loadDefaultPublicKey()
            val verifier = Signature.getInstance("SHA256withRSA")
            verifier.initVerify(pubKey)
            FileInputStream(file).use { fis ->
                val buf = ByteArray(65536)
                while (true) {
                    val n = fis.read(buf)
                    if (n <= 0) break
                    verifier.update(buf, 0, n)
                }
            }
            if (verifier.verify(sigBytes)) {
                true to null
            } else {
                false to "Assinatura digital RSA inválida."
            }
        } catch (ex: Exception) {
            false to "Erro ao validar assinatura digital: ${ex.message ?: ex.javaClass.simpleName}"
        }
    }

    fun stageUploadedApk(
        input: InputStream,
        contentLength: Long,
        expectedSha256: String,
        targetVersion: String,
        signatureBase64: String?,
        updatesDir: File
    ): Triple<Boolean, File?, String?> {
        if (contentLength > MAX_APK_BYTES) {
            return Triple(false, null, "Pacote OTA excede o limite máximo de 100 MB.")
        }
        if (!updatesDir.exists() && !updatesDir.mkdirs()) {
            return Triple(false, null, "Não foi possível criar diretório de atualizações.")
        }
        val safeVersion = targetVersion.replace(Regex("[^0-9A-Za-z._-]"), "_").ifBlank { "update" }
        val tmpFile = File(updatesDir, "vks-ota-${UUID.randomUUID().toString().take(8)}.tmp")
        var total = 0L
        try {
            FileOutputStream(tmpFile).use { fos ->
                val buf = ByteArray(65536)
                while (contentLength <= 0L || total < contentLength) {
                    val toRead = if (contentLength > 0L) minOf(buf.size.toLong(), contentLength - total).toInt() else buf.size
                    if (toRead <= 0) break
                    val n = input.read(buf, 0, toRead)
                    if (n <= 0) break
                    total += n
                    if (total > MAX_APK_BYTES) {
                        throw IllegalArgumentException("Pacote OTA excede o limite máximo de 100 MB.")
                    }
                    fos.write(buf, 0, n)
                }
                fos.flush()
            }
            if (total <= 0L) {
                tmpFile.delete()
                return Triple(false, null, "Pacote OTA vazio.")
            }
            val (ok, err) = verifySha256AndSignature(tmpFile, expectedSha256, signatureBase64)
            if (!ok) {
                tmpFile.delete()
                return Triple(false, null, err)
            }
            val finalFile = File(updatesDir, "vks-player-tv-$safeVersion.apk")
            if (finalFile.exists()) finalFile.delete()
            if (!tmpFile.renameTo(finalFile)) {
                tmpFile.copyTo(finalFile, overwrite = true)
                tmpFile.delete()
            }
            return Triple(true, finalFile, null)
        } catch (ex: Exception) {
            try { tmpFile.delete() } catch (_: Exception) {}
            return Triple(false, null, ex.message ?: "Erro ao gravar pacote OTA.")
        }
    }

    fun installApk(context: Context, apkFile: File): Pair<Boolean, String?> {
        if (!apkFile.exists()) return false to "Arquivo APK não encontrado."
        if (isDeviceOwner(context)) {
            return installSilentlyAsDeviceOwner(context, apkFile)
        }
        return try {
            val uri: Uri = FileProvider.getUriForFile(
                context,
                "${context.packageName}.fileprovider",
                apkFile
            )
            val intent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, "application/vnd.android.package-archive")
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            context.startActivity(intent)
            true to null
        } catch (ex: Exception) {
            false to "Falha ao abrir instalador do Android: ${ex.message ?: ex.javaClass.simpleName}"
        }
    }

    private fun installSilentlyAsDeviceOwner(context: Context, apkFile: File): Pair<Boolean, String?> {
        return try {
            val installer = context.packageManager.packageInstaller
            val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL)
            val sessionId = installer.createSession(params)
            val session = installer.openSession(sessionId)
            FileInputStream(apkFile).use { fis ->
                session.openWrite("vks_ota.apk", 0, apkFile.length()).use { out ->
                    fis.copyTo(out)
                    session.fsync(out)
                }
            }
            val flags = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE
            } else {
                PendingIntent.FLAG_UPDATE_CURRENT
            }
            val pi = PendingIntent.getBroadcast(
                context,
                sessionId,
                Intent("com.wjr.videokiosksync.playertv.OTA_STATUS").setPackage(context.packageName),
                flags
            )
            session.commit(pi.intentSender)
            session.close()
            true to null
        } catch (ex: Exception) {
            false to "Falha na instalação silenciosa: ${ex.message ?: ex.javaClass.simpleName}"
        }
    }
}
