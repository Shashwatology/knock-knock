# Two-Device Physical Acceptance Test Guide

Use two authorized Windows 10/11 laptops (**Host / Receive Assistance** and **Helper / Provide Assistance**) with both owners present.

## Preconditions
1. Both laptops have Microsoft Quick Assist installed (`ms-quick-assist://` registered) and Internet access.
2. Download `KnockKnock.exe` and `SHA256SUMS.txt` from the same release and verify the SHA-256 checksum.
3. Close sensitive documents, password managers, and personal chats on both machines.

## Test Scenarios
1. **Same Wi-Fi**: Both laptops on the same wireless router. Verify Receive/Provide Assistance instructions, `SupportReview` cancellation (`Cancel` default), and explicit Quick Assist approval.
2. **Different Internet Connections**: Host on home broadband, Helper on separate ISP (e.g., Gwalior and Bhopal).
3. **Mobile Hotspot**: Connect Host to a mobile hotspot and repeat attended session.
4. **Temporary Network Interruption**: Disconnect Host Wi-Fi for 15 seconds mid-session; verify Quick Assist behavior and confirm Knock Knock does not auto-reconnect or grant silent access.
5. **User Cancellation**: Click `Review and open` -> click `Cancel (stay here)`; verify Quick Assist does not launch and status shows `Cancelled`.
6. **View-Only Permission**: Approve screen sharing in Quick Assist, then **Decline** keyboard/mouse control; verify Helper cannot type or move cursor.
7. **Explicit Keyboard & Mouse Permission**: Request control separately, accept on Host, type a test word in a blank Notepad window.
8. **Session Termination**: Click **Leave** in Quick Assist on Host; verify sharing stops immediately regardless of Knock Knock's local reminder timer.
9. **Application Restart**: Close and reopen Knock Knock during/after a session; confirm Quick Assist stays independent and old reminders/AI pauses do not silently restore.
10. **Missing Quick Assist**: Test on a machine without Quick Assist registered (or verify registry status notice) and confirm `Ctrl + Windows + Q` / Microsoft Store guidance appears.
