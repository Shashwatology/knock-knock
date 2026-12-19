using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class OidcSession
{
    public string Issuer { get; set; }
    public string ClientId { get; set; }
    public string Subject { get; set; }
    public string DisplayName { get; set; }
    public string Email { get; set; }
    public string AccessToken { get; set; }
    public string IdToken { get; set; }
    public string ExpiresAtUtc { get; set; }

    internal bool IsExpired(DateTime nowUtc)
    {
        DateTime exp;
        if (String.IsNullOrEmpty(ExpiresAtUtc) || !DateTime.TryParse(ExpiresAtUtc, null,
            System.Globalization.DateTimeStyles.RoundtripKind, out exp)) return true;
        return exp.ToUniversalTime() <= nowUtc;
    }
}

internal static class OidcClient
{
    internal static string DefaultSessionPath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(Path.Combine(root, "KnockKnock"), "oidc-session.dpapi");
    }

    internal static HttpClient CreateHttpClient()
    {
        return new HttpClient(new HttpClientHandler {
            UseProxy = false, AllowAutoRedirect = false, UseCookies = false
        }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 131072 };
    }

    internal static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    internal static byte[] DecodeBase64Url(string input)
    {
        string s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4) {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }
        return Convert.FromBase64String(s);
    }

    internal static string RandomToken(int byteCount)
    {
        var buf = new byte[byteCount];
        using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(buf);
        return Base64Url(buf);
    }

    internal static string ComputeCodeChallenge(string codeVerifier)
    {
        using (var sha = SHA256.Create()) {
            return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(codeVerifier)));
        }
    }

    internal static bool IsValidHttpsUrl(string url)
    {
        Uri uri;
        return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps;
    }

    internal static string BuildAuthorizationUrl(string authEndpoint, string clientId, string redirectUri,
        string state, string nonce, string codeChallenge)
    {
        return authEndpoint +
            "?response_type=code" +
            "&client_id=" + Uri.EscapeDataString(clientId) +
            "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
            "&scope=" + Uri.EscapeDataString("openid profile email") +
            "&state=" + Uri.EscapeDataString(state) +
            "&nonce=" + Uri.EscapeDataString(nonce) +
            "&code_challenge=" + Uri.EscapeDataString(codeChallenge) +
            "&code_challenge_method=S256";
    }

    internal static async Task<string[]> DiscoverEndpointsAsync(HttpClient http, string issuer, CancellationToken token)
    {
        if (!IsValidHttpsUrl(issuer)) throw new ArgumentException("Issuer must be a valid HTTPS URL.");
        string wellKnown = issuer.TrimEnd('/') + "/.well-known/openid-configuration";
        using (var res = await http.GetAsync(wellKnown, token).ConfigureAwait(false)) {
            res.EnsureSuccessStatusCode();
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 8 };
            var doc = json.Deserialize<Dictionary<string, object>>(body);
            if (doc == null || !doc.ContainsKey("authorization_endpoint") || !doc.ContainsKey("token_endpoint"))
                throw new FormatException("Discovery document missing required OIDC endpoints.");
            string auth = Convert.ToString(doc["authorization_endpoint"]);
            string tok = Convert.ToString(doc["token_endpoint"]);
            if (!IsValidHttpsUrl(auth) || !IsValidHttpsUrl(tok))
                throw new FormatException("OIDC endpoints must use HTTPS.");
            return new string[] { auth, tok };
        }
    }

    internal static async Task<OidcSession> ExchangeCodeAsync(HttpClient http, string issuer, string tokenEndpoint,
        string clientId, string code, string redirectUri, string codeVerifier, string expectedNonce, CancellationToken token)
    {
        if (String.IsNullOrWhiteSpace(code) || String.IsNullOrWhiteSpace(clientId))
            throw new ArgumentException("Missing authorization code or client_id.");
        var pairs = new List<KeyValuePair<string, string>> {
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("client_id", clientId),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("redirect_uri", redirectUri),
            new KeyValuePair<string, string>("code_verifier", codeVerifier)
        };
        using (var form = new FormUrlEncodedContent(pairs))
        using (var res = await http.PostAsync(tokenEndpoint, form, token).ConfigureAwait(false)) {
            res.EnsureSuccessStatusCode();
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 8 };
            var doc = json.Deserialize<Dictionary<string, object>>(body);
            if (doc == null || !doc.ContainsKey("access_token"))
                throw new FormatException("Token response missing access_token.");
            int expiresIn = 3600;
            if (doc.ContainsKey("expires_in")) {
                int parsed;
                if (Int32.TryParse(Convert.ToString(doc["expires_in"]), out parsed) && parsed > 0) expiresIn = parsed;
            }
            string idToken = doc.ContainsKey("id_token") ? Convert.ToString(doc["id_token"]) : null;
            var claims = ParseJwtPayload(idToken);
            if (claims != null && !String.IsNullOrEmpty(expectedNonce) && claims.ContainsKey("nonce")) {
                if (Convert.ToString(claims["nonce"]) != expectedNonce)
                    throw new InvalidOperationException("OIDC nonce mismatch.");
            }
            return new OidcSession {
                Issuer = issuer,
                ClientId = clientId,
                Subject = claims != null && claims.ContainsKey("sub") ? Convert.ToString(claims["sub"]) : "authenticated-user",
                DisplayName = claims != null && claims.ContainsKey("name") ? Convert.ToString(claims["name"]) : null,
                Email = claims != null && claims.ContainsKey("email") ? Convert.ToString(claims["email"]) : null,
                AccessToken = Convert.ToString(doc["access_token"]),
                IdToken = idToken,
                ExpiresAtUtc = DateTime.UtcNow.AddSeconds(expiresIn).ToString("o")
            };
        }
    }

    internal static Dictionary<string, object> ParseJwtPayload(string jwt)
    {
        if (String.IsNullOrEmpty(jwt)) return null;
        string[] parts = jwt.Split('.');
        if (parts.Length != 3) return null;
        try {
            string payloadJson = Encoding.UTF8.GetString(DecodeBase64Url(parts[1]));
            var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 8 };
            return json.Deserialize<Dictionary<string, object>>(payloadJson);
        } catch (Exception) { return null; }
    }

    internal static string RedactSecrets(string message)
    {
        if (String.IsNullOrEmpty(message)) return message;
        string redacted = Regex.Replace(message, @"(?i)(Bearer\s+)[A-Za-z0-9\-_\.=]+", "$1[REDACTED]");
        redacted = Regex.Replace(redacted, @"(?i)(""?(?:access_token|id_token|refresh_token|code|code_verifier)""?\s*[:=]\s*""?)([^""&\s,}]+)", "$1[REDACTED]");
        return redacted;
    }

    internal static void SaveSession(string path, OidcSession session)
    {
        string dir = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 6 };
        byte[] plain = Encoding.UTF8.GetBytes(json.Serialize(session));
        byte[] cipher = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
        Array.Clear(plain, 0, plain.Length);
        File.WriteAllBytes(path, cipher);
    }

    internal static OidcSession LoadSession(string path)
    {
        if (!File.Exists(path)) return null;
        try {
            byte[] cipher = File.ReadAllBytes(path);
            byte[] plain = ProtectedData.Unprotect(cipher, null, DataProtectionScope.CurrentUser);
            string text = Encoding.UTF8.GetString(plain);
            Array.Clear(plain, 0, plain.Length);
            var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 6 };
            return json.Deserialize<OidcSession>(text);
        } catch (Exception) { return null; }
    }

    internal static void ClearSession(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    sealed class MockHandler : HttpMessageHandler
    {
        internal string DiscoveryJson;
        internal string TokenJson;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            if (req.Method == HttpMethod.Get && req.RequestUri.AbsoluteUri.EndsWith("/.well-known/openid-configuration"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(DiscoveryJson) });
            if (req.Method == HttpMethod.Post && req.RequestUri.AbsoluteUri == "https://idp.example.test/token")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(TokenJson) });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    internal static bool Check()
    {
        string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        string challenge = ComputeCodeChallenge(verifier);
        if (challenge != "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM") return false;
        string url = BuildAuthorizationUrl("https://idp.example.test/auth", "kk-client", "http://127.0.0.1:5000/callback/", "st1", "nc1", challenge);
        if (!url.Contains("code_challenge_method=S256") || !url.Contains("state=st1")) return false;
        string fakePayload = Base64Url(Encoding.UTF8.GetBytes("{\"sub\":\"u-1\",\"name\":\"Asha\",\"email\":\"asha@example.test\",\"nonce\":\"nc1\"}"));
        string fakeJwt = "eyJhbGciOiJSUzI1NiJ9." + fakePayload + ".sig";
        var handler = new MockHandler {
            DiscoveryJson = "{\"authorization_endpoint\":\"https://idp.example.test/auth\",\"token_endpoint\":\"https://idp.example.test/token\"}",
            TokenJson = "{\"access_token\":\"tok-secret-123\",\"id_token\":\"" + fakeJwt + "\",\"expires_in\":1800}"
        };
        string temp = Path.Combine(Path.GetTempPath(), "kk-oidc-" + Guid.NewGuid().ToString("N") + ".dpapi");
        try {
            using (var http = new HttpClient(handler)) {
                var endpoints = DiscoverEndpointsAsync(http, "https://idp.example.test", CancellationToken.None).GetAwaiter().GetResult();
                if (endpoints[0] != "https://idp.example.test/auth" || endpoints[1] != "https://idp.example.test/token") return false;
                var sess = ExchangeCodeAsync(http, "https://idp.example.test", endpoints[1], "kk-client", "code-123",
                    "http://127.0.0.1:5000/callback/", verifier, "nc1", CancellationToken.None).GetAwaiter().GetResult();
                if (sess.Subject != "u-1" || sess.Email != "asha@example.test" || sess.IsExpired(DateTime.UtcNow)) return false;
                if (!sess.IsExpired(DateTime.UtcNow.AddHours(2))) return false;
                try {
                    ExchangeCodeAsync(http, "https://idp.example.test", endpoints[1], "kk-client", "code-123",
                        "http://127.0.0.1:5000/callback/", verifier, "wrong-nonce", CancellationToken.None).GetAwaiter().GetResult();
                    return false;
                } catch (InvalidOperationException) {}
                SaveSession(temp, sess);
                var loaded = LoadSession(temp);
                if (loaded == null || loaded.Subject != "u-1") return false;
                ClearSession(temp);
                if (LoadSession(temp) != null) return false;
            }
            string red = RedactSecrets("Bearer abc.def.ghi access_token=tok123 code=xyz");
            if (red.Contains("abc.def.ghi") || red.Contains("tok123") || red.Contains("xyz")) return false;
            return true;
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
