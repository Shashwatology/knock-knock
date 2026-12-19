<p align="center">
  <img src="assets/knock-knock.png" width="620" alt="Knock Knock">
</p>
<h1 align="center">Your computer is just a knock away.</h1>
<p align="center">A Windows companion for attended support with Microsoft Quick Assist.</p>
<p align="center">
  <a href="windows/README.md">Windows setup</a> · <a href="https://github.com/Shashwatology/knock-knock/releases">Releases</a> ·
  <a href="docs/design.md">Architecture</a> ·
  <a href="#roadmap">Roadmap</a> ·
  <a href="CONTRIBUTING.md">Contribute</a> ·
  <a href="SECURITY.md">Security</a>
</p>

## Windows preview

[![Windows companion](https://github.com/Shashwatology/knock-knock/actions/workflows/windows.yml/badge.svg)](https://github.com/Shashwatology/knock-knock/actions/workflows/windows.yml)

**Home opens first** with quick actions for **Receive Assistance**, **Provide Assistance**, **Quick Answers (`Ctrl+F`)**, **Account**, **Diagnostics**, **Settings**, and **About**. Every Quick Assist launch requires a fresh confirmation (Cancel is the default). On confirmation, this instance closes local questions and pauses reopening them before asking Windows to launch Microsoft Quick Assist.

**Sharing is a separate decision.** The person receiving help approves screen sharing and input control in Quick Assist. Choose **Leave in Quick Assist** to disconnect. Knock Knock cannot detect the session or terminate it. Check sharing has ended before selecting **Resume local AI**. The pause applies only to this running instance.

- [Windows build and checksum](https://github.com/Shashwatology/knock-knock/releases) · [Two-laptop checklist](windows/README.md) · [Readiness review](docs/review.md)
- Local reminders cover 10m, 15m, 1h, 2h, 24h and 48h. They cannot end a session or grant access.
- Unsigned preview. Quick Assist handles the connection. No unattended access, automatic approval, or persistent background service.

### Optional local questions

Press Ctrl+F to search the separate offline reference library.

Type a question for a locally installed **Ollama · gemma3:1b** model. Answers appear as plain text. Read aloud, stop or clear on demand. No screen, microphone or camera feed enters the model. In **Audio & AI**, play a local test sound or open Windows microphone privacy settings. No recording or calls are started.

[Setup and limitations](windows/README.md#local-questions-and-read-aloud) · [Product comparison and readiness](docs/product-review.md)

## Offline research playground

The rest of this page describes a separate **simulation** of a proposed access policy. It cannot enforce permissions on Windows.

### What happens in the simulation when the power goes out?

You give Ravi a day to help with your laptop. Two hours later the power cuts out. When the laptop comes back, should Ravi have to ask again? Should he get another 24 hours?

**He gets the remaining 22 hours.** If you revoked his pass while the laptop was offline, he gets none.

| Monday, 10 AM | Monday, noon | Tuesday, 10 AM |
| --- | --- | --- |
| Guest Pass starts | Laptop comes back online | Original deadline |
| Ravi connects | Ravi reconnects with 22h left | Viewing ends automatically |

### Try the simulation in 60 seconds

Download the [source ZIP](https://github.com/Shashwatology/knock-knock/archive/refs/heads/main.zip) or use **Code → Download ZIP**, extract it, and open [index.html](index.html) in your browser. Keep the assets folder next to it.

1. Choose **24 hours** and press **Connect** on Ravi’s phone.
2. Select **Power off**, **+ 2 hours**, then **Power on**. Connect again and check the time left.
3. Select **Jump to expiry**. Try connecting once more.
4. Reset and try revoking the pass while the laptop is offline.

The clock only moves when you tell it to. Reloading the page resets the simulation.

## Who’s there?

| Control | Effect |
| --- | --- |
| **Disconnect** | End this session. The guest can return while the pass is valid. |
| **Revoke pass** | End viewing and block future connections with this pass. |
| **Power off** | Drop the session without extending the deadline. |
| **Reset** | Start a fresh fictional scenario. This is a demo control only. |

## Under the hood

[![Guest Pass checks](https://github.com/Shashwatology/knock-knock/actions/workflows/checks.yml/badge.svg)](https://github.com/Shashwatology/knock-knock/actions/workflows/checks.yml)

The browser playground and the [Python reference model](demo.py) are independent simulations. The Python model also covers invitation reuse, wrong-device attempts and clock rollback. Neither is an authentication system.

Run the reference scenario and tests from the repository root with Python 3.10+ and Node.js 20+.

```sh
python demo.py
python -m unittest -v
node tests/playground.mjs
```

No third-party packages are required. On Windows, substitute `py` for `python` if needed.

## Roadmap

- [x] Simulate 24h and 48h passes, outages, expiry and revocation.
- [x] Add a two-sided playground and automated policy checks.
- [ ] Test the experience with keyboard and screen-reader users.
- [ ] Review device enrollment, time verification and lost-device recovery.
- [ ] Pilot visible, owner-approved, view-only sessions on test devices.
- [ ] Evaluate separate permissions for control, files and audio.

Read the [proposed architecture](docs/design.md) and [engineering brief](docs/engineering-brief.md) for the decisions behind the roadmap.

## Help shape Knock Knock

**Good first issue** · [Test keyboard navigation and phone layouts](https://github.com/Shashwatology/knock-knock/issues/2)

Try the offline revocation scenario. **At what point did you know the guest could no longer reconnect?** [Open a feedback issue](https://github.com/Shashwatology/knock-knock/issues/new/choose) with the exact step and what you expected to see. A single confusing label is a useful report.

[Contribution guide](CONTRIBUTING.md) · [Security policy](SECURITY.md) · [Release notes](CHANGELOG.md) · [Brand kit](docs/brand.md)
