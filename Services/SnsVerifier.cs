using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MailFlows.Services;

/// <summary>Verifies an Amazon SNS message signature so forged bounce/complaint POSTs can't suppress contacts.
/// Checks the signing cert really comes from AWS, then RSA-verifies the canonical string-to-sign.</summary>
public interface ISnsVerifier
{
    Task<bool> VerifyAsync(JsonElement message, CancellationToken ct = default);
}

public class SnsVerifier : ISnsVerifier
{
    private readonly IHttpClientFactory _http;
    private static readonly ConcurrentDictionary<string, X509Certificate2> CertCache = new();
    private static readonly Regex CertHost = new(@"^sns\.[a-z0-9-]+\.amazonaws\.com$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public SnsVerifier(IHttpClientFactory http) => _http = http;

    public async Task<bool> VerifyAsync(JsonElement m, CancellationToken ct = default)
    {
        try
        {
            var type = Str(m, "Type");
            var certUrl = Str(m, "SigningCertURL");
            var sig = Str(m, "Signature");
            var sigVer = Str(m, "SignatureVersion");
            if (string.IsNullOrEmpty(certUrl) || string.IsNullOrEmpty(sig)) return false;
            if (!Uri.TryCreate(certUrl, UriKind.Absolute, out var cu) || cu.Scheme != "https" || !CertHost.IsMatch(cu.Host)) return false;

            var toSign = StringToSign(m, type);
            if (toSign == null) return false;

            var cert = await GetCertAsync(certUrl, ct);
            using var rsa = cert.GetRSAPublicKey();
            if (rsa == null) return false;
            var alg = sigVer == "2" ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA1;
            return rsa.VerifyData(Encoding.UTF8.GetBytes(toSign), Convert.FromBase64String(sig), alg, RSASignaturePadding.Pkcs1);
        }
        catch { return false; }
    }

    private static string? StringToSign(JsonElement m, string type)
    {
        string[] keys = type switch
        {
            "Notification" => new[] { "Message", "MessageId", "Subject", "Timestamp", "TopicArn", "Type" },
            "SubscriptionConfirmation" or "UnsubscribeConfirmation" => new[] { "Message", "MessageId", "SubscribeURL", "Timestamp", "Token", "TopicArn", "Type" },
            _ => Array.Empty<string>()
        };
        if (keys.Length == 0) return null;
        var sb = new StringBuilder();
        foreach (var k in keys)
        {
            if (!m.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.String) continue; // Subject is optional
            sb.Append(k).Append('\n').Append(v.GetString()).Append('\n');
        }
        return sb.ToString();
    }

    private async Task<X509Certificate2> GetCertAsync(string url, CancellationToken ct)
    {
        if (CertCache.TryGetValue(url, out var cached)) return cached;
        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(8);
        var pem = await client.GetStringAsync(url, ct);
        var cert = X509Certificate2.CreateFromPem(pem);
        CertCache[url] = cert;
        return cert;
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
