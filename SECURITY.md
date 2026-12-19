# Security policy

The Windows preview uses Quick Assist for attended support. An optional local operator profile in **Security & Profile** is stored in `%LOCALAPPDATA%\KnockKnock\operator.dpapi` using Windows DPAPI (`DataProtectionScope.CurrentUser`) and PBKDF2 (100,000 iterations, salted). Never enter your Windows account password; local profile sign-in does not authorize remote access. Local questions are sent only after Ask to the service on 127.0.0.1:11434. Use a trusted Ollama installation with a local model. Another process on that port could receive typed text. Never submit passwords, customer data or connection codes. Knock Knock does not authenticate that process. Checksum verification is not code signing.

The v0.1 playground is an educational simulation. Do not rely on it to protect devices or decide real permissions. Never enter real credentials. The demo should make no outbound requests.

For a vulnerability, use **Security → Report a vulnerability** if enabled. If unavailable, open a public issue requesting a private contact channel without including sensitive details. Never post exploit instructions, tokens, personal screenshots or private device identifiers.

In a private report, include the affected version, expected behavior, observed impact and a minimal reproduction using dummy data. Test only the offline demo on your own machine.
