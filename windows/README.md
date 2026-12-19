# Windows attended support · Preview 8

Knock Knock opens Microsoft Quick Assist and runs a separate local reminder. **A person at the receiving laptop must approve sharing.** No unattended access, enforced time limit, automatic reconnection or microphone is included.

Documentation: [OIDC provider setup](../docs/oidc-providers.md) · [Security & auth architecture](../docs/security-auth.md) · [Two-device test guide](../docs/two-device-test-guide.md) · [Test results template](../docs/test-results-template.md) · [Troubleshooting](../docs/troubleshooting.md)

## First launch

The first tab is **Get or give help**. Choose a role, then **Review and open**. No is the default. Declining leaves local questions untouched. Each Yes requests one launch of Microsoft Quick Assist. It does not grant screen or input access.

Before requesting launch, Knock Knock closes its local AI window, cancels the client request and pauses reopening AI in this instance. Previously submitted text may still be processed by the local runtime. Close other sensitive windows yourself, including other copies of Knock Knock. The pause remains if launch fails. To return, check that no sharing is active, then choose **Resume local AI** on the support tab and confirm. This is a manual acknowledgement, not session detection. It does not survive an app restart or protect sessions started outside Knock Knock.

You can skip the terminal and model setup. In **Quick Answers**, press Ctrl+F and try `stack`, `स्टैक`, `binary search` or `DNS`. Pick a subject or use All. Select a topic to see the written explanation and example in English. This is keyword search across 18 built-in entries. No remote queries, account, model or API key are needed. No match ever triggers AI.

**Get or give help** contains Quick Assist, launch failure recovery (`Ctrl + Windows + Q`), an optional local reminder (10m, 15m, 30m, 1h, 2h, 6h, 12h, 24h, 25h, 48h, or custom minutes) with start/end/timezone status and pause/resume controls, and an opt-in **Minimize to system tray** toggle. **Audio & AI** contains a local Windows sound test, a mic privacy shortcut and the optional local model. Test sound depends on the Windows sound scheme and volume. It does not test a remote connection or use the microphone. Camera controls are absent.

Pause mutes the alert and freezes the displayed countdown. The deadline still applies. If it passes while paused, the status changes to Due without a popup. The tray icon is off by default. Enable it to minimize to the tray, double-click to restore, or choose Exit. Exit asks before cancelling an active reminder. Copy answer writes to the system clipboard, which may have history or sync enabled. Clear does not erase clipboard history.

## Before the call

Use two updated Windows laptops with Quick Assist installed and Internet access. They can be on different networks. Check with the network administrator if policy restricts remote help. Do not change firewall settings. Make sure you can contact the other person independently and close sensitive documents and notifications.

Download KnockKnock.exe and SHA256SUMS.txt from the same [GitHub release](https://github.com/Shashwatology/knock-knock/releases). This early binary is unsigned. Respect security warnings and use an approved test computer. Check the download from PowerShell in its folder.

```powershell
$actual = (Get-FileHash .\KnockKnock.exe -Algorithm SHA256).Hash
$expected = ((Get-Content .\SHA256SUMS.txt -Raw) -split '\s+')[0]
if ($actual -ne $expected) { throw "File mismatch" }
```

The checksum verifies consistency with the release, not publisher identity. No administrator access is requested. You can also use Quick Assist directly with Ctrl + Windows + Q.

## Check the privacy pause

Open local AI with a fictional draft. Cancel the launch confirmation and check that the draft remains. Confirm a second time and verify the question window closes before Quick Assist opens. Try reopening local AI. It should remain disabled until you explicitly resume it. Only **Leave** in Quick Assist ends sharing. Neither closing Knock Knock nor resuming local AI disconnects a viewer.

## Two-laptop acceptance test

| Step | Action | Expected result |
| --- | --- | --- |
| 1 | Select Get or give help on each laptop. One selects Give help and the other Get help. | Different instructions. No remote session yet. |
| 2 | Select Review and open. Decline once and verify nothing launches. Repeat and confirm on both laptops. The helper selects Help someone and signs in. | Quick Assist supplies a temporary code. Use only its own UI for codes. |
| 3 | The owner enters the code, verifies the helper and approves screen sharing. | A blank test document is visible to the helper. |
| 4 | Helper requests control. Owner declines first. | Helper cannot type. |
| 5 | Request again. Owner accepts. Type a short test phrase in the blank document. | Input appears on the intended laptop only. |
| 6 | Set a 10-minute reminder. When prompted select Leave in Quick Assist. | The reminder itself does not stop access. Verify the helper can no longer see or type. |
| 7 | Start again, interrupt the test network (or switch to mobile hotspot) and reconnect. | No automatic approval by Knock Knock. Record the actual Quick Assist behavior. |
| 8 | Close Knock Knock during a reminder, or restart Knock Knock mid-session. | A warning offers cancellation. Restarting does not restore old reminders or permissions. |
| 9 | Test across different screen resolutions / DPI scaling (e.g. 100% and 150%) and repeated launch attempts within 15s. | UI remains readable and duplicate launch guard warns before reopening Quick Assist. |

Report OS versions, whether networks differed, steps and outcomes only. Never post codes, email addresses, IPs or captured screens. A 48-hour reminder does not mean Quick Assist supports a 48-hour session. Reminders use the Windows clock, do not survive exit or reboot and can be delayed during sleep.

## Build on Windows

From the repository root in Windows PowerShell with .NET Framework 4.8 installed, run the following.

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /out:KnockKnock.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:Microsoft.CSharp.dll windows\KnockKnock.cs windows\LocalHelp.cs windows\ModelChecks.cs windows\Answers.cs windows\ProfileStore.cs windows\OidcClient.cs windows\SupportReview.cs windows\AuthTests.cs /resource:assets\knock-knock.png,brand.png
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
$test = Start-Process .\KnockKnock.exe -ArgumentList '--self-test' -PassThru -Wait
if ($test.ExitCode -ne 0) { throw "Self-test failed" }
```

[Microsoft Quick Assist documentation](https://learn.microsoft.com/en-us/windows/client-management/quick-assist)

## Local questions and read-aloud

The optional model is separate from Quick Assist. Install a trusted [Ollama](https://ollama.com/) runtime on your own Windows PC and download [Gemma 3 1B](https://ollama.com/library/gemma3:1b) with `ollama pull gemma3:1b`. Review the model terms. For offline testing disable cloud features using the [Ollama FAQ](https://docs.ollama.com/faq), restart the runtime and disconnect from the Internet after download.

Select **Audio & AI → Open local AI** and type a short, non-sensitive question, for example “Show why binary search requires sorted input.” Select **Check model** to verify whether `127.0.0.1:11434` is reachable and `gemma3:1b` is available locally, or select **Ask**. Only this question goes to the local service. It is a single-turn panel and does not remember previous questions. Select **Copy answer** to copy the response text, or **Read aloud** only when appropriate. Anyone nearby may hear the answer. **Stop voice** stops playback. **Clear** clears the window, not third-party logs. Closing the panel cancels the client request. An already received request may still run in the local service.

Test with Ollama stopped, a missing model, a Hindi question, cancellation, and a second question after clearing. Check that a shared desktop still shows the window. The on-screen time is end-to-end model response time. It does not measure remote desktop latency.

**Mic privacy settings** opens [Windows Settings](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings). This shortcut cannot grant permission or open a media stream. To speak to someone during support, agree on a separate visible call.

The fixed service at `127.0.0.1:11434` must be trusted. The app does not authenticate the local process. It has no model download, cloud fallback, screen feed, clipboard monitoring or command execution. Do not submit passwords or Quick Assist codes. The built-in checks use in-memory replies and do not exercise real hardware.
