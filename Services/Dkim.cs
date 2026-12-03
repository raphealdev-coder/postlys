using System.Text;
using MimeKit;
using MimeKit.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Security;

namespace MailFlows.Services;

/// <summary>DKIM signing (and self-verification) for outgoing mail, using a sending domain's RSA key pair.
/// The private key is PKCS#8 base64 (as generated in DomainsController); the public key is SubjectPublicKeyInfo.</summary>
public static class Dkim
{
    // Which headers to cover with the signature — the ones receivers check for authenticity.
    private static readonly HeaderId[] SignedHeaders =
        { HeaderId.From, HeaderId.To, HeaderId.Subject, HeaderId.Date, HeaderId.MessageId };

    public static void Sign(MimeMessage message, string privateKeyBase64, string domain, string selector)
    {
        message.Prepare(EncodingConstraint.SevenBit);   // freeze body encoding before hashing
        using var pem = new MemoryStream(Encoding.ASCII.GetBytes(ToPem(privateKeyBase64)));
        var signer = new DkimSigner(pem, domain, selector)
        {
            SignatureAlgorithm = DkimSignatureAlgorithm.RsaSha256,
            HeaderCanonicalizationAlgorithm = DkimCanonicalizationAlgorithm.Relaxed,
            BodyCanonicalizationAlgorithm = DkimCanonicalizationAlgorithm.Relaxed,
            AgentOrUserIdentifier = "@" + domain,
        };
        signer.Sign(message, SignedHeaders);
    }

    /// <summary>Verify a message's own DKIM-Signature against the domain's public key (used to self-check at send time).</summary>
    public static bool Verify(MimeMessage message, string publicKeyBase64)
    {
        try
        {
            Header? dkim = null;
            foreach (var h in message.Headers) if (h.Id == HeaderId.DkimSignature) dkim = h;
            if (dkim == null) return false;
            var verifier = new DkimVerifier(new StaticKeyLocator(publicKeyBase64));
            return verifier.Verify(message, dkim);
        }
        catch { return false; }
    }

    private static string ToPem(string base64)
    {
        var sb = new StringBuilder("-----BEGIN PRIVATE KEY-----\n");
        for (int i = 0; i < base64.Length; i += 64) sb.Append(base64, i, Math.Min(64, base64.Length - i)).Append('\n');
        return sb.Append("-----END PRIVATE KEY-----\n").ToString();
    }

    private sealed class StaticKeyLocator : IDkimPublicKeyLocator
    {
        private readonly AsymmetricKeyParameter _key;
        public StaticKeyLocator(string publicKeyBase64) => _key = PublicKeyFactory.CreateKey(Convert.FromBase64String(publicKeyBase64));
        public AsymmetricKeyParameter LocatePublicKey(string methods, string domain, string selector, CancellationToken ct = default) => _key;
        public Task<AsymmetricKeyParameter> LocatePublicKeyAsync(string methods, string domain, string selector, CancellationToken ct = default) => Task.FromResult(_key);
    }
}
