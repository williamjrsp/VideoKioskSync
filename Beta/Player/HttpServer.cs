using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace VideoKioskSync {
    public class SimpleHttpRequest {
        public string HttpMethod { get; set; }
        public Uri Url { get; set; }
        public NameValueCollection Headers { get; set; }
        public NameValueCollection QueryString { get; set; }
        public bool HasEntityBody { get; set; }
        public long ContentLength64 { get; set; }
        public Stream InputStream { get; set; }
        public Encoding ContentEncoding { get; set; }
        public string RemoteIpAddress { get; set; }
    }

    public class SimpleHttpResponse {
        private readonly Stream _networkStream;
        private readonly TcpClient _client;
        private readonly BoundedPrefixedStream _requestBodyStream;
        private readonly MemoryStream _bodyStream = new MemoryStream();
        private bool _closed;

        public NameValueCollection Headers { get; private set; }
        public int StatusCode { get; set; }
        public string ContentType { get; set; }
        public long ContentLength64 { get; set; }

        public Stream OutputStream {
            get { return _bodyStream; }
        }

        public bool IsClosed {
            get { return _closed; }
        }

        public SimpleHttpResponse(Stream networkStream, TcpClient client, BoundedPrefixedStream requestBodyStream) {
            _networkStream = networkStream;
            _client = client;
            _requestBodyStream = requestBodyStream;
            Headers = new NameValueCollection(StringComparer.OrdinalIgnoreCase);
            StatusCode = 200;
        }

        private static string SanitizeHeaderToken(string value) {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\r", string.Empty).Replace("\n", string.Empty);
        }

        public void Close() {
            if (_closed) return;
            _closed = true;

            try {
                // Drena eventual corpo pequeno não lido apenas em respostas de sucesso (< 400)
                // para evitar TCP RST no cliente sem abrir vetor de slow-body DoS em 401/400/413.
                if (StatusCode < 400 && _requestBodyStream != null && _requestBodyStream.Remaining > 0 && _requestBodyStream.Remaining <= 65536) {
                    try { _requestBodyStream.Drain(); } catch { }
                }

                byte[] body = _bodyStream.ToArray();
                long len = ContentLength64 > 0 ? ContentLength64 : body.Length;

                var sb = new StringBuilder();
                sb.AppendFormat(CultureInfo.InvariantCulture, "HTTP/1.1 {0} {1}\r\n", StatusCode, GetReasonPhrase(StatusCode));
                sb.Append("Server: VideoKioskSync/1.0\r\n");
                sb.Append("Connection: close\r\n");

                if (!string.IsNullOrEmpty(ContentType)) {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Content-Type: {0}\r\n", SanitizeHeaderToken(ContentType));
                }
                sb.AppendFormat(CultureInfo.InvariantCulture, "Content-Length: {0}\r\n", len);

                AppendCustomHeaders(sb);
                sb.Append("\r\n");

                byte[] headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
                _networkStream.Write(headerBytes, 0, headerBytes.Length);
                if (body.Length > 0) {
                    _networkStream.Write(body, 0, body.Length);
                }
                _networkStream.Flush();
                try { _client.Client.Shutdown(SocketShutdown.Send); } catch { }
            } catch {
            } finally {
                try { _bodyStream.Dispose(); } catch { }
                try { _networkStream.Close(); } catch { }
                try { _client.Close(); } catch { }
            }
        }

        public void SendFile(string filePath, string contentType) {
            if (_closed) return;
            _closed = true;

            try {
                if (_requestBodyStream != null && _requestBodyStream.Remaining > 0 && _requestBodyStream.Remaining <= 65536) {
                    try { _requestBodyStream.Drain(); } catch { }
                }

                // Abre o arquivo ANTES de escrever headers HTTP/1.1 200 OK (elimina TOCTOU)
                FileStream fs = null;
                try {
                    fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                } catch (FileNotFoundException) {
                    WriteSimpleErrorResponse(404, "{\"Success\":false,\"Error\":\"Arquivo não encontrado.\"}");
                    return;
                } catch (DirectoryNotFoundException) {
                    WriteSimpleErrorResponse(404, "{\"Success\":false,\"Error\":\"Arquivo não encontrado.\"}");
                    return;
                } catch {
                    WriteSimpleErrorResponse(500, "{\"Success\":false,\"Error\":\"Não foi possível abrir o arquivo solicitado.\"}");
                    return;
                }

                using (fs) {
                    long len = fs.Length;

                    var sb = new StringBuilder();
                    sb.Append("HTTP/1.1 200 OK\r\n");
                    sb.Append("Server: VideoKioskSync/1.0\r\n");
                    sb.Append("Connection: close\r\n");
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Content-Type: {0}\r\n",
                        string.IsNullOrEmpty(contentType) ? "application/octet-stream" : SanitizeHeaderToken(contentType));
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Content-Length: {0}\r\n", len);
                    AppendCustomHeaders(sb);
                    sb.Append("\r\n");

                    byte[] headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
                    _networkStream.Write(headerBytes, 0, headerBytes.Length);

                    byte[] buffer = new byte[65536];
                    long remaining = len;
                    while (remaining > 0) {
                        int toRead = (int)Math.Min(buffer.Length, remaining);
                        int read = fs.Read(buffer, 0, toRead);
                        if (read <= 0) break;
                        _networkStream.Write(buffer, 0, read);
                        remaining -= read;
                    }
                }
                _networkStream.Flush();
                try { _client.Client.Shutdown(SocketShutdown.Send); } catch { }
            } catch {
            } finally {
                try { _bodyStream.Dispose(); } catch { }
                try { _networkStream.Close(); } catch { }
                try { _client.Close(); } catch { }
            }
        }

        public void SendBytes(byte[] data, string contentType) {
            if (_closed) return;
            StatusCode = 200;
            ContentType = string.IsNullOrEmpty(contentType) ? "application/octet-stream" : contentType;
            byte[] payload = data ?? new byte[0];
            ContentLength64 = payload.Length;
            if (payload.Length > 0) {
                OutputStream.Write(payload, 0, payload.Length);
            }
            Close();
        }

        private void WriteSimpleErrorResponse(int statusCode, string jsonBody) {
            byte[] body = Encoding.UTF8.GetBytes(jsonBody ?? string.Empty);
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "HTTP/1.1 {0} {1}\r\n", statusCode, GetReasonPhrase(statusCode));
            sb.Append("Server: VideoKioskSync/1.0\r\n");
            sb.Append("Connection: close\r\n");
            sb.Append("Content-Type: application/json; charset=utf-8\r\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "Content-Length: {0}\r\n", body.Length);
            AppendCustomHeaders(sb);
            sb.Append("\r\n");
            byte[] headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
            _networkStream.Write(headerBytes, 0, headerBytes.Length);
            if (body.Length > 0) {
                _networkStream.Write(body, 0, body.Length);
            }
            _networkStream.Flush();
            try { _client.Client.Shutdown(SocketShutdown.Send); } catch { }
        }

        private void AppendCustomHeaders(StringBuilder sb) {
            for (int i = 0; i < Headers.Count; i++) {
                string key = SanitizeHeaderToken(Headers.GetKey(i));
                string val = SanitizeHeaderToken(Headers.Get(i));
                if (!string.IsNullOrEmpty(key) && val != null) {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0}: {1}\r\n", key, val);
                }
            }
        }

        private static string GetReasonPhrase(int code) {
            switch (code) {
                case 200: return "OK";
                case 201: return "Created";
                case 204: return "No Content";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 409: return "Conflict";
                case 411: return "Length Required";
                case 413: return "Payload Too Large";
                case 423: return "Locked";
                case 429: return "Too Many Requests";
                case 500: return "Internal Server Error";
                case 501: return "Not Implemented";
                case 503: return "Service Unavailable";
                default: return "OK";
            }
        }
    }

    public class SimpleHttpContext {
        public SimpleHttpRequest Request { get; set; }
        public SimpleHttpResponse Response { get; set; }
    }

    public sealed class BoundedPrefixedStream : Stream {
        private readonly Stream _inner;
        private readonly byte[] _prefix;
        private int _prefixOffset;
        private int _prefixCount;
        private long _remaining;
        private volatile bool _disposed;

        public long Remaining {
            get { return _remaining; }
        }

        public BoundedPrefixedStream(byte[] prefix, int offset, int count, Stream inner, long totalLength) {
            _prefix = prefix;
            _prefixOffset = offset;
            int availablePrefix = Math.Max(0, Math.Min(count, (int)Math.Min(totalLength, int.MaxValue)));
            _prefixCount = availablePrefix;
            _inner = inner;
            _remaining = Math.Max(0L, totalLength);
        }

        public void Drain() {
            if (_remaining <= 0 || _disposed) return;
            byte[] tmp = new byte[4096];
            while (_remaining > 0 && !_disposed) {
                int n = Read(tmp, 0, tmp.Length);
                if (n <= 0) break;
            }
        }

        public override bool CanRead { get { return !_disposed; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _remaining; } }
        public override long Position {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override int Read(byte[] buffer, int offset, int count) {
            if (_disposed) throw new ObjectDisposedException("BoundedPrefixedStream");
            if (_remaining <= 0 || count <= 0) return 0;

            int toRead = (int)Math.Min(count, _remaining);
            if (_prefixCount > 0) {
                int copyLen = Math.Min(toRead, _prefixCount);
                Buffer.BlockCopy(_prefix, _prefixOffset, buffer, offset, copyLen);
                _prefixOffset += copyLen;
                _prefixCount -= copyLen;
                _remaining -= copyLen;
                return copyLen;
            }

            int n = _inner.Read(buffer, offset, toRead);
            if (n > 0) {
                _remaining -= n;
            } else {
                _remaining = 0;
            }
            return n;
        }

        protected override void Dispose(bool disposing) {
            if (!_disposed) {
                _disposed = true;
                if (disposing && _inner != null) {
                    try { _inner.Close(); } catch { }
                }
            }
            base.Dispose(disposing);
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    public class HttpServer : IDisposable {
        private const int MaxConcurrentClients = 32;
        private const int HeaderReceiveTimeoutMs = 10000;
        private const int BodyReceiveTimeoutMs = 120000;
        private const int SendTimeoutMs = 30000;

        private int _port;
        private readonly ApiRouter _router;
        private readonly X509Certificate2 _tlsCertificate;
        private readonly bool _ownsCertificate;
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private readonly object _lock = new object();
        private readonly object _clientsLock = new object();
        private readonly HashSet<TcpClient> _activeClients = new HashSet<TcpClient>();
        private readonly SemaphoreSlim _concurrencyLimiter = new SemaphoreSlim(MaxConcurrentClients, MaxConcurrentClients);

        public int Port {
            get { return _port; }
        }

        public string CertFingerprint { get; private set; }

        public bool IsRunning {
            get { return _running; }
        }

        public HttpServer(int port, ApiRouter router, X509Certificate2 tlsCertificate = null) {
            _port = port > 0 ? port : AppInfo.DefaultHttpPort;
            _router = router;
            if (tlsCertificate != null) {
                _tlsCertificate = tlsCertificate;
                _ownsCertificate = false;
            } else {
                _tlsCertificate = TlsCertificateManager.LoadOrCreate(null);
                _ownsCertificate = true;
            }
            CertFingerprint = TlsCertificateManager.GetSha256Fingerprint(_tlsCertificate);
        }

        public static int FindAvailablePort() {
            try {
                var listener = new TcpListener(IPAddress.Any, 0);
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
                return port;
            } catch {
                try {
                    var listener = new TcpListener(IPAddress.Loopback, 0);
                    listener.Start();
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    listener.Stop();
                    return port;
                } catch {
                    return new Random().Next(10000, 60000);
                }
            }
        }

        public bool StartWithFallback(int preferredPort, int maxFallbackSteps, out int actualPort, out string error, int primaryRetries = 6) {
            actualPort = 0;
            error = null;

            int basePort = preferredPort > 0 ? preferredPort : AppInfo.DefaultHttpPort;
            int steps = Math.Max(0, maxFallbackSteps);
            int retries = Math.Max(1, primaryRetries);

            // Tenta reabrir a porta preferencial repetidamente antes de cair em fallback,
            // dando tempo ao kernel liberar o socket logo apos o encerramento do processo antigo no OTA.
            for (int retry = 0; retry < retries; retry++) {
                _port = basePort;
                if (Start(out error)) {
                    actualPort = _port;
                    return true;
                }
                if (retry + 1 < retries) {
                    Thread.Sleep(350);
                }
            }

            for (int i = 0; i <= steps; i++) {
                int candidate = basePort + i;
                if (candidate > 65535) break;
                _port = candidate;
                if (Start(out error)) {
                    actualPort = _port;
                    return true;
                }
            }

            int lastResort = FindAvailablePort();
            if (lastResort > 0) {
                _port = lastResort;
                if (Start(out error)) {
                    actualPort = _port;
                    return true;
                }
            }

            return false;
        }

        private static bool IsPortInUse(int port) {
            try {
                IPEndPoint[] endpoints = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
                for (int i = 0; i < endpoints.Length; i++) {
                    if (endpoints[i].Port == port) return true;
                }
            } catch { }
            return false;
        }

        public bool Start(out string error) {
            error = null;
            lock (_lock) {
                if (_running) return true;

                if (IsPortInUse(_port)) {
                    error = "Falha ao iniciar servidor HTTP na porta " + _port + ": porta já está em uso.";
                    return false;
                }

                try {
                    // TcpListener funciona sem privilégios de administrador e sem reserva netsh URLACL,
                    // aceitando conexões tanto da rede local (LAN/Wi-Fi) quanto de localhost.
                    try {
                        _listener = TcpListener.Create(_port);
                        _listener.ExclusiveAddressUse = true;
                        _listener.Start();
                    } catch {
                        if (_listener != null) {
                            try { _listener.Stop(); } catch { }
                        }
                        _listener = new TcpListener(IPAddress.Any, _port);
                        _listener.ExclusiveAddressUse = true;
                        _listener.Start();
                    }

                    _running = true;
                    _acceptThread = new Thread(AcceptLoop) {
                        IsBackground = true,
                        Name = "VideoKioskSync_HttpAccept"
                    };
                    _acceptThread.Start();
                    return true;
                } catch (Exception ex) {
                    error = "Falha ao iniciar servidor HTTP na porta " + _port + ": " + ex.Message;
                    _running = false;
                    if (_listener != null) {
                        try { _listener.Stop(); } catch { }
                        _listener = null;
                    }
                    return false;
                }
            }
        }

        private void AcceptLoop() {
            while (_running) {
                TcpListener listener = _listener;
                if (listener == null) break;
                try {
                    TcpClient client = listener.AcceptTcpClient();
                    if (!_concurrencyLimiter.Wait(0)) {
                        RejectOverloadedClient(client);
                        continue;
                    }
                    lock (_clientsLock) {
                        _activeClients.Add(client);
                    }
                    try {
                        ThreadPool.QueueUserWorkItem(ProcessClient, client);
                    } catch {
                        lock (_clientsLock) { _activeClients.Remove(client); }
                        try { _concurrencyLimiter.Release(); } catch { }
                        try { client.Close(); } catch { }
                    }
                } catch {
                    if (!_running) break;
                    Thread.Sleep(50);
                }
            }
        }

        private static void RejectOverloadedClient(TcpClient client) {
            try {
                client.SendTimeout = 2000;
                using (var ns = client.GetStream()) {
                    byte[] resp = Encoding.ASCII.GetBytes(
                        "HTTP/1.1 503 Service Unavailable\r\n" +
                        "Server: VideoKioskSync/1.0\r\n" +
                        "Connection: close\r\n" +
                        "Content-Type: application/json; charset=utf-8\r\n" +
                        "Content-Length: 55\r\n\r\n" +
                        "{\"Success\":false,\"Error\":\"Servidor temporariamente cheio.\"}");
                    ns.Write(resp, 0, resp.Length);
                    ns.Flush();
                }
            } catch {
            } finally {
                try { client.Close(); } catch { }
            }
        }

        private void ProcessClient(object state) {
            var client = state as TcpClient;
            if (client == null) return;

            NetworkStream netStream = null;
            SslStream sslStream = null;
            SimpleHttpResponse response = null;
            try {
                client.ReceiveTimeout = HeaderReceiveTimeoutMs;
                client.SendTimeout = SendTimeoutMs;
                netStream = client.GetStream();

                sslStream = new SslStream(netStream, false);
                sslStream.ReadTimeout = HeaderReceiveTimeoutMs;
                sslStream.WriteTimeout = SendTimeoutMs;
                sslStream.AuthenticateAsServer(_tlsCertificate, false, SslProtocols.Tls12, false);

                int parseErrStatus;
                string parseErrMsg;
                SimpleHttpRequest request = ReadRequest(sslStream, out parseErrStatus, out parseErrMsg);
                if (request == null) {
                    if (parseErrStatus > 0) {
                        response = new SimpleHttpResponse(sslStream, client, null);
                        response.StatusCode = parseErrStatus;
                        response.ContentType = "application/json; charset=utf-8";
                        byte[] errBytes = Encoding.UTF8.GetBytes(
                            string.Format("{{\"Success\":false,\"Error\":\"{0}\"}}", (parseErrMsg ?? "Requisição inválida.").Replace("\"", "'")));
                        response.ContentLength64 = errBytes.Length;
                        response.OutputStream.Write(errBytes, 0, errBytes.Length);
                        response.Close();
                    } else {
                        try { client.Close(); } catch { }
                    }
                    return;
                }

                // Timeout maior apenas após cabeçalhos válidos (para uploads grandes)
                client.ReceiveTimeout = BodyReceiveTimeoutMs;
                sslStream.ReadTimeout = BodyReceiveTimeoutMs;

                try {
                    var ep = client.Client.RemoteEndPoint as IPEndPoint;
                    if (ep != null && ep.Address != null) {
                        var addr = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address;
                        request.RemoteIpAddress = addr.ToString();
                    }
                } catch { }

                response = new SimpleHttpResponse(sslStream, client, request.InputStream as BoundedPrefixedStream);
                var context = new SimpleHttpContext {
                    Request = request,
                    Response = response
                };

                _router.HandleRequest(context);
            } catch {
            } finally {
                if (response != null && !response.IsClosed) {
                    try { response.Close(); } catch { }
                    try { client.Close(); } catch { }
                } else {
                    try { if (sslStream != null) sslStream.Close(); } catch { }
                    try { if (netStream != null) netStream.Close(); } catch { }
                    try { client.Close(); } catch { }
                }
                lock (_clientsLock) {
                    _activeClients.Remove(client);
                }
                try { _concurrencyLimiter.Release(); } catch { }
            }
        }

        private static SimpleHttpRequest ReadRequest(Stream stream, out int errorStatus, out string errorMessage) {
            errorStatus = 0;
            errorMessage = null;

            byte[] buffer = new byte[65536];
            int totalRead = 0;
            int headerEndIndex = -1;
            var sw = Stopwatch.StartNew();

            while (totalRead < buffer.Length) {
                int remainingMs = HeaderReceiveTimeoutMs - (int)sw.ElapsedMilliseconds;
                if (remainingMs <= 0) {
                    errorStatus = 408;
                    errorMessage = "Tempo limite excedido ao receber cabeçalhos HTTP.";
                    return null;
                }
                try { stream.ReadTimeout = remainingMs; } catch { }

                int read = stream.Read(buffer, totalRead, buffer.Length - totalRead);
                if (read <= 0) break;
                totalRead += read;

                headerEndIndex = FindHeaderEnd(buffer, totalRead);
                if (headerEndIndex >= 0) break;
            }

            if (headerEndIndex < 0) {
                if (sw.ElapsedMilliseconds >= HeaderReceiveTimeoutMs) {
                    errorStatus = 408;
                    errorMessage = "Tempo limite excedido ao receber cabeçalhos HTTP.";
                } else if (totalRead >= buffer.Length) {
                    errorStatus = 413;
                    errorMessage = "Cabeçalho HTTP excede o limite permitido.";
                }
                return null;
            }

            string headerText = Encoding.UTF8.GetString(buffer, 0, headerEndIndex);
            string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || string.IsNullOrWhiteSpace(lines[0])) {
                errorStatus = 400;
                errorMessage = "Linha de requisição HTTP inválida.";
                return null;
            }

            string[] reqParts = lines[0].Split(' ');
            if (reqParts.Length < 2 || string.IsNullOrWhiteSpace(reqParts[0]) || string.IsNullOrWhiteSpace(reqParts[1])) {
                errorStatus = 400;
                errorMessage = "Linha de requisição HTTP malformada.";
                return null;
            }

            string method = reqParts[0].Trim().ToUpperInvariant();
            string rawTarget = reqParts[1].Trim();

            string rawPath = rawTarget;
            string rawQuery = string.Empty;
            int qIdx = rawTarget.IndexOf('?');
            if (qIdx >= 0) {
                rawPath = rawTarget.Substring(0, qIdx);
                rawQuery = rawTarget.Substring(qIdx + 1);
            }
            if (!rawPath.StartsWith("/")) rawPath = "/" + rawPath;

            var headers = new NameValueCollection(StringComparer.OrdinalIgnoreCase);
            bool seenContentLength = false;
            string firstContentLength = null;

            for (int i = 1; i < lines.Length; i++) {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) continue;
                int colon = line.IndexOf(':');
                if (colon > 0) {
                    string name = line.Substring(0, colon).Trim();
                    string value = line.Substring(colon + 1).Trim();
                    if (string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase)) {
                        if (seenContentLength) {
                            errorStatus = 400;
                            errorMessage = "Cabeçalho Content-Length duplicado.";
                            return null;
                        }
                        seenContentLength = true;
                        firstContentLength = value;
                    }
                    headers.Add(name, value);
                }
            }

            string transferEncoding = headers["Transfer-Encoding"];
            if (!string.IsNullOrEmpty(transferEncoding) &&
                transferEncoding.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0) {
                errorStatus = 501;
                errorMessage = "Transfer-Encoding chunked não suportado.";
                return null;
            }

            long contentLength = 0;
            if (seenContentLength) {
                if (string.IsNullOrEmpty(firstContentLength) ||
                    !long.TryParse(firstContentLength, NumberStyles.None, CultureInfo.InvariantCulture, out contentLength) ||
                    contentLength < 0) {
                    errorStatus = 400;
                    errorMessage = "Cabeçalho Content-Length inválido.";
                    return null;
                }
            }

            Uri parsedUri;
            NameValueCollection parsedQuery;
            try {
                parsedUri = new Uri("http://localhost" + rawPath);
                parsedQuery = ParseQueryString(rawQuery);
            } catch {
                errorStatus = 400;
                errorMessage = "URL ou query string malformada.";
                return null;
            }

            // Responde 100-continue somente após validar cabeçalhos e URI
            string expect = headers["Expect"];
            if (!string.IsNullOrEmpty(expect) && expect.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0) {
                byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                stream.Write(cont, 0, cont.Length);
                stream.Flush();
            }

            int bodyOffset = headerEndIndex + 4;
            int bodyInBuf = Math.Max(0, totalRead - bodyOffset);

            var req = new SimpleHttpRequest {
                HttpMethod = method,
                Url = parsedUri,
                Headers = headers,
                QueryString = parsedQuery,
                HasEntityBody = contentLength > 0,
                ContentLength64 = contentLength,
                InputStream = new BoundedPrefixedStream(buffer, bodyOffset, bodyInBuf, stream, contentLength),
                ContentEncoding = Encoding.UTF8
            };
            return req;
        }

        private static int FindHeaderEnd(byte[] buffer, int length) {
            for (int i = 0; i <= length - 4; i++) {
                if (buffer[i] == 13 && buffer[i + 1] == 10 && buffer[i + 2] == 13 && buffer[i + 3] == 10) {
                    return i;
                }
            }
            return -1;
        }

        private static NameValueCollection ParseQueryString(string query) {
            var nvc = new NameValueCollection(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return nvc;

            string[] pairs = query.Split(new char[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string pair in pairs) {
                int eq = pair.IndexOf('=');
                if (eq >= 0) {
                    string k = Uri.UnescapeDataString(pair.Substring(0, eq).Replace("+", " "));
                    string v = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace("+", " "));
                    nvc.Add(k, v);
                } else {
                    nvc.Add(Uri.UnescapeDataString(pair.Replace("+", " ")), string.Empty);
                }
            }
            return nvc;
        }

        public void Stop() {
            Thread acceptThread;
            lock (_lock) {
                _running = false;
                if (_listener != null) {
                    try { _listener.Stop(); } catch { }
                    _listener = null;
                }
                acceptThread = _acceptThread;
                _acceptThread = null;
            }

            List<TcpClient> clientsSnapshot;
            lock (_clientsLock) {
                clientsSnapshot = new List<TcpClient>(_activeClients);
            }
            for (int i = 0; i < clientsSnapshot.Count; i++) {
                try { clientsSnapshot[i].Close(); } catch { }
            }

            if (acceptThread != null && acceptThread.IsAlive && acceptThread != Thread.CurrentThread) {
                try { acceptThread.Join(1000); } catch { }
            }
        }

        public void Dispose() {
            Stop();
            if (_ownsCertificate && _tlsCertificate != null) {
                try { _tlsCertificate.Dispose(); } catch { }
            }
        }
    }
}
