# Proposed remote desktop design

These are design goals. The current playground has no network or device access.

## What the owner sees

| When | Host status | Local action |
|---|---|---|
| Before sharing | No one has access | Create pass |
| Grant issued | Ravi · view only · ends tomorrow 10 AM IST | Revoke |
| Connected | Ravi is viewing · mic off · system audio off | Disconnect or revoke |
| Laptop asleep | Viewer sees “Host unavailable” and last contact time | Wake locally if needed |
| After expiry | Access ended · no active sessions | Issue new pass |
| Fully stopped | Remote access disabled, including after restart | Start manually |

Disconnect ends a session. Revoke also cancels future use of that grant. Stop all disables every grant and shuts the host down.

## Design and trust boundaries

```mermaid
flowchart TD
  A[Host owner] -->|sets scope and expiry| P[Grant service]
  V[Viewer] -->|authenticate| P
  P -->|short lease| H[Host policy check]
  H -->|allowed| S[Visible session]
  H -->|denied| D[Explain and stop]
  S -->|encrypted direct or relay| V
  A -->|stop or revoke| H
  Q[Typed question] --> L[Local model]
  Q -->|explicit send| G[Gemini gateway]
```

No automatic path from the session to the assistant. The grant service handles identity and policy metadata. A relay carries encrypted traffic and sees transport metadata. The host makes the final decision. See the [engineering brief](engineering-brief.md) for failure cases and research links.
