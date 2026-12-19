# Release notes

## Unreleased (Sprint 08 — `feat/local-diagnostics`)

- Add left-side navigation rail (`Home`, `Receive Assistance`, `Provide Assistance`, `Quick Answers`, `Account`, `Diagnostics`, `Settings`, `About`) preserving `#FFCF00` / `#161616` / `#FAF9F6` branding.
- Simplify **Account** UX with plain-language status and collapsible **Advanced provider settings** (HTTPS Issuer, public Client ID, `Apply provider`).
- Add user-initiated **Diagnostics** page (`windows/LocalDiagnostics.cs`) with `Run Diagnostics`, `Copy Sanitized Report`, and `Export Report` (zero passwords, tokens, emails, or IP addresses; never auto-uploaded).
- Replace fixed-height wrapped labels with dynamic `AutoSize`/`MaximumSize` layout for DPI scaling consistency; add `AutoScaleMode.Font` to `SupportReview` and `LocalHelp`.
- Harden `--test-report` CLI validation (returns exit code `18` for malformed/unquoted paths), atomic `ProfileStore.Save()`, runtime window/taskbar icon, `.gitignore` exclusions, and self-test exit codes `19`–`20`.
- Add `CODE_OF_CONDUCT.md`, continuity docs (`AGENTS.md`, `PROJECT_STATUS.md`, `ARCHITECTURE.md`, `DEVELOPMENT_SETUP.md`, `NEW_MACHINE_SETUP.md`, `ROADMAP.md`), fix stale `"30-case"` workflow release note string, and document Entra ID / Google OAuth Desktop PKCE nuances.

## v0.8.0-preview.1

- Enforce full OIDC ID token validation in `OidcClient`: HTTPS `jwks_uri` discovery, strict `RS256` algorithm restriction, `RSACryptoServiceProvider` signature verification, JWKS key rotation refresh, `iss`, `aud`/`azp`, mandatory `sub` (removed `authenticated-user` fallback), mandatory `nonce`, mandatory numeric `iat`, `exp`/`nbf` clock-skew bounds, and single-use callback state validation.
- Implement explicit `AuthState` lifecycle (`SignedOut` through `SigningOut`), active background expiration timer (`authTimer`) + Windows sleep/resume check (`SystemEvents.PowerModeChanged`), non-destructive provider editing (`Apply provider`), safe account switching (preserving valid sessions on switch cancel/failure), atomic DPAPI cache writes (stripping raw tokens from disk), linked `HttpListener` browser callback timeout/cancellation (`WaitForCallbackAsync`), and UI state recovery.
- Add 36-case `AuthTests` suite with typed `OidcValidationException` assertions, machine-readable JSON reporting (`--test-report`) validated in CI across 5 consecutive runs, and a real loopback `HttpListener` OIDC IdP integration test (`AUTH-30`).
- Rename attended support roles to **Receive Assistance** and **Provide Assistance** with explicit honest session state labels.
- Add [OIDC providers guide](docs/oidc-providers.md), [two-device test guide](docs/two-device-test-guide.md), [test results template](docs/test-results-template.md), [troubleshooting guide](docs/troubleshooting.md), [remote SDK comparison](docs/remote-sdk-comparison.md), and [physical two-laptop acceptance matrix](docs/physical-acceptance-matrix.md).

## v0.7.0-preview.1

- Add dedicated `SupportReview` permission review modal with Quick Assist registry availability detection, role/screen/input/audio separation, and Cancel default.
- Add optional OpenID Connect + OAuth 2.0 Authorization Code (PKCE `S256`) public client with loopback `HttpListener`, DPAPI session cache (`oidc-session.dpapi`), expiry enforcement, and secret redaction.
- Add optional local operator profile in **Security & Profile** using Windows DPAPI (`DataProtectionScope.CurrentUser`) and PBKDF2 (100,000 iterations, random salt, constant-time verification).
- Add a 15-second duplicate Quick Assist launch guard and clearer screen-sharing, keyboard/mouse control, and disconnect guidance.
- Fix GDI+ `Font` disposal in `Support` and `LocalHelp`, `CancellationTokenSource` disposal race in `CancelRequest`, and COM `SAPI.SpVoice` release on exit.
- Expand `--self-test` coverage to 16 checks (including DPAPI/PBKDF2 profile store, duplicate launch guard, OIDC PKCE/redaction, and permission review dialog).

## v0.6.0-preview.1

- Expand local reminder durations to 10m, 15m, 30m, 1h, 2h, 6h, 12h, 24h, 25h, 48h, and custom minutes (1–10080).
- Display start time, end time, remaining time, local timezone, and reminder status (Inactive, Active, Paused, Due/expired), plus Pause/Resume reminder controls.
- Add opt-in Minimize to system tray with a tray icon, status menu, and clean exit disposal.
- Add Copy answer and Check model (`http://127.0.0.1:11434/api/tags`) controls to Local questions.
- Add Quick Assist `Ctrl + Windows + Q` recovery guidance on launch failure.
- Expand Windows `--self-test` checks (exit codes 9–12 and model tag availability checks).

- Keep the original deadline while paused, confirm tray Exit during active reminders and require an exact model name.

## v0.5.0-preview.1

- Open on attended support. Ask before every Quick Assist launch, defaulting to No.
- Close local questions and pause reopening them for this instance until explicit acknowledgement.
- Test cancellation, repeat attempts, reentrant launch prevention, failed launch and manual resume with a fake launcher.
- Screen and input permissions remain in Quick Assist. No session detection, remote microphone, background agent or automatic disconnection.

## v0.4.0-preview.1

- Start with 18 offline explanations and examples, subject filters, selected Hindi aliases and Ctrl+F search.
- Separate attended support from sound and optional AI. Embed the brand logo.
- Add a speaker test and remove the camera shortcut. No audio input or device streaming.

## v0.3.0-preview.1

- Optional, single-question local Ollama integration, manual Windows read-aloud and stop controls.
- Windows camera and microphone privacy settings links. No media capture.
- In-memory tests for request scope, Unicode and malformed responses. Actual model throughput is unverified.

## v0.2.0-preview.1

- Windows Quick Assist companion and local reminder. No automatic disconnection.
- Windows build, self-test and SHA-256 release artifact.

## v0.1.0 — The first knock

Try two things in the [playground](index.html). Reconnect after a simulated outage and revoke a pass while the laptop is offline.

- 24-hour and 48-hour guest passes with an explicit clock and event history
- Independent owner and guest controls in one browser tab
- Python policy model, eight unit tests and a JavaScript event check
- Twin-door logo and brand palette

**Limitations** · All data is fictional and resets on refresh. The two models do not share state. The JavaScript test uses a DOM stub and does not verify layout. No real sessions or production binaries are included.
