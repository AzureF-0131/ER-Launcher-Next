using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ErrorReportLauncher
{
    internal sealed class OneTimeBrowserPage : IDisposable
    {
        private const int HeaderLimit = 8192;
        private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
        private int _stopped;

        public Uri Address { get; }

        public OneTimeBrowserPage(byte[] html, TimeSpan lifetime)
        {
            _listener.Start(backlog: 4);
            Address = new UriBuilder(Uri.UriSchemeHttp, IPAddress.Loopback.ToString(), ((IPEndPoint)_listener.LocalEndpoint).Port,
                $"/{Guid.NewGuid():N}/").Uri;
            _ = Task.Run(() => Serve(html, lifetime));
        }

        private void Serve(byte[] html, TimeSpan lifetime)
        {
            using var expiration = new CancellationTokenSource(lifetime);
            using var stopListener = expiration.Token.Register(Dispose);
            try
            {
                while (Volatile.Read(ref _stopped) == 0)
                {
                    using TcpClient client = _listener.AcceptTcpClient();
                    if (TryServe(client, html, expiration.Token))
                    {
                        break;
                    }
                }
            }
            catch (Exception error) when (error is SocketException || error is InvalidOperationException)
            {
                // Stopping the listener interrupts a pending accept.
            }
            finally
            {
                Dispose();
                Array.Clear(html, 0, html.Length);
            }
        }

        private bool TryServe(TcpClient client, byte[] html, CancellationToken expiration)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var closeOnDeadline = deadline.Token.Register(client.Close);
            using var closeOnExpiry = expiration.Register(client.Close);
            bool served = false;
            try
            {
                using NetworkStream stream = client.GetStream();
                served = MatchesRequest(stream);
                string status = served ? "200 OK" : "404 Not Found";
                string contentLength = (served ? html.Length : 0).ToString(CultureInfo.InvariantCulture);
                byte[] response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {contentLength}\r\n" +
                    "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\n" +
                    "Referrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n\r\n");
                stream.Write(response, 0, response.Length);
                if (served)
                {
                    stream.Write(html, 0, html.Length);
                }
            }
            catch (Exception error) when (error is IOException || error is SocketException || error is InvalidOperationException)
            {
                // A disconnected or stalled browser must not leave the listener running indefinitely.
            }
            return served;
        }

        private bool MatchesRequest(NetworkStream stream)
        {
            var bytes = new byte[HeaderLimit];
            int length = 0;
            while (length < bytes.Length)
            {
                int read = stream.Read(bytes, length, bytes.Length - length);
                if (read == 0) return false;
                length += read;
                string request = Encoding.ASCII.GetString(bytes, 0, length);
                int end = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end < 0) continue;

                var lines = request.Substring(0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
                string target = $"GET {Address.AbsolutePath}";
                if (lines[0] != target + " HTTP/1.1" && lines[0] != target + " HTTP/1.0") return false;
                for (int index = 1; index < lines.Length; index++)
                {
                    if (lines[index].StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                    {
                        return string.Equals(lines[index].Substring(5).Trim(), Address.Authority, StringComparison.OrdinalIgnoreCase);
                    }
                }
                return false;
            }
            return false;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _stopped, 1) == 0)
            {
                _listener.Stop();
            }
        }
    }
}
