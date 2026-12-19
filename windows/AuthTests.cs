using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class AuthTests
{
    static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    sealed class TestIdpHandler : HttpMessageHandler
    {
        internal string DiscoveryJson;
        internal string JwksJson;
        internal string TokenJson;
        internal bool ThrowNetwork;
        internal bool DelayTimeout;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            if (DelayTimeout) {
                await Task.Delay(5000, token).ConfigureAwait(false);
            }
            if (ThrowNetwork) throw new HttpRequestException("Simulated network outage.");
            string uri = req.RequestUri.AbsoluteUri;
            if (uri.EndsWith("/.well-known/openid-configuration"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(DiscoveryJson) };
            if (uri.EndsWith("/jwks"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JwksJson) };
            if (uri.EndsWith("/token"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(TokenJson) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    static string SignJwt(RSACryptoServiceProvider rsa, string alg, string kid, Dictionary<string, object> claims)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 6 };
        var header = new Dictionary<string, object> { { "alg", alg }, { "typ", "JWT" }, { "kid", kid } };
        string h = OidcClient.Base64Url(Encoding.UTF8.GetBytes(json.Serialize(header)));
        string p = OidcClient.Base64Url(Encoding.UTF8.GetBytes(json.Serialize(claims)));
        byte[] input = Encoding.ASCII.GetBytes(h + "." + p);
        byte[] sig = rsa.SignData(input, CryptoConfig.MapNameToOID("SHA256"));
        return h + "." + p + "." + OidcClient.Base64Url(sig);
    }

    static string BuildJwks(params KeyValuePair<string, RSAParameters>[] keys)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 6 };
        var arr = new List<Dictionary<string, object>>();
        foreach (var kv in keys) {
            arr.Add(new Dictionary<string, object> {
                { "kty", "RSA" }, { "kid", kv.Key }, { "alg", "RS256" },
                { "n", OidcClient.Base64Url(kv.Value.Modulus) },
                { "e", OidcClient.Base64Url(kv.Value.Exponent) }
            });
        }
        return json.Serialize(new Dictionary<string, object> { { "keys", arr } });
    }

    static Dictionary<string, object> BaseClaims(string issuer, string clientId, string sub, string nonce, DateTime now)
    {
        long nowUnix = (long)(now - UnixEpoch).TotalSeconds;
        return new Dictionary<string, object> {
            { "iss", issuer }, { "aud", clientId }, { "sub", sub },
            { "nonce", nonce }, { "iat", nowUnix }, { "exp", nowUnix + 1800 },
            { "name", "Asha Test" }, { "email", "asha@example.test" }
        };
    }

    static bool ExpectFail(Action action)
    {
        try { action(); return false; }
        catch (Exception) { return true; }
    }

    internal static bool RunAll()
    {
        const string issuer = "https://idp.example.test";
        const string clientId = "kk-public-client";
        const string redirectUri = "http://127.0.0.1:5000/callback/";
        string verifier = OidcClient.RandomToken(32);
        DateTime now = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        string temp = Path.Combine(Path.GetTempPath(), "kk-auth-test-" + Guid.NewGuid().ToString("N") + ".dpapi");

        try {
        using (var rsa1 = new RSACryptoServiceProvider(2048))
        using (var rsa2 = new RSACryptoServiceProvider(2048)) {
            string jwks1 = BuildJwks(new KeyValuePair<string, RSAParameters>("k1", rsa1.ExportParameters(false)));
            string jwksRotated = BuildJwks(new KeyValuePair<string, RSAParameters>("k2", rsa2.ExportParameters(false)));
            string disc = "{\"issuer\":\"" + issuer + "\",\"authorization_endpoint\":\"" + issuer + "/auth\",\"token_endpoint\":\"" + issuer + "/token\",\"jwks_uri\":\"" + issuer + "/jwks\"}";

            var handler = new TestIdpHandler { DiscoveryJson = disc, JwksJson = jwks1 };
            using (var http = new HttpClient(handler)) {
                var meta = OidcClient.DiscoverAsync(http, issuer, CancellationToken.None).GetAwaiter().GetResult();

                // 01 & 30. Valid authentication + provider-backed mock flow
                string validJwt = SignJwt(rsa1, "RS256", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                handler.TokenJson = "{\"access_token\":\"tok-1\",\"id_token\":\"" + validJwt + "\",\"expires_in\":3600}";
                var sess = OidcClient.ExchangeCodeAsync(http, meta, clientId, "code-1", redirectUri, verifier, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                if (sess.Subject != "sub-asha" || sess.IsExpired(now)) return false;

                // 02. Missing ID token
                handler.TokenJson = "{\"access_token\":\"tok-1\",\"expires_in\":3600}";
                if (!ExpectFail(() => OidcClient.ExchangeCodeAsync(http, meta, clientId, "c", redirectUri, verifier, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 03. Invalid signature (signed with rsa2, JWKS has k1)
                string badSigJwt = SignJwt(rsa2, "RS256", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, badSigJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 04. Incorrect issuer
                string badIssJwt = SignJwt(rsa1, "RS256", "k1", BaseClaims("https://evil.example.test", clientId, "sub-asha", "nc-1", now));
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, badIssJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 05. Incorrect audience
                string badAudJwt = SignJwt(rsa1, "RS256", "k1", BaseClaims(issuer, "other-client", "sub-asha", "nc-1", now));
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, badAudJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 06. Expired identity token (beyond 5-min skew)
                string expJwt = SignJwt(rsa1, "RS256", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now.AddHours(-2)));
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, expJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 07. Missing subject
                var noSub = BaseClaims(issuer, clientId, "", "nc-1", now); noSub.Remove("sub");
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, SignJwt(rsa1, "RS256", "k1", noSub), clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 08. Missing nonce
                var noNonce = BaseClaims(issuer, clientId, "sub-asha", "nc-1", now); noNonce.Remove("nonce");
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, SignJwt(rsa1, "RS256", "k1", noNonce), clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 09. Incorrect nonce
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, validJwt, clientId, "wrong-nonce", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 10, 11, 27, 28. Callback state mismatch, cancelled, reused, interrupted
                bool consumed = false;
                if (!ExpectFail(() => OidcClient.ValidateCallback("c", "bad-state", null, "st-1", ref consumed))) return false;
                consumed = false;
                if (!ExpectFail(() => OidcClient.ValidateCallback(null, "st-1", "access_denied", "st-1", ref consumed))) return false;
                consumed = false;
                if (OidcClient.ValidateCallback("c", "st-1", null, "st-1", ref consumed) != "c") return false;
                if (!ExpectFail(() => OidcClient.ValidateCallback("c", "st-1", null, "st-1", ref consumed))) return false;
                consumed = false;
                if (!ExpectFail(() => OidcClient.ValidateCallback(null, "st-1", null, "st-1", ref consumed))) return false;

                // 12. Authentication timeout
                handler.DelayTimeout = true;
                using (var cts = new CancellationTokenSource(40)) {
                    if (!ExpectFail(() => OidcClient.DiscoverAsync(http, issuer, cts.Token).GetAwaiter().GetResult())) return false;
                }
                handler.DelayTimeout = false;

                // 13. Invalid discovery metadata (missing jwks_uri)
                handler.DiscoveryJson = "{\"issuer\":\"" + issuer + "\",\"authorization_endpoint\":\"" + issuer + "/auth\",\"token_endpoint\":\"" + issuer + "/token\"}";
                if (!ExpectFail(() => OidcClient.DiscoverAsync(http, issuer, CancellationToken.None).GetAwaiter().GetResult())) return false;
                handler.DiscoveryJson = disc;

                // 14. Unavailable identity provider
                handler.ThrowNetwork = true;
                if (!ExpectFail(() => OidcClient.DiscoverAsync(http, issuer, CancellationToken.None).GetAwaiter().GetResult())) return false;
                handler.ThrowNetwork = false;

                // 15, 16, 17, 18, 20, 29. DPAPI cache: save, restart load, account switch, corrupt, expired, logout/remove
                OidcClient.SaveSession(temp, sess);
                var reloaded = OidcClient.LoadSession(temp);
                if (reloaded == null || reloaded.Subject != "sub-asha") return false;
                var switched = new OidcSession { Issuer = issuer, ClientId = clientId, Subject = "sub-ravi", ExpiresAtUtc = now.AddHours(1).ToString("o") };
                OidcClient.SaveSession(temp, switched);
                if (OidcClient.LoadSession(temp).Subject != "sub-ravi") return false;
                var expiredSess = new OidcSession { Issuer = issuer, ClientId = clientId, Subject = "sub-ravi", ExpiresAtUtc = now.AddMinutes(-5).ToString("o") };
                if (!expiredSess.IsExpired(now)) return false;
                File.WriteAllBytes(temp, new byte[] { 9, 8, 7, 6 });
                if (OidcClient.LoadSession(temp) != null) return false;
                OidcClient.ClearSession(temp);
                if (File.Exists(temp)) return false;

                // 19. Secret redaction
                string red = OidcClient.RedactSecrets("Bearer eyJ.abc.def access_token=secret123 id_token=id456 code=auth789");
                if (red.Contains("eyJ.abc.def") || red.Contains("secret123") || red.Contains("id456") || red.Contains("auth789")) return false;

                // 22. Unsupported signing algorithm (none / HS256)
                string noneJwt = SignJwt(rsa1, "none", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, noneJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;

                // 23 & 24. Missing & invalid configuration
                if (OidcClient.IsValidHttpsUrl("") || OidcClient.IsValidHttpsUrl("http://insecure.example.test")) return false;

                // 25. Signing-key rotation (cached JWKS has k1, token signed with k2, provider JWKS updated to k2)
                var oldCache = OidcClient.FetchJwksAsync(http, meta.JwksUri, CancellationToken.None).GetAwaiter().GetResult();
                handler.JwksJson = jwksRotated;
                string rotatedJwt = SignJwt(rsa2, "RS256", "k2", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                var rotClaims = OidcClient.ValidateIdTokenAsync(http, meta, rotatedJwt, clientId, "nc-1", now, CancellationToken.None, oldCache).GetAwaiter().GetResult();
                if (Convert.ToString(rotClaims["sub"]) != "sub-asha") return false;

                // 26. Future-dated token (iat 1 hour in the future)
                string futureJwt = SignJwt(rsa2, "RS256", "k2", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now.AddHours(1)));
                if (!ExpectFail(() => OidcClient.ValidateIdTokenAsync(http, meta, futureJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult())) return false;
            }
            return true;
        }
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
