# Security and Authentication Architecture

## Current Implementation (v0.7.0-preview.1)

Knock Knock does not yet operate a cloud identity provider or independent remote desktop transport. Microsoft Quick Assist handles all remote session authentication, temporary codes, screen sharing, and input control.

For local operator identity on Windows:

- **Storage**: `%LOCALAPPDATA%\KnockKnock\operator.dpapi`
- **Encryption**: Windows Data Protection API (`ProtectedData.Protect` with `DataProtectionScope.CurrentUser`)
- **Passphrase hashing**: PBKDF2 (`Rfc2898DeriveBytes`, 100,000 iterations, 16-byte `RNGCryptoServiceProvider` salt, 32-byte hash) with constant-time verification (`FixedTimeEquals`)
- **Boundary**: Signing into a local operator profile **never** authorizes remote access to any computer and **never** requests or stores Windows account passwords.

## Future Identity Provider Evaluation

When Knock Knock introduces an independent, consent-based remote support transport (tracked in Issue #13):

1. **Windows Hello**: Use `Windows.Security.Credentials.UI.UserConsentVerifier` (available on Windows 10/11 via Windows App SDK / .NET 8 WinRT projection) for local operator presence verification before approving sensitive actions.
2. **Passkeys / WebAuthn & OIDC**: Prefer standard OIDC + FIDO2/WebAuthn (e.g., Entra ID / GitHub / standard OIDC) for cross-device identity rather than building custom password servers.
3. **MFA & Revocation**: Require MFA on account login, maintain per-device enrollment records, and ensure remote session consent remains a separate, explicit, per-session action on the receiving device.
