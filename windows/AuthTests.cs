using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class AuthTestCaseResult
{
    public string id { get; set; }
    public string description { get; set; }
    public string expected { get; set; }
    public string actual { get; set; }
    public double durationMs { get; set; }
    public bool passed { get; set; }
}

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
            if (DelayTimeout) await Task.Delay(5000, token).ConfigureAwait(false);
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

    static int FreeLoopbackPort()
    {
        var sock = new TcpListener(IPAddress.Loopback, 0);
        try {
            sock.Start();
            return ((IPEndPoint)sock.LocalEndpoint).Port;
        } finally { sock.Stop(); }
    }

    static void RecordPass(List<AuthTestCaseResult> list, string id, string desc, string expected, string cachePath, Action action)
    {
        var sw = Stopwatch.StartNew();
        bool existedBefore = File.Exists(cachePath);
        byte[] bytesBefore = existedBefore ? File.ReadAllBytes(cachePath) : null;
        try {
            action();
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = expected, actual = "Passed",
                durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = true
            });
        } catch (Exception ex) {
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = expected,
                actual = "Unexpected failure: " + ex.GetType().Name + " - " + ex.Message,
                durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = false
            });
        }
        if (bytesBefore != null && File.Exists(cachePath)) {
            byte[] bytesAfter = File.ReadAllBytes(cachePath);
            if (bytesAfter.Length != bytesBefore.Length) {
                list[list.Count - 1].passed = false;
                list[list.Count - 1].actual += " (cache modified unexpectedly)";
            }
        }
    }

    static void AssertRejectsReason(List<AuthTestCaseResult> list, string id, string desc,
        OidcFailureReason expectedReason, string cachePath, string secretNeedle, Action action)
    {
        var sw = Stopwatch.StartNew();
        bool existedBefore = File.Exists(cachePath);
        try {
            action();
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = "Reject with " + expectedReason,
                actual = "Succeeded unexpectedly", durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = false
            });
        } catch (OidcValidationException ex) {
            bool cacheIntact = File.Exists(cachePath) == existedBefore;
            bool leaked = !String.IsNullOrEmpty(secretNeedle) && ex.Message.Contains(secretNeedle);
            bool ok = ex.Reason == expectedReason && cacheIntact && !leaked;
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = "Reject with " + expectedReason,
                actual = "Rejected with " + ex.Reason + (leaked ? " [SECRET LEAKED]" : "") + (!cacheIntact ? " [CACHE MUTATED]" : ""),
                durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = ok
            });
        } catch (Exception ex) {
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = "Reject with OidcValidationException(" + expectedReason + ")",
                actual = "Wrong exception type: " + ex.GetType().Name + " - " + ex.Message,
                durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = false
            });
        }
    }

    static void AssertRejectsException<TEx>(List<AuthTestCaseResult> list, string id, string desc, Action action) where TEx : Exception
    {
        var sw = Stopwatch.StartNew();
        try {
            action();
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = "Reject with " + typeof(TEx).Name,
                actual = "Succeeded unexpectedly", durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = false
            });
        } catch (TEx ex) {
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = "Reject with " + typeof(TEx).Name,
                actual = "Rejected with " + ex.GetType().Name + ": " + ex.Message,
                durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = true
            });
        } catch (Exception ex) {
            list.Add(new AuthTestCaseResult {
                id = id, description = desc, expected = "Reject with " + typeof(TEx).Name,
                actual = "Wrong exception type: " + ex.GetType().Name,
                durationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2), passed = false
            });
        }
    }

    static bool RunLoopbackIdpIntegration(List<AuthTestCaseResult> list, RSACryptoServiceProvider rsa, string kid, string cachePath)
    {
        int idpPort = FreeLoopbackPort();
        int cbPort = FreeLoopbackPort();
        string issuer = "http://127.0.0.1:" + idpPort;
        string redirectUri = "http://127.0.0.1:" + cbPort + "/callback/";
        string clientId = "kk-loopback-client";
        string state = OidcClient.RandomToken(16);
        string nonce = OidcClient.RandomToken(16);
        string verifier = OidcClient.RandomToken(32);
        string challenge = OidcClient.ComputeCodeChallenge(verifier);
        DateTime now = DateTime.UtcNow;

        string disc = "{\"issuer\":\"" + issuer + "\",\"authorization_endpoint\":\"" + issuer + "/authorize\",\"token_endpoint\":\"" + issuer + "/token\",\"jwks_uri\":\"" + issuer + "/jwks\"}";
        string jwks = BuildJwks(new KeyValuePair<string, RSAParameters>(kid, rsa.ExportParameters(false)));
        string idJwt = SignJwt(rsa, "RS256", kid, BaseClaims(issuer, clientId, "loopback-asha", nonce, now));
        string tokJson = "{\"access_token\":\"loop-acc-secret\",\"id_token\":\"" + idJwt + "\",\"expires_in\":1800}";

        using (var idp = new HttpListener())
        using (var cb = new HttpListener()) {
            idp.Prefixes.Add(issuer + "/");
            cb.Prefixes.Add(redirectUri);
            idp.Start();
            cb.Start();

            using (var serverCts = new CancellationTokenSource(10000)) {
                var serverTask = Task.Run(async delegate {
                    while (!serverCts.IsCancellationRequested) {
                        HttpListenerContext c;
                        try { c = await idp.GetContextAsync().ConfigureAwait(false); }
                        catch (Exception) { break; }
                        string path = c.Request.Url.AbsolutePath;
                        string respBody = "{}";
                        if (path == "/.well-known/openid-configuration") respBody = disc;
                        else if (path == "/jwks") respBody = jwks;
                        else if (path == "/token") respBody = tokJson;
                        else if (path == "/authorize") {
                            string red = c.Request.QueryString["redirect_uri"] + "?code=loop-code-1&state=" + c.Request.QueryString["state"];
                            c.Response.Redirect(red);
                            c.Response.Close();
                            continue;
                        }
                        byte[] buf = Encoding.UTF8.GetBytes(respBody);
                        c.Response.ContentLength64 = buf.Length;
                        await c.Response.OutputStream.WriteAsync(buf, 0, buf.Length).ConfigureAwait(false);
                        c.Response.Close();
                    }
                });

                RecordPass(list, "AUTH-30", "Local loopback HttpListener OIDC PKCE end-to-end integration", "Authenticated session", cachePath, delegate {
                    using (var http = OidcClient.CreateHttpClient()) {
                        var meta = OidcClient.DiscoverAsync(http, issuer, CancellationToken.None, true).GetAwaiter().GetResult();
                        string authUrl = OidcClient.BuildAuthorizationUrl(meta.AuthorizationEndpoint, clientId, redirectUri, state, nonce, challenge);
                        var waitTask = OidcClient.WaitForCallbackAsync(cb, CancellationToken.None, 5000);
                        // Simulate browser visiting /authorize and following redirect to loopback callback concurrently.
                        using (var browser = new HttpClient() { Timeout = TimeSpan.FromSeconds(5) }) {
                            var browserTask = browser.GetAsync(authUrl);
                            var cbCtx = waitTask.GetAwaiter().GetResult();
                            string code = cbCtx.Request.QueryString["code"];
                            string retState = cbCtx.Request.QueryString["state"];
                            byte[] okBuf = Encoding.UTF8.GetBytes("OK");
                            cbCtx.Response.StatusCode = 200;
                            cbCtx.Response.ContentLength64 = okBuf.Length;
                            cbCtx.Response.OutputStream.Write(okBuf, 0, okBuf.Length);
                            cbCtx.Response.Close();
                            using (var bRes = browserTask.GetAwaiter().GetResult()) {}
                            bool consumed = false;
                            string verifiedCode = OidcClient.ValidateCallback(code, retState, null, state, ref consumed);
                            var sess = OidcClient.ExchangeCodeAsync(http, meta, clientId, verifiedCode, redirectUri, verifier, nonce, DateTime.UtcNow, CancellationToken.None, null, true).GetAwaiter().GetResult();
                            if (sess.Subject != "loopback-asha") throw new InvalidOperationException("Unexpected loopback subject.");
                            OidcClient.SaveSession(cachePath, sess);
                        }
                    }
                });

                serverCts.Cancel();
                idp.Stop();
                try { serverTask.Wait(1000); } catch (Exception) {}
            }
        }
        return list[list.Count - 1].passed;
    }

    internal static bool RunAll(string reportPath = null)
    {
        var results = new List<AuthTestCaseResult>();
        const string issuer = "https://idp.example.test";
        const string clientId = "kk-public-client";
        const string redirectUri = "http://127.0.0.1:5000/callback/";
        string verifier = OidcClient.RandomToken(32);
        DateTime now = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        string temp = Path.Combine(Path.GetTempPath(), "kk-auth-suite-" + Guid.NewGuid().ToString("N") + ".dpapi");

        try {
        using (var rsa1 = new RSACryptoServiceProvider(2048))
        using (var rsa2 = new RSACryptoServiceProvider(2048)) {
            string jwks1 = BuildJwks(new KeyValuePair<string, RSAParameters>("k1", rsa1.ExportParameters(false)));
            string jwksRotated = BuildJwks(new KeyValuePair<string, RSAParameters>("k2", rsa2.ExportParameters(false)));
            string disc = "{\"issuer\":\"" + issuer + "\",\"authorization_endpoint\":\"" + issuer + "/auth\",\"token_endpoint\":\"" + issuer + "/token\",\"jwks_uri\":\"" + issuer + "/jwks\"}";

            var handler = new TestIdpHandler { DiscoveryJson = disc, JwksJson = jwks1 };
            using (var http = new HttpClient(handler)) {
                var meta = OidcClient.DiscoverAsync(http, issuer, CancellationToken.None).GetAwaiter().GetResult();
                string validJwt = SignJwt(rsa1, "RS256", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                OidcSession validSession = null;

                RecordPass(results, "AUTH-01", "Valid RS256 OIDC authorization code + PKCE exchange", "Authenticated session sub-asha", temp, delegate {
                    handler.TokenJson = "{\"access_token\":\"tok-1\",\"id_token\":\"" + validJwt + "\",\"expires_in\":3600}";
                    validSession = OidcClient.ExchangeCodeAsync(http, meta, clientId, "code-1", redirectUri, verifier, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                    if (validSession.Subject != "sub-asha" || validSession.IsExpired(now)) throw new InvalidOperationException("Invalid valid session.");
                });

                AssertRejectsReason(results, "AUTH-02", "Missing ID token rejected", OidcFailureReason.MissingIdToken, temp, "tok-1", delegate {
                    handler.TokenJson = "{\"access_token\":\"tok-1\",\"expires_in\":3600}";
                    OidcClient.ExchangeCodeAsync(http, meta, clientId, "c", redirectUri, verifier, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-03", "Invalid RSA signature rejected", OidcFailureReason.InvalidSignature, temp, validJwt, delegate {
                    string badSig = SignJwt(rsa2, "RS256", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                    OidcClient.ValidateIdTokenAsync(http, meta, badSig, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-04", "Incorrect issuer claim rejected", OidcFailureReason.IssuerMismatch, temp, null, delegate {
                    string badIss = SignJwt(rsa1, "RS256", "k1", BaseClaims("https://evil.example.test", clientId, "sub-asha", "nc-1", now));
                    OidcClient.ValidateIdTokenAsync(http, meta, badIss, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-05", "Incorrect audience claim rejected", OidcFailureReason.AudienceMismatch, temp, null, delegate {
                    string badAud = SignJwt(rsa1, "RS256", "k1", BaseClaims(issuer, "other-client", "sub-asha", "nc-1", now));
                    OidcClient.ValidateIdTokenAsync(http, meta, badAud, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-06", "Expired ID token rejected", OidcFailureReason.TokenExpired, temp, null, delegate {
                    string expJwt = SignJwt(rsa1, "RS256", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now.AddHours(-2)));
                    OidcClient.ValidateIdTokenAsync(http, meta, expJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-07", "Missing sub claim rejected", OidcFailureReason.MissingSubject, temp, null, delegate {
                    var c = BaseClaims(issuer, clientId, "sub-asha", "nc-1", now); c.Remove("sub");
                    OidcClient.ValidateIdTokenAsync(http, meta, SignJwt(rsa1, "RS256", "k1", c), clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-08", "Missing nonce claim rejected", OidcFailureReason.MissingOrMismatchedNonce, temp, null, delegate {
                    var c = BaseClaims(issuer, clientId, "sub-asha", "nc-1", now); c.Remove("nonce");
                    OidcClient.ValidateIdTokenAsync(http, meta, SignJwt(rsa1, "RS256", "k1", c), clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-09", "Incorrect nonce claim rejected", OidcFailureReason.MissingOrMismatchedNonce, temp, null, delegate {
                    OidcClient.ValidateIdTokenAsync(http, meta, validJwt, clientId, "wrong-nonce", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-10", "Callback state mismatch rejected", OidcFailureReason.StateMismatch, temp, null, delegate {
                    bool consumed = false;
                    OidcClient.ValidateCallback("c", "bad-state", null, "st-1", ref consumed);
                });

                AssertRejectsReason(results, "AUTH-11", "Provider-cancelled callback rejected", OidcFailureReason.Cancelled, temp, null, delegate {
                    bool consumed = false;
                    OidcClient.ValidateCallback(null, "st-1", "access_denied", "st-1", ref consumed);
                });

                AssertRejectsException<OperationCanceledException>(results, "AUTH-12", "Provider discovery HTTP timeout", delegate {
                    handler.DelayTimeout = true;
                    try {
                        using (var cts = new CancellationTokenSource(40))
                            OidcClient.DiscoverAsync(http, issuer, cts.Token).GetAwaiter().GetResult();
                    } finally { handler.DelayTimeout = false; }
                });

                AssertRejectsReason(results, "AUTH-13", "Invalid discovery metadata missing jwks_uri", OidcFailureReason.InvalidMetadata, temp, null, delegate {
                    handler.DiscoveryJson = "{\"issuer\":\"" + issuer + "\",\"authorization_endpoint\":\"" + issuer + "/auth\",\"token_endpoint\":\"" + issuer + "/token\"}";
                    try { OidcClient.DiscoverAsync(http, issuer, CancellationToken.None).GetAwaiter().GetResult(); }
                    finally { handler.DiscoveryJson = disc; }
                });

                AssertRejectsException<HttpRequestException>(results, "AUTH-14", "Unavailable identity provider network failure", delegate {
                    handler.ThrowNetwork = true;
                    try { OidcClient.DiscoverAsync(http, issuer, CancellationToken.None).GetAwaiter().GetResult(); }
                    finally { handler.ThrowNetwork = false; }
                });

                RecordPass(results, "AUTH-15", "Corrupted DPAPI cache fails safely", "Null session", temp, delegate {
                    File.WriteAllBytes(temp, new byte[] { 9, 8, 7, 6 });
                    if (OidcClient.LoadSession(temp) != null) throw new InvalidOperationException("Corrupt cache loaded.");
                    OidcClient.ClearSession(temp);
                });

                RecordPass(results, "AUTH-16", "Expired cached session rejected on restore", "AuthState.Expired", temp, delegate {
                    var exp = new OidcSession { Issuer = issuer, ClientId = clientId, Subject = "sub-ravi", ExpiresAtUtc = now.AddMinutes(-1).ToString("o") };
                    if (OidcClient.ResolveRestoredState(exp, issuer, clientId, now) != AuthState.Expired)
                        throw new InvalidOperationException("Expired session not flagged.");
                });

                RecordPass(results, "AUTH-17", "Logout clears DPAPI cache cleanly", "File deleted", temp, delegate {
                    OidcClient.SaveSession(temp, validSession);
                    OidcClient.ClearSession(temp);
                    if (File.Exists(temp) || OidcClient.LoadSession(temp) != null) throw new InvalidOperationException("Cache not removed.");
                });

                RecordPass(results, "AUTH-18", "Account switch overwrites previous subject cleanly", "Subject updated", temp, delegate {
                    OidcClient.SaveSession(temp, validSession);
                    var switched = new OidcSession { Issuer = issuer, ClientId = clientId, Subject = "sub-ravi", ExpiresAtUtc = now.AddHours(1).ToString("o") };
                    OidcClient.SaveSession(temp, switched);
                    if (OidcClient.LoadSession(temp).Subject != "sub-ravi") throw new InvalidOperationException("Account switch failed.");
                    OidcClient.ClearSession(temp);
                });

                RecordPass(results, "AUTH-19", "Secret redaction strips Bearer tokens and auth params", "Tokens redacted", temp, delegate {
                    string red = OidcClient.RedactSecrets("Bearer eyJ.abc.def access_token=secret123 id_token=id456 code=auth789");
                    if (red.Contains("eyJ.abc.def") || red.Contains("secret123") || red.Contains("id456") || red.Contains("auth789"))
                        throw new InvalidOperationException("Secret leaked.");
                });

                RecordPass(results, "AUTH-20", "Application restart restores valid session", "AuthState.Authenticated", temp, delegate {
                    OidcClient.SaveSession(temp, validSession);
                    var reloaded = OidcClient.LoadSession(temp);
                    if (OidcClient.ResolveRestoredState(reloaded, issuer, clientId, now) != AuthState.Authenticated)
                        throw new InvalidOperationException("Valid session failed restore.");
                    OidcClient.ClearSession(temp);
                });

                AssertRejectsReason(results, "AUTH-21", "Unsupported signing algorithm alg=none rejected", OidcFailureReason.UnsupportedAlgorithm, temp, null, delegate {
                    string noneJwt = SignJwt(rsa1, "none", "k1", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                    OidcClient.ValidateIdTokenAsync(http, meta, noneJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-22", "Invalid HTTP non-TLS issuer configuration rejected", OidcFailureReason.InvalidConfiguration, temp, null, delegate {
                    OidcClient.DiscoverAsync(http, "http://insecure.example.test", CancellationToken.None).GetAwaiter().GetResult();
                });

                RecordPass(results, "AUTH-23", "Signing-key rotation refreshes JWKS and accepts new kid k2", "sub-asha verified", temp, delegate {
                    var oldCache = OidcClient.FetchJwksAsync(http, meta.JwksUri, CancellationToken.None).GetAwaiter().GetResult();
                    handler.JwksJson = jwksRotated;
                    string rotatedJwt = SignJwt(rsa2, "RS256", "k2", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now));
                    var rotClaims = OidcClient.ValidateIdTokenAsync(http, meta, rotatedJwt, clientId, "nc-1", now, CancellationToken.None, oldCache).GetAwaiter().GetResult();
                    if (Convert.ToString(rotClaims["sub"]) != "sub-asha") throw new InvalidOperationException("Rotation failed.");
                });

                AssertRejectsReason(results, "AUTH-24", "Future-dated iat token rejected", OidcFailureReason.TokenNotYetValid, temp, null, delegate {
                    string futureJwt = SignJwt(rsa2, "RS256", "k2", BaseClaims(issuer, clientId, "sub-asha", "nc-1", now.AddHours(1)));
                    OidcClient.ValidateIdTokenAsync(http, meta, futureJwt, clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-25", "Reused authentication callback state rejected", OidcFailureReason.ReusedCallback, temp, null, delegate {
                    bool consumed = false;
                    OidcClient.ValidateCallback("c", "st-1", null, "st-1", ref consumed);
                    OidcClient.ValidateCallback("c", "st-1", null, "st-1", ref consumed);
                });

                AssertRejectsReason(results, "AUTH-26", "Interrupted callback missing code rejected", OidcFailureReason.MissingCode, temp, null, delegate {
                    bool consumed = false;
                    OidcClient.ValidateCallback(null, "st-1", null, "st-1", ref consumed);
                });

                AssertRejectsReason(results, "AUTH-27", "Missing required iat claim rejected", OidcFailureReason.MissingIat, temp, null, delegate {
                    var c = BaseClaims(issuer, clientId, "sub-asha", "nc-1", now); c.Remove("iat");
                    OidcClient.ValidateIdTokenAsync(http, meta, SignJwt(rsa2, "RS256", "k2", c), clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                AssertRejectsReason(results, "AUTH-28", "Invalid string claim type for exp rejected", OidcFailureReason.InvalidClaimType, temp, null, delegate {
                    var c = BaseClaims(issuer, clientId, "sub-asha", "nc-1", now); c["exp"] = "not-a-timestamp";
                    OidcClient.ValidateIdTokenAsync(http, meta, SignJwt(rsa2, "RS256", "k2", c), clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                RecordPass(results, "AUTH-29", "Provider issuer change invalidates incompatible cached session", "AuthState.SignedOut", temp, delegate {
                    if (OidcClient.ResolveRestoredState(validSession, "https://other-idp.example.test", clientId, now) != AuthState.SignedOut)
                        throw new InvalidOperationException("Provider mismatch did not invalidate session.");
                });

                RunLoopbackIdpIntegration(results, rsa2, "k2", temp);
                OidcClient.ClearSession(temp);

                AssertRejectsReason(results, "AUTH-31", "Real HttpListener browser callback timeout releases listener", OidcFailureReason.Timeout, temp, null, delegate {
                    int p = FreeLoopbackPort();
                    using (var l = new HttpListener()) {
                        l.Prefixes.Add("http://127.0.0.1:" + p + "/callback/");
                        l.Start();
                        OidcClient.WaitForCallbackAsync(l, CancellationToken.None, 40).GetAwaiter().GetResult();
                    }
                });

                AssertRejectsReason(results, "AUTH-32", "Real HttpListener cancellation mid-wait cleans up and allows retry", OidcFailureReason.Cancelled, temp, null, delegate {
                    int p = FreeLoopbackPort();
                    using (var l = new HttpListener())
                    using (var cts = new CancellationTokenSource(30)) {
                        l.Prefixes.Add("http://127.0.0.1:" + p + "/callback/");
                        l.Start();
                        OidcClient.WaitForCallbackAsync(l, cts.Token, 5000).GetAwaiter().GetResult();
                    }
                });

                AssertRejectsReason(results, "AUTH-33", "Multi-audience token with wrong azp rejected", OidcFailureReason.AudienceMismatch, temp, null, delegate {
                    var c = BaseClaims(issuer, clientId, "sub-asha", "nc-1", now);
                    c["aud"] = new object[] { clientId, "other-aud" };
                    c["azp"] = "other-client";
                    OidcClient.ValidateIdTokenAsync(http, meta, SignJwt(rsa2, "RS256", "k2", c), clientId, "nc-1", now, CancellationToken.None).GetAwaiter().GetResult();
                });

                RecordPass(results, "AUTH-34", "Repeated loopback listener cancellation and same-port rebind cleanup", "3 cycles succeed", temp, delegate {
                    int p = FreeLoopbackPort();
                    string uri = "http://127.0.0.1:" + p + "/callback/";
                    for (int i = 0; i < 3; i++) {
                        using (var l = new HttpListener())
                        using (var cts = new CancellationTokenSource(20)) {
                            l.Prefixes.Add(uri);
                            l.Start();
                            try {
                                OidcClient.WaitForCallbackAsync(l, cts.Token, 5000).GetAwaiter().GetResult();
                                throw new InvalidOperationException("Expected cancellation.");
                            } catch (OidcValidationException ex) {
                                if (ex.Reason != OidcFailureReason.Cancelled) throw;
                            }
                        }
                    }
                });

                RecordPass(results, "AUTH-35", "Atomic session cache write strips raw tokens and leaves zero temp files", "Tokens stripped, atomic replace", temp, delegate {
                    OidcClient.SaveSession(temp, validSession);
                    OidcClient.SaveSession(temp, validSession);
                    var loaded = OidcClient.LoadSession(temp);
                    if (loaded == null || loaded.AccessToken != null || loaded.IdToken != null)
                        throw new InvalidOperationException("Raw tokens persisted on disk.");
                    string[] leftover = Directory.GetFiles(Path.GetDirectoryName(temp), Path.GetFileName(temp) + ".tmp.*");
                    if (leftover.Length != 0) throw new InvalidOperationException("Temp files left behind.");
                    OidcClient.ClearSession(temp);
                });

                RecordPass(results, "AUTH-36", "Non-secret OIDC provider config atomic save and load", "Issuer and ClientId restored", temp, delegate {
                    string pFile = Path.Combine(Path.GetTempPath(), "kk-prov-" + Guid.NewGuid().ToString("N") + ".json");
                    try {
                        OidcClient.SaveProviderConfig(pFile, issuer + "/", " " + clientId + " ");
                        var cfg = OidcClient.LoadProviderConfig(pFile);
                        if (cfg == null || cfg.Issuer != issuer || cfg.ClientId != clientId)
                            throw new InvalidOperationException("Provider config mismatch.");
                    } finally {
                        if (File.Exists(pFile)) File.Delete(pFile);
                    }
                });
            }

            if (!String.IsNullOrEmpty(reportPath)) {
                string rDir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
                if (!String.IsNullOrEmpty(rDir) && !Directory.Exists(rDir)) Directory.CreateDirectory(rDir);
                var serializer = new JavaScriptSerializer { MaxJsonLength = 262144, RecursionLimit = 6 };
                File.WriteAllText(reportPath, serializer.Serialize(results), Encoding.UTF8);
            }

            foreach (var r in results) {
                if (!r.passed) return false;
            }
            return results.Count == 36;
        }
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
