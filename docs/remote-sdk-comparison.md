# Remote Support SDK & Integration Comparison

Documentation- and licensing-level evaluation of maintained Windows remote-support options for future attended integration (Issue #13).

| Option | Windows Support | License | Consent & Visibility | Auth Support | Maintenance | Accessibility | Deployment | Cost | Security Docs |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **Microsoft Quick Assist** (Current) | Windows 10/11 | Proprietary (Inbox / Store) | Explicit code + separate view/control prompts | Microsoft Account (MSA) | Active (Microsoft) | High (Windows native) | Zero-install on Win 11 | Free | [Microsoft Learn](https://learn.microsoft.com/en-us/windows/client-management/quick-assist) |
| **RustDesk** (Self-hosted / OSS) | Windows 10/11 | AGPL-3.0 | Attended ID/pass + permission toggles | Custom / Pro OIDC | Active (GitHub) | Moderate | Medium (client + relay) | Free OSS (relay infra cost) | [rustdesk.com/docs](https://rustdesk.com/docs/en/) |
| **WebRTC + Windows.Graphics.Capture** (Custom) | Windows 10 1903+ / 11 | Permissive (MIT/BSD libs) | Full app-controlled consent & yellow capture border | Bring-your-own OIDC | High engineering effort | Full app control | High (TURN/STUN + signaling) | STUN/TURN server cost | Custom |
| **Windows RDP / Remote Assistance (msra.exe)** | Windows 10/11 | Proprietary (OS built-in) | Invitation file + consent prompt | Windows / AD | Maintenance mode | Moderate | Low (NAT traversal limited) | Free | Microsoft Docs |
