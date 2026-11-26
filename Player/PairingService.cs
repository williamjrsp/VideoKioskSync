using System;
using System.Collections.Generic;

namespace VideoKioskSync {
    public class PairingService {
        private readonly object _lock = new object();
        private string _currentPin;
        private DateTime _pinGeneratedAt;
        private readonly TimeSpan _pinLifetime = TimeSpan.FromMinutes(15);
        private readonly Random _random = new Random();

        public event Action<string> PinChanged;

        public string CurrentPin {
            get {
                lock (_lock) {
                    EnsureValidPin();
                    return _currentPin;
                }
            }
        }

        public PairingService() {
            GenerateNewPin();
        }

        public string GenerateNewPin() {
            lock (_lock) {
                int code = _random.Next(100000, 1000000);
                _currentPin = code.ToString();
                _pinGeneratedAt = DateTime.UtcNow;

                Action<string> handler = PinChanged;
                if (handler != null) {
                    handler(_currentPin);
                }
                return _currentPin;
            }
        }

        private void EnsureValidPin() {
            if (string.IsNullOrEmpty(_currentPin) || (DateTime.UtcNow - _pinGeneratedAt) > _pinLifetime) {
                GenerateNewPin();
            }
        }

        public bool ValidatePinAndPair(string pin, string clientName, out string token, out string error) {
            token = null;
            error = null;

            if (string.IsNullOrEmpty(pin)) {
                error = "PIN não fornecido.";
                return false;
            }

            lock (_lock) {
                EnsureValidPin();
                if (!string.Equals(pin.Trim(), _currentPin, StringComparison.OrdinalIgnoreCase)) {
                    error = "PIN inválido ou expirado.";
                    return false;
                }

                token = Guid.NewGuid().ToString("N");
                string name = string.IsNullOrEmpty(clientName) ? "Cliente Remoto" : clientName.Trim();

                var list = SyncConfig.LoadPairedClients();
                list.Add(new PairedClientInfo {
                    Token = token,
                    ClientName = name,
                    PairedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
                });
                SyncConfig.SavePairedClients(list);

                // Gera um novo PIN para próximos pareamentos
                GenerateNewPin();
                return true;
            }
        }

        public bool IsTokenValid(string token, out string clientName) {
            clientName = null;
            if (string.IsNullOrEmpty(token)) return false;

            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                foreach (var item in list) {
                    if (string.Equals(item.Token, token.Trim(), StringComparison.OrdinalIgnoreCase)) {
                        clientName = item.ClientName;
                        return true;
                    }
                }
            }
            return false;
        }

        public bool RevokeToken(string token) {
            if (string.IsNullOrEmpty(token)) return false;
            lock (_lock) {
                var list = SyncConfig.LoadPairedClients();
                int removed = 0;
                for (int i = list.Count - 1; i >= 0; i--) {
                    if (list[i] != null && string.Equals(list[i].Token, token.Trim(), StringComparison.OrdinalIgnoreCase)) {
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

        public void RevokeAllTokens() {
            lock (_lock) {
                SyncConfig.SavePairedClients(new List<PairedClientInfo>());
                GenerateNewPin();
            }
        }
    }
}
