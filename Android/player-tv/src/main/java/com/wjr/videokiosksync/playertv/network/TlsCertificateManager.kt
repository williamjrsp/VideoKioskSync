package com.wjr.videokiosksync.playertv.network

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import java.math.BigInteger
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.MessageDigest
import java.security.cert.Certificate
import java.util.Calendar
import java.util.Date
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLServerSocketFactory
import javax.security.auth.x500.X500Principal

class TlsCertificateManager private constructor(
    val sslServerSocketFactory: SSLServerSocketFactory,
    val certFingerprintSha256: String
) {
    companion object {
        private const val ANDROID_KEYSTORE = "AndroidKeyStore"
        private const val CERT_ALIAS = "vks_player_tls_cert"
        private val lock = Any()

        fun loadOrCreate(totemId: String): TlsCertificateManager = synchronized(lock) {
            val keyStore = KeyStore.getInstance(ANDROID_KEYSTORE).apply { load(null) }
            if (!keyStore.containsAlias(CERT_ALIAS) || keyStore.getCertificate(CERT_ALIAS) == null) {
                generateSelfSignedInKeyStore(totemId)
                keyStore.load(null)
            }

            val cert = keyStore.getCertificate(CERT_ALIAS)
                ?: throw IllegalStateException("Certificado TLS não encontrado no AndroidKeyStore.")

            val kmf = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm()).apply {
                init(keyStore, null)
            }
            val sslContext = SSLContext.getInstance("TLSv1.2").apply {
                init(kmf.keyManagers, null, null)
            }

            TlsCertificateManager(
                sslServerSocketFactory = sslContext.serverSocketFactory,
                certFingerprintSha256 = sha256Fingerprint(cert)
            )
        }

        private fun generateSelfSignedInKeyStore(totemId: String) {
            val safeId = totemId.ifBlank { "default" }
            val start = Calendar.getInstance().apply { add(Calendar.DAY_OF_YEAR, -1) }.time
            val end = Calendar.getInstance().apply { add(Calendar.YEAR, 10) }.time

            val spec = KeyGenParameterSpec.Builder(
                CERT_ALIAS,
                KeyProperties.PURPOSE_SIGN or KeyProperties.PURPOSE_DECRYPT
            )
                .setKeySize(2048)
                .setDigests(
                    KeyProperties.DIGEST_NONE,
                    KeyProperties.DIGEST_SHA256,
                    KeyProperties.DIGEST_SHA384,
                    KeyProperties.DIGEST_SHA512
                )
                .setSignaturePaddings(
                    KeyProperties.SIGNATURE_PADDING_RSA_PKCS1,
                    KeyProperties.SIGNATURE_PADDING_RSA_PSS
                )
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_RSA_PKCS1)
                .setCertificateSubject(X500Principal("CN=VKS-Totem-$safeId"))
                .setCertificateSerialNumber(BigInteger.valueOf(System.currentTimeMillis().coerceAtLeast(1L)))
                .setCertificateNotBefore(Date(start.time))
                .setCertificateNotAfter(Date(end.time))
                .build()

            val kpg = KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_RSA, ANDROID_KEYSTORE)
            kpg.initialize(spec)
            kpg.generateKeyPair()
        }

        fun sha256Fingerprint(cert: Certificate): String {
            val digest = MessageDigest.getInstance("SHA-256").digest(cert.encoded)
            val sb = StringBuilder(digest.size * 2)
            for (b in digest) {
                sb.append("%02X".format(b))
            }
            return sb.toString()
        }
    }
}
