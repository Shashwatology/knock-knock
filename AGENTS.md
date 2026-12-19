# AGENTS.md — Knock Knock Contributor & Agent Guide

This file helps AI coding agents and human contributors understand the **Knock Knock** repository without requiring prior conversation history.

## 1. Identity & Mission
- **Project name**: Knock Knock (permanent; do not rename)
- **Repository**: `https://github.com/Shashwatology/knock-knock`
- **Default branch**: `main`
- **Current baseline**: `v0.8.0-preview.1` (commit `0867104c4d2e5713c39f0a5ae8918729f2cffca2`)
- **Primary release blocker**: Issue #13 — independent remote desktop access and enforced session expiry are unverified/unimplemented.
- **License status**: No `LICENSE` file has been selected yet (see `CONTRIBUTING.md`). Do not add or assume a license without maintainer approval.

## 2. Architecture & Code Map
- `windows/KnockKnock.cs` — WinForms entry point (`Support` form), tabs (`Get or give help`, `Quick Answers`, `Audio & AI`, `Security & Profile`), Quick Assist handoff (`ms-quick-assist://`), reminders, opt-in tray lifecycle, OIDC UI orchestration, CLI `--self-test` / `--test-report`.
- `windows/OidcClient.cs` — Public-client OAuth 2.0 Authorization Code + PKCE (`S256`), HTTPS discovery, `RS256` JWKS verification (with rotation refresh), strict claim validation, `AuthState` enum, loopback `HttpListener` callback wait, secret redaction, atomic DPAPI cache (strips raw tokens from disk).
- `windows/ProfileStore.cs` — Optional local offline operator profile (`operator.dpapi`), DPAPI (`CurrentUser`), PBKDF2 (100,000 iterations, 16-byte salt, constant-time compare), atomic file writes.
- `windows/SupportReview.cs` — Modal permission review dialog before every Quick Assist launch (Cancel default, 15s duplicate-launch warning, registry availability check).
- `windows/LocalHelp.cs` — Optional single-turn local Ollama (`gemma3:1b`) Q&A panel on loopback `127.0.0.1:11434`, read-aloud via `SAPI.SpVoice`, copy/clear/cancel.
- `windows/ModelChecks.cs` — In-memory `HttpMessageHandler` tests for `LocalModel` request boundaries and exact tag matching.
- `windows/Answers.cs` — Offline keyword-searchable library (18 entries: Python, DSA, Networks; selected Hindi aliases; `Ctrl+F`).
- `windows/AuthTests.cs` — 36-case authentication verification suite (`AUTH-01`..`AUTH-36`) including loopback `HttpListener` IdP integration (`AUTH-30`), JSON reporting.
- `demo.py`, `test_demo.py`, `index.html`, `tests/playground.mjs`, `tests/keyboard.py` — Independent offline Guest Pass policy **simulation** (not real enforcement).

## 3. Hard Security & Honesty Boundaries
1. **Quick Assist delegation**: All remote session codes, screen sharing, input control, and disconnects happen inside Microsoft Quick Assist. Knock Knock cannot detect active sessions or force-disconnect viewers.
2. **Local reminder ≠ access limit**: Reminders are local UI countdowns only.
3. **Auth ≠ remote authorization**: Signing into the local profile or OIDC provider identifies the local operator only; it never grants remote access to another device.
4. **C# 5 compatibility**: Build with inbox .NET Framework 4.8 `csc.exe` (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). Do **not** use C# 6+ syntax (`?.`, `$""`, expression-bodied members, `nameof`) or migrate frameworks unnecessarily.
5. **No secrets in git**: Never commit tokens, `.dpapi` files, `oidc-provider.json`, client secrets, connection codes, or screenshots with private data.
6. **No covert access**: Never implement hidden access, auto-approval, surveillance, or Defender/SmartScreen bypasses.
7. **Always quote Windows paths** with spaces when invoking `--test-report` via PowerShell `Start-Process`.

## 4. Build & Test Commands
See [docs/DEVELOPMENT_SETUP.md](docs/DEVELOPMENT_SETUP.md) for full details. Quick commands from repo root:
```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /warn:4 /out:dist\local-build\KnockKnock.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:Microsoft.CSharp.dll windows\KnockKnock.cs windows\LocalHelp.cs windows\ModelChecks.cs windows\Answers.cs windows\ProfileStore.cs windows\OidcClient.cs windows\SupportReview.cs windows\AuthTests.cs /resource:assets\knock-knock.png,brand.png
Start-Process -FilePath .\dist\local-build\KnockKnock.exe -ArgumentList '--self-test --test-report "dist\test-reports\auth-report.json"' -Wait -PassThru
python -m unittest -v
node tests/playground.mjs
```

## 5. Continuity Documentation
- [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md) — Current verified state, blockers, and gap matrix.
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — Component, auth lifecycle, storage, and trust boundary map.
- [docs/DEVELOPMENT_SETUP.md](docs/DEVELOPMENT_SETUP.md) — Toolchain, build, test, CI, and release process.
- [docs/NEW_MACHINE_SETUP.md](docs/NEW_MACHINE_SETUP.md) — Migrating to a new Windows PC cleanly.
- [docs/ROADMAP.md](docs/ROADMAP.md) — Prioritized sprint plan toward `v0.9.0-preview.1` and Issue #13.
