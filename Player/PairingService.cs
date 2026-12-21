using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace VideoKioskSync {
    public class PairingService {
        private sealed class AuthAttemptState {
            public int Failures;
            public DateTime LockedUntilUtc;
            public DateTime LastAttemptUtc;
        }

        public const string TokenHashPrefix = "sha256:";

        private const string UnknownIpKey = "__unknown__";
        private const int MaxAuthFailures = 5;
        private const int MaxGlobalAuthFailures = 30;
        private const int AuthLockoutSeconds = 120;
        private const int PinTtlMinutes = 10;
        private const int Pbkdf2Iterations = 100000;
        private const int MaxAcceptedPasswordInputLength = 128;

        private readonly object _lock = new object();
        private readonly SemaphoreSlim _pbkdf2Gate = new SemaphoreSlim(2, 2);
        private string _currentPin;
        private DateTime _pinGeneratedAtUtc = DateTime.MinValue;
        private readonly Dictionary<string, AuthAttemptState> _failedAttempts = new Dictionary<string, AuthAttemptState>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _lastTouchByTokenHash = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly AuthAttemptState _globalAttempts = new AuthAttemptState();

        public event Action<string> PinChanged;

        public string CurrentPin {
            get {
                string pin;
                string changedPin;
                lock (_lock) {
                    EnsureValidPinLocked(out changedPin);
                    pin = _currentPin;
                }
                if (changedPin != null) {
                    RaisePinChanged(changedPin);
                }
                return pin;
            }
        }

        public PairingService() {
            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                if (PruneExpiredClients(list, DateTime.UtcNow)) {
                    SyncConfig.SavePairedClients(list);
                }
            }
            GenerateNewPin();
        }

        public string GenerateNewPin() {
            string newPin;
            lock (_lock) {
                newPin = GenerateNewPinLocked();
            }
            RaisePinChanged(newPin);
            return newPin;
        }

        private string GenerateNewPinLocked() {
            string candidate = null;
            for (int attempt = 0; attempt < 500; attempt++) {
                int code = NextCryptoInt(10000);
                string formatted = code.ToString("D4", CultureInfo.InvariantCulture);
                if (AppInfo.IsValidFourDigitPin(formatted)) {
                    candidate = formatted;
                    break;
                }
            }
            if (candidate == null) {
                // Fallback criptográfico determinístico sem PIN hardcoded
                int d0 = NextCryptoInt(10);
                int d1 = (d0 + 2 + NextCryptoInt(6)) % 10;
                int d2 = (d1 + 2 + NextCryptoInt(6)) % 10;
                int d3 = (d2 + 2 + NextCryptoInt(6)) % 10;
                candidate = string.Format(CultureInfo.InvariantCulture, "{0}{1}{2}{3}", d0, d1, d2, d3);
            }
            _currentPin = candidate;
            _pinGeneratedAtUtc = DateTime.UtcNow;
            return _currentPin;
        }

        private static int NextCryptoInt(int maxExclusive) {
            if (maxExclusive <= 0) return 0;
            uint range = (uint)maxExclusive;
            uint maxValid = uint.MaxValue - (uint.MaxValue % range);
            byte[] buf = new byte[4];
            using (var rng = new RNGCryptoServiceProvider()) {
                while (true) {
                    rng.GetBytes(buf);
                    uint val = BitConverter.ToUInt32(buf, 0);
                    if (val < maxValid) {
                        return (int)(val % range);
                    }
                }
            }
        }

        private void RaisePinChanged(string pin) {
            Action<string> handler = PinChanged;
            if (handler != null) {
                try {
                    handler(pin);
                } catch { }
            }
        }

        public void EnsurePinFresh() {
            string changedPin;
            lock (_lock) {
                EnsureValidPinLocked(out changedPin);
            }
            if (changedPin != null) {
                RaisePinChanged(changedPin);
            }
        }

        private void EnsureValidPinLocked(out string changedPin) {
            changedPin = null;
            bool expired = _pinGeneratedAtUtc == DateTime.MinValue || (DateTime.UtcNow - _pinGeneratedAtUtc).TotalMinutes >= PinTtlMinutes;
            if (expired || string.IsNullOrEmpty(_currentPin) || !AppInfo.IsValidFourDigitPin(_currentPin)) {
                changedPin = GenerateNewPinLocked();
            }
        }

        private static string NormalizeClientIp(string clientIp) {
            return string.IsNullOrWhiteSpace(clientIp) ? UnknownIpKey : clientIp.Trim();
        }

        private void PruneFailedAttemptsLocked(DateTime nowUtc) {
            if (_failedAttempts.Count <= 100) return;
            var toRemove = new List<string>();
            foreach (var kv in _failedAttempts) {
                var st = kv.Value;
                bool lockExpired = st.LockedUntilUtc == DateTime.MinValue || st.LockedUntilUtc <= nowUtc;
                bool stale = (nowUtc - st.LastAttemptUtc).TotalMinutes >= 15;
                if (lockExpired && stale) {
                    toRemove.Add(kv.Key);
                }
            }
            for (int i = 0; i < toRemove.Count; i++) {
                _failedAttempts.Remove(toRemove[i]);
            }
        }

        private bool IsLockedOutLocked(string clientIp, out string lockError) {
            lockError = null;
            DateTime nowUtc = DateTime.UtcNow;

            if (_globalAttempts.LockedUntilUtc > nowUtc) {
                int remSec = Math.Max(1, (int)Math.Ceiling((_globalAttempts.LockedUntilUtc - nowUtc).TotalSeconds));
                lockError = string.Format("Muitas tentativas incorretas. Aguarde {0}s para tentar novamente.", remSec);
                return true;
            }
            if (_globalAttempts.LockedUntilUtc != DateTime.MinValue) {
                _globalAttempts.Failures = 0;
                _globalAttempts.LockedUntilUtc = DateTime.MinValue;
            }

            string key = NormalizeClientIp(clientIp);
            AuthAttemptState state;
            if (_failedAttempts.TryGetValue(key, out state)) {
                if (state.LockedUntilUtc > nowUtc) {
                    int remSec = Math.Max(1, (int)Math.Ceiling((state.LockedUntilUtc - nowUtc).TotalSeconds));
                    lockError = string.Format("Muitas tentativas incorretas. Aguarde {0}s para tentar novamente.", remSec);
                    return true;
                }
                if (state.LockedUntilUtc != DateTime.MinValue) {
                    state.Failures = 0;
                    state.LockedUntilUtc = DateTime.MinValue;
                }
            }
            return false;
        }

        private bool RecordAuthFailureLocked(string clientIp) {
            DateTime nowUtc = DateTime.UtcNow;
            PruneFailedAttemptsLocked(nowUtc);

            bool triggered = false;
            string key = NormalizeClientIp(clientIp);
            AuthAttemptState state;
            if (!_failedAttempts.TryGetValue(key, out state)) {
                state = new AuthAttemptState();
                _failedAttempts[key] = state;
            }
            state.LastAttemptUtc = nowUtc;
            state.Failures++;
            if (state.Failures >= MaxAuthFailures) {
                state.Failures = 0;
                state.LockedUntilUtc = nowUtc.AddSeconds(AuthLockoutSeconds);
                triggered = true;

                // Contabiliza lockout global apenas por IP bloqueado, evitando que um único IP
                // cause bloqueio global imediato (DoS) contra os demais operadores.
                _globalAttempts.LastAttemptUtc = nowUtc;
                _globalAttempts.Failures++;
                if (_globalAttempts.Failures >= MaxGlobalAuthFailures) {
                    _globalAttempts.Failures = 0;
                    _globalAttempts.LockedUntilUtc = nowUtc.AddSeconds(AuthLockoutSeconds);
                }
            }

            return triggered;
        }

        private void ClearAuthFailuresLocked(string clientIp) {
            string key = NormalizeClientIp(clientIp);
            _failedAttempts.Remove(key);
            if (_globalAttempts.Failures > 0) {
                _globalAttempts.Failures = 0;
            }
        }

        public bool ValidatePinAndPair(string pin, string clientName, out string token, out string error) {
            return ValidatePinAndPair(pin, clientName, null, out token, out error);
        }

        public bool ValidatePinAndPair(string pin, string clientName, string clientIp, out string token, out string error) {
            token = null;
            error = null;

            if (string.IsNullOrEmpty(pin)) {
                error = "PIN não fornecido.";
                return false;
            }

            string changedPin = null;
            bool result = false;

            lock (_lock) {
                string lockErr;
                if (IsLockedOutLocked(clientIp, out lockErr)) {
                    error = lockErr;
                    return false;
                }

                string refreshedPin;
                EnsureValidPinLocked(out refreshedPin);
                if (refreshedPin != null) changedPin = refreshedPin;

                if (!FixedTimeEqualsString(pin.Trim(), _currentPin ?? string.Empty)) {
                    bool triggeredLockout = RecordAuthFailureLocked(clientIp);
                    if (triggeredLockout) {
                        changedPin = GenerateNewPinLocked();
                        error = string.Format("Muitas tentativas incorretas. Bloqueado por {0}s e novo PIN gerado.", AuthLockoutSeconds);
                    } else {
                        error = "PIN inválido ou desatualizado.";
                    }
                    result = false;
                } else {
                    ClearAuthFailuresLocked(clientIp);
                    token = IssueTokenLocked(clientName, true);

                    // Gera um novo PIN de 4 dígitos para próximos pareamentos
                    changedPin = GenerateNewPinLocked();
                    result = true;
                }
            }

            if (changedPin != null) {
                RaisePinChanged(changedPin);
            }
            return result;
        }

        public bool SetFixedPassword(SyncConfig config, string password, out string error) {
            return SetFixedPassword(config, password, null, out error);
        }

        public bool SetFixedPassword(SyncConfig config, string password, string callerToken, out string error) {
            error = null;
            if (config == null) {
                error = "Configuração indisponível.";
                return false;
            }
            if (!AppInfo.IsValidFixedPassword(password, out error)) {
                return false;
            }

            // PBKDF2 executado FORA do lock para evitar contenção/DoS
            string newHash = HashPassword(password.Trim());

            lock (_lock) {
                config.FixedPasswordHash = newHash;
                config.Save();

                var list = SyncConfig.LoadPairedClients();
                bool modified = false;
                DateTime newExpires = DateTime.UtcNow.AddDays(AppInfo.FixedPasswordTokenValidityDays);

                for (int i = list.Count - 1; i >= 0; i--) {
                    var item = list[i];
                    if (item == null) {
                        list.RemoveAt(i);
                        modified = true;
                        continue;
                    }
                    // Revoga tokens gerados via senha fixa anterior
                    if (!item.PairedViaPin) {
                        list.RemoveAt(i);
                        modified = true;
                        continue;
                    }
                    if (!string.IsNullOrEmpty(callerToken)) {
                        bool isLegacy;
                        if (TokenMatchesStored(callerToken, item.Token, out isLegacy)) {
                            if (isLegacy) item.Token = HashToken(item.Token);
                            item.ExpiresAt = newExpires.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                            modified = true;
                        }
                    }
                }
                if (modified) {
                    SyncConfig.SavePairedClients(list);
                }
                return true;
            }
        }

        public bool RenewTokenWithFixedPassword(SyncConfig config, string token, string password, out string newExpiresAtText, out string error) {
            return RenewTokenWithFixedPassword(config, token, password, null, out newExpiresAtText, out error);
        }

        public bool RenewTokenWithFixedPassword(SyncConfig config, string token, string password, string clientIp, out string newExpiresAtText, out string error) {
            newExpiresAtText = string.Empty;
            error = null;
            if (config == null || !config.HasFixedPassword) {
                error = "Nenhuma senha fixa configurada neste Player.";
                return false;
            }
            if (string.IsNullOrEmpty(token)) {
                error = "Token não fornecido.";
                return false;
            }
            if (string.IsNullOrEmpty(password)) {
                error = "Informe a senha fixa para renovar.";
                return false;
            }
            string trimmedPwd = password.Trim();
            if (trimmedPwd.Length == 0 || trimmedPwd.Length > MaxAcceptedPasswordInputLength) {
                error = "Senha fixa incorreta.";
                return false;
            }

            string storedHash;
            lock (_lock) {
                string lockErr;
                if (IsLockedOutLocked(clientIp, out lockErr)) {
                    error = lockErr;
                    return false;
                }

                var list = SyncConfig.LoadPairedClients();
                PairedClientInfo target = FindMatchingClient(list, token);
                if (target == null) {
                    error = "Conexão não encontrada ou revogada. Pareie novamente com o PIN.";
                    return false;
                }

                DateTime expiresUtc;
                if (!TryGetTokenExpirationUtc(target, out expiresUtc)) {
                    error = "Token com validade inválida. Pareie novamente usando o PIN de 4 dígitos.";
                    return false;
                }
                TimeSpan remaining = expiresUtc - DateTime.UtcNow;
                if (remaining.TotalSeconds <= 0) {
                    error = "Token já expirado. Pareie novamente usando o PIN de 4 dígitos.";
                    return false;
                }
                if (remaining > TimeSpan.FromHours(AppInfo.FixedPasswordRenewalWindowHours)) {
                    error = string.Format("A renovação por +{0} dias fica disponível nos últimos {1} dias antes da expiração.",
                        AppInfo.FixedPasswordTokenValidityDays,
                        AppInfo.FixedPasswordRenewalWindowHours / 24);
                    return false;
                }

                storedHash = config.FixedPasswordHash;
            }

            // PBKDF2 executado FORA do lock com limite de concorrência
            if (!_pbkdf2Gate.Wait(2000)) {
                error = "Muitas solicitações de autenticação simultâneas. Tente novamente.";
                return false;
            }
            bool upgraded;
            bool matched;
            string upgradedHash;
            try {
                matched = VerifyFixedPassword(trimmedPwd, storedHash, out upgraded);
                upgradedHash = (matched && upgraded) ? HashPassword(trimmedPwd) : null;
            } finally {
                _pbkdf2Gate.Release();
            }

            lock (_lock) {
                string lockErr;
                if (IsLockedOutLocked(clientIp, out lockErr)) {
                    error = lockErr;
                    return false;
                }

                if (!matched) {
                    bool triggeredLockout = RecordAuthFailureLocked(clientIp);
                    error = triggeredLockout
                        ? string.Format("Muitas tentativas incorretas. Aguarde {0}s para tentar novamente.", AuthLockoutSeconds)
                        : "Senha fixa incorreta.";
                    return false;
                }

                if (upgradedHash != null && string.Equals(config.FixedPasswordHash, storedHash, StringComparison.Ordinal)) {
                    config.FixedPasswordHash = upgradedHash;
                    config.Save();
                }

                var list = SyncConfig.LoadPairedClients();
                PairedClientInfo target = FindMatchingClient(list, token);
                if (target == null) {
                    error = "Conexão não encontrada ou revogada. Pareie novamente com o PIN.";
                    return false;
                }

                bool isLegacy;
                if (TokenMatchesStored(token, target.Token, out isLegacy) && isLegacy) {
                    target.Token = HashToken(target.Token);
                }

                ClearAuthFailuresLocked(clientIp);
                DateTime newExpiresUtc = DateTime.UtcNow.AddDays(AppInfo.FixedPasswordTokenValidityDays);
                target.ExpiresAt = newExpiresUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                SyncConfig.SavePairedClients(list);
                newExpiresAtText = newExpiresUtc.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                return true;
            }
        }

        public bool ValidateFixedPasswordAndPair(SyncConfig config, string password, string clientName, out string token, out string error) {
            return ValidateFixedPasswordAndPair(config, password, clientName, null, out token, out error);
        }

        public bool ValidateFixedPasswordAndPair(SyncConfig config, string password, string clientName, string clientIp, out string token, out string error) {
            token = null;
            error = null;

            if (config == null || !config.HasFixedPassword) {
                error = "Nenhuma senha fixa configurada neste Totem. Use o PIN de 4 dígitos.";
                return false;
            }
            if (string.IsNullOrEmpty(password)) {
                error = "Senha fixa não fornecida.";
                return false;
            }
            string trimmedPwd = password.Trim();
            if (trimmedPwd.Length == 0 || trimmedPwd.Length > MaxAcceptedPasswordInputLength) {
                lock (_lock) {
                    string lockErr;
                    if (IsLockedOutLocked(clientIp, out lockErr)) {
                        error = lockErr;
                        return false;
                    }
                    bool triggered = RecordAuthFailureLocked(clientIp);
                    error = triggered
                        ? string.Format("Muitas tentativas incorretas. Aguarde {0}s para tentar novamente.", AuthLockoutSeconds)
                        : "Senha fixa incorreta.";
                }
                return false;
            }

            string storedHash;
            lock (_lock) {
                string lockErr;
                if (IsLockedOutLocked(clientIp, out lockErr)) {
                    error = lockErr;
                    return false;
                }
                storedHash = config.FixedPasswordHash;
            }

            // PBKDF2 executado FORA do lock com limite de concorrência
            if (!_pbkdf2Gate.Wait(2000)) {
                error = "Muitas solicitações de autenticação simultâneas. Tente novamente.";
                return false;
            }
            bool upgraded;
            bool matched;
            string upgradedHash;
            try {
                matched = VerifyFixedPassword(trimmedPwd, storedHash, out upgraded);
                upgradedHash = (matched && upgraded) ? HashPassword(trimmedPwd) : null;
            } finally {
                _pbkdf2Gate.Release();
            }

            lock (_lock) {
                string lockErr;
                if (IsLockedOutLocked(clientIp, out lockErr)) {
                    error = lockErr;
                    return false;
                }

                if (!matched) {
                    bool triggeredLockout = RecordAuthFailureLocked(clientIp);
                    error = triggeredLockout
                        ? string.Format("Muitas tentativas incorretas. Aguarde {0}s para tentar novamente.", AuthLockoutSeconds)
                        : "Senha fixa incorreta.";
                    return false;
                }

                if (upgradedHash != null && string.Equals(config.FixedPasswordHash, storedHash, StringComparison.Ordinal)) {
                    config.FixedPasswordHash = upgradedHash;
                    config.Save();
                }

                ClearAuthFailuresLocked(clientIp);
                token = IssueTokenLocked(clientName, false);
                return true;
            }
        }

        public bool IsPinPairedToken(string token) {
            return CanTokenSetFixedPassword(token);
        }

        public bool CanTokenSetFixedPassword(string token) {
            if (string.IsNullOrEmpty(token)) return false;
            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                bool modified = false;
                for (int i = list.Count - 1; i >= 0; i--) {
                    var item = list[i];
                    if (item == null) continue;
                    bool isLegacy;
                    if (TokenMatchesStored(token, item.Token, out isLegacy)) {
                        DateTime expiresUtc;
                        if (!TryGetTokenExpirationUtc(item, out expiresUtc) || DateTime.UtcNow > expiresUtc) {
                            list.RemoveAt(i);
                            modified = true;
                            continue;
                        }
                        if (isLegacy) {
                            item.Token = HashToken(item.Token);
                            modified = true;
                        }
                        if (modified) SyncConfig.SavePairedClients(list);
                        return item.PairedViaPin;
                    }
                }
                if (modified) SyncConfig.SavePairedClients(list);
            }
            return false;
        }

        public bool HasPairedClients() {
            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                if (PruneExpiredClients(list, DateTime.UtcNow)) {
                    SyncConfig.SavePairedClients(list);
                }
                return list.Count > 0;
            }
        }

        public int GetPairedClientsCount() {
            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                if (PruneExpiredClients(list, DateTime.UtcNow)) {
                    SyncConfig.SavePairedClients(list);
                }
                return list.Count;
            }
        }

        private static bool PruneExpiredClients(List<PairedClientInfo> list, DateTime nowUtc) {
            if (list == null) return false;
            bool modified = false;
            for (int i = list.Count - 1; i >= 0; i--) {
                var item = list[i];
                if (item == null || string.IsNullOrEmpty(item.Token)) {
                    list.RemoveAt(i);
                    modified = true;
                    continue;
                }
                DateTime exp;
                if (!TryGetTokenExpirationUtc(item, out exp) || nowUtc > exp) {
                    list.RemoveAt(i);
                    modified = true;
                }
            }
            return modified;
        }

        private string IssueTokenLocked(string clientName, bool pairedViaPin) {
            string rawToken = GenerateCryptoTokenHex();
            string name = string.IsNullOrEmpty(clientName) ? "Cliente Remoto" : clientName.Trim();
            DateTime nowUtc = DateTime.UtcNow;
            int validityDays = pairedViaPin ? AppInfo.PinTokenValidityDays : AppInfo.FixedPasswordTokenValidityDays;
            DateTime expiresUtc = nowUtc.AddDays(validityDays);

            var list = SyncConfig.LoadPairedClients();
            PruneExpiredClients(list, nowUtc);
            list.Add(new PairedClientInfo {
                ClientId = Guid.NewGuid().ToString("N").Substring(0, 12),
                Token = HashToken(rawToken),
                ClientName = name,
                PairedAt = nowUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ExpiresAt = expiresUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                LastSeenAt = nowUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                PairedViaPin = pairedViaPin
            });
            SyncConfig.SavePairedClients(list);
            return rawToken;
        }

        private static string GenerateCryptoTokenHex() {
            byte[] bytes = new byte[32];
            using (var rng = new RNGCryptoServiceProvider()) {
                rng.GetBytes(bytes);
            }
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) {
                sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static string HashToken(string token) {
            if (string.IsNullOrEmpty(token)) return string.Empty;
            string trimmed = token.Trim();
            using (var sha = SHA256.Create()) {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(trimmed.ToLowerInvariant()));
                var sb = new StringBuilder(TokenHashPrefix.Length + hash.Length * 2);
                sb.Append(TokenHashPrefix);
                for (int i = 0; i < hash.Length; i++) {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        private static bool TokenMatchesStored(string inputToken, string storedToken, out bool isLegacyPlaintext) {
            isLegacyPlaintext = false;
            if (string.IsNullOrEmpty(inputToken) || string.IsNullOrEmpty(storedToken)) return false;

            string trimmedInput = inputToken.Trim();
            string trimmedStored = storedToken.Trim();

            // Nunca aceita o hash armazenado ("sha256:...") como credencial Bearer (previne pass-the-hash)
            if (trimmedInput.StartsWith(TokenHashPrefix, StringComparison.OrdinalIgnoreCase)) {
                return false;
            }

            if (trimmedStored.StartsWith(TokenHashPrefix, StringComparison.OrdinalIgnoreCase)) {
                string computedHash = HashToken(trimmedInput);
                return FixedTimeEqualsString(computedHash, trimmedStored.ToLowerInvariant());
            }

            // Compatibilidade com tokens legados em texto puro (serão migrados para sha256:)
            bool matched = FixedTimeEqualsString(trimmedInput.ToLowerInvariant(), trimmedStored.ToLowerInvariant());
            if (matched) {
                isLegacyPlaintext = true;
            }
            return matched;
        }

        private static bool TokenHashMatchesStored(string tokenOrHash, string storedToken) {
            if (string.IsNullOrEmpty(tokenOrHash) || string.IsNullOrEmpty(storedToken)) return false;

            string trimmedInput = tokenOrHash.Trim();
            string trimmedStored = storedToken.Trim();

            if (trimmedInput.StartsWith(TokenHashPrefix, StringComparison.OrdinalIgnoreCase)) {
                string normalizedInput = TokenHashPrefix + trimmedInput.Substring(TokenHashPrefix.Length).ToLowerInvariant();
                string normalizedStored = trimmedStored.StartsWith(TokenHashPrefix, StringComparison.OrdinalIgnoreCase)
                    ? TokenHashPrefix + trimmedStored.Substring(TokenHashPrefix.Length).ToLowerInvariant()
                    : HashToken(trimmedStored);
                return FixedTimeEqualsString(normalizedInput, normalizedStored);
            }

            bool isLegacy;
            return TokenMatchesStored(trimmedInput, trimmedStored, out isLegacy);
        }

        private static PairedClientInfo FindMatchingClient(List<PairedClientInfo> list, string token) {
            if (list == null || string.IsNullOrEmpty(token)) return null;
            for (int i = 0; i < list.Count; i++) {
                var item = list[i];
                if (item == null) continue;
                bool isLegacy;
                if (TokenMatchesStored(token, item.Token, out isLegacy)) {
                    return item;
                }
            }
            return null;
        }

        private static string HashPassword(string password) {
            byte[] salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) {
                rng.GetBytes(salt);
            }
            using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Pbkdf2Iterations)) {
                byte[] hash = pbkdf2.GetBytes(32);
                return string.Format(CultureInfo.InvariantCulture, "PBKDF2${0}${1}${2}",
                    Pbkdf2Iterations,
                    Convert.ToBase64String(salt),
                    Convert.ToBase64String(hash));
            }
        }

        private static bool VerifyFixedPassword(string password, string storedHash, out bool needsUpgrade) {
            needsUpgrade = false;
            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash)) return false;

            if (storedHash.StartsWith("PBKDF2$", StringComparison.Ordinal)) {
                string[] parts = storedHash.Split('$');
                if (parts.Length != 4) return false;
                int iterations;
                if (!int.TryParse(parts[1], out iterations) || iterations < 1000) return false;
                try {
                    byte[] salt = Convert.FromBase64String(parts[2]);
                    byte[] expected = Convert.FromBase64String(parts[3]);
                    using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations)) {
                        byte[] actual = pbkdf2.GetBytes(expected.Length);
                        return FixedTimeEquals(actual, expected);
                    }
                } catch {
                    return false;
                }
            }

            // Compatibilidade com hashes legados SHA-256 (atualiza automaticamente para PBKDF2 ao validar)
            string legacyHash = LegacySha256Hash(password);
            if (FixedTimeEqualsString(legacyHash, storedHash)) {
                needsUpgrade = true;
                return true;
            }
            return false;
        }

        private static string LegacySha256Hash(string password) {
            using (var sha = SHA256.Create()) {
                byte[] bytes = Encoding.UTF8.GetBytes("VKS_FIXED_" + password);
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b) {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }

        private static bool FixedTimeEqualsString(string a, string b) {
            if (a == null || b == null) return false;
            return FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
        }

        private static bool TryGetTokenExpirationUtc(PairedClientInfo item, out DateTime expiresUtc) {
            expiresUtc = DateTime.MinValue;
            if (item == null) return false;

            DateTime parsed;
            if (!string.IsNullOrEmpty(item.ExpiresAt) &&
                DateTime.TryParseExact(item.ExpiresAt.Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed)) {
                expiresUtc = parsed;
                return true;
            }

            if (!string.IsNullOrEmpty(item.PairedAt) &&
                DateTime.TryParseExact(item.PairedAt.Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed)) {
                int validityDays = item.PairedViaPin ? AppInfo.PinTokenValidityDays : AppInfo.FixedPasswordTokenValidityDays;
                expiresUtc = parsed.AddDays(validityDays);
                return true;
            }

            return false;
        }

        public bool IsTokenValid(string token, out string clientName) {
            clientName = null;
            if (string.IsNullOrEmpty(token)) return false;

            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                bool modified = false;
                for (int i = list.Count - 1; i >= 0; i--) {
                    var item = list[i];
                    if (item == null) continue;
                    bool isLegacy;
                    if (TokenMatchesStored(token, item.Token, out isLegacy)) {
                        DateTime expiresUtc;
                        // Fail-closed: data inválida/ausente ou expirada invalida o token
                        if (!TryGetTokenExpirationUtc(item, out expiresUtc) || DateTime.UtcNow > expiresUtc) {
                            list.RemoveAt(i);
                            modified = true;
                            continue;
                        }
                        if (isLegacy) {
                            item.Token = HashToken(item.Token);
                            modified = true;
                        }
                        clientName = item.ClientName;
                        if (modified) SyncConfig.SavePairedClients(list);
                        return true;
                    }
                }
                if (modified) SyncConfig.SavePairedClients(list);
            }
            return false;
        }

        public bool TrySlidingRenewToken(string token, out int remainingDays, out int remainingHours, out string expiresAtText) {
            remainingDays = 0;
            remainingHours = 0;
            expiresAtText = string.Empty;
            if (string.IsNullOrEmpty(token)) return false;

            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                DateTime nowUtc = DateTime.UtcNow;
                bool modified = false;

                for (int i = list.Count - 1; i >= 0; i--) {
                    var item = list[i];
                    if (item == null) continue;
                    bool isLegacy;
                    if (TokenMatchesStored(token, item.Token, out isLegacy)) {
                        DateTime expiresUtc;
                        if (!TryGetTokenExpirationUtc(item, out expiresUtc) || nowUtc > expiresUtc) {
                            list.RemoveAt(i);
                            SyncConfig.SavePairedClients(list);
                            return false;
                        }
                        if (isLegacy) {
                            item.Token = HashToken(item.Token);
                            modified = true;
                        }

                        bool renewed = false;
                        int validityDays = item.PairedViaPin ? AppInfo.PinTokenValidityDays : AppInfo.FixedPasswordTokenValidityDays;
                        double halfTtlDays = validityDays * 0.5;
                        TimeSpan remaining = expiresUtc - nowUtc;
                        if (remaining.TotalDays <= halfTtlDays) {
                            expiresUtc = nowUtc.AddDays(validityDays);
                            item.ExpiresAt = expiresUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                            modified = true;
                            renewed = true;
                        }

                        if (modified) {
                            SyncConfig.SavePairedClients(list);
                        }

                        TimeSpan diff = expiresUtc - nowUtc;
                        remainingDays = Math.Max(0, Math.Min(AppInfo.FixedPasswordTokenValidityDays, (int)Math.Ceiling(diff.TotalDays)));
                        remainingHours = Math.Max(0, (int)Math.Ceiling(diff.TotalHours));
                        expiresAtText = expiresUtc.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                        return renewed;
                    }
                }
            }
            return false;
        }

        public void GetTokenValidity(string token, out int remainingDays, out string expiresAtText) {
            int remainingHours;
            GetTokenValidity(token, out remainingDays, out remainingHours, out expiresAtText);
        }

        public void GetTokenValidity(string token, out int remainingDays, out int remainingHours, out string expiresAtText) {
            remainingDays = 0;
            remainingHours = 0;
            expiresAtText = string.Empty;
            if (string.IsNullOrEmpty(token)) return;

            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                foreach (var item in list) {
                    if (item == null) continue;
                    bool isLegacy;
                    if (TokenMatchesStored(token, item.Token, out isLegacy)) {
                        DateTime expiresUtc;
                        if (!TryGetTokenExpirationUtc(item, out expiresUtc)) return;
                        TimeSpan diff = expiresUtc - DateTime.UtcNow;
                        remainingDays = Math.Max(0, Math.Min(AppInfo.FixedPasswordTokenValidityDays, (int)Math.Ceiling(diff.TotalDays)));
                        remainingHours = Math.Max(0, (int)Math.Ceiling(diff.TotalHours));
                        expiresAtText = expiresUtc.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                        return;
                    }
                }
            }
        }

        public bool IsTokenHashValid(string tokenHash) {
            if (string.IsNullOrEmpty(tokenHash)) return false;

            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                bool modified = false;
                for (int i = list.Count - 1; i >= 0; i--) {
                    var item = list[i];
                    if (item == null) continue;
                    if (TokenHashMatchesStored(tokenHash, item.Token)) {
                        DateTime expiresUtc;
                        if (!TryGetTokenExpirationUtc(item, out expiresUtc) || DateTime.UtcNow > expiresUtc) {
                            list.RemoveAt(i);
                            modified = true;
                            continue;
                        }
                        if (modified) SyncConfig.SavePairedClients(list);
                        return true;
                    }
                }
                if (modified) SyncConfig.SavePairedClients(list);
            }
            return false;
        }

        public bool RevokeTokenByHash(string tokenHash) {
            if (string.IsNullOrEmpty(tokenHash)) return false;
            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                int removed = 0;
                for (int i = list.Count - 1; i >= 0; i--) {
                    if (list[i] != null && TokenHashMatchesStored(tokenHash, list[i].Token)) {
                        list.RemoveAt(i);
                        removed++;
                    }
                }
                if (removed > 0) {
                    SyncConfig.SavePairedClients(list);
                    return true;
                }
                return false;
            }
        }

        public bool RevokeToken(string token) {
            return RevokeTokenByHash(token);
        }

        public void RevokeAllTokens() {
            string newPin;
            lock (_lock) {
                SyncConfig.SavePairedClients(new List<PairedClientInfo>());
                newPin = GenerateNewPinLocked();
            }
            RaisePinChanged(newPin);
        }

        public void TouchClientActivity(string token, string ip) {
            if (string.IsNullOrEmpty(token)) return;
            string tokenKey = HashToken(token);
            DateTime nowUtc = DateTime.UtcNow;
            lock (_lock) {
                DateTime lastTouch;
                if (_lastTouchByTokenHash.TryGetValue(tokenKey, out lastTouch) && (nowUtc - lastTouch).TotalSeconds < 60.0) {
                    return;
                }
                _lastTouchByTokenHash[tokenKey] = nowUtc;

                var list = SyncConfig.LoadPairedClients();
                bool modified = false;
                for (int i = 0; i < list.Count; i++) {
                    var item = list[i];
                    if (item == null) continue;
                    bool isLegacy;
                    if (TokenMatchesStored(token, item.Token, out isLegacy)) {
                        if (isLegacy) item.Token = tokenKey;
                        if (string.IsNullOrEmpty(item.ClientId)) {
                            item.ClientId = Guid.NewGuid().ToString("N").Substring(0, 12);
                        }
                        item.LastSeenAt = nowUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(ip)) item.LastIp = ip.Trim();
                        modified = true;
                        break;
                    }
                }
                if (modified) {
                    SyncConfig.SavePairedClients(list);
                }
            }
        }

        public List<TrustedClientSummary> ListPairedClients(string currentToken = null) {
            var res = new List<TrustedClientSummary>();
            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                if (PruneExpiredClients(list, DateTime.UtcNow)) {
                    SyncConfig.SavePairedClients(list);
                }
                bool anyIdFixed = false;
                for (int i = 0; i < list.Count; i++) {
                    var item = list[i];
                    if (item == null) continue;
                    if (string.IsNullOrEmpty(item.ClientId)) {
                        item.ClientId = Guid.NewGuid().ToString("N").Substring(0, 12);
                        anyIdFixed = true;
                    }
                    bool isCurrent = false;
                    if (!string.IsNullOrEmpty(currentToken)) {
                        bool isLegacy;
                        isCurrent = TokenMatchesStored(currentToken, item.Token, out isLegacy);
                    }
                    res.Add(new TrustedClientSummary {
                        ClientId = item.ClientId,
                        ClientName = item.ClientName ?? "Cliente Remoto",
                        PairedAt = item.PairedAt ?? string.Empty,
                        ExpiresAt = item.ExpiresAt ?? string.Empty,
                        LastSeenAt = item.LastSeenAt ?? string.Empty,
                        LastIp = item.LastIp ?? string.Empty,
                        PairedViaPin = item.PairedViaPin,
                        IsCurrent = isCurrent
                    });
                }
                if (anyIdFixed) {
                    SyncConfig.SavePairedClients(list);
                }
            }
            return res;
        }

        public bool RevokeClientById(string clientId, out string revokedTokenHash, out string revokedClientName) {
            revokedTokenHash = null;
            revokedClientName = null;
            if (string.IsNullOrEmpty(clientId)) return false;

            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                string targetId = clientId.Trim();
                for (int i = list.Count - 1; i >= 0; i--) {
                    var item = list[i];
                    if (item != null && string.Equals(item.ClientId, targetId, StringComparison.OrdinalIgnoreCase)) {
                        revokedClientName = item.ClientName;
                        if (!string.IsNullOrEmpty(item.Token)) {
                            revokedTokenHash = item.Token.StartsWith(TokenHashPrefix, StringComparison.Ordinal)
                                ? item.Token
                                : HashToken(item.Token);
                        }
                        list.RemoveAt(i);
                        SyncConfig.SavePairedClients(list);
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
