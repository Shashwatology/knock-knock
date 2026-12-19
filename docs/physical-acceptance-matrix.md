# Physical Two-Laptop Acceptance Matrix (Issue #13)

Status: **NOT RUN** (only one physical Windows 11 test machine was available during development; never fabricate physical test results).

| Test ID | Scenario | Preconditions | Expected Result | Observed Result | Status | Remaining Limitation |
| --- | --- | --- | --- | --- | --- | --- |
| PA-01 | Same Wi-Fi attended session | 2 Windows 11 laptops on same LAN, Quick Assist installed | Receive/Provide Assistance opens Quick Assist; code + view-only approval succeeds | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-02 | Different Wi-Fi networks | 2 laptops on separate home ISPs | Relay/connection succeeds via Quick Assist | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-03 | Mobile hotspot | Receiver on mobile hotspot | Session connects or reports clear network error | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-04 | Different geographic locations | Gwalior + Bhopal test devices | Attended session completes with acceptable latency | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-05 | Temporary internet interruption | Active session, toggle Wi-Fi off 15s | Quick Assist drops; Knock Knock does not auto-reconnect | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-06 | Application restart mid-session | Close and reopen Knock Knock | Quick Assist unaffected; reminders/AI pause state reset cleanly | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-07 | User cancellation | Click `Cancel (stay here)` in `SupportReview` | Quick Assist not launched; state = `Cancelled` | Verified in `--self-test` | PASS (unit) | Full UI E2E pending |
| PA-08 | Permission denial (control) | Decline control request in Quick Assist | Helper cannot send keyboard/mouse input | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-09 | View-only approval | Approve screen sharing only | Helper sees screen; input blocked | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-10 | Explicit keyboard/mouse approval | Approve control separately | Helper input reaches intended window | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-11 | User-initiated termination | Click `Leave` in Quick Assist | Sharing ends immediately | NOT RUN | NOT RUN | Needs 2nd physical device |
| PA-12 | Missing Quick Assist | Registry key absent | Status shows not detected + `Ctrl + Windows + Q` / Store guidance | Verified in `--self-test` | PASS (unit) | Uninstall test pending |
| PA-13 | Duplicate launch request | Click launch twice within 15s | `SupportReview` shows `WARNING` | Verified in `--self-test` | PASS (unit) | Live UI click pending |
