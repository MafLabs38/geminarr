# Threat model

> Read by the review agents of review-kit (their rules: `rules/review-rules.md`): a finding is blocking only when an attacker named here can reach an asset named here, past the barriers listed here. One page; the full account is `docs/SPEC.md` §11 (assets, rules, threats, accepted risks), which wins where the two differ. *(Draft of 2026-11-30, to be confirmed by the maintainer.)*

## What is protected

1. **The browser profile**: the session of a Google account. Whoever holds it is that account, 2-step verification included.
2. **The Mnemarr key** (ingest-only, bound to the machine) and **the extension's token** (`EXTENSION__TOKENFILE`): whoever holds it can push turns that Mnemarr stores as real.
3. **The conversations** in flight (the outbox) and, in Mnemarr, at rest.
4. The operator's session on Geminarr's page.

## Who may attack, and how

- **Someone on the network** who is not signed in: to reach the page, the API, or the screen of the browser container through the relay.
- **A cross-site page** the operator visits: to open the live view or its input channel (origin, CSRF, WebSocket origin).
- **The content Geminarr reads**: the assistant's pages and the text of conversations, which may try to steer what reads them, or carry secrets that must be masked before they leave.
- **A compromised dependency or browser binary.**

## Out of scope

- The provider locking or limiting the account: reading a consumer product by automation is against its terms, a risk the maintainer accepts on the account he chooses (§11.5).
- An attacker who already holds the host or the maintainer's accounts; the maintainer's own machine.

## Barriers that already hold

- The session lives in the browser container's own volume (mode `0700`), which Geminarr never mounts nor reads; excluded from every clear backup (§7.1, D-30).
- The browser container has no address of its own: its screen only through Geminarr's relay, on an origin of its own, opened by a single-use ticket of the sign-in (§11.3).
- Every page and API call requires a signed-in operator; reason codes only in logs and errors.
- The Mnemarr key is ingest-only, machine-bound, `0600`, HTTPS only, no redirects; the Mnemarr address is configuration, never request input.
- Pinned images, binaries and Actions; no new dependency without the maintainer (ADR 0008).
- The review agents of CI run in a job with no write permission, read the repository only and have no shell (the actions of `MafLabs38/review-kit` that `.github/workflows/ai-review.yml` pins).
