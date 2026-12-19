using System;
using System.Collections;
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

internal sealed class OidcMetadata
{
    internal string Issuer;
    internal string AuthorizationEndpoint;
    internal string TokenEndpoint;
    internal string JwksUri;
}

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
    const int ClockSkewSeconds = 300;
    static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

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
        if (String.IsNullOrEmpty(input)) throw new FormatException("Empty base64url segment.");
        string s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4) {
            case 2: s += "=="; break;
            case 3: s += "="; break;
            case 1: throw new FormatException("Invalid base64url length.");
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

    internal static string NormalizeIssuer(string issuer)
    {
        return String.IsNullOrEmpty(issuer) ? "" : issuer.Trim().TrimEnd('/');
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

    internal static string ValidateCallback(string code, string returnedState, string error,
        string expectedState, ref bool consumed)
    {
        if (consumed) throw new InvalidOperationException("Authentication callback has already been used.");
        consumed = true;
        if (!String.IsNullOrEmpty(error))
            throw new InvalidOperationException("Authentication cancelled or denied by provider (" + error + ").");
        if (String.IsNullOrEmpty(expectedState) || returnedState != expectedState)
            throw new InvalidOperationException("OIDC state mismatch.");
        if (String.IsNullOrWhiteSpace(code))
            throw new InvalidOperationException("Authorization code missing from callback.");
        return code;
    }

    internal static async Task<OidcMetadata> DiscoverAsync(HttpClient http, string issuer, CancellationToken token)
    {
        if (!IsValidHttpsUrl(issuer)) throw new ArgumentException("Issuer must be a valid HTTPS URL.");
        string normalized = NormalizeIssuer(issuer);
        string wellKnown = normalized + "/.well-known/openid-configuration";
        using (var res = await http.GetAsync(wellKnown, token).ConfigureAwait(false)) {
            res.EnsureSuccessStatusCode();
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 8 };
            var doc = json.Deserialize<Dictionary<string, object>>(body);
            if (doc == null || !doc.ContainsKey("authorization_endpoint") ||
                !doc.ContainsKey("token_endpoint") || !doc.ContainsKey("jwks_uri"))
                throw new FormatException("Discovery document missing required OIDC endpoints or jwks_uri.");
            string docIssuer = doc.ContainsKey("issuer") ? NormalizeIssuer(Convert.ToString(doc["issuer"])) : "";
            if (docIssuer != normalized)
                throw new FormatException("Discovery issuer does not match configured issuer.");
            var meta = new OidcMetadata {
                Issuer = docIssuer,
                AuthorizationEndpoint = Convert.ToString(doc["authorization_endpoint"]),
                TokenEndpoint = Convert.ToString(doc["token_endpoint"]),
                JwksUri = Convert.ToString(doc["jwks_uri"])
            };
            if (!IsValidHttpsUrl(meta.AuthorizationEndpoint) ||
                !IsValidHttpsUrl(meta.TokenEndpoint) ||
                !IsValidHttpsUrl(meta.JwksUri))
                throw new FormatException("OIDC endpoints and jwks_uri must use HTTPS.");
            return meta;
        }
    }

    internal static async Task<List<Dictionary<string, object>>> FetchJwksAsync(
        HttpClient http, string jwksUri, CancellationToken token)
    {
        if (!IsValidHttpsUrl(jwksUri)) throw new ArgumentException("jwks_uri must use HTTPS.");
        using (var res = await http.GetAsync(jwksUri, token).ConfigureAwait(false)) {
            res.EnsureSuccessStatusCode();
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 262144, RecursionLimit = 10 };
            var doc = json.Deserialize<Dictionary<string, object>>(body);
            if (doc == null || !doc.ContainsKey("keys"))
                throw new FormatException("JWKS response missing keys array.");
            var rawKeys = doc["keys"] as ArrayList;
            if (rawKeys == null || rawKeys.Count == 0)
                throw new FormatException("JWKS contains no keys.");
            var list = new List<Dictionary<string, object>>();
            foreach (object item in rawKeys) {
                var key = item as Dictionary<string, object>;
                if (key != null) list.Add(key);
            }
            return list;
        }
    }

    static bool VerifyRs256WithKey(byte[] signingInput, byte[] signature, Dictionary<string, object> jwk)
    {
        string kty = jwk.ContainsKey("kty") ? Convert.ToString(jwk["kty"]) : "";
        if (kty != "RSA") return false;
        if (jwk.ContainsKey("alg") && Convert.ToString(jwk["alg"]) != "RS256") return false;
        if (!jwk.ContainsKey("n") || !jwk.ContainsKey("e")) return false;
        byte[] modulus = DecodeBase64Url(Convert.ToString(jwk["n"]));
        byte[] exponent = DecodeBase64Url(Convert.ToString(jwk["e"]));
        using (var rsa = new RSACryptoServiceProvider()) {
            rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
            return rsa.VerifyData(signingInput, CryptoConfig.MapNameToOID("SHA256"), signature);
        }
    }

    static Dictionary<string, object> FindMatchingKey(List<Dictionary<string, object>> keys, string kid)
    {
        foreach (var k in keys) {
            if (!k.ContainsKey("kty") || Convert.ToString(k["kty"]) != "RSA") continue;
            if (!String.IsNullOrEmpty(kid)) {
                string keyId = k.ContainsKey("kid") ? Convert.ToString(k["kid"]) : "";
                if (keyId == kid) return k;
            } else if (keys.Count == 1) {
                return k;
            }
        }
        return null;
    }

    static long ReadUnixClaim(Dictionary<string, object> claims, string name, bool required)
    {
        if (!claims.ContainsKey(name) || claims[name] == null) {
            if (required) throw new InvalidOperationException("ID token missing required claim: " + name);
            return 0;
        }
        long val;
        if (!Int64.TryParse(Convert.ToString(claims[name]), out val))
            throw new FormatException("ID token claim is not a valid timestamp: " + name);
        return val;
    }

    static void ValidateAudience(Dictionary<string, object> claims, string expectedClientId)
    {
        if (!claims.ContainsKey("aud") || claims["aud"] == null)
            throw new InvalidOperationException("ID token missing aud claim.");
        var audList = claims["aud"] as ArrayList;
        if (audList != null) {
            bool found = false;
            foreach (object item in audList) {
                if (Convert.ToString(item) == expectedClientId) { found = true; break; }
            }
            if (!found) throw new InvalidOperationException("ID token audience does not include this client.");
            if (audList.Count > 1) {
                string azp = claims.ContainsKey("azp") ? Convert.ToString(claims["azp"]) : "";
                if (azp != expectedClientId)
                    throw new InvalidOperationException("ID token azp does not match client_id.");
            }
            return;
        }
        if (Convert.ToString(claims["aud"]) != expectedClientId)
            throw new InvalidOperationException("ID token audience mismatch.");
    }

    internal static async Task<Dictionary<string, object>> ValidateIdTokenAsync(
        HttpClient http, OidcMetadata meta, string idToken, string expectedClientId,
        string expectedNonce, DateTime nowUtc, CancellationToken token,
        List<Dictionary<string, object>> cachedJwks = null)
    {
        if (String.IsNullOrWhiteSpace(idToken))
            throw new InvalidOperationException("Token response missing id_token.");
        string[] parts = idToken.Split('.');
        if (parts.Length != 3) throw new FormatException("Invalid JWT format.");

        var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 8 };
        var header = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(DecodeBase64Url(parts[0])));
        if (header == null || !header.ContainsKey("alg"))
            throw new FormatException("ID token header missing alg.");
        string alg = Convert.ToString(header["alg"]);
        if (alg != "RS256")
            throw new InvalidOperationException("Unsupported ID token signing algorithm: " + alg);

        string kid = header.ContainsKey("kid") ? Convert.ToString(header["kid"]) : "";
        var keys = cachedJwks ?? await FetchJwksAsync(http, meta.JwksUri, token).ConfigureAwait(false);
        var jwk = FindMatchingKey(keys, kid);
        if (jwk == null && cachedJwks != null) {
            keys = await FetchJwksAsync(http, meta.JwksUri, token).ConfigureAwait(false);
            jwk = FindMatchingKey(keys, kid);
        }
        if (jwk == null) throw new InvalidOperationException("No matching RSA signing key found in JWKS.");

        byte[] signingInput = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        byte[] sig = DecodeBase64Url(parts[2]);
        if (!VerifyRs256WithKey(signingInput, sig, jwk))
            throw new InvalidOperationException("ID token signature verification failed.");

        var claims = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(DecodeBase64Url(parts[1])));
        if (claims == null) throw new FormatException("ID token payload invalid.");

        string iss = claims.ContainsKey("iss") ? NormalizeIssuer(Convert.ToString(claims["iss"])) : "";
        if (iss != NormalizeIssuer(meta.Issuer))
            throw new InvalidOperationException("ID token issuer mismatch.");

        ValidateAudience(claims, expectedClientId);

        string sub = claims.ContainsKey("sub") ? Convert.ToString(claims["sub"]) : "";
        if (String.IsNullOrWhiteSpace(sub))
            throw new InvalidOperationException("ID token missing required sub claim.");

        if (!String.IsNullOrEmpty(expectedNonce)) {
            string nonce = claims.ContainsKey("nonce") ? Convert.ToString(claims["nonce"]) : "";
            if (nonce != expectedNonce)
                throw new InvalidOperationException("ID token nonce missing or mismatched.");
        }

        long nowUnix = (long)(nowUtc - UnixEpoch).TotalSeconds;
        long exp = ReadUnixClaim(claims, "exp", true);
        if (exp <= nowUnix - ClockSkewSeconds)
            throw new InvalidOperationException("ID token is expired.");

        if (claims.ContainsKey("nbf")) {
            long nbf = ReadUnixClaim(claims, "nbf", false);
            if (nbf > nowUnix + ClockSkewSeconds)
                throw new InvalidOperationException("ID token is not yet valid (nbf).");
        }
        if (claims.ContainsKey("iat")) {
            long iat = ReadUnixClaim(claims, "iat", false);
            if (iat > nowUnix + ClockSkewSeconds)
                throw new InvalidOperationException("ID token issued-at time is in the future.");
        }
        return claims;
    }

    internal static async Task<OidcSession> ExchangeCodeAsync(HttpClient http, OidcMetadata meta,
        string clientId, string code, string redirectUri, string codeVerifier,
        string expectedNonce, DateTime nowUtc, CancellationToken token,
        List<Dictionary<string, object>> cachedJwks = null)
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
        using (var res = await http.PostAsync(meta.TokenEndpoint, form, token).ConfigureAwait(false)) {
            res.EnsureSuccessStatusCode();
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 8 };
            var doc = json.Deserialize<Dictionary<string, object>>(body);
            if (doc == null || !doc.ContainsKey("access_token"))
                throw new FormatException("Token response missing access_token.");

            string idToken = doc.ContainsKey("id_token") ? Convert.ToString(doc["id_token"]) : null;
            var claims = await ValidateIdTokenAsync(http, meta, idToken, clientId, expectedNonce, nowUtc, token, cachedJwks)
                .ConfigureAwait(false);

            long idExpUnix = ReadUnixClaim(claims, "exp", true);
            DateTime tokenExp = UnixEpoch.AddSeconds(idExpUnix);
            DateTime sessionExp = tokenExp;
            if (doc.ContainsKey("expires_in")) {
                int expiresIn;
                if (Int32.TryParse(Convert.ToString(doc["expires_in"]), out expiresIn) && expiresIn > 0) {
                    DateTime accessExp = nowUtc.AddSeconds(expiresIn);
                    if (accessExp < sessionExp) sessionExp = accessExp;
                }
            }

            return new OidcSession {
                Issuer = meta.Issuer,
                ClientId = clientId,
                Subject = Convert.ToString(claims["sub"]),
                DisplayName = claims.ContainsKey("name") ? Convert.ToString(claims["name"]) : null,
                Email = claims.ContainsKey("email") ? Convert.ToString(claims["email"]) : null,
                AccessToken = Convert.ToString(doc["access_token"]),
                IdToken = idToken,
                ExpiresAtUtc = sessionExp.ToString("o")
            };
        }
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
}
