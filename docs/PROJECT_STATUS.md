# Project Status

**Snapshot**: Baseline `v0.8.0-preview.1` (`0867104c4d2e5713c39f0a5ae8918729f2cffca2`), verified on migrated Windows 11 laptop (`fix/new-machine-compatibility` branch adds build/CLI/DPI/atomic-write hardening and continuity docs).

## Status Summary

| Capability | Status | Evidence / Notes |
| --- | --- | --- |
| WinForms companion app (`KnockKnock.exe`) | VERIFIED | Builds cleanly (`/warn:4`, 0 errors/warnings, 939,520 bytes at baseline). Launches in ~561 ms median warm / ~45 MB working set. |
| Brand identity & embedded logo/icon | VERIFIED | Uses `#FFCF00` / `#161616` / `#FAF9F6`; `brand.png` embedded as managed resource, powers header, tray icon, and window icon (`fix/new-machine-compatibility`). No Win32 `/win32icon` resource yet. |
| Local operator profile (DPAPI + PBKDF2) | VERIFIED | `ProfileStore.cs` (100k iterations, 16-byte salt, constant-time verify). Atomic writes added on `fix/new-machine-compatibility`. |
| OAuth 2.0 PKCE (`S256`) + OIDC `RS256` validation | VERIFIED (unit + loopback) | 36/36 `AuthTests` (`AUTH-01`–`AUTH-36`) pass 5/5 consecutive runs; includes real loopback `HttpListener` IdP (`AUTH-30`). |
| Real external identity provider login | NOT RUN | Requires registering a test client ID (Entra ID, Google, Keycloak, or Auth0) and interactive browser login. |
| Microsoft Quick Assist delegation | PARTIALLY VERIFIED | `HKCR\ms-quick-assist` detected on Windows 11 (`MicrosoftCorporationII.QuickAssist 2.0.29.0`). Review dialog, 15s duplicate-launch guard, and pause-AI flow pass self-tests. |
| Physical two-laptop acceptance tests | NOT RUN | Only one laptop active during audit. See [physical-acceptance-matrix.md](physical-acceptance-matrix.md) and Issue #13. |
| Local reminders & opt-in tray | VERIFIED | 10m–48h + custom minutes, pause/resume, timezone display, DST-safe deadline check, tray exit confirmation. Cannot terminate Quick Assist. |
| Offline Quick Answers library | VERIFIED | 18 entries (Python, DSA, Networks, Hindi aliases, `Ctrl+F` shortcut). |
| Local Ollama AI panel (`gemma3:1b`) | PARTIALLY VERIFIED | In-memory boundary checks pass (`ModelChecks.cs`); live Ollama inference not tested (Ollama not installed on current laptop). |
| Guest Pass browser/Python simulation | VERIFIED | `python -m unittest -v` (8/8 ok), `node tests/playground.mjs` (pass). Simulation only, not enforcement. |
| GitHub release `v0.8.0-preview.1` checksum | VERIFIED | Matches `SHA256SUMS.txt` and reference hash `37D604F6092C27DC27F5E78038D25754B31CA688523CE437509C4CC03BC505A1`. |
| Authenticode code signing | NOT IMPLEMENTED | Preview builds are unsigned (`NotSigned`). |
| Independent remote desktop / screen capture / input | NOT IMPLEMENTED | Tracked under open [Issue #13](https://github.com/Shashwatology/knock-knock/issues/13). |
| Enforced remote session expiry | NOT IMPLEMENTED | Local reminder does not disconnect Quick Assist. |
| Windows installer (MSI/MSIX/winget) | NOT IMPLEMENTED | Portable `.exe` only. |
| Reuse license (`LICENSE`) | NOT IMPLEMENTED | Pending maintainer decision (noted in `CONTRIBUTING.md`). |

## Open Issue
- **Issue #13** (open release blocker): Independent attended access and enforced session expiry are unverified. Keep open until physical two-device acceptance evidence exists.

## Open-Source License Options (Maintainer Decision Pending)
No `LICENSE` file has been selected yet (`CONTRIBUTING.md`). Options to consider:
- **MIT**: Simple permissive license; maximizes adoption and commercial reuse with minimal obligations.
- **Apache-2.0**: Permissive with explicit patent grant and notice preservation; well suited for security/remote-access tools.
- **GPL-3.0**: Strong copyleft requiring derivative works to remain open source under GPL-3.0.

## Sprint 08 Enhancements (`feat/local-diagnostics`)
1. Left-side navigation rail (`Home`, `Receive Assistance`, `Provide Assistance`, `Quick Answers`, `Account`, `Diagnostics`, `Settings`, `About`) retaining `#FFCF00` / `#161616` / `#FAF9F6`.
2. Plain-language **Account** experience with collapsible **Advanced provider settings** (hiding HTTPS Issuer / Client ID / PKCE details by default for ordinary users).
3. New `windows/LocalDiagnostics.cs` and **Diagnostics** page (`Run Diagnostics`, `Copy Sanitized Report`, `Export Report`) excluding passwords, tokens, emails, and IP addresses.
4. DPI-safe wrapped labels (`AutoSize` + dynamic `MaximumSize`) replacing rigid clipped heights across main pages.
5. Fixed stale `"30-case authentication test suite"` text in `.github/workflows/windows.yml` to `"36-case"`, added `CODE_OF_CONDUCT.md`, and documented Google Desktop OAuth `client_secret` vs Entra ID public client PKCE details in `docs/oidc-providers.md`.

## Known Defects Addressed on `fix/new-machine-compatibility`
1. `.gitignore` previously lacked `dist/`, `*.exe`, `auth-report*.json`, `SHA256SUMS.txt`, `*.dpapi`, `oidc-provider.json`, and temp/backup artifacts.
2. `KnockKnock.exe --self-test --test-report <path with spaces>` silently dropped malformed/unquoted args and exited `0` without writing a report; now exits `18`.
3. `ProfileStore.Save()` used non-atomic `File.WriteAllBytes`; now uses atomic temp-file write + `Flush(true)` + `File.Replace`/`File.Move`.
4. `SupportReview` and `LocalHelp` lacked `AutoScaleMode = AutoScaleMode.Font` for consistent high-DPI scaling.
5. Main `Support` window did not assign `Form.Icon` from the embedded `brand.png` icon.
