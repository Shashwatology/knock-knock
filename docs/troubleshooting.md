# Troubleshooting Guide

## Quick Assist Not Detected or Fails to Launch
- Knock Knock checks `HKEY_CLASSES_ROOT\ms-quick-assist`.
- Press `Ctrl + Windows + Q` directly, or install **Microsoft Quick Assist** from the Microsoft Store.
- Check corporate/school network policies if Quick Assist fails to fetch a security code.

## OIDC Sign-In Errors
- **InvalidConfiguration**: Issuer must start with `https://` and Client ID must be non-empty.
- **Timeout / Cancelled**: Browser sign-in timed out after 120 seconds or you clicked **Cancel sign-in**. Click **Sign in with browser (PKCE)** to try again; Knock Knock automatically closes the temporary loopback listener.
- **UnsupportedAlgorithm / InvalidSignature**: Knock Knock enforces `RS256` ID token signatures verified against the provider's `jwks_uri`.
- **Expired**: Cached OIDC sessions expire automatically based on the earlier of ID token `exp` and access token `expires_in`. Sign in again or click **Switch account**.

## Local Ollama Questions Not Answering
- Click **Check model** inside **Audio & AI -> Open local AI**.
- Ensure Ollama is running on `http://127.0.0.1:11434` and `ollama pull gemma3:1b` has completed.
- For zero-setup explanations without Ollama, use the **Quick Answers** tab (`Ctrl + F`).
