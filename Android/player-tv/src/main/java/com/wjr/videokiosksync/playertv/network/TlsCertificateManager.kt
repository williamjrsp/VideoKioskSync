package com.wjr.videokiosksync.playertv.network

import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.math.BigInteger
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.MessageDigest
import java.security.PrivateKey
import java.security.SecureRandom
import java.security.Signature
import java.security.cert.Certificate
import java.security.cert.CertificateFactory
import java.security.cert.X509Certificate
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale
import java.util.TimeZone
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLServerSocketFactory

class TlsCertificateManager private constructor(
    val sslServerSocketFactory: SSLServerSocketFactory,
    val certFingerprintSha256: String,
    val certificate: X509Certificate
) {
    companion object {
        private const val CERT_FILE_NAME = "vks_tls_server.p12"
        private const val CERT_ALIAS = "vks_player_tls"
        private val KEYSTORE_PASSWORD = charArrayOf()
        private val lock = Any()

        /**
         * Loads or creates a portable PKCS#12 RSA-2048 self-signed TLS certificate
         * stored inside the app's private directory. Avoids AndroidKeyStore limitations
         * with SSLServerSocket + Schannel (.NET 4.8) on Google TV / Android TV boxes.
         */
        fun loadOrCreate(totemId: String, storageDir: File): TlsCertificateManager = synchronized(lock) {
            if (!storageDir.exists()) storageDir.mkdirs()
            val p12File = File(storageDir, CERT_FILE_NAME)

            val keyStore = KeyStore.getInstance("PKCS12")
            var loaded = false
            if (p12File.exists() && p12File.length() > 0L) {
                try {
                    FileInputStream(p12File).use { fis ->
                        keyStore.load(fis, KEYSTORE_PASSWORD)
                    }
                    val existing = keyStore.getCertificate(CERT_ALIAS) as? X509Certificate
                    if (existing != null && keyStore.containsAlias(CERT_ALIAS)) {
                        existing.checkValidity()
                        loaded = true
                    }
                } catch (_: Exception) {
                    loaded = false
                }
            }

            if (!loaded) {
                keyStore.load(null, KEYSTORE_PASSWORD)
                val kpg = KeyPairGenerator.getInstance("RSA").apply {
                    initialize(2048, SecureRandom())
                }
                val kp = kpg.generateKeyPair()
                val cert = buildSelfSignedX509Cert(kp, "VKS-Totem-${totemId.ifBlank { "default" }}")
                keyStore.setKeyEntry(CERT_ALIAS, kp.private, KEYSTORE_PASSWORD, arrayOf(cert))
                FileOutputStream(p12File).use { fos ->
                    keyStore.store(fos, KEYSTORE_PASSWORD)
                    fos.flush()
                }
            }

            val cert = keyStore.getCertificate(CERT_ALIAS) as X509Certificate
            val kmf = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm()).apply {
                init(keyStore, KEYSTORE_PASSWORD)
            }
            val sslContext = SSLContext.getInstance("TLSv1.2").apply {
                init(kmf.keyManagers, null, SecureRandom())
            }

            TlsCertificateManager(
                sslServerSocketFactory = sslContext.serverSocketFactory,
                certFingerprintSha256 = sha256Fingerprint(cert),
                certificate = cert
            )
        }

        fun sha256Fingerprint(cert: Certificate): String {
            val digest = MessageDigest.getInstance("SHA-256").digest(cert.encoded)
            val sb = StringBuilder(digest.size * 2)
            for (b in digest) sb.append("%02X".format(b))
            return sb.toString()
        }

        // -------------------------------------------------------------
        // Minimal pure-Kotlin DER/ASN.1 builder for X.509 v3 self-signed cert
        // -------------------------------------------------------------

        private fun buildSelfSignedX509Cert(kp: KeyPair, commonName: String): X509Certificate {
            val serial = BigInteger(63, SecureRandom()).abs().max(BigInteger.ONE)
            val notBefore = Calendar.getInstance(TimeZone.getTimeZone("UTC")).apply {
                add(Calendar.DAY_OF_YEAR, -1)
            }.time
            val notAfter = Calendar.getInstance(TimeZone.getTimeZone("UTC")).apply {
                add(Calendar.YEAR, 10)
            }.time

            // sha256WithRSAEncryption OID: 1.2.840.113549.1.1.11
            val sigAlgId = derSequence(
                derOid(byteArrayOf(0x2A, 0x86.toByte(), 0x48, 0x86.toByte(), 0xF7.toByte(), 0x0D, 0x01, 0x01, 0x0B)),
                derNull()
            )
            // CN=<commonName> OID: 2.5.4.3
            val rdnCn = derSet(
                derSequence(
                    derOid(byteArrayOf(0x55, 0x04, 0x03)),
                    derUtf8String(commonName.take(64))
                )
            )
            val name = derSequence(rdnCn)
            val validity = derSequence(derUtcTime(notBefore), derUtcTime(notAfter))
            val spki = kp.public.encoded // already valid SubjectPublicKeyInfo DER

            // KeyUsage extension (digitalSignature | keyEncipherment) + ExtendedKeyUsage (serverAuth)
            val keyUsageVal = derBitString(byteArrayOf(0xA0.toByte()), unusedBits = 5)
            val extKeyUsage = derSequence(
                derOid(byteArrayOf(0x55, 0x1D, 0x0F)),
                derBoolean(true),
                derOctetString(keyUsageVal)
            )
            val ekuVal = derSequence(
                derOid(byteArrayOf(0x2B, 0x06, 0x01, 0x05, 0x05, 0x07, 0x03, 0x01)) // id-kp-serverAuth
            )
            val extEku = derSequence(
                derOid(byteArrayOf(0x55, 0x1D, 0x25)),
                derOctetString(ekuVal)
            )
            val extensions = derTag(0xA3, derSequence(extKeyUsage, extEku))

            val tbsCertificate = derSequence(
                derTag(0xA0, derInteger(BigInteger.valueOf(2))), // v3
                derInteger(serial),
                sigAlgId,
                name, // issuer
                validity,
                name, // subject
                spki,
                extensions
            )

            val signer = Signature.getInstance("SHA256withRSA")
            signer.initSign(kp.private)
            signer.update(tbsCertificate)
            val signatureBytes = signer.sign()

            val certDer = derSequence(
                tbsCertificate,
                sigAlgId,
                derBitString(signatureBytes, unusedBits = 0)
            )

            val cf = CertificateFactory.getInstance("X.509")
            return cf.generateCertificate(ByteArrayInputStream(certDer)) as X509Certificate
        }

        private fun derLength(len: Int): ByteArray {
            if (len < 128) return byteArrayOf(len.toByte())
            val out = ByteArrayOutputStream()
            var n = len
            val tmp = ByteArrayOutputStream()
            while (n > 0) {
                tmp.write(n and 0xFF)
                n = n ushr 8
            }
            val bytes = tmp.toByteArray()
            out.write(0x80 or bytes.size)
            for (i in bytes.lastIndex downTo 0) out.write(bytes[i].toInt())
            return out.toByteArray()
        }

        private fun derTag(tag: Int, vararg parts: ByteArray): ByteArray {
            val body = ByteArrayOutputStream()
            for (p in parts) body.write(p)
            val bodyBytes = body.toByteArray()
            val out = ByteArrayOutputStream()
            out.write(tag)
            out.write(derLength(bodyBytes.size))
            out.write(bodyBytes)
            return out.toByteArray()
        }

        private fun derSequence(vararg parts: ByteArray): ByteArray = derTag(0x30, *parts)
        private fun derSet(vararg parts: ByteArray): ByteArray = derTag(0x31, *parts)
        private fun derOid(encodedOidBytes: ByteArray): ByteArray = derTag(0x06, encodedOidBytes)
        private fun derNull(): ByteArray = byteArrayOf(0x05, 0x00)
        private fun derBoolean(v: Boolean): ByteArray = byteArrayOf(0x01, 0x01, if (v) 0xFF.toByte() else 0x00)
        private fun derInteger(value: BigInteger): ByteArray = derTag(0x02, value.toByteArray())
        private fun derOctetString(bytes: ByteArray): ByteArray = derTag(0x04, bytes)
        private fun derUtf8String(text: String): ByteArray = derTag(0x0C, text.toByteArray(Charsets.UTF_8))

        private fun derBitString(bytes: ByteArray, unusedBits: Int): ByteArray {
            val body = ByteArray(bytes.size + 1)
            body[0] = unusedBits.toByte()
            System.arraycopy(bytes, 0, body, 1, bytes.size)
            return derTag(0x03, body)
        }

        private fun derUtcTime(date: Date): ByteArray {
            val fmt = SimpleDateFormat("yyMMddHHmmss'Z'", Locale.US).apply {
                timeZone = TimeZone.getTimeZone("UTC")
            }
            return derTag(0x17, fmt.format(date).toByteArray(Charsets.US_ASCII))
        }
    }
}
