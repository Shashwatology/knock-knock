# Knock Knock engineering brief

This proposal describes future behavior. The current offline demo only simulates time and permission changes.

**North star** — At 10 AM IST on Monday I give Ravi view and control of my PC until Tuesday 10 AM. A power cut occurs at 4 PM. At 6 PM someone powers it back up. Once the host and OS are ready, Ravi can authenticate again on his enrolled device without another local click. His access still ends Tuesday at 10 AM. If I revoke at 7 PM, he loses access then. A reboot never resets the timer. OS sign-in and encryption requirements still apply.

## Product contract

1. **Two modes.** Attended support uses a single-use invitation plus local acceptance. Scheduled access uses a one-time pairing invitation redeemed by a named, authenticated account on an approved device. The resulting grant is reusable until its deadline. Never ask for the host's OS password. A human-readable device ID is a locator only. Support account passwords through a maintained identity provider with MFA, and prefer passkeys. Rate-limit attempts and notify the owner of new devices. A new phone must enroll separately.
2. **Access pass.** Show recipient, device, capabilities, starts, ends, timezone and remaining time before confirmation. Offer 1h, 24h, 48h and custom duration. Restrict “until revoked” to the owner's own trusted devices with periodic review and fresh authentication. Store UTC deadlines, enforce start inclusive and end exclusive. Reconnect always rechecks identity, device, scope, time, grant version and local stop state. Deny on uncertain time or stale authorization. Reject reused invitations and concurrent double redemption.
3. **Owner controls.** Default to view only. Independently grant keyboard/mouse, clipboard text, file transfer and system audio. Require local confirmation for transfers and show destination, size and direction. No automatic folder sync. Local input wins. Show a visible connection strip with who, permissions, time left, disconnect and revoke. A tray control may replace the main window while idle. Never hide activity from the OS, screen sharing, cameras, exams or security tools. No covert access, monitoring bypass, hidden recording or proprietary cloning.
4. **Audio.** Mic is off by default. Require fresh, explicit local consent and OS permission for each session, with persistent indicators on both ends, mute and immediate stop. Reconnecting cannot restore mic consent. No unattended mic. System sound has a separate switch and local permission. Explain echo, headphones and unsupported audio sources. Never record by default.
5. **Reliability.** Owner may opt into supported startup. Distinguish minimize, disconnect, revoke and Stop all. Stop all ends streams, disables startup and invalidates grants even after reboot. Manual restart never restores old grants. After sleep or outage discard queued input and stale frames. Recheck policy before reconnect. Display offline, retrying, locked, expired or revoked truthfully. No promise of computation in deep sleep or without power. Offer optional time-limited keep-awake on AC with battery warnings. Evaluate supported Wake-on-LAN separately. Respect lock screens and disk unlock. Do not bypass organizational VPN or firewall policy.
6. **Privacy.** Idle means no screen, mic, system audio, clipboard, files, keystrokes or app history collected. Document minimum presence and authorization metadata including time and network addresses. No content logs. Propose 7-day owner-visible event history with deletion controls, and justify any exceptions. Verify by inspecting test traffic and logs. Explain what each server can see. Never promise zero bytes while online.
7. **Study assistant.** Visible, movable, resizable panel with remappable Ctrl+/ to toggle and Ctrl+Backslash to focus. Check conflicts and retain readable contrast. Answer Python, DSA and networks questions from deliberately entered text. Offer offline local inference such as Gemma via a local runtime, loaded on demand. Gemini API is a separate opt-in cloud mode. Preview outbound text, redact secrets, use a server-side secret store, and never silently fall back to cloud. No session feed, clipboard polling, automatic listening, shell or remote-control rights. Use only where permitted.

## Engineering plan

Propose Windows 11 first, desktop viewer first and mobile viewer later. Start with a single-language prototype. Evaluate C#/.NET with a supported Windows UI framework and a maintained WebRTC implementation before adding another runtime. Verify current support and licenses. Use original code, published APIs and public documentation only.

Draw the component and session sequence diagrams. Compare direct connectivity on LAN and across NAT with authenticated TURN relay fallback. Keep identity and signaling separate from encrypted media. Authenticate peers and bind sessions to grants. Require standard reviewed cryptography. Explain relay metadata and cost. If policy blocks connectivity, explain the failure. For v1 even LAN requires fresh authorization. Document the offline tradeoff.

Define a state machine and invariants. Use an indexed grant lookup and a bounded latest-frame queue. Explain average and worst-case costs. Never replay input after reconnect. Use immediate revocation events and short authorization leases bounded by grant expiry. Target under 2 seconds to stop on connected revocation and a maximum 15-second stale lease on partition, never beyond expiry. Stop immediately on local revoke. Measure and disclose actual results.

## Research starting points

Recheck these primary sources before implementation. Cite the specific claims they support and clearly mark proposed behavior.

- [AnyDesk unattended access](https://support.anydesk.com/unattended-access) — password and second factor.
- [TeamViewer Easy Access](https://www.teamviewer.com/en/global/support/knowledge-base/teamviewer-classic/remote-control/connection-methods/remote-control-via-easy-access/) — account-bound access.
- [Chrome Remote Desktop](https://support.google.com/chrome/answer/1649523?hl=en) — personal PIN versus support code.
- [Windows power states](https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/system-power-states) and [Wake-on-LAN](https://support.anydesk.com/docs/wake-on-lan) — power and hardware constraints.
- [WebRTC TURN](https://webrtc.org/getting-started/turn-server) — relay fallback.
- [Gemini API keys](https://ai.google.dev/gemini-api/docs/api-key) and [Gemma](https://ai.google.dev/gemma/docs) — cloud credentials versus local models.

