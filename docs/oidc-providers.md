# Supported OpenID Connect Providers (Desktop PKCE)

Knock Knock uses standard **OAuth 2.0 Authorization Code Flow with PKCE (`S256`)** and a dynamic loopback redirect (`http://127.0.0.1:<port>/callback/`), per **RFC 8252**. No confidential client secret is embedded in `KnockKnock.exe`.

| Provider | Desktop Public Client + PKCE | Loopback Redirect Support | Free Tier / Licensing | Official Reference |
| --- | --- | --- | --- | --- |
| **Microsoft Entra ID** | Supported (Mobile and desktop applications) | `http://localhost` / `http://127.0.0.1` | Free tier included in Entra ID Free | [Microsoft Learn](https://learn.microsoft.com/entra/identity-platform/v2-oauth2-auth-code-flow) |
| **Google Identity** | Supported (Desktop app OAuth client) | `http://127.0.0.1:<port>` / `http://localhost:<port>` | Free OAuth client via Google Cloud Console | [Google Developers](https://developers.google.com/identity/protocols/oauth2/native-app) |
| **Keycloak** | Supported (Client Authentication = Off, Standard Flow, PKCE `S256`) | `http://127.0.0.1/*` | Apache-2.0 open source (self-hosted) | [Keycloak Docs](https://www.keycloak.org/docs/latest/securing_apps/) |
| **Auth0** | Supported (Native App, PKCE `S256`) | Allowed Callback URL `http://127.0.0.1/callback` | Free tier up to plan limits | [Auth0 Docs](https://auth0.com/docs/get-started/authentication-and-authorization-flow/authorization-code-flow-with-pkce) |

## Configuration in Knock Knock

1. Register a **public native/desktop application** in your chosen OIDC provider with `http://127.0.0.1` loopback redirect enabled and **RS256** ID token signing.
2. Open **Security & Profile** in Knock Knock.
3. Enter the provider's **HTTPS Issuer URL** (e.g., `https://login.microsoftonline.com/<tenant>/v2.0` or `https://accounts.google.com` or your Keycloak realm URL) and **Public Client ID**.
4. Select **Sign in with browser (PKCE)**.
5. Signing in identifies the local operator only; it **never** authorizes remote screen sharing or control on any device.

> **Provider Implementation Notes (verified against official docs)**:
> - **Microsoft Entra ID**: Register under *Mobile and desktop applications* with loopback redirect `http://localhost` / `http://127.0.0.1` and set **Allow public client flows = Yes** for PKCE `S256` without a client secret.
> - **Google Identity**: Prefers explicit IPv4 loopback `http://127.0.0.1:<port>` (not `localhost`) to avoid local firewall issues. Note that Google's *Desktop app* OAuth client still issues a non-confidential `client_secret`; verify interactively whether your client configuration requires sending it, because `OidcClient.cs` intentionally never embeds or sends a `client_secret`.
> - **Verification Status**: Local loopback `HttpListener` OIDC PKCE + RS256 JWKS verification is verified end-to-end in `AuthTests` (`AUTH-30`). Live external provider sign-in requires registering a tenant/client ID and completing interactive browser login.
