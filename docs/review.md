# Readiness review · Windows preview 1

**Decision** · Limited attended pilot only. No production rollout. The independent remote desktop goal remains unmet.

Scores are engineering judgments. A zero means absent, five means partially tested and ten requires repeatable evidence on target hardware.

| Perspective | Score | Evidence | Required next |
| --- | ---: | --- | --- |
| Product | 3/10 | Windows role selection and reminders work in isolation. Quick Assist owns every remote session. | Observe a successful help call between separate networks. |
| Engineering | 4/10 | A Windows runner builds the app and checks the form and time calculations. | Validate the protocol handler and fallback on Windows 11, including scaled displays. |
| UX | 3/10 | Separate consent and reminder copy. No physical user test. | Keyboard-only and large-text checks. Confirm users know where to disconnect. |
| Security | 3/10 | No local credential store or capture. Unsigned executable. | Establish publisher identity and signing, then independently review the distribution path. |
| Marketing | 3/10 | README distinguishes the companion from the simulation. | Test whether first-time visitors can explain the difference without prompting. |
| Founder and operations | 2/10 | No evidence of repeat demand, support cost or retention. | Interview pilot users and measure successful calls without collecting session content. |
| Enforced 24/48h access | 0/10 | No authorization engine or session lifecycle in the Windows companion. | Do not promise this feature or market reminders as access limits. |

## Review prompt for each pull request

Read the issue, diff, CI results and any device reports. Assess product value, security, usability, operations and truthful positioning independently. For each finding give severity, evidence, reproduction, proposed fix and a measurable retest. Distinguish local checks, CI and physical device tests. Block release claims that exceed evidence. Keep actual commit timestamps and link the relevant issue. Record unresolved risks and a ship or hold decision.
