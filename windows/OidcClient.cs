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

internal enum AuthState
{
    SignedOut,
    Initializing,
    DiscoveringProvider,
    WaitingForBrowser,
    ValidatingIdentity,
    Authenticated,
    Expired,
    Cancelled,
    Failed,
    SigningOut
}

internal enum OidcFailureReason
{
    InvalidConfiguration,
    InvalidMetadata,
    NetworkFailure,
    Timeout,
    Cancelled,
    StateMismatch,
    ReusedCallback,
    MissingCode,
    MissingIdToken,
    UnsupportedAlgorithm,
    InvalidSignature,
    MissingOrUnknownKey,
    IssuerMismatch,
    AudienceMismatch,
    MissingSubject,
    MissingOrMismatchedNonce,
    TokenExpired,
    TokenNotYetValid,
    MissingIat,
    InvalidClaimType,
    StorageError,
    ProviderMismatch,
    UnexpectedError
}

internal sealed class OidcValidationException : Exception
{
    internal readonly OidcFailureReason Reason;
    internal OidcValidationException(OidcFailureReason reason, string message) : base(message)
    {
        Reason = reason;
    }
}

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

internal sealed class OidcProviderConfig
{
    public string Issuer { get; set; }
    public string ClientId { get; set; }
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

    internal static string DefaultProviderPath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(Path.Combine(root, "KnockKnock"), "oidc-provider.json");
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
        if (String.IsNullOrEmpty(input))
            throw new OidcValidationException(OidcFailureReason.InvalidSignature, "Empty base64url segment.");
        string s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4) {
            case 2: s += "=="; break;
            case 3: s += "="; break;
            case 1: throw new OidcValidationException(OidcFailureReason.InvalidSignature, "Invalid base64url length.");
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

    internal static bool IsAllowedEndpointUrl(string url, bool allowLoopbackHttpForTests)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
        if (uri.Scheme == Uri.UriSchemeHttps) return true;
        if (allowLoopbackHttpForTests && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) return true;
        return false;
    }

    internal static string NormalizeIssuer(string issuer)
    {
        return String.IsNullOrEmpty(issuer) ? "" : issuer.Trim().TrimEnd('/');
    }

    internal static string BuildAuthorizationUrl(string authEndpoint, string clientId, string redirectUri,
        string state, string nonce, string codeChallenge, bool forceLogin = false)
    {
        string url = authEndpoint +
            "?response_type=code" +
            "&client_id=" + Uri.EscapeDataString(clientId) +
            "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
            "&scope=" + Uri.EscapeDataString("openid profile email") +
            "&state=" + Uri.EscapeDataString(state) +
            "&nonce=" + Uri.EscapeDataString(nonce) +
            "&code_challenge=" + Uri.EscapeDataString(codeChallenge) +
            "&code_challenge_method=S256";
        if (forceLogin) url += "&prompt=login";
        return url;
    }

    internal static async Task<HttpListenerContext> WaitForCallbackAsync(
        HttpListener listener, CancellationToken cancelToken, int timeoutMs)
    {
        using (var timeoutCts = new CancellationTokenSource(timeoutMs))
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancelToken, timeoutCts.Token))
        using (linked.Token.Register(delegate {
            try { listener.Stop(); }
            catch (ObjectDisposedException) {}
            catch (HttpListenerException) {}
        })) {
            try {
                return await listener.GetContextAsync().ConfigureAwait(false);
            } catch (HttpListenerException) {
                if (cancelToken.IsCancellationRequested)
                    throw new OidcValidationException(OidcFailureReason.Cancelled, "Browser authentication was cancelled.");
                if (timeoutCts.IsCancellationRequested)
                    throw new OidcValidationException(OidcFailureReason.Timeout, "Timed out waiting for browser authentication callback.");
                throw;
            } catch (ObjectDisposedException) {
                if (cancelToken.IsCancellationRequested)
                    throw new OidcValidationException(OidcFailureReason.Cancelled, "Browser authentication was cancelled.");
                if (timeoutCts.IsCancellationRequested)
                    throw new OidcValidationException(OidcFailureReason.Timeout, "Timed out waiting for browser authentication callback.");
                throw;
            }
        }
    }

    internal static string ValidateCallback(string code, string returnedState, string error,
        string expectedState, ref bool consumed)
    {
        if (consumed)
            throw new OidcValidationException(OidcFailureReason.ReusedCallback, "Authentication callback has already been used.");
        consumed = true;
        if (!String.IsNullOrEmpty(error))
            throw new OidcValidationException(OidcFailureReason.Cancelled, "Authentication cancelled or denied by provider (" + error + ").");
        if (String.IsNullOrEmpty(expectedState) || returnedState != expectedState)
            throw new OidcValidationException(OidcFailureReason.StateMismatch, "OIDC state mismatch.");
        if (String.IsNullOrWhiteSpace(code))
            throw new OidcValidationException(OidcFailureReason.MissingCode, "Authorization code missing from callback.");
        return code;
    }

    internal static async Task<OidcMetadata> DiscoverAsync(
        HttpClient http, string issuer, CancellationToken token, bool allowLoopbackHttpForTests = false)
    {
        if (!IsAllowedEndpointUrl(issuer, allowLoopbackHttpForTests))
            throw new OidcValidationException(OidcFailureReason.InvalidConfiguration, "Issuer must be a valid HTTPS URL.");
        string normalized = NormalizeIssuer(issuer);
        string wellKnown = normalized + "/.well-known/openid-configuration";
        using (var res = await http.GetAsync(wellKnown, token).ConfigureAwait(false)) {
            if (!res.IsSuccessStatusCode)
                throw new OidcValidationException(OidcFailureReason.NetworkFailure, "Provider metadata endpoint returned HTTP " + (int)res.StatusCode + ".");
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 8 };
            Dictionary<string, object> doc;
            try { doc = json.Deserialize<Dictionary<string, object>>(body); }
            catch (Exception) {
                throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "Discovery metadata is not valid JSON.");
            }
            if (doc == null || !doc.ContainsKey("authorization_endpoint") ||
                !doc.ContainsKey("token_endpoint") || !doc.ContainsKey("jwks_uri"))
                throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "Discovery document missing required OIDC endpoints or jwks_uri.");
            string docIssuer = doc.ContainsKey("issuer") && doc["issuer"] is string
                ? NormalizeIssuer((string)doc["issuer"]) : "";
            if (docIssuer != normalized)
                throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "Discovery issuer does not match configured issuer.");
            if (!(doc["authorization_endpoint"] is string) || !(doc["token_endpoint"] is string) || !(doc["jwks_uri"] is string))
                throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "Discovery endpoints must be JSON strings.");
            var meta = new OidcMetadata {
                Issuer = docIssuer,
                AuthorizationEndpoint = (string)doc["authorization_endpoint"],
                TokenEndpoint = (string)doc["token_endpoint"],
                JwksUri = (string)doc["jwks_uri"]
            };
            if (!IsAllowedEndpointUrl(meta.AuthorizationEndpoint, allowLoopbackHttpForTests) ||
                !IsAllowedEndpointUrl(meta.TokenEndpoint, allowLoopbackHttpForTests) ||
                !IsAllowedEndpointUrl(meta.JwksUri, allowLoopbackHttpForTests))
                throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "OIDC endpoints and jwks_uri must use HTTPS.");
            return meta;
        }
    }

    internal static async Task<List<Dictionary<string, object>>> FetchJwksAsync(
        HttpClient http, string jwksUri, CancellationToken token, bool allowLoopbackHttpForTests = false)
    {
        if (!IsAllowedEndpointUrl(jwksUri, allowLoopbackHttpForTests))
            throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "jwks_uri must use HTTPS.");
        using (var res = await http.GetAsync(jwksUri, token).ConfigureAwait(false)) {
            if (!res.IsSuccessStatusCode)
                throw new OidcValidationException(OidcFailureReason.NetworkFailure, "JWKS endpoint returned HTTP " + (int)res.StatusCode + ".");
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 262144, RecursionLimit = 10 };
            var doc = json.Deserialize<Dictionary<string, object>>(body);
            if (doc == null || !doc.ContainsKey("keys"))
                throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "JWKS response missing keys array.");
            var rawKeys = doc["keys"] as ArrayList;
            if (rawKeys == null || rawKeys.Count == 0)
                throw new OidcValidationException(OidcFailureReason.InvalidMetadata, "JWKS contains no keys.");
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
        string kty = jwk.ContainsKey("kty") && jwk["kty"] is string ? (string)jwk["kty"] : "";
        if (kty != "RSA") return false;
        if (jwk.ContainsKey("alg") && (!(jwk["alg"] is string) || (string)jwk["alg"] != "RS256")) return false;
        if (!jwk.ContainsKey("n") || !jwk.ContainsKey("e") || !(jwk["n"] is string) || !(jwk["e"] is string)) return false;
        byte[] modulus = DecodeBase64Url((string)jwk["n"]);
        byte[] exponent = DecodeBase64Url((string)jwk["e"]);
        using (var rsa = new RSACryptoServiceProvider()) {
            rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
            return rsa.VerifyData(signingInput, CryptoConfig.MapNameToOID("SHA256"), signature);
        }
    }

    static Dictionary<string, object> FindMatchingKey(List<Dictionary<string, object>> keys, string kid)
    {
        foreach (var k in keys) {
            if (!k.ContainsKey("kty") || !(k["kty"] is string) || (string)k["kty"] != "RSA") continue;
            if (!String.IsNullOrEmpty(kid)) {
                string keyId = k.ContainsKey("kid") && k["kid"] is string ? (string)k["kid"] : "";
                if (keyId == kid) return k;
            } else if (keys.Count == 1) {
                return k;
            }
        }
        return null;
    }

    static long ReadStrictUnixClaim(Dictionary<string, object> claims, string name, bool required, OidcFailureReason missingReason)
    {
        if (!claims.ContainsKey(name) || claims[name] == null) {
            if (required) throw new OidcValidationException(missingReason, "ID token missing required claim: " + name);
            return 0;
        }
        object raw = claims[name];
        if (raw is int) return (int)raw;
        if (raw is long) return (long)raw;
        if (raw is decimal) {
            decimal d = (decimal)raw;
            if (decimal.Truncate(d) != d)
                throw new OidcValidationException(OidcFailureReason.InvalidClaimType, "ID token claim must be an integer timestamp: " + name);
            return (long)d;
        }
        if (raw is double) {
            double d = (double)raw;
            if (Double.IsNaN(d) || Double.IsInfinity(d) || Math.Truncate(d) != d)
                throw new OidcValidationException(OidcFailureReason.InvalidClaimType, "ID token claim must be an integer timestamp: " + name);
            return (long)d;
        }
        throw new OidcValidationException(OidcFailureReason.InvalidClaimType, "ID token claim has invalid JSON type (expected integer): " + name);
    }

    static string ReadStrictStringClaim(Dictionary<string, object> claims, string name, bool required, OidcFailureReason missingReason)
    {
        if (!claims.ContainsKey(name) || claims[name] == null) {
            if (required) throw new OidcValidationException(missingReason, "ID token missing required claim: " + name);
            return null;
        }
        if (!(claims[name] is string))
            throw new OidcValidationException(OidcFailureReason.InvalidClaimType, "ID token claim has invalid JSON type (expected string): " + name);
        string val = (string)claims[name];
        if (required && String.IsNullOrWhiteSpace(val))
            throw new OidcValidationException(missingReason, "ID token claim is empty: " + name);
        return val;
    }

    static void ValidateAudience(Dictionary<string, object> claims, string expectedClientId)
    {
        if (!claims.ContainsKey("aud") || claims["aud"] == null)
            throw new OidcValidationException(OidcFailureReason.AudienceMismatch, "ID token missing aud claim.");
        var audList = claims["aud"] as ArrayList;
        if (audList != null) {
            bool found = false;
            foreach (object item in audList) {
                if (!(item is string))
                    throw new OidcValidationException(OidcFailureReason.InvalidClaimType, "ID token aud array contains non-string entry.");
                if ((string)item == expectedClientId) found = true;
            }
            if (!found)
                throw new OidcValidationException(OidcFailureReason.AudienceMismatch, "ID token audience does not include this client.");
            if (audList.Count > 1) {
                string azp = ReadStrictStringClaim(claims, "azp", true, OidcFailureReason.AudienceMismatch);
                if (azp != expectedClientId)
                    throw new OidcValidationException(OidcFailureReason.AudienceMismatch, "ID token azp does not match client_id.");
            }
            return;
        }
        string singleAud = ReadStrictStringClaim(claims, "aud", true, OidcFailureReason.AudienceMismatch);
        if (singleAud != expectedClientId)
            throw new OidcValidationException(OidcFailureReason.AudienceMismatch, "ID token audience mismatch.");
    }

    internal static async Task<Dictionary<string, object>> ValidateIdTokenAsync(
        HttpClient http, OidcMetadata meta, string idToken, string expectedClientId,
        string expectedNonce, DateTime nowUtc, CancellationToken token,
        List<Dictionary<string, object>> cachedJwks = null,
        bool allowLoopbackHttpForTests = false)
    {
        if (String.IsNullOrWhiteSpace(idToken))
            throw new OidcValidationException(OidcFailureReason.MissingIdToken, "Token response missing id_token.");
        string[] parts = idToken.Split('.');
        if (parts.Length != 3)
            throw new OidcValidationException(OidcFailureReason.InvalidSignature, "Invalid JWT format.");

        var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 8 };
        Dictionary<string, object> header;
        try {
            header = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(DecodeBase64Url(parts[0])));
        } catch (OidcValidationException) { throw; }
          catch (Exception) {
            throw new OidcValidationException(OidcFailureReason.InvalidSignature, "Invalid JWT header.");
        }
        if (header == null || !header.ContainsKey("alg") || !(header["alg"] is string))
            throw new OidcValidationException(OidcFailureReason.UnsupportedAlgorithm, "ID token header missing valid alg.");
        string alg = (string)header["alg"];
        if (alg != "RS256")
            throw new OidcValidationException(OidcFailureReason.UnsupportedAlgorithm, "Unsupported ID token signing algorithm: " + alg);

        string kid = header.ContainsKey("kid") && header["kid"] is string ? (string)header["kid"] : "";
        var keys = cachedJwks ?? await FetchJwksAsync(http, meta.JwksUri, token, allowLoopbackHttpForTests).ConfigureAwait(false);
        var jwk = FindMatchingKey(keys, kid);
        if (jwk == null && cachedJwks != null) {
            keys = await FetchJwksAsync(http, meta.JwksUri, token, allowLoopbackHttpForTests).ConfigureAwait(false);
            jwk = FindMatchingKey(keys, kid);
        }
        if (jwk == null)
            throw new OidcValidationException(OidcFailureReason.MissingOrUnknownKey, "No matching RSA signing key found in JWKS.");

        byte[] signingInput = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        byte[] sig = DecodeBase64Url(parts[2]);
        if (!VerifyRs256WithKey(signingInput, sig, jwk))
            throw new OidcValidationException(OidcFailureReason.InvalidSignature, "ID token signature verification failed.");

        Dictionary<string, object> claims;
        try {
            claims = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(DecodeBase64Url(parts[1])));
        } catch (Exception) {
            throw new OidcValidationException(OidcFailureReason.InvalidClaimType, "ID token payload is not valid JSON.");
        }
        if (claims == null)
            throw new OidcValidationException(OidcFailureReason.InvalidClaimType, "ID token payload invalid.");

        string iss = NormalizeIssuer(ReadStrictStringClaim(claims, "iss", true, OidcFailureReason.IssuerMismatch));
        if (iss != NormalizeIssuer(meta.Issuer))
            throw new OidcValidationException(OidcFailureReason.IssuerMismatch, "ID token issuer mismatch.");

        ValidateAudience(claims, expectedClientId);

        ReadStrictStringClaim(claims, "sub", true, OidcFailureReason.MissingSubject);

        if (!String.IsNullOrEmpty(expectedNonce)) {
            string nonce = ReadStrictStringClaim(claims, "nonce", true, OidcFailureReason.MissingOrMismatchedNonce);
            if (nonce != expectedNonce)
                throw new OidcValidationException(OidcFailureReason.MissingOrMismatchedNonce, "ID token nonce mismatch.");
        }

        long nowUnix = (long)(nowUtc - UnixEpoch).TotalSeconds;
        long exp = ReadStrictUnixClaim(claims, "exp", true, OidcFailureReason.TokenExpired);
        if (exp <= nowUnix - ClockSkewSeconds)
            throw new OidcValidationException(OidcFailureReason.TokenExpired, "ID token is expired.");

        long iat = ReadStrictUnixClaim(claims, "iat", true, OidcFailureReason.MissingIat);
        if (iat > nowUnix + ClockSkewSeconds)
            throw new OidcValidationException(OidcFailureReason.TokenNotYetValid, "ID token issued-at time is in the future.");

        if (claims.ContainsKey("nbf")) {
            long nbf = ReadStrictUnixClaim(claims, "nbf", false, OidcFailureReason.TokenNotYetValid);
            if (nbf > nowUnix + ClockSkewSeconds)
                throw new OidcValidationException(OidcFailureReason.TokenNotYetValid, "ID token is not yet valid (nbf).");
        }
        return claims;
    }

    internal static async Task<OidcSession> ExchangeCodeAsync(HttpClient http, OidcMetadata meta,
        string clientId, string code, string redirectUri, string codeVerifier,
        string expectedNonce, DateTime nowUtc, CancellationToken token,
        List<Dictionary<string, object>> cachedJwks = null,
        bool allowLoopbackHttpForTests = false)
    {
        if (String.IsNullOrWhiteSpace(code) || String.IsNullOrWhiteSpace(clientId))
            throw new OidcValidationException(OidcFailureReason.MissingCode, "Missing authorization code or client_id.");
        var pairs = new List<KeyValuePair<string, string>> {
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("client_id", clientId),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("redirect_uri", redirectUri),
            new KeyValuePair<string, string>("code_verifier", codeVerifier)
        };
        using (var form = new FormUrlEncodedContent(pairs))
        using (var res = await http.PostAsync(meta.TokenEndpoint, form, token).ConfigureAwait(false)) {
            if (!res.IsSuccessStatusCode)
                throw new OidcValidationException(OidcFailureReason.NetworkFailure, "Token endpoint returned HTTP " + (int)res.StatusCode + ".");
            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 8 };
            var doc = json.Deserialize<Dictionary<string, object>>(body);
            if (doc == null || !doc.ContainsKey("access_token") || !(doc["access_token"] is string))
                throw new OidcValidationException(OidcFailureReason.UnexpectedError, "Token response missing access_token.");

            string idToken = doc.ContainsKey("id_token") && doc["id_token"] is string ? (string)doc["id_token"] : null;
            var claims = await ValidateIdTokenAsync(http, meta, idToken, clientId, expectedNonce, nowUtc, token, cachedJwks, allowLoopbackHttpForTests)
                .ConfigureAwait(false);

            long idExpUnix = ReadStrictUnixClaim(claims, "exp", true, OidcFailureReason.TokenExpired);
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
                Subject = ReadStrictStringClaim(claims, "sub", true, OidcFailureReason.MissingSubject),
                DisplayName = ReadStrictStringClaim(claims, "name", false, OidcFailureReason.InvalidClaimType),
                Email = ReadStrictStringClaim(claims, "email", false, OidcFailureReason.InvalidClaimType),
                AccessToken = (string)doc["access_token"],
                IdToken = idToken,
                ExpiresAtUtc = sessionExp.ToString("o")
            };
        }
    }

    internal static AuthState ResolveRestoredState(OidcSession sess, string configuredIssuer, string configuredClientId, DateTime nowUtc)
    {
        if (sess == null) return AuthState.SignedOut;
        if (!String.IsNullOrEmpty(configuredIssuer) &&
            NormalizeIssuer(sess.Issuer) != NormalizeIssuer(configuredIssuer)) return AuthState.SignedOut;
        if (!String.IsNullOrEmpty(configuredClientId) &&
            sess.ClientId != configuredClientId) return AuthState.SignedOut;
        if (sess.IsExpired(nowUtc)) return AuthState.Expired;
        if (String.IsNullOrWhiteSpace(sess.Subject)) return AuthState.SignedOut;
        return AuthState.Authenticated;
    }

    internal static string RedactSecrets(string message)
    {
        if (String.IsNullOrEmpty(message)) return message;
        string redacted = Regex.Replace(message, @"(?i)(Bearer\s+)[A-Za-z0-9\-_\.=]+", "$1[REDACTED]");
        redacted = Regex.Replace(redacted, @"(?i)(""?(?:access_token|id_token|refresh_token|code|code_verifier)""?\s*[:=]\s*""?)([^""&\s,}]+)", "$1[REDACTED]");
        return redacted;
    }

    internal static void SaveProviderConfig(string path, string issuer, string clientId)
    {
        string dir = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        var json = new JavaScriptSerializer { MaxJsonLength = 8192, RecursionLimit = 4 };
        string text = json.Serialize(new OidcProviderConfig { Issuer = NormalizeIssuer(issuer), ClientId = clientId == null ? "" : clientId.Trim() });
        WriteAtomicBytes(path, Encoding.UTF8.GetBytes(text));
    }

    internal static OidcProviderConfig LoadProviderConfig(string path)
    {
        if (!File.Exists(path)) return null;
        try {
            var json = new JavaScriptSerializer { MaxJsonLength = 8192, RecursionLimit = 4 };
            return json.Deserialize<OidcProviderConfig>(File.ReadAllText(path, Encoding.UTF8));
        } catch (Exception) { return null; }
    }

    static void WriteAtomicBytes(string path, byte[] data)
    {
        string dir = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
        try {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }
            if (File.Exists(path)) {
                string backup = path + ".bak." + Guid.NewGuid().ToString("N");
                File.Replace(tmp, path, backup, true);
                if (File.Exists(backup)) File.Delete(backup);
            } else {
                File.Move(tmp, path);
            }
        } finally {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    internal static void SaveSession(string path, OidcSession session)
    {
        var persisted = new OidcSession {
            Issuer = session.Issuer,
            ClientId = session.ClientId,
            Subject = session.Subject,
            DisplayName = session.DisplayName,
            Email = session.Email,
            AccessToken = null,
            IdToken = null,
            ExpiresAtUtc = session.ExpiresAtUtc
        };
        var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 6 };
        byte[] plain = Encoding.UTF8.GetBytes(json.Serialize(persisted));
        byte[] cipher = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
        Array.Clear(plain, 0, plain.Length);
        WriteAtomicBytes(path, cipher);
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
