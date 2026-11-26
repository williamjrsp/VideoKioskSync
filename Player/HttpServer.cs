using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace VideoKioskSync {
    public class SimpleHttpRequest {
        public string HttpMethod { get; set; }
        public Uri Url { get; set; }
        public NameValueCollection Headers { get; set; }
        public NameValueCollection QueryString { get; set; }
        public bool HasEntityBody { get; set; }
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

        public void Close() {
            if (_closed) return;
            _closed = true;

            try {
                // Drena eventual corpo não lido do request (ex: POST /api/session/acquire)
                // para evitar TCP RST no HttpWebRequest do cliente.
                if (_requestBodyStream != null && _requestBodyStream.Remaining > 0 && _requestBodyStream.Remaining <= 1048576) {
                    try { _requestBodyStream.Drain(); } catch { }
                }

                byte[] body = _bodyStream.ToArray();
                long len = ContentLength64 > 0 ? ContentLength64 : body.Length;

                var sb = new StringBuilder();
                sb.AppendFormat("HTTP/1.1 {0} {1}\r\n", StatusCode, GetReasonPhrase(StatusCode));
                sb.Append("Server: VideoKioskSync/1.0\r\n");
                sb.Append("Connection: close\r\n");

                if (!string.IsNullOrEmpty(ContentType)) {
                    sb.AppendFormat("Content-Type: {0}\r\n", ContentType);
                }
                sb.AppendFormat("Content-Length: {0}\r\n", len);

                for (int i = 0; i < Headers.Count; i++) {
                    string key = Headers.GetKey(i);
                    string val = Headers.Get(i);
                    if (!string.IsNullOrEmpty(key) && val != null) {
                        sb.AppendFormat("{0}: {1}\r\n", key, val);
                    }
                }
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

        private static string GetReasonPhrase(int code) {
            switch (code) {
                case 200: return "OK";
                case 201: return "Created";
                case 204: return "No Content";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 409: return "Conflict";
                case 423: return "Locked";
                case 500: return "Internal Server Error";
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
        private long _remaining;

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
            if (_remaining <= 0) return;
            byte[] tmp = new byte[4096];
            while (_remaining > 0) {
                int n = Read(tmp, 0, tmp.Length);
                if (n <= 0) break;
            }
        }

        private int _prefixCount;

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _remaining; } }
        public override long Position {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override int Read(byte[] buffer, int offset, int count) {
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

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    public class HttpServer : IDisposable {
        private int _port;
        private readonly ApiRouter _router;
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private readonly object _lock = new object();

        public int Port {
            get { return _port; }
        }

        public bool IsRunning {
            get { return _running; }
        }

        public HttpServer(int port, ApiRouter router) {
            _port = port > 0 ? port : AppInfo.DefaultHttpPort;
            _router = router;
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

        public bool StartWithFallback(int preferredPort, int maxFallbackSteps, out int actualPort, out string error) {
            actualPort = 0;
            error = null;

            int basePort = preferredPort > 0 ? preferredPort : AppInfo.DefaultHttpPort;
            int steps = Math.Max(0, maxFallbackSteps);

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
            while (_running && _listener != null) {
                try {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(ProcessClient, client);
                } catch {
                    if (!_running) break;
                    Thread.Sleep(50);
                }
            }
        }

        private void ProcessClient(object state) {
            var client = state as TcpClient;
            if (client == null) return;

            NetworkStream stream = null;
            SimpleHttpResponse response = null;
            try {
                client.ReceiveTimeout = 120000;
                client.SendTimeout = 30000;
                stream = client.GetStream();

                SimpleHttpRequest request = ReadRequest(stream);
                if (request == null) {
                    try { client.Close(); } catch { }
                    return;
                }

                try {
                    var ep = client.Client.RemoteEndPoint as IPEndPoint;
                    if (ep != null && ep.Address != null) {
                        var addr = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address;
                        request.RemoteIpAddress = addr.ToString();
                    }
                } catch { }

                response = new SimpleHttpResponse(stream, client, request.InputStream as BoundedPrefixedStream);
                var context = new SimpleHttpContext {
                    Request = request,
                    Response = response
                };

                _router.HandleRequest(context);
            } catch {
            } finally {
                if (response != null && !response.IsClosed) {
                    response.Close();
                } else {
                    try { if (stream != null) stream.Close(); } catch { }
                    try { client.Close(); } catch { }
                }
            }
        }

        private static SimpleHttpRequest ReadRequest(NetworkStream stream) {
            byte[] buffer = new byte[65536];
            int totalRead = 0;
            int headerEndIndex = -1;

            while (totalRead < buffer.Length) {
                int read = stream.Read(buffer, totalRead, buffer.Length - totalRead);
                if (read <= 0) break;
                totalRead += read;

                headerEndIndex = FindHeaderEnd(buffer, totalRead);
                if (headerEndIndex >= 0) break;
            }

            if (headerEndIndex < 0) return null;

            string headerText = Encoding.ASCII.GetString(buffer, 0, headerEndIndex);
            string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return null;

            string[] reqParts = lines[0].Split(' ');
            if (reqParts.Length < 2) return null;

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
            for (int i = 1; i < lines.Length; i++) {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) continue;
                int colon = line.IndexOf(':');
                if (colon > 0) {
                    string name = line.Substring(0, colon).Trim();
                    string value = line.Substring(colon + 1).Trim();
                    headers.Add(name, value);
                }
            }

            // Responde 100-continue imediatamente quando o HttpWebRequest enviar Expect: 100-continue
            string expect = headers["Expect"];
            if (!string.IsNullOrEmpty(expect) && expect.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0) {
                byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                stream.Write(cont, 0, cont.Length);
                stream.Flush();
            }

            long contentLength = 0;
            string clHeader = headers["Content-Length"];
            if (!string.IsNullOrEmpty(clHeader)) {
                long.TryParse(clHeader.Trim(), out contentLength);
            }

            int bodyOffset = headerEndIndex + 4;
            int bodyInBuf = Math.Max(0, totalRead - bodyOffset);

            var req = new SimpleHttpRequest {
                HttpMethod = method,
                Url = new Uri("http://localhost" + rawPath),
                Headers = headers,
                QueryString = ParseQueryString(rawQuery),
                HasEntityBody = contentLength > 0,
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
            lock (_lock) {
                _running = false;
                if (_listener != null) {
                    try { _listener.Stop(); } catch { }
                    _listener = null;
                }
            }
        }

        public void Dispose() {
            Stop();
        }
    }
}
