using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Self-contained HTTPS + RFC 6455 WebSocket (WSS) + /pkt HTTP fallback server in pure C#.
/// Removes any dependency on Python or external packages for exported Windows builds.
/// </summary>
public sealed class AirSwordNativeServer : IDisposable
{
    private const string WebSocketMagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private const int MaxHttpHeaderBytes = 16384;
    private const int MaxWsPayloadBytes = 65536;

    private static readonly byte[] NoContentResponseBytes = Encoding.ASCII.GetBytes(
        "HTTP/1.1 204 No Content\r\n" +
        "Content-Length: 0\r\n" +
        "Cache-Control: no-store\r\n" +
        "Connection: close\r\n\r\n");
    private static readonly byte[] BadRequestResponseBytes = Encoding.ASCII.GetBytes(
        "HTTP/1.1 400 Bad Request\r\nContent-Type: text/plain\r\nContent-Length: 11\r\nCache-Control: no-store\r\nConnection: close\r\n\r\nBad Request");
    private static readonly byte[] MethodNotAllowedResponseBytes = Encoding.ASCII.GetBytes(
        "HTTP/1.1 405 Method Not Allowed\r\nContent-Type: text/plain\r\nContent-Length: 18\r\nCache-Control: no-store\r\nConnection: close\r\n\r\nMethod Not Allowed");
    private static readonly byte[] NotFoundResponseBytes = Encoding.ASCII.GetBytes(
        "HTTP/1.1 404 Not Found\r\nContent-Type: text/plain\r\nContent-Length: 9\r\nCache-Control: no-store\r\nConnection: close\r\n\r\nNot Found");

    private readonly int port;
    private readonly string htmlPath;
    private readonly X509Certificate2 certificate;
    private readonly Action<string> onPacket;
    private readonly Action<string> onLog;
    private readonly HashSet<TcpClient> activeClients = new HashSet<TcpClient>();
    private readonly object clientsLock = new object();

    private TcpListener listener;
    private CancellationTokenSource cts;
    private volatile bool running;

    private byte[] cachedHtmlBytes;
    private DateTime cachedHtmlWriteUtc;
    private readonly object htmlCacheLock = new object();

    public bool IsRunning => running;

    public AirSwordNativeServer(int port, string pfxPath, string htmlPath, Action<string> onPacket, Action<string> onLog = null)
    {
        this.port = port;
        this.htmlPath = htmlPath;
        this.onPacket = onPacket;
        this.onLog = onLog;
        certificate = LoadCertificate(pfxPath);
    }

    private static X509Certificate2 LoadCertificate(string pfxPath)
    {
        byte[] pfxBytes = File.ReadAllBytes(pfxPath);
        try
        {
            return new X509Certificate2(pfxBytes, string.Empty, X509KeyStorageFlags.DefaultKeySet);
        }
        catch
        {
            return new X509Certificate2(pfxBytes, string.Empty, X509KeyStorageFlags.Exportable);
        }
    }

    public bool Start(out string errorMessage)
    {
        errorMessage = null;
        if (running) return true;

        try
        {
            cts = new CancellationTokenSource();
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            running = true;
            _ = Task.Run(() => AcceptLoopAsync(cts.Token));
            return true;
        }
        catch (SocketException ex)
        {
            running = false;
            errorMessage = ex.SocketErrorCode == SocketError.AddressAlreadyInUse
                ? $"Port {port} is already in use (10048)"
                : ex.Message;
            Stop();
            return false;
        }
        catch (Exception ex)
        {
            running = false;
            errorMessage = ex.Message;
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        running = false;
        try { cts?.Cancel(); } catch { }
        try { listener?.Stop(); } catch { }
        lock (clientsLock)
        {
            foreach (TcpClient c in activeClients)
            {
                try { c?.Close(); } catch { }
            }
            activeClients.Clear();
        }
        try { cts?.Dispose(); } catch { }
        listener = null;
        cts = null;
    }

    public void Dispose()
    {
        Stop();
        try { certificate?.Dispose(); } catch { }
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (running && !token.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch
            {
                break;
            }

            client.NoDelay = true;
            _ = Task.Run(() => HandleClientAsync(client, token), token);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        lock (clientsLock) activeClients.Add(client);
        using (client)
        {
            SslStream ssl = null;
            try
            {
                NetworkStream netStream = client.GetStream();
                ssl = new SslStream(netStream, leaveInnerStreamOpen: false);
                await ssl.AuthenticateAsServerAsync(certificate, false, SslProtocols.Tls12, false).ConfigureAwait(false);

                string rawHeader = await ReadHttpHeaderAsync(ssl, token).ConfigureAwait(false);
                if (string.IsNullOrEmpty(rawHeader)) return;

                if (!TryParseHttpRequest(rawHeader, out string method, out string rawPath, out Dictionary<string, string> headers))
                {
                    await ssl.WriteAsync(BadRequestResponseBytes, 0, BadRequestResponseBytes.Length, token).ConfigureAwait(false);
                    await ssl.FlushAsync(token).ConfigureAwait(false);
                    return;
                }

                string pathOnly = rawPath;
                string query = string.Empty;
                int qIdx = rawPath.IndexOf('?');
                if (qIdx >= 0)
                {
                    pathOnly = rawPath.Substring(0, qIdx);
                    query = rawPath.Substring(qIdx + 1);
                }

                string lowerPath = pathOnly.ToLowerInvariant();

                if (lowerPath.StartsWith("/ws", StringComparison.Ordinal) &&
                    headers.TryGetValue("sec-websocket-key", out string wsKey) &&
                    !string.IsNullOrWhiteSpace(wsKey))
                {
                    await HandleWebSocketAsync(ssl, wsKey.Trim(), client.Client.RemoteEndPoint, token).ConfigureAwait(false);
                    return;
                }

                if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    await ssl.WriteAsync(MethodNotAllowedResponseBytes, 0, MethodNotAllowedResponseBytes.Length, token).ConfigureAwait(false);
                    await ssl.FlushAsync(token).ConfigureAwait(false);
                    return;
                }

                if (lowerPath == "/pkt")
                {
                    DispatchQueryPackets(query);
                    await ssl.WriteAsync(NoContentResponseBytes, 0, NoContentResponseBytes.Length, token).ConfigureAwait(false);
                    await ssl.FlushAsync(token).ConfigureAwait(false);
                    return;
                }

                if (lowerPath == "" || lowerPath == "/" || lowerPath == "/sword.html")
                {
                    byte[] body = GetHtmlBytes();
                    if (body == null)
                    {
                        await ssl.WriteAsync(NotFoundResponseBytes, 0, NotFoundResponseBytes.Length, token).ConfigureAwait(false);
                        await ssl.FlushAsync(token).ConfigureAwait(false);
                        return;
                    }
                    await WriteHttpResponseAsync(ssl, 200, "OK", "text/html; charset=utf-8", body, token).ConfigureAwait(false);
                    return;
                }

                await ssl.WriteAsync(NotFoundResponseBytes, 0, NotFoundResponseBytes.Length, token).ConfigureAwait(false);
                await ssl.FlushAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                onLog?.Invoke($"[AirSwordNativeServer] Client error: {ex.Message}");
            }
            finally
            {
                lock (clientsLock) activeClients.Remove(client);
                if (ssl != null)
                {
                    try { ssl.Dispose(); } catch { }
                }
            }
        }
    }

    private byte[] GetHtmlBytes()
    {
        if (string.IsNullOrEmpty(htmlPath) || !File.Exists(htmlPath)) return null;
        DateTime writeUtc = File.GetLastWriteTimeUtc(htmlPath);
        lock (htmlCacheLock)
        {
            if (cachedHtmlBytes == null || writeUtc != cachedHtmlWriteUtc)
            {
                cachedHtmlBytes = File.ReadAllBytes(htmlPath);
                cachedHtmlWriteUtc = writeUtc;
            }
            return cachedHtmlBytes;
        }
    }

    private void DispatchQueryPackets(string query)
    {
        if (string.IsNullOrEmpty(query)) return;
        string[] pairs = query.Split('&');
        for (int i = 0; i < pairs.Length; i++)
        {
            string pair = pairs[i];
            int eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            string key = pair.Substring(0, eq);
            if (!string.Equals(key, "m", StringComparison.Ordinal)) continue;
            string rawVal = pair.Substring(eq + 1).Replace('+', ' ');
            string decoded = Uri.UnescapeDataString(rawVal);
            if (!string.IsNullOrEmpty(decoded))
            {
                onPacket?.Invoke(decoded);
            }
        }
    }

    private async Task HandleWebSocketAsync(SslStream ssl, string wsKey, EndPoint remoteEp, CancellationToken token)
    {
        string acceptKey;
        using (var sha1 = SHA1.Create())
        {
            byte[] hash = sha1.ComputeHash(Encoding.ASCII.GetBytes(wsKey + WebSocketMagicGuid));
            acceptKey = Convert.ToBase64String(hash);
        }

        string handshake =
            "HTTP/1.1 101 Switching Protocols\r\n" +
            "Upgrade: websocket\r\n" +
            "Connection: Upgrade\r\n" +
            $"Sec-WebSocket-Accept: {acceptKey}\r\n\r\n";
        byte[] hsBytes = Encoding.ASCII.GetBytes(handshake);
        await ssl.WriteAsync(hsBytes, 0, hsBytes.Length, token).ConfigureAwait(false);
        await ssl.FlushAsync(token).ConfigureAwait(false);

        onLog?.Invoke($"[AirSwordNativeServer] Phone WebSocket connected: {remoteEp}");

        byte[] headerBuf = new byte[2];
        byte[] extLenBuf = new byte[8];
        byte[] maskKey = new byte[4];
        byte[] payloadBuf = new byte[4096];
        var fragBuffer = new MemoryStream();
        int currentOpcode = 0;

        while (running && !token.IsCancellationRequested)
        {
            if (!await ReadExactAsync(ssl, headerBuf, 0, 2, token).ConfigureAwait(false)) break;

            bool fin = (headerBuf[0] & 0x80) != 0;
            int opcode = headerBuf[0] & 0x0F;
            bool masked = (headerBuf[1] & 0x80) != 0;
            ulong len = (ulong)(headerBuf[1] & 0x7F);

            if (len == 126)
            {
                if (!await ReadExactAsync(ssl, extLenBuf, 0, 2, token).ConfigureAwait(false)) break;
                len = (ulong)((extLenBuf[0] << 8) | extLenBuf[1]);
            }
            else if (len == 127)
            {
                if (!await ReadExactAsync(ssl, extLenBuf, 0, 8, token).ConfigureAwait(false)) break;
                len = 0;
                for (int i = 0; i < 8; i++) len = (len << 8) | extLenBuf[i];
            }

            if (len > MaxWsPayloadBytes) break;

            if (masked)
            {
                if (!await ReadExactAsync(ssl, maskKey, 0, 4, token).ConfigureAwait(false)) break;
            }

            int payloadLen = (int)len;
            if (payloadLen > payloadBuf.Length)
            {
                payloadBuf = new byte[payloadLen];
            }

            if (payloadLen > 0)
            {
                if (!await ReadExactAsync(ssl, payloadBuf, 0, payloadLen, token).ConfigureAwait(false)) break;
                if (masked)
                {
                    for (int i = 0; i < payloadLen; i++)
                    {
                        payloadBuf[i] ^= maskKey[i & 3];
                    }
                }
            }

            if (opcode == 0x8) // Close
            {
                byte[] closeFrame = { 0x88, 0x00 };
                try
                {
                    await ssl.WriteAsync(closeFrame, 0, 2, token).ConfigureAwait(false);
                    await ssl.FlushAsync(token).ConfigureAwait(false);
                }
                catch { }
                break;
            }

            if (opcode == 0x9) // Ping -> Pong
            {
                byte[] pong = new byte[2 + payloadLen];
                pong[0] = 0x8A;
                pong[1] = (byte)payloadLen;
                if (payloadLen > 0) Buffer.BlockCopy(payloadBuf, 0, pong, 2, payloadLen);
                await ssl.WriteAsync(pong, 0, pong.Length, token).ConfigureAwait(false);
                await ssl.FlushAsync(token).ConfigureAwait(false);
                continue;
            }

            if (opcode == 0xA) // Pong
            {
                continue;
            }

            if (opcode == 0x1 || opcode == 0x2)
            {
                currentOpcode = opcode;
                fragBuffer.SetLength(0);
            }

            if (opcode == 0x1 || opcode == 0x0)
            {
                if (payloadLen > 0) fragBuffer.Write(payloadBuf, 0, payloadLen);
                if (fin && currentOpcode == 0x1)
                {
                    string msg = Encoding.UTF8.GetString(fragBuffer.GetBuffer(), 0, (int)fragBuffer.Length);
                    fragBuffer.SetLength(0);
                    if (!string.IsNullOrEmpty(msg))
                    {
                        onPacket?.Invoke(msg);
                    }
                }
            }
        }
    }

    private static async Task<string> ReadHttpHeaderAsync(Stream stream, CancellationToken token)
    {
        byte[] buf = new byte[MaxHttpHeaderBytes];
        int len = 0;
        int matchState = 0;

        while (len < MaxHttpHeaderBytes)
        {
            int read = await stream.ReadAsync(buf, len, 1, token).ConfigureAwait(false);
            if (read <= 0) return null;

            byte b = buf[len];
            len++;

            if ((matchState == 0 || matchState == 2) && b == '\r') matchState++;
            else if (matchState == 1 && b == '\n') matchState++;
            else if (matchState == 3 && b == '\n') break;
            else matchState = (b == '\r') ? 1 : 0;
        }

        return Encoding.ASCII.GetString(buf, 0, len);
    }

    private static bool TryParseHttpRequest(string raw, out string method, out string path, out Dictionary<string, string> headers)
    {
        method = null;
        path = null;
        headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string[] lines = raw.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return false;

        string[] reqParts = lines[0].Split(' ');
        if (reqParts.Length < 2) return false;

        method = reqParts[0].Trim();
        path = reqParts[1].Trim();

        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            string name = lines[i].Substring(0, colon).Trim();
            string val = lines[i].Substring(colon + 1).Trim();
            headers[name] = val;
        }
        return true;
    }

    private static async Task WriteHttpResponseAsync(Stream stream, int statusCode, string reason, string contentType, byte[] body, CancellationToken token)
    {
        string header =
            $"HTTP/1.1 {statusCode} {reason}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {body.Length}\r\n" +
            "Cache-Control: no-store\r\n" +
            "Connection: close\r\n\r\n";
        byte[] headerBytes = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(headerBytes, 0, headerBytes.Length, token).ConfigureAwait(false);
        if (body.Length > 0)
        {
            await stream.WriteAsync(body, 0, body.Length, token).ConfigureAwait(false);
        }
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, int offset, int count, CancellationToken token)
    {
        int total = 0;
        while (total < count)
        {
            int read = await stream.ReadAsync(buffer, offset + total, count - total, token).ConfigureAwait(false);
            if (read <= 0) return false;
            total += read;
        }
        return true;
    }
}
