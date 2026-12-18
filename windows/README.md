# Windows attended support · Preview 1

Knock Knock opens Microsoft Quick Assist and runs a separate local reminder. **A person at the receiving laptop must approve sharing.** No unattended access, enforced time limit, automatic reconnection or microphone is included.

## Before the call

Use two updated Windows laptops with Quick Assist installed and Internet access. They can be on different networks. Check with the network administrator if policy restricts remote help. Do not change firewall settings. Make sure you can contact the other person independently and close sensitive documents and notifications.

Download KnockKnock.exe and SHA256SUMS.txt from the same [GitHub release](https://github.com/Shashwatology/knock-knock/releases). This early binary is unsigned. Respect security warnings and use an approved test computer. Check the download from PowerShell in its folder.

```powershell
$actual = (Get-FileHash .\KnockKnock.exe -Algorithm SHA256).Hash
$expected = ((Get-Content .\SHA256SUMS.txt -Raw) -split '\s+')[0]
if ($actual -ne $expected) { throw "File mismatch" }
```

The checksum verifies consistency with the release, not publisher identity. No administrator access is requested. You can also use Quick Assist directly with Ctrl + Windows + Q.

## Two-laptop acceptance test

| Step | Action | Expected result |
| --- | --- | --- |
| 1 | Launch on each laptop. One selects Give help and the other Get help. | Different instructions. No remote session yet. |
| 2 | Both select Open Quick Assist. The helper selects Help someone and signs in. | Quick Assist supplies a temporary code. Use only its own UI for codes. |
| 3 | The owner enters the code, verifies the helper and approves screen sharing. | A blank test document is visible to the helper. |
| 4 | Helper requests control. Owner declines first. | Helper cannot type. |
| 5 | Request again. Owner accepts. Type a short test phrase in the blank document. | Input appears on the intended laptop only. |
| 6 | Set a 10-minute reminder. When prompted select Leave in Quick Assist. | The reminder itself does not stop access. Verify the helper can no longer see or type. |
| 7 | Start again, interrupt the test network and reconnect. | No automatic approval by Knock Knock. Record the actual Quick Assist behavior. |
| 8 | Close Knock Knock during a reminder. | A warning offers cancellation. Check Quick Assist separately and leave the session. |

Report OS versions, whether networks differed, steps and outcomes only. Never post codes, email addresses, IPs or captured screens. A 48-hour reminder does not mean Quick Assist supports a 48-hour session. Reminders use the Windows clock, do not survive exit or reboot and can be delayed during sleep.

## Build on Windows

From the repository root in Windows PowerShell with .NET Framework 4.8 installed, run the following.

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /out:KnockKnock.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll windows\KnockKnock.cs
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
$test = Start-Process .\KnockKnock.exe -ArgumentList '--self-test' -PassThru -Wait
if ($test.ExitCode -ne 0) { throw "Self-test failed" }
```

[Microsoft Quick Assist documentation](https://learn.microsoft.com/en-us/windows/client-management/quick-assist)
