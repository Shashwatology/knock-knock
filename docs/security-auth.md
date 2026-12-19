# Security and Authentication Architecture

## Current Implementation (v0.8.0-preview.1)

Knock Knock does not yet operate a cloud identity provider or independent remote desktop transport. Microsoft Quick Assist handles all remote session authentication, temporary codes, screen sharing, and input control.

### 1. Local Operator Profile (Offline)
- **Storage**: `%LOCALAPPDATA%\KnockKnock\operator.dpapi`
- **Encryption**: Windows Data Protection API (`ProtectedData.Protect` with `DataProtectionScope.CurrentUser`)
- **Passphrase hashing**: PBKDF2 (`Rfc2898DeriveBytes`, 100,000 iterations, 16-byte `RNGCryptoServiceProvider` salt, 32-byte hash) with constant-time verification (`FixedTimeEquals`)

### 2. OpenID Connect + OAuth 2.0 PKCE (`OidcClient.cs`)
- **Flow**: Public native client (no embedded client secret) using `S256` PKCE and dynamic loopback `HttpListener` (`http://127.0.0.1:<port>/callback/`) with a 120-second linked timeout and explicit cancel cleanup.
- **Discovery**: Enforces HTTPS `issuer`, `authorization_endpoint`, `token_endpoint`, and `jwks_uri`.
- **Token validation**: Enforces `alg == "RS256"`, verifies RSA-SHA256 signature via `RSACryptoServiceProvider` against `jwks_uri` (with one-time key-rotation refresh), and validates strict JSON types and values for `iss`, `aud`/`azp`, `sub`, `nonce`, `exp`, required `iat`, and optional `nbf`.
- **Session lifecycle**: Explicit `AuthState` machine (`SignedOut`, `Initializing`, `DiscoveringProvider`, `WaitingForBrowser`, `ValidatingIdentity`, `Authenticated`, `Expired`, `Cancelled`, `Failed`, `SigningOut`) with a dedicated 1-second active expiration timer (`authTimer`) and Windows sleep/resume re-validation (`SystemEvents.PowerModeChanged`). Cache writes use atomic temp-file replacement (`File.Replace`/`File.Move`) and omit raw access/ID tokens from disk. Editing provider fields does not destroy active sessions until confirmed via **Apply provider** or **Sign in**. Raw tokens never appear in UI labels or redacted logs (`RedactSecrets`).
- **Boundary**: Signing into a local profile or OIDC provider **never** authorizes remote access to any computer and **never** requests or stores Windows account passwords.

## Future Identity Provider Evaluation

See [Supported OpenID Connect Providers](oidc-providers.md) for Microsoft Entra ID, Google Identity, Keycloak, and Auth0 setup. When Knock Knock introduces an independent remote support transport (tracked in Issue #13), evaluate Windows Hello (`UserConsentVerifier`) and per-session host approval tokens.
