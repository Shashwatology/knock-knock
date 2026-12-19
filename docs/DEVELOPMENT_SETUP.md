# Development Setup

## Prerequisites
- **OS**: Windows 10 or Windows 11 (64-bit)
- **Compiler & Runtime**: .NET Framework 4.8 Developer/Runtime with inbox `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (C# 5 syntax only; no `.NET SDK` or Visual Studio required)
- **Git**: Git 2.40+
- **GitHub CLI**: `gh` (optional for local builds; required for PR/issue/release operations)
- **Python**: Python 3.10+ (tested on 3.12 and 3.13)
- **Node.js**: Node.js 20+ (tested on 22 and 24)
- **Optional**: Ollama + `gemma3:1b` only if manually testing live local AI answers

## Build (`KnockKnock.exe`)
From the repository root in Windows PowerShell:

```powershell
New-Item -ItemType Directory -Path dist\local-build, dist\test-reports -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /warn:4 `
  /out:dist\local-build\KnockKnock.exe `
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll `
  /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:Microsoft.CSharp.dll `
  windows\KnockKnock.cs windows\LocalHelp.cs windows\ModelChecks.cs windows\Answers.cs `
  windows\ProfileStore.cs windows\OidcClient.cs windows\SupportReview.cs windows\AuthTests.cs `
  /resource:assets\knock-knock.png,brand.png
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
```

## Test Suites

### Windows Self-Test (17 checks + 36-case OIDC suite)
> **PowerShell quoting note**: Always double-quote the report path inside `-ArgumentList` when the path contains spaces (e.g., Windows user profile `First Last`). Passing malformed/unquoted `--test-report` arguments returns exit code `18`.

```powershell
$report = (Join-Path (Get-Location) "dist\test-reports\auth-report.json")
$p = Start-Process -FilePath .\dist\local-build\KnockKnock.exe -ArgumentList "--self-test --test-report `"$report`"" -PassThru -Wait
if ($p.ExitCode -ne 0) { throw "Self-test failed with exit code $($p.ExitCode)" }
```

| Exit Code | Check |
| --- | --- |
| 0 | All checks passed |
| 1–12 | Durations, timer, support roles, local model, library, search shortcut, initial tab, support confirmation/privacy, custom duration, reminder summary/tz, pause/resume, paused expiry & tray defaults |
| 13 | DPAPI + PBKDF2 local profile store (incl. atomic write check) |
| 14 | 15-second duplicate launch window guard |
| 15 | 36-case OIDC `RS256` & lifecycle suite (`AUTH-01`–`AUTH-36`) |
| 16 | `SupportReview` permission dialog |
| 17 | OIDC UI state recovery & active expiration |
| 18 | Invalid `--test-report` CLI arguments |
| 19 | Sanitized local diagnostics report and secret/email redaction |
| 20 | Navigation rail, Quick Answers shortcut, and collapsible advanced provider settings |

### Python & Node Simulation Tests
```powershell
python -m unittest -v
node tests/playground.mjs
```

### Browser Keyboard Test (Optional local; runs in CI)
```powershell
python -m pip install playwright==1.51.0
python tests/keyboard.py
```

## Release Workflow
1. Ensure all CI checks (`Windows companion` and `Guest Pass checks`) are green on the PR and `main`.
2. `.github/workflows/windows.yml` runs 5 consecutive self-tests, checks `auth-report.json` for zero secret leaks and all 36 unique passing IDs, writes `SHA256SUMS.txt`, and publishes the prerelease tag **only if that tag does not already exist**.
3. Update the tag string in `.github/workflows/windows.yml` only when cutting a genuinely new preview release (e.g., `v0.9.0-preview.1`).
