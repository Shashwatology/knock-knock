# Knock Knock | Product review for Windows preview 3

**Your computer is just a knock away.**

Decision — keep the release in testing. A Windows companion and a local question panel do not provide independent remote access. The access timer in the playground and the desktop reminder are separate from the real Quick Assist session.

## Three requested references

| Public material reviewed | Product lesson | Boundary |
| --- | --- | --- |
| [TITS](https://github.com/gtxprime/tits) README, package manifest, GPL-3.0 license, language lookup and Hindi dictionary | Maintain a shared vocabulary for English and Hindi. Keep language support separate from inference. | No source copied or binary run. No capture or concealment features. |
| [Cheating Daddy](https://github.com/sohzm/cheating-daddy) README | Explicit user context can make an answer more useful. | The user types context for one question. No profile collection. |
| [ParakeetAI](https://www.parakeet-ai.com/) public product page | Measure usefulness in multiple languages and response delays. | No paid implementation inspected. No exam integration. |

Parrot AI is a separate [meeting product](https://parrot.ai/). A useful future experiment would summarize notes that the user deliberately pastes, with no joining or listening to meetings.

## Ten additional references

These are design comparisons from public documentation. They are not performance tests or code audits.

| Reference | What to borrow | Acceptance check |
| --- | --- | --- |
| [Microsoft Quick Assist](https://learn.microsoft.com/en-us/windows/client-management/quick-assist) | Separate view and control consent | Decline control and confirm no typing reaches the owner. |
| [Google Meet](https://support.google.com/meet/answer/10409699) | Before-call device check | A user knows which device will be used before joining. |
| [Zoom](https://support.zoom.com/hc/pb/article?id=zm_kb&sysparm_article=KB0062765) | Test sound separately from conversation | A user can confirm output without sharing audio. |
| [Discord](https://support.discord.com/hc/en-us/articles/360020641332-Mic-Testing) | Distinguish testing from live audio | A test must never send audio to another person. |
| [Signal](https://support.signal.org/hc/en-us/articles/360007060492-Voice-or-Video-Calling) | Explicit voice and video choices | A call cannot silently add a camera. |
| [OBS Studio](https://obsproject.com/kb/Audio-Mixer-Guide) | Make the active audio source understandable | Label sound sources independently with visible state. |
| [Firefox](https://support.mozilla.org/en-US/kb/how-manage-your-camera-and-microphone-permissions) | Make permission review discoverable | The user can locate the OS privacy panel without granting permission. |
| [LM Studio](https://lmstudio.ai/docs/app/offline) | Separate model download from offline inference | Recheck with Internet disconnected after setup. |
| [Ollama](https://docs.ollama.com/api/generate) | Explicit model, request and completion | Accept completed answers only. Reject empty answers and redirects. |
| [whisper.cpp](https://github.com/ggml-org/whisper.cpp) | Evaluate offline speech recognition as a separate component | Future tests use volunteered prerecorded samples only, never a session feed. |

## Evidence and next decision

| Area | Previous | Current estimate | Why |
| --- | ---: | ---: | --- |
| Engineering | 4/10 | 5/10 | A bounded local request and fixture tests exist. No real model timing yet. |
| Security | 3/10 | 4/10 | Fixed loopback address, no proxy or redirects, no device capture. The EXE remains unsigned and the local service is trusted. |
| UX | 3/10 | 3/10 | Manual speech and clear controls exist. Device usability is untested. |
| Independent time-limited access | 0/10 | 0/10 | No session enforcement in this product. |
| Marketing | 3/10 | 3/10 | No pilot evidence for a standalone remote desktop claim. |
| Business readiness | 2/10 | 2/10 | No measured support or distribution costs. Free use is a goal. |

**Release gate** — Before calling this production software, record a two-laptop test with separate networks, a disconnect and an explicit denial. Confirm the local model still works offline, report cold-start time separately and run 20 warm questions per language. Sort the 20 times and report the median and 19th value as nearest-rank p95. Keep prompts and identifying data out of public results. Report remote input delay separately. Never infer transport performance from AI answer time.
