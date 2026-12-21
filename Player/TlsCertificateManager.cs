using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace VideoKioskSync {
    public static class TlsCertificateManager {
        private static readonly object _certLock = new object();

        public static X509Certificate2 LoadOrCreate(string totemId) {
            lock (_certLock) {
                string dir = SyncConfig.GetConfigDirectory();
                string pfxPath = Path.Combine(dir, "player_tls.pfx");
                string keyPath = Path.Combine(dir, "player_tls.key");

                if (File.Exists(pfxPath) && File.Exists(keyPath)) {
                    try {
                        string password = ReadProtectedPassword(keyPath);
                        if (!string.IsNullOrEmpty(password)) {
                            var loaded = new X509Certificate2(
                                pfxPath,
                                password,
                                X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet);
                            if (loaded.HasPrivateKey && loaded.NotAfter > DateTime.UtcNow.AddDays(30)) {
                                return loaded;
                            }
                            loaded.Dispose();
                        }
                    } catch {
                        // Certificado corrompido ou ilegível: regenera abaixo
                    }
                }

                string newPassword = GenerateRandomPassword();
                byte[] pfxBytes = CreateSelfSignedPfx(totemId, newPassword);
                WriteProtectedPassword(keyPath, newPassword);
                WriteAtomicBytes(pfxPath, pfxBytes);

                return new X509Certificate2(
                    pfxPath,
                    newPassword,
                    X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet);
            }
        }

        public static string GetSha256Fingerprint(X509Certificate cert) {
            if (cert == null) return string.Empty;
            byte[] der = cert.GetRawCertData();
            using (var sha = SHA256.Create()) {
                byte[] hash = sha.ComputeHash(der);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) {
                    sb.Append(hash[i].ToString("X2"));
                }
                return sb.ToString();
            }
        }

        private static byte[] CreateSelfSignedPfx(string totemId, string password) {
            string safeId = string.IsNullOrEmpty(totemId) ? Guid.NewGuid().ToString("N") : totemId;
            string subject = "CN=VKS-Totem-" + safeId;

            using (var rsa = RSA.Create(2048)) {
                var req = new CertificateRequest(
                    new X500DistinguishedName(subject),
                    rsa,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1);

                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
                req.CertificateExtensions.Add(new X509KeyUsageExtension(
                    X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
                    false));
                req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                    new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") },
                    false));

                DateTimeOffset now = DateTimeOffset.UtcNow;
                using (X509Certificate2 cert = req.CreateSelfSigned(now.AddDays(-1), now.AddYears(10))) {
                    return cert.Export(X509ContentType.Pfx, password);
                }
            }
        }

        private static string GenerateRandomPassword() {
            byte[] buf = new byte[24];
            using (var rng = new RNGCryptoServiceProvider()) {
                rng.GetBytes(buf);
            }
            return Convert.ToBase64String(buf);
        }

        private static void WriteProtectedPassword(string keyPath, string password) {
            byte[] plain = Encoding.UTF8.GetBytes(password);
            byte[] enc = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            WriteAtomicBytes(keyPath, enc);
        }

        private static string ReadProtectedPassword(string keyPath) {
            byte[] enc = File.ReadAllBytes(keyPath);
            byte[] plain = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }

        private static void WriteAtomicBytes(string targetPath, byte[] data) {
            string tmpPath = targetPath + ".tmp." + Guid.NewGuid().ToString("N").Substring(0, 8);
            try {
                File.WriteAllBytes(tmpPath, data);
                if (File.Exists(targetPath)) {
                    try {
                        File.Replace(tmpPath, targetPath, null, true);
                        tmpPath = null;
                    } catch {
                        File.Copy(tmpPath, targetPath, true);
                    }
                } else {
                    File.Move(tmpPath, targetPath);
                    tmpPath = null;
                }
            } finally {
                if (!string.IsNullOrEmpty(tmpPath) && File.Exists(tmpPath)) {
                    try { File.Delete(tmpPath); } catch { }
                }
            }
        }
    }
}
