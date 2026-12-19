# Roadmap

This roadmap reflects verified gaps as of `v0.8.0-preview.1`.

## Priority 0 — Baseline & New Machine Hygiene (In Progress)
- Verify build, 5× repeatable self-tests, Python/Node suites, and release SHA-256 on migrated hardware.
- Fix `.gitignore` exclusions, `--test-report` path-with-spaces handling (exit code `18`), atomic `ProfileStore` writes, consistent `AutoScaleMode`, and taskbar/window icon.
- Establish continuity docs (`AGENTS.md`, `PROJECT_STATUS.md`, `DEVELOPMENT_SETUP.md`, `ARCHITECTURE.md`, `NEW_MACHINE_SETUP.md`, `ROADMAP.md`).

## Priority 1 — Live External OIDC Verification
- Register a test public desktop OAuth/OIDC client (Entra ID, Google Identity, Keycloak, or Auth0) outside the repo.
- Verify interactive system-browser login, logout, account switching, restart restore, active expiration, and cancellation.
- Document anonymized verification evidence in `docs/oidc-providers.md`.

## Priority 2 — Physical Two-Device Acceptance (Issue #13)
- Run the scenarios in [two-device-test-guide.md](two-device-test-guide.md) across two consenting Windows laptops (same Wi-Fi, different Wi-Fi, hotspot, interruption, denial, view-only, input control, Leave, restart).
- Record observed results in [physical-acceptance-matrix.md](physical-acceptance-matrix.md) using [test-results-template.md](test-results-template.md).
- Keep Issue #13 open until independent remote access and enforced expiry claims are backed by evidence.

## Priority 3 — UI/UX, DPI & Accessibility (`v0.9.0-preview.1` candidate)
- Validate layout at 100%, 125%, and 150% DPI scaling; replace fixed label heights with auto-sizing wrapped text where needed.
- Improve navigation clarity (`Home` / `Receive Assistance` / `Provide Assistance` / `Account` / `Settings` / `Diagnostics` / `About`) while keeping `#FFCF00` / `#161616` / `#FAF9F6` brand tokens.
- Add a Win32 `.ico` resource (`/win32icon:`) so Explorer displays the Knock Knock icon directly.
- Add an explicit diagnostics view showing Quick Assist registration, network adapter state, DPI, runtime version, and redacted auth state.

## Priority 4 — Independent Remote Support Architecture & Release Readiness
- Select a repository license (`LICENSE`) with the maintainer.
- Complete a security & license evaluation for direct attended remote transport (see [remote-sdk-comparison.md](remote-sdk-comparison.md)).
- Evaluate installer packaging and Authenticode code signing once an identity certificate is available.
- Plan `v0.9.0-preview.1` only after meaningful user-facing improvements land and pass CI.
