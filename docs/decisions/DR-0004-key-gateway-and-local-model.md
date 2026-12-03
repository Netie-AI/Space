---
status: proposed
date: 2026-12-03
decision-makers: founder
---

# DR-0004 - One key gateway for every Netie user, with a local model first

## Context and Problem Statement

Founder, 2026-12-03: "use local model at least and all api keys ... research how ppl make the
buttons setting page natural or host one login page or our users login with key assignment in
nas ... scale".

Today:

- Each device pulls raw provider secrets from OpenVault (`OpenVaultKeySync`:
  `GET /api/keys`, then `GET /api/keys/{id}/secret`) into its own process. Every user who can
  run Space can read every provider key.
- Setup lists one row per provider (Gemini, Groq, ...). Without OpenVault on the PC every row is
  "Not set", so the peek summary silently falls back to the extractive `LocalSummaryService`.
- `PRODUCT_ROLES.md` (OpenVault): "do not grow a second key vault".

This crosses repos (Space, OpenVault, AirGPT, DropConvert) and is expensive to reverse, so it
gets a DR.

## Considered Options

1. Keep per-device pull from OpenVault.
2. An LLM gateway on the NAS (LiteLLM proxy). Provider keys come from OpenVault at start; users
   get their own gateway key or sign in; the apps only know the gateway URL.
3. Build the gateway into OpenVault.

## Decision Outcome

Proposed: option 2.

- Gateway: LiteLLM proxy (OpenAI-compatible, `/v1/chat/completions`) on the NAS, with Postgres
  for keys and spend. Provider keys are `os.environ/...` references in `config.yaml`, filled from
  OpenVault when the container starts. The gateway stores no provider key of its own, so OpenVault
  stays the only vault.
- Users: an admin creates a user and a virtual key (`/key/generate` with `user_id`, `models`,
  `max_budget`, `rpm_limit`) in the LiteLLM admin UI. Company sign-in (Open WebUI SSO forwarding
  the user's token, LiteLLM JWT auth) needs a LiteLLM enterprise licence: later, not now.
- Local model first: a small quantized model (Qwen2.5 1.5B or 3B instruct, Q4) served by
  Ollama or llama.cpp and registered in the gateway as `local-summary`. Summaries go to it
  first; cloud models are the fallback. DropConvert's in-process Qwen (`dc_notes.LocalLLM`,
  float32, about 6 GB while loaded) is not used as a server: it is loaded per job and freed.
- Space:
  - Setup becomes two fields: gateway URL and "Your Netie key", plus "Connect OpenVault" for a
    single-user PC. The per-provider rows move under "Advanced".
  - `AiService` adds one provider, `netie-gateway`, first in the list.
  - A gateway on the LAN or localhost serving `local-summary` does not need the cloud-AI consent
    prompt; any cloud model behind it still does.
- AirGPT and DropConvert point their OpenAI-compatible calls at the same gateway URL.

### Consequences

Positive: provider keys never reach a laptop; one place to add, rotate or cap a key; per-person
budgets and rate limits; summaries work offline on the LAN.

Negative: the NAS becomes a dependency (Space must still run the extractive summary when it is
down); Postgres and LiteLLM to operate; a CPU-only NAS makes the local model slow (to be
measured).

## Open questions

- NAS model, CPU/GPU and free RAM: decides 1.5B vs 3B and expected seconds per summary.
- Does OpenVault already export secrets as environment variables for a container, or does it
  need a small `openvault env --for litellm` command?
- Virtual keys only, or pay for SSO later?

## Confirmation

Planned enforcer, not written yet: `tests/NetieSpace.Tests/AiGatewayProviderTests.cs`, which
checks that a configured gateway is the first provider, that `local-summary` skips the cloud
consent prompt, and that no provider secret is read from OpenVault when a gateway key is set.
This DR stays `proposed` until that file exists.

## Sources

- LiteLLM virtual keys: https://docs.litellm.ai/docs/proxy/virtual_keys
- LiteLLM user onboarding: https://docs.litellm.ai/docs/proxy/user_onboarding
- LiteLLM + Open WebUI for organizations (SSO): https://docs.litellm.ai/docs/tutorials/openwebui_org_rollout
- Reference stack (Docker Compose, per-user budgets): https://github.com/pexon-consulting/litellm-open-webui
