using System.Net;
using System.Net.Sockets;
using PdfSharp.Drawing;
namespace Orcai.Api.Utils;

public static class SafeLogo
{
    public static async Task<byte[]?> Download(string? url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo)) return null;
        try
        {
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                ConnectCallback = async (context, token) =>
                {
                    var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
                    if (addresses.Length == 0 || addresses.Any(x => !IsPublic(x))) throw new HttpRequestException("Endereço de logo não permitido.");
                    var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                    try { await socket.ConnectAsync(new IPEndPoint(addresses[0], context.DnsEndPoint.Port), token); return new NetworkStream(socket, true); } catch { socket.Dispose(); throw; }
                }
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(3) };
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 1024 * 1024 || response.Content.Headers.ContentType?.MediaType is not ("image/png" or "image/jpeg")) return null;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct); deadline.CancelAfter(TimeSpan.FromSeconds(3));
            await using var input = await response.Content.ReadAsStreamAsync(deadline.Token); using var output = new MemoryStream(); var buffer = new byte[8192];
            int read; while ((read = await input.ReadAsync(buffer, deadline.Token)) > 0) { if (output.Length + read > 1024 * 1024) return null; output.Write(buffer, 0, read); }
            var bytes = output.ToArray(); if (!HasSafeDimensions(bytes)) return null; using var image = XImage.FromStream(new MemoryStream(bytes));
            return image.PixelWidth <= 4096 && image.PixelHeight <= 4096 ? bytes : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException) { return null; }
    }
    /// <summary>The media type of an uploaded logo, from its content (never from the name or the browser), or null when it is not a usable PNG or JPEG.</summary>
    public static string? UploadType(byte[] data)
    {
        if (data.Length == 0 || data.Length > Orcai.Domain.BusinessLogo.MaxBytes || !HasSafeDimensions(data)) return null;
        var type = data[0] == 137 ? "image/png" : "image/jpeg";
        try { using var image = XImage.FromStream(new MemoryStream(data)); return image.PixelWidth > 0 && image.PixelHeight > 0 ? type : null; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or IOException or OverflowException) { return null; }
    }
    public static bool HasSafeDimensions(byte[] data)
    {
        static bool Allowed(int w, int h) => w > 0 && h > 0 && w <= 4096 && h <= 4096;
        if (data.Length >= 24 && data.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return Allowed(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16, 4)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20, 4)));
        if (data.Length < 4 || data[0] != 255 || data[1] != 216) return false;
        var offset = 2;
        while (offset + 4 <= data.Length)
        {
            if (data[offset++] != 255) return false;
            while (offset < data.Length && data[offset] == 255) offset++;
            if (offset >= data.Length) return false;
            var marker = data[offset++];
            if (marker is 0xD9 or 0xDA) return false;
            if (marker is 0x01 or >= 0xD0 and <= 0xD8) continue;
            if (offset + 2 > data.Length) return false;
            var length = (data[offset] << 8) | data[offset + 1];
            if (length < 2 || offset + length > data.Length) return false;
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
                return length >= 7 && Allowed((data[offset + 5] << 8) | data[offset + 6], (data[offset + 3] << 8) | data[offset + 4]);
            offset += length;
        }
        return false;
    }
    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4(); if (IPAddress.IsLoopback(ip)) return false; var b = ip.GetAddressBytes();
        if (b.Length == 16) return (b[0] & 0xe0) == 0x20 && !(b[0] == 0x20 && b[1] == 2) && !(b[0] == 0x20 && b[1] == 1 && b[2] < 2) && !(b[0] == 0x20 && b[1] == 1 && b[2] == 0x0d && b[3] == 0xb8);
        return b[0] is not (0 or 10 or 127) && b[0] < 224 && !(b[0] == 100 && b[1] >= 64 && b[1] <= 127) && !(b[0] == 169 && b[1] == 254) &&
            !(b[0] == 172 && b[1] >= 16 && b[1] <= 31) && !(b[0] == 192 && (b[1] == 168 || b[1] == 0 || b[1] == 88 || b[1] == 2)) && !(b[0] == 198 && (b[1] == 18 || b[1] == 19 || b[1] == 51 && b[2] == 100)) && !(b[0] == 203 && b[1] == 0 && b[2] == 113);
    }
}
