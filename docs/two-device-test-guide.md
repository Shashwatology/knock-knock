# Two-Device Physical Acceptance Test Guide

Use two authorized Windows 10/11 laptops:
- **Device A**: Person receiving assistance (**Receive Assistance**).
- **Device B**: Person providing assistance (**Provide Assistance**).

## Preconditions
1. Both laptops have Microsoft Quick Assist installed (`ms-quick-assist://` registered) and Internet access.
2. Download `KnockKnock.exe` and `SHA256SUMS.txt` from the same release and verify the SHA-256 checksum on both machines.
3. Close sensitive documents, password managers, and personal chats on both machines.

## Test Scenarios (`PA-01` – `PA-10`)
- **PA-01 Same Wi-Fi connection**: Device A and Device B on the same router. Verify `SupportReview`, code handoff in Quick Assist, and explicit sharing approval.
- **PA-02 Different Wi-Fi connections**: Device A on home broadband, Device B on a separate ISP.
- **PA-03 Mobile hotspot**: Connect Device A to a phone mobile hotspot and repeat attended session.
- **PA-04 Separate geographic locations**: Test Device A and Device B from two different cities (e.g., Gwalior and Bhopal).
- **PA-05 Temporary network interruption**: Disconnect Device A Wi-Fi for 15 seconds mid-session; verify Quick Assist behavior and confirm Knock Knock does not auto-reconnect.
- **PA-06 User cancellation**: On Device A, click `Review and open` -> `Cancel (stay here)`; verify Quick Assist does not launch and status reads `Cancelled`.
- **PA-07 View-only acceptance**: Device A approves screen sharing in Quick Assist and **declines** keyboard/mouse control; verify Device B cannot type or move cursor.
- **PA-08 Explicit keyboard and mouse approval**: Device B requests control separately; Device A accepts and tests typing in a blank Notepad window.
- **PA-09 User-initiated session termination**: Device A clicks **Leave** in Quick Assist; verify sharing stops immediately regardless of Knock Knock's local reminder timer.
- **PA-10 Application restart**: Close and reopen Knock Knock during/after a session; verify Quick Assist remains independent and old reminders/AI pauses do not silently restore.
