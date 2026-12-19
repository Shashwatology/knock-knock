# Architecture Overview

Knock Knock currently operates as a **native Windows Forms attended-support companion** wrapping Microsoft Quick Assist, paired with optional local authentication, an offline Quick Answers library, an optional loopback-only Ollama Q&A window, and an independent browser/Python policy simulation.

## Module Inventory

```mermaid
flowchart LR
  subgraph UI["WinForms UI (windows/)"]
    Main["KnockKnock.cs\n(Support Form & Entry Point)"]
    Review["SupportReview.cs\n(Consent Modal)"]
    Answers["Answers.cs\n(18-Entry Offline Library)"]
    Help["LocalHelp.cs\n(Ollama Panel + SAPI)"]
  end
  subgraph Security["Local Auth & Storage"]
    Profile["ProfileStore.cs\n(DPAPI + PBKDF2)"]
    Oidc["OidcClient.cs\n(PKCE S256 + RS256 JWKS)"]
  end
  subgraph Tests["Embedded Verification"]
    ModelChecks["ModelChecks.cs"]
    AuthTests["AuthTests.cs (AUTH-01..36)"]
  end
  Main --> Review
  Main --> Answers
  Main --> Help
  Main --> Profile
  Main --> Oidc
  Main --> ModelChecks
  Main --> AuthTests
  Main -->|ms-quick-assist://| QA["Microsoft Quick Assist\n(External OS App)"]
  Help -->|127.0.0.1:11434| Ollama["Local Ollama\n(Optional, gemma3:1b)"]
  Oidc -->|Loopback HttpListener\n+ System Browser| IdP["HTTPS OIDC Provider"]
```

## Authentication State Machine (`OidcClient.cs` & `KnockKnock.cs`)

States defined in `AuthState`:
`SignedOut`, `Initializing`, `DiscoveringProvider`, `WaitingForBrowser`, `ValidatingIdentity`, `Authenticated`, `Expired`, `Cancelled`, `Failed`, `SigningOut`.

- **Discovery & TLS**: Enforces HTTPS for `issuer`, `authorization_endpoint`, `token_endpoint`, and `jwks_uri` (loopback HTTP allowed strictly inside `AuthTests` via `allowLoopbackHttpForTests = true`).
- **Token Verification**: Enforces `alg == "RS256"`, verifies signature via `RSACryptoServiceProvider` against `jwks_uri` (with one-time JWKS refresh on unknown `kid`), validates `iss`, `aud`/`azp`, mandatory `sub`, mandatory `nonce`, integer `exp`, mandatory `iat`, optional `nbf` (300s clock skew tolerance).
- **Session Lifecycle**: 1-second `authTimer` + `SystemEvents.PowerModeChanged` (`Resume`) re-evaluates expiration. Typing into provider text fields does not invalidate an active session until **Apply provider** or **Sign in**. Failed/cancelled **Switch account** preserves the prior valid session.
- **Persistence**: `%LOCALAPPDATA%\KnockKnock\oidc-session.dpapi` stores metadata (`Issuer`, `ClientId`, `Subject`, `DisplayName`, `Email`, `ExpiresAtUtc`) protected with DPAPI `CurrentUser` using atomic temp-file replacement. Raw `AccessToken` and `IdToken` are stripped (`null`) before writing to disk. Provider config (`oidc-provider.json`) stores non-secret `Issuer` and `ClientId` atomically.

## Local Operator Profile (`ProfileStore.cs`)
- Stored at `%LOCALAPPDATA%\KnockKnock\operator.dpapi`.
- Uses DPAPI (`DataProtectionScope.CurrentUser`) around JSON containing salted PBKDF2-HMAC-SHA1 (`Rfc2898DeriveBytes`, 100,000 iterations, 16-byte salt, 32-byte hash) verified via constant-time `FixedTimeEquals`.
- Atomic writes via temp file + `Flush(true)` + `File.Replace`/`File.Move`.

## Remote Assistance Trust Boundary
- Knock Knock launches `ms-quick-assist://` only after explicit confirmation in `SupportReview` (default button: `Cancel (stay here)`).
- Before launch, Knock Knock closes `LocalHelp`, cancels pending AI requests, and disables reopening AI until manual acknowledgement (**Resume local AI**).
- Knock Knock has **zero visibility** into Quick Assist session state, screen sharing, input control, or disconnection. Reminders do **not** terminate Quick Assist.

## Packaging, Build & CI
- Single-assembly WinForms executable compiled with inbox .NET Framework 4.8 `csc.exe` (C# 5 compatibility).
- `assets/knock-knock.png` embedded as managed resource `brand.png` (used for header logo, tray icon, and window icon).
- `.github/workflows/windows.yml`: Compiles on `windows-2022`, runs `--self-test --test-report auth-report.json` 5 consecutive times, checks secret regex and all 36 unique IDs, emits `SHA256SUMS.txt`, uploads artifacts, and publishes prerelease tag if absent.
- `.github/workflows/checks.yml`: Runs `python -m unittest -v`, `node tests/playground.mjs`, and Playwright keyboard/overflow tests (`tests/keyboard.py`) on `ubuntu-latest`.

## Independent Simulation Layer
- `demo.py` / `test_demo.py`: Python reference model for Guest Pass outage/revocation/expiry/clock-rollback logic.
- `index.html` / `tests/playground.mjs` / `tests/keyboard.py`: Browser playground simulation. Shares no code or state with the Windows application.
