using System.Net;
using System.Security.Cryptography;
using System.Text;
namespace Orcai.Api.Utils;

/// <summary>
/// The browser reaches the API through the front's nginx, so the connection address is always the proxy's and per-client
/// limits would count everyone together. Client data is only believed from a request that proves it came from that proxy:
/// the API also has a public address, and anyone calling it directly could otherwise choose their own IP.
/// </summary>
public static class TrustedProxy
{
    public const string SecretHeader = "X-Orcai-Proxy-Secret";
    public const string ClientIpHeader = "X-Orcai-Client-Ip";
    public const string ClientProtoHeader = "X-Orcai-Client-Proto";

    public static void UseTrustedProxy(this WebApplication app)
    {
        var configured = app.Configuration["Proxy:SharedSecret"];
        if (string.IsNullOrWhiteSpace(configured)) return;
        var secret = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        app.Use((context, next) =>
        {
            var headers = context.Request.Headers;
            var sent = SHA256.HashData(Encoding.UTF8.GetBytes(headers[SecretHeader].ToString()));
            if (CryptographicOperations.FixedTimeEquals(sent, secret))
            {
                if (ParseAddress(headers[ClientIpHeader].ToString()) is { } address) context.Connection.RemoteIpAddress = address;
                if (headers[ClientProtoHeader].ToString() is "https" or "http") context.Request.Scheme = headers[ClientProtoHeader].ToString();
            }
            headers.Remove(SecretHeader);
            return next(context);
        });
    }

    /// <summary>App Service may report the client as "address:port".</summary>
    public static IPAddress? ParseAddress(string value) =>
        IPAddress.TryParse(value, out var address) && value.Count(x => x == ':') != 1 ? address
        : IPEndPoint.TryParse(value, out var endpoint) ? endpoint.Address
        : null;
}
