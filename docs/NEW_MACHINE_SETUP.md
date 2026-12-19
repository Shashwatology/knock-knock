# New Machine Setup & Migration Guide

Use this guide when moving Knock Knock development to a new Windows PC.

## 1. Local Credential & DPAPI Migration Rule
- `operator.dpapi` and `oidc-session.dpapi` are encrypted with Windows **DPAPI `CurrentUser`**.
- **Do not copy** `.dpapi` files, tokens, or local caches between Windows machines or Windows user accounts.
- Initialize fresh local configuration on the new machine and re-authenticate normally.

## 2. Check Hardware & Tools First
- Minimum comfortable setup: Windows 10/11 64-bit, .NET Framework 4.8 (ships inbox with Windows 11).
- Check free space on `C:` before installing heavy SDKs. Knock Knock itself builds with inbox `csc.exe` and requires no `.NET SDK`, Docker, GPU drivers, or Ollama models.
- Note on Quick Assist: Modern Windows 11 installs Quick Assist as a Microsoft Store Appx package (`MicrosoftCorporationII.QuickAssist`), so `C:\Windows\System32\quickassist.exe` may not exist even when `HKEY_CLASSES_ROOT\ms-quick-assist` is registered and working.

## 3. Clone Repository
Preferred path: `%USERPROFILE%\source\repos\knock-knock`

```powershell
git clone https://github.com/Shashwatology/knock-knock.git "$env:USERPROFILE\source\repos\knock-knock"
cd "$env:USERPROFILE\source\repos\knock-knock"
git remote -v
git fetch --all --tags
git rev-parse HEAD
```

## 4. Install Missing Tools Only
Check `git`, `gh`, `python`, `node`, and `csc.exe`:
- If `gh` is missing: `winget install --id GitHub.cli --exact --source winget --accept-package-agreements --accept-source-agreements`
- Authenticate GitHub CLI interactively via browser: `gh auth login --web` (never paste tokens/passwords in chat or code).

## 5. Build, Verify & Benchmark
1. Compile into `dist\local-build\KnockKnock.exe` following [DEVELOPMENT_SETUP.md](DEVELOPMENT_SETUP.md).
2. Run 5 consecutive self-tests (remember to **double-quote** `--test-report` paths if `%USERPROFILE%` contains spaces).
3. Run `python -m unittest -v` and `node tests/playground.mjs`.
4. Optionally download the latest release executable + `SHA256SUMS.txt` into `dist\verified-release\` and verify `Get-FileHash -Algorithm SHA256` before launching.
5. Note: Unsigned previews report `Authenticode: NotSigned`. Do not disable Microsoft Defender or SmartScreen.
