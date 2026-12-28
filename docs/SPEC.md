# Geminarr — Functional and Technical Specification

> **Status**: draft v0.11 (2026-11-20). The architecture and the security model are decided (D-01 to D-35); the foundation, the operator access, the link to Mnemarr, the reader and the walk of the history (verticals 0 to 3 and 5) are built and Mnemarr's side of the contract is delivered (Mnemarr 0.4.0 and later). **Gemini is read by an extension in the browser that a person signed in to (D-30, ADR 0022)**: the sections below that speak of Geminarr driving a browser (the Playwright adapter, the profile folder, the live view, the route filter) describe the design that D-30 replaced; they are kept until the vertical that rewrites them (vertical 4, the sign-in) and each says so.

> **Related documents**: [VISION.md](VISION.md) (why) · [ROADMAP.md](ROADMAP.md) (the verticals) · [adr/](adr/README.md) (decision records) · [mnemarr-changes.md](mnemarr-changes.md) (what Mnemarr must gain)
> **Audience**: the project owner, contributors.
>
> ⚠️ This document is intended for the **public repo**. It contains **no real infrastructure values and no real conversation or account**. All names (`homelab.example`, `server-1`, `a-dedicated-account@example.com`…) are examples.

## Legend

| Marker | Meaning                                                               |
| ------ | --------------------------------------------------------------------- |
| ✅     | **Frozen**: decided, does not change without a new ADR                |
| 🟡     | **Proposed**: written by the analyst, pending validation or the spike |
| ❓     | **Open**: unanswered question, see §11                                |
| 🧪     | **Spike**: to be measured on the real target before it is designed    |

Identifiers: `D-xx` decision · `F-XXX-nn` feature · `Q-xx` question · `M-n` change asked of Mnemarr.

## Table of contents

1. [Vision](#1-vision)
2. [Decisions](#2-decisions)
3. [Architecture](#3-architecture)
4. [Data model](#4-data-model)
5. [The contract with Mnemarr](#5-the-contract-with-mnemarr)
6. [The reader](#6-the-reader)
7. [The session and the browser container](#7-the-session-and-the-browser-container)
8. [Accounts](#8-accounts)
9. [Feature catalog](#9-feature-catalog)
10. [API, settings and health](#10-api-settings-and-health)
11. [Security and privacy](#11-security-and-privacy)
12. [Non-functional requirements](#12-non-functional-requirements)
13. [Question register](#13-question-register)
14. [Glossary](#14-glossary)
15. [Changelog](#15-changelog)

---

## 1. Vision

Geminarr is a **satellite of [Mnemarr](https://github.com/MafLabs38/mnemarr)**: a self-hosted container that brings the **conversation history of a web assistant** (Gemini, first) into Mnemarr, which finds it again by meaning and by text. It exists because that history has no API: it can only be read the way a person reads it, signed in to the web product.

What it does, in one sentence: _signed in to a Google account, it reads the Gemini conversations that appeared or grew since its last visit, and sends their new turns to Mnemarr, which stores them as notes and indexes them._

What it is **not**:

- **Not a memory.** It keeps no copy of the conversations once Mnemarr has them (D-06). Search, notes, titles and everything a person does with a conversation happen in Mnemarr.
- **Not a consolidator.** Gemini conversations are an _idea repository_, not a build log: nothing is summarised or turned into decisions (D-05). They are raw notes found by meaning.
- **Not a Gemini client.** It never writes to Gemini, never starts a conversation and visits no page but the assistant's own (D-08).
- **Any account may be signed in** (D-34, §11).

How it fits the constellation:

| Product         | Job           | Relation to Geminarr                                                                         |
| --------------- | ------------- | -------------------------------------------------------------------------------------------- |
| **Mnemarr**     | Remember      | Receives the turns (ingest API), shows Geminarr as a machine, sends the "sign in again" mail |
| **Portarr**     | See the fleet | Registers Geminarr as an application and checks its health endpoint                          |
| **Orchestrarr** | Act           | Not involved                                                                                 |

---

## 2. Decisions

| # | Decision | Rationale | ADR |
|---|---|---|---|
| ✅ D-01 | **An *arr-style application**: one container, .NET API, React frontend, API first. Same stack, structure, quality chain and process as Mnemarr. | The family shares conventions; a contributor of one project works in the others. | [0002](adr/0002-the-family-stack-and-structure.md) |
| ✅ D-02 | **A satellite**: Geminarr talks to Mnemarr only through Mnemarr's public API (ingest, positions, heartbeat, pairing), outbound only. Mnemarr never calls Geminarr. | Mnemarr must not know how data is fetched; a fragile scraper must not be able to take Mnemarr down. | [0003](adr/0003-geminarr-is-a-satellite-that-sends-turns-to-mnemarr-as-a-machine.md) |
| ✅ D-03 | **Geminarr is a machine for Mnemarr**: machine name `gemini` (configurable), application `gemini`, one session per Gemini conversation. | Reuses enrolment, keys, positions, masking, states and the machines page. | [0003](adr/0003-geminarr-is-a-satellite-that-sends-turns-to-mnemarr-as-a-machine.md) |
| ✅ D-04 | **A new neutral format `chat-turns`** (one JSON line per turn) for the ingest of conversations that no CLI wrote. Defined in §5, built in Mnemarr (M-1). | Not a Gemini-specific format: any web assistant fits. | [0003](adr/0003-geminarr-is-a-satellite-that-sends-turns-to-mnemarr-as-a-machine.md) |
| ✅ D-05 | **No consolidation of these conversations.** Mnemarr gains a per-machine switch (M-2); the search by meaning already covers them. | The maintainer uses Gemini to think out loud, not to build. | [0003](adr/0003-geminarr-is-a-satellite-that-sends-turns-to-mnemarr-as-a-machine.md) |
| ✅ D-06 | **No second copy.** Geminarr stores metadata, positions and an outbox of unacknowledged batches; the text of a turn is deleted from the outbox when Mnemarr acknowledges it. | One copy is easier to protect and to delete. | [0003](adr/0003-geminarr-is-a-satellite-that-sends-turns-to-mnemarr-as-a-machine.md) |
| ✅ D-07 | **Reading is by position and idempotent**: a turn is identified by its index in its conversation; nothing is sent twice, nothing is skipped, a restart loses nothing. | Mnemarr's contract (ADR 0024); same guarantees as a collector. | [0003](adr/0003-geminarr-is-a-satellite-that-sends-turns-to-mnemarr-as-a-machine.md) |
| ✅ D-08 | **Read-only, on the assistant's own pages.** Geminarr navigates to the assistant's origin only (a redirect to the sign-in pages of its account provider is what says the session is gone); the one other page it opens is the account provider's sign-in page (`BROWSER__SIGNINURL`, a host of `SIGNINHOSTS`, validated at start), in the browser's desktop, where the person signs in by hand (it is the page the browser opens on, ADR 0021); it never submits a prompt, and never types a credential. | Limits what a bug or a compromise can do on the account, and the footprint on the provider. | [0004](adr/0004-a-dedicated-google-account-never-the-main-one.md) |
| ✗ D-09 | *Withdrawn on 2026-11-20.* A dedicated Google account, never the main one, was the first rule. The maintainer decided otherwise: no account is forbidden, and the one that is signed in is read (D-34). | He is the only person who signs in, and the exposure of a session that is signed in for a day is small next to what he wants: his conversations in his memory. | [0027](adr/0027-any-account-may-be-signed-in-and-there-is-no-import.md) |
| ✗ D-10 | *Withdrawn on 2026-11-20.* There is no import of the past and no archive: what is read is what a signed-in account shows (D-34). | The maintainer never asked for an import; it was an invention of the specification. | [0027](adr/0027-any-account-may-be-signed-in-and-there-is-no-import.md) |
| ✅ D-11 | **A session that stops working is a state, not a silence**: Geminarr reports `needs-login` to Mnemarr in its heartbeat, and Mnemarr mails the maintainer (D-20). Geminarr holds no mail credential, and nothing it wrote is in the mail. | One place sends mail (M-3); fewer secrets in the most sensitive container. | [0003](adr/0003-geminarr-is-a-satellite-that-sends-turns-to-mnemarr-as-a-machine.md) |
| ✅ D-12 | **The same pipeline, review agents and process as Mnemarr, with stricter coverage thresholds** (85 % overall, zero smells) (verticals, one PR each, local gates, push once, triaged review). | The maintainer's rule: identical structures, processes and skills. | [0005](adr/0005-the-same-quality-chain-and-process-as-mnemarr.md) |
| ✅ D-13 | **Releases by semantic-release from `main`, consumed by pulling** (image on GHCR; a GitOps tool in the cluster follows the versions). Nothing in the CI can reach a host. | Same as Mnemarr's ADR 0013. | [0006](adr/0006-releases-with-semantic-release-consumed-by-pulling.md) |
| ✅ D-14 | **Everything is described as code**: the repository (Terraform, `github-template`), the image (this repo), the deployment (the private GitOps repository). The container is configurable by environment variables and files only. | The maintainer deploys Geminarr like Mnemarr, on the Kubernetes cluster, by GitOps. | [0007](adr/0007-geminarr-is-described-as-code-at-three-levels.md) |
| 🟡 D-15 | **The reader is an interface** (the web reader, by the extension) and a sink (Mnemarr). Selectors and the internal calls of the web product live in one versioned place. | The web product changes without notice; the pipeline must not. | *after the spike* |
| 🟡 D-16 | *Superseded by D-29 (ADR 0021) and D-30 (ADR 0022).* **A pass attached to the browser container, opened a page of its own and closed it** (the browser itself is resident, in its own container). | The browser holds the session and is used by hand to sign in, so it stays up; Geminarr only borrows it for a pass. | [0016](adr/0016-the-browser-is-a-container-of-its-own.md) |
| ✅ D-17 | **Default port 8282** (Portarr has 8484, Mnemarr 8383). | No collision on a default install. | [0009](adr/0009-default-port.md) |
| ✅ D-19 | **One operator, a session in memory.** Geminarr has a single operator (a name, and a password in a mounted file read at each sign-in, at least twelve characters unless a sandbox lowers it, D-26), signed in by a cookie (`HttpOnly`, `SameSite=Strict`, `Secure` unless told otherwise, `__Host-` prefixed), whose session lives in memory with an absolute lifetime (12 hours by default): a restart signs everybody out, and signing out kills a copied cookie. Five wrong passwords lock a name for fifteen minutes, counted per name whether it exists or not. Every call but the probes needs the session; every write carries `X-Geminarr-Request`; a request for a `Host` that is not allowed is refused (the probes excepted). No accounts to manage, no database. | The container holds a signed-in session of an account: the page that reaches it must be closed by default, simple enough to audit, and leave nothing at rest to steal. | [0011](adr/0011-one-operator-a-session-in-memory-and-everything-closed-but-the-probes.md) |
| ✅ D-20 | **The mail is Mnemarr's, and points to Mnemarr.** On an `attention` signal Mnemarr (0.4.0, its ADR 0041 and 0042) shows its own sentence and the satellite's link on its Machines page and sends **one mail** per episode (a reminder at most once a day, a few at most) from its own mailbox to its own recipient, by SMTP. The mail holds Mnemarr's sentence and the address of **Mnemarr's** Machines page, **never the link or any text the satellite wrote**: a leaked ingest key must not be able to make Mnemarr send a convincing "sign in here". The link of Geminarr's sign-in page is shown there, with its host visible. | The consequence of an ingest-only key being low-trust. This replaces the "link to Geminarr's page in the mail" of ADR 0003 §6. | [0012](adr/0012-the-attention-mail-points-to-mnemarr-not-to-the-satellite.md) |
| ✅ D-21 | **The menu says which environment it is**: a name, a picture and the version at the bottom of the menu, the same as Mnemarr's and Portarr's. The deployment gives the name, the colors and a mounted image file (checked by its content); the product's own drawing is the default. The personal picture lives in the GitOps folder, not in this repository. | One design for the family, and the laboratory's face stays out of a public repository. | [0013](adr/0013-the-menu-says-which-environment-it-is-with-a-name-a-logo-and-the-version.md) |
| ✅ D-22 | **One pass is the unit of work; the outbox holds the only copy of a turn until Mnemarr acknowledges it; Mnemarr's positions win; the key is a file; a demonstration reader (a sandbox setting) proves the chain before the real reader exists.** | The reader is the unknown; the chain after it is the same whatever reads. | [0014](adr/0014-the-pass-the-outbox-and-mnemarrs-positions.md) |
| ✅ D-23 | *Withdrawn.* One Chromium that Geminarr launches and drives, a route filter and a live view: Google refuses a browser that a program drives at sign-in (Q-14). | — | [0015](adr/0015-the-browser-the-live-view-and-the-profile.md) (superseded) |
| ✅ D-24 | **The browser is a container of its own that a person signs in to by hand; Geminarr only relays its web desktop, and has no debugging port to it (D-29).** Every decision stays in Core; the container is in the infrastructure as code and every deployment file in the same pull request. | Google accepts a manual sign-in in an ordinary browser and refuses one that a program drives; the debugging port is the key to the session, so it is never on a network. | [0016](adr/0016-the-browser-is-a-container-of-its-own.md) |
| ✅ D-25 | **The browser is for Geminarr alone: no port, no Service, no address, no sign-in of its own. Geminarr relays its web desktop, behind the operator's own sign-in (D-27: on an origin of its own), and the browser opens on the assistant.** The desktop address must be a loopback address. | One identity (the person signs in to Geminarr once, and only the account's own credentials are typed); the browser is a support that Geminarr uses to reach the assistant, and nothing else may reach it. | [0017](adr/0017-the-browser-is-for-geminarr-alone-and-geminarr-relays-its-screen.md) |
| ✅ D-26 | **A guard may be lightened in a sandbox by an explicit setting, and is strict by default.** First one: the minimum length of the operator's password (`GEMINARR__AUTH__MINPASSWORDLENGTH`, default 12). This guard is also the key to the browser's session (D-25): **it is not lightened while a browser is configured** (the container refuses to start), and a warning is logged at every start while it is lowered without one. The guards that keep the browser reachable by Geminarr alone are not lightened. | In development a strong password protects nothing and costs the maintainer a login that is typed at every address. | [0018](adr/0018-a-guard-may-be-lightened-in-a-sandbox-by-a-setting-and-is-strict-by-default.md) |
| ✅ D-27 | **The desktop has an origin of its own, opened by a ticket of the operator's session.** The relay is a second port of Geminarr (`BROWSER__DESKTOPPORT`, 8283) that answers for the desktop and nothing else; the operator's session asks for a single-use ticket (a minute), which the desktop's origin exchanges for a cookie of that origin only. The desktop's scripts never run where the operator's cookie is sent. | The desktop is another program's: a flaw in it must not be able to act as the operator (review finding R-24-71), and the person must not type a second password. | [0019](adr/0019-the-desktop-has-an-origin-of-its-own-opened-by-a-ticket.md) |
| ✅ D-28 | **Geminarr's own egress is limited by its user in the shared namespace, and Geminarr checks that the guard is there.** Rules of the namespace's output chain, set once by a container of their own that Geminarr cannot touch, let the process of Geminarr's user reach Mnemarr's address and port, the browser's two loopback ports and the listed name servers, and refuse the rest; the browser's processes keep what the pod's policy allows. Geminarr tries a refused connection from time to time and closes the desktop and the reading while the guard is missing. **It does not cover what the browser itself may reach**: that reach is the browser's, and is bounded by the pod's network policy by name (R-24-34). | A network policy cannot tell two containers of a pod apart: without this, a flaw that makes Geminarr connect out would use the browser's egress (R-24-2). | [0020](adr/0020-geminarrs-own-egress-is-limited-by-its-user-in-the-shared-namespace.md) |
| ✅ D-29 | **Geminarr has no debugging port to the browser**: it does not attach to it, does not drive it, and does not start it with one; the person signs in by hand in the desktop that Geminarr relays, and the extension of the browser says what the session is (next pull request). Until then the connection reads "not connected" and *Disconnect* is refused. | The debugging port gives whoever holds it the whole browser (cookies, pages, scripts); the maintainer refused it. | [0021](adr/0021-geminarr-has-no-debugging-port-to-the-browser.md) |
| ✅ D-18 | **Review findings are answered in a register** (`docs/review-decisions/`) that the agents read; a blocker, critical, high or major finding that is not fixed is accepted by the maintainer in a comment, checked by the `review-decisions` job. | The agents always find something and forget between rounds; the maintainer keeps control of what is serious without chasing the rest. | [0010](adr/0010-review-findings-are-answered-in-a-register-the-agents-read.md) |
| ✅ D-30 | **The reader is an extension in the browser that a person signed in to.** The extension reads the assistant's pages and pushes what it reads to Geminarr with a token; it is ours, signed by the pipeline and installed by the browser's policy, with one permission on one host. Geminarr holds no session, drives no browser and uses no debugging port. | Whoever holds a debugging port holds the browser and its Google session; the browser a person signed in to by hand already has the session, and the extension needs none of it to leave the browser. | [0022](adr/0022-the-reader-is-an-extension-in-the-browser-a-person-signed-in-to.md) |
| ✅ D-31 | **What changes is pushed to the screens as it changes** ([ADR 0023](adr/0023-what-changes-is-pushed-to-the-screens-as-it-changes.md)). A SignalR channel (`/api/v1/live`, signed in only) announces topics (`connection`, `status`, `runs`, `mnemarr`), never data; the page reads again through the API. The extension also tells Geminarr when a page of the assistant that a person has open has loaded (`page`), so a sign-in is noticed in seconds; and the extension keeps a request open (`listen`) that Geminarr answers at once when the operator disconnects or asks for a round. Polling is the fallback. | A person who signs in or disconnects waits for the page to say so; a page that polls hides what happens, and the family shows what happens as it happens. | [0023](adr/0023-what-changes-is-pushed-to-the-screens-as-it-changes.md) |
| ✅ D-32 | **The history is walked slowly, and its end is told by the list** ([ADR 0024](adr/0024-the-history-is-walked-slowly-and-its-end-is-told-by-the-list.md); its pace and its bounds are superseded by D-37). Backfill is a mode of the same pass: up to `BackfillPerPass` (10) conversations below the ones that a pass looks at, never seen, newest first; no stored flag (the progress is told from the list and from what was seen); the list says whether it ends there; the pages of one answer are opened one after the other with a pause. *Conversations* and *Runs* show it, metadata only. | The first visit has years to read; a burst from a browser that holds a session is what a person would not do, and a flag can disagree with the list. | [0024](adr/0024-the-history-is-walked-slowly-and-its-end-is-told-by-the-list.md) |
| ✅ D-33 | **A conversation is read from its end, as far back as Geminarr needs** ([ADR 0025](adr/0025-a-conversation-is-read-from-its-end-as-far-as-geminarr-needs.md)). Geminarr keeps an *anchor* per conversation (a hash of its last three turns as sent); for a conversation that it holds whole, the extension reads the end only and hands it over as a part, Geminarr finds the anchor in it and keeps what follows, or asks for the whole conversation when the part does not join. The reader says where what it read begins (`ConversationContent`). | Sending was incremental and reading was not: a continued conversation cost its whole length at every reading, and the cost of a long one grew for turns that nothing waited for. | [0025](adr/0025-a-conversation-is-read-from-its-end-as-far-as-geminarr-needs.md) |
| ✅ D-34 | **Any Google account may be signed in, and the one that is signed in is the one that is read.** Nothing in the product forbids an account, and nothing says that one is "the" account. An account that is signed out is not read. | The maintainer's decision (2026-11-20): the mailbox that he uses is the one whose conversations he wants. | [0027](adr/0027-any-account-may-be-signed-in-and-there-is-no-import.md) |
| ✅ D-35 | **One account signed in is one machine of notes** ([ADR 0026](adr/0026-one-account-signed-in-is-one-machine-of-notes.md), §8). The account that is signed in (read from the label of its button) selects a **workspace** of its own: its conversations, its outbox, its runs, its destination and its Mnemarr key. Each account is paired as a machine of its own, whose name is made from its address (`geminarr-` and the part before the `@`); nobody types it. An account that is signed out is not read, and its notes stay in its machine. | The maintainer reads his main account once and goes on with another one: two sets of notes, as two machines on two clouds, without any import and without a second Geminarr. | [0026](adr/0026-one-account-signed-in-is-one-machine-of-notes.md) |
| 🟡 D-36 | **The review agents come from review-kit and follow its rules**: the agents, their rules, their actions and the checker of the register are those of `MafLabs38/review-kit` at the commit the workflows pin; three levels (blocking only with a refuted-against scenario, to fix, nit), at most five findings, two rounds; the project holds `docs/THREAT-MODEL.md` and its notes for each agent (`.claude/review/`). | The agents' levels, limits and checker were copies that drifted from one project to the next, and a sister project's pull request took eleven rounds; one place to change the review of every project, strict on what matters (the maintainer, 2026-11-30). | [0028](adr/0028-the-review-agents-come-from-review-kit-and-follow-its-rules.md) |
| 🟡 D-37 | **The whole history is read, as fast as the browser reads it** ([ADR 0029](adr/0029-the-whole-history-is-read-as-fast-as-the-browser-reads-it.md)). The list is read in a window that is shown, until it is filled (a first conversation is waited for, 30 s) and ends (ten scrolls, about seventeen seconds, that bring nothing, the list being nudged from the third on; three were too few on the real page); the whole list is sent, bounded by the time of a reading only; while the history is walked, the next round comes after `HistoryRoundMinutes` (1), up to 25 conversations an answer; the bounds that stay are physical (windows at once, the body of a request, the time of a reading); each list says how it was read, and Geminarr logs it. Supersedes the pace and the bounds of D-32. | The list came back empty from a hidden tab on a real account, and the conversations are the raw material of the memory: the maintainer wants all of them, and a bound only where something physical needs it (2026-12-01). | [0029](adr/0029-the-whole-history-is-read-as-fast-as-the-browser-reads-it.md) |
| 🟡 D-38 | **The reader opens the side panel it needs, and the browser takes its new versions** ([ADR 0030](adr/0030-the-reader-opens-the-side-panel-and-the-browser-takes-its-new-versions.md)). The policy sets `override_update_url: true`, so that the browser looks for new versions at Geminarr; the extension loads itself again as soon as one is downloaded; it opens the side panel when it is closed (the page then shows no conversation), reads the list and closes it again, the only click besides the scroll; each list says how the panel was found and the state of its window. | On a real account the extension had kept its first version through two releases, and a closed panel left nothing to read. | [0030](adr/0030-the-reader-opens-the-side-panel-and-the-browser-takes-its-new-versions.md) |
| 🟡 D-39 | **At most three pages of the assistant are open at once** ([ADR 0031](adr/0031-at-most-three-pages-are-open-at-once.md)). The extension opens the conversations of an answer as pages close (an answer may still name 25), closes the page of the list first, and opens no new list meanwhile; a conversation that shows no turn says what its page looked like, in counts and booleans. Amends the physical bounds of D-37. | 25 pages at once killed a browser of 2 GiB and stalled the walk at 8 conversations; three pages kept it under 1 GiB for 540 conversations. | [0031](adr/0031-at-most-three-pages-are-open-at-once.md) |
| 🟡 D-40 | **The end-to-end journey runs before a release, not at every push** ([ADR 0032](adr/0032-the-journey-runs-before-a-release-not-at-every-push.md)): on a pull request into `main` and on demand; the other end-to-end tests run everywhere. A test stack may set the rounds in seconds (`EXTENSION__TESTROUNDSECONDS`, not set by default). | The maintainer (2026-12-21): a pipeline of thirty minutes, waited for three times in a row, is not acceptable. | [0032](adr/0032-the-journey-runs-before-a-release-not-at-every-push.md) |

---

## 3. Architecture

### 3.1 Overview

```text
                         ┌──────────────────────────── Geminarr (one container) ─────────────────────────────┐
  operator's browser ───▶│  page (React)  ──▶  REST API /api/v1  ──▶  Core                                    │
  (behind the proxy's    │                           │                 ├─ ConnectionStateMachine               │
   single sign-on, and   │                           │                 ├─ PassScheduler  (every N minutes)     │
   Geminarr's own login) │                           │                 ├─ ConversationPipeline ──▶ Outbox      │
                         │                           │                 └─ MnemarrSink (HTTP client)            │
                         │                           ◀─┘                        ▲                                │
                         │        │ web desktop (loopback of a shared namespace)      │ reads                          │
                         │        ▼                                          │                                │
                         │   [D-30: the reader is an extension in a browser that has a container of its own]  │

                         │   Desktop host (looks at the browser's web desktop only)                           │
                         └───────────┬───────────────────────────────────────────────────────┬────────────────┘
                                     │ HTTPS out (D-08)                                      │ HTTPS out
                                     ▼                                                       ▼
                           gemini.google.com                                      Mnemarr  /api/v1/ingest/*
                           accounts.google.com            (the browser container, where a person signs in by hand)
```

### 3.2 Projects (same layers as Mnemarr)

| Project                     | Role                                                                                                                                                                                                 | Rules                                                                                                                         |
| --------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------- |
| `Geminarr.Core`             | Domain and use cases: connection state machine, scheduler, pipeline, outbox, ports (`IConversationReader`, `IConversationSink`, `TimeProvider`; the profile store of the first design is gone, D-30) | No ASP.NET, no browser code. Everything testable with fakes and `FakeTimeProvider`.                                           |
| `extension/` _(vertical 3)_ | The reader that runs **in the browser** (JavaScript, not a .NET project): reads the pages and pushes them to Core's `ExtensionService`; packed and signed by `tools/extension`                       | Behind the ports of Core (`ExtensionReader`); selectors of the web product in one place, `extension/content.js` (D-15, D-30). |

| `Geminarr.Core` | Domain and use cases: connection state machine, scheduler, pipeline, outbox, ports (`IConversationReader`, `IConversationSink`, `IBrowserHost`, `TimeProvider`) | No ASP.NET, no browser code. Everything testable with fakes and `FakeTimeProvider`. |
| `DesktopBrowserHost` (in Core) | Looks at the browser container's web desktop and nothing else (ADR 0021): no attachment; the session comes from the extension of the browser | Behind the ports of Core |
| `Geminarr.Api.V1` | Controllers and resources of `/api/v1` | Thin. Authentication, the hosts and the header of writes are built (vertical 1). |
| `Geminarr.Host` | Entry point, configuration, health, static files of the frontend, **the relay of the browser's web desktop** (a reverse proxy of a third party's pages on an origin of its own, behind a cookie that a ticket of the operator's session gives: the surface that the review reads hardest, ADR 0017, 0019) and **the audit of the shared namespace** (`/proc/net/tcp*`) | The only project that knows the others. |
| `frontend/` | React page: overview, connection, conversations, runs, settings | Server data only through the data hooks (DESIGN.md). |
| Tests | `Geminarr.Core.Test` (unit), `Geminarr.Integration.Test` (the real host in memory), `tests/e2e` (Playwright against the image) | See [TESTING.md](TESTING.md). |

### 3.3 One pass (the unit of work)

```text
scheduler (every ~20 min ± 20 %, or "run now")
  1. ConnectionStateMachine: may we run?  (paused / needs-login / not-connected  →  skip, heartbeat only)
  2. check that the browser container's desktop answers (the session itself is the extension's word, ADR 0021)
        not signed in ×N  →  state needs-login, stop
  3. list the recent conversations (bounded), compare with `conversations`  →  the ones that are new or moved up
  4. for each, at most MaxOpenPerPass:  open it, extract the turns, compare with turns_sent
        new turns  →  outbox batch (from = position of the first new line)
  5. close the browser
  6. flush the outbox to Mnemarr (batches of ≤ 500 lines / 3 MB), delete what is acknowledged
  7. heartbeat to Mnemarr (state, version, pending lines, error/attention)
  8. write the run (counts, outcome, reason)
```

Steps 6 and 7 happen even when 2 failed: the outbox of an earlier pass is still flushed, and Mnemarr must hear that Geminarr is alive and what is wrong.

---

## 4. Data model

SQLite, a schema in **numbered steps** as in Mnemarr (ADR 0018), ADO.NET behind interfaces. The data folder holds one **root database** (`geminarr.db`: the state of the connection) and, for **each account**, a workspace `accounts/<key>/` with a database of the same schema (the tables below, but the connection's) and the Mnemarr key (D-35, §8). The browser profile is **not** here: it has its own folder (§11).

| Table           | Columns (type)                                                                                                                                                                                                                                                                                                                                                                                                        | Notes                                                                                                                                                      |
| --------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| _(the version)_ | `PRAGMA user_version`                                                                                                                                                                                                                                                                                                                                                                                                 | The migration ledger: a number, not a table (ADR 0014).                                                                                                    |
| `connection`    | `id` (=1), `state` (text), `since` (ts), `last_ok_at` (ts?), `consecutive_failures` (int), `last_reason` (text?)                                                                                                                                                                                                                                                                                                      | A single row. `state` is one of §7.2; a pause keeps the state it took over in three more columns.                                                          |
| `destination`   | `id` (=1), `url` (text), `machine` (text?), `linked_at` (ts?), `last_heartbeat_at` (ts?), `last_problem` (text?)                                                                                                                                                                                                                                                                                                      | The Mnemarr this Geminarr sends to, when the page gave the address. The **key is never in the database**: it is a file only the container's user can read. |
| `conversations` | `id` (text, PK: the assistant's own id), `title_hash` (text?: a short hash, to see a rename; **never the title**, which is what the person asked), `first_seen_at`, `last_seen_at`, `last_opened_at` (ts?), `list_rank` (int?), `turns_known` (int), `turns_sent` (int), `last_turn_hash` (text?), `rewritten_turns` (int), `source` (`web`), `state` (`new`/`synced`/`gone`/`error`), `last_error` (text?: a reason of ours, such as `unfinished-read`), `anchor` (text?: a short hash of the last three turns as sent, ADR 0025) | **No text of a turn.** `turns_sent` is Geminarr's position; Mnemarr's (`GET /api/v1/ingest/positions`) is the truth and wins when they differ (§5.4).      |
| `outbox`        | `id`, `conversation_id`, `from_position` (int), `line_count` (int), `lines` (blob, compressed JSON lines), `created_at`, `attempts` (int), `last_error`                                                                                                                                                                                                                                                               | Batches not yet acknowledged. The only place a turn's text is held, and only until acknowledged.                                                           |
| `runs`          | `id`, `kind` (`pass`/`heartbeat`/`import`; the backfill is a mode of the pass, ADR 0024), `started_at`, `ended_at`, `outcome` (`ok`/`partial`/`failed`/`skipped`), `reason` (text?), `listed`, `opened`, `turns_sent`, `duration_ms`                                                                                                                                                                                                                     | Kept 90 days (setting).                                                                                                                                    |

Invariants: `turns_sent ≤ turns_known`; a conversation's lines in the outbox are contiguous from `turns_sent`; deleting a conversation row never deletes what Mnemarr holds.

---

## 5. The contract with Mnemarr

Geminarr is a client of Mnemarr's existing ingest API ([collector.md](https://github.com/MafLabs38/mnemarr/blob/develop/docs/collector.md), ADR 0024/0027/0030). Only the **format** and the **attention signal** are new (M-1, M-3). The contract is written here so that both repositories are built against the same text.

### 5.1 Joining Mnemarr

Two ways, both ending with a key file (`GEMINARR__MNEMARR__KEYFILE`, by default one for each account, `<data>/accounts/<key>/mnemarr/key`, mode `0600`; a key given by this setting is one for the deployment):

- **Each account is a computer of its own for Mnemarr.** Both calls below carry a `computerId`: the SHA-256 of `geminarr-account:` and the key of the account, in 64 lower-case hexadecimal digits (no address in it). Mnemarr binds the machine to it (its ADR 0031 and 0033, D-53): a machine that is enrolled on one computer is not given to another (`409`), and the computer that comes back is told that it is that machine and writes its name to take it over. A Mnemarr older than those decisions ignores the field, and then rule 5 of §8.2 is Geminarr's own check only.
- **By asking (pairing, Mnemarr's ADR 0030)**, for a person at the page: Geminarr calls `POST /api/v1/ingest/pair`, shows the approval address and a code; a person approves in Mnemarr, names the machine (default `gemini`); `…/pair/poll` returns the key once.
- **By a code (enrolment, Mnemarr's ADR 0027)**, for a deployment as code: `GEMINARR__MNEMARR__ENROLMENTCODEFILE` names a file with a one-time code; Geminarr exchanges it at start (`POST /api/v1/ingest/enrol`) and writes the key. A key already provided as a file (`…KEYFILE` mounted from a sealed secret) is used as it is.

The key is **ingest-only** and **bound to the machine**; a 401/403 puts the destination in `mnemarr-refused` (§10.3) and Geminarr stops sending until it is paired again. The address must be HTTPS (a loopback or an explicit `…ALLOWINSECUREHTTP=true` sandbox excepted), and redirects are not followed.

### 5.2 The format `chat-turns` (M-1)

`POST /api/v1/ingest/conversations`

```json
{
  "format": "chat-turns",
  "machine": "gemini",
  "application": "gemini",
  "session": "gemini-c1a2b3c4d5e6",
  "from": 0,
  "lines": [
    "{\"v\":1,\"meta\":{\"title\":\"A distributed AI?\",\"source\":\"web\",\"id\":\"c1a2b3c4d5e6\"}}",
    "{\"v\":1,\"role\":\"user\",\"at\":\"2026-11-11T08:03:12Z\",\"text\":\"…\"}",
    "{\"v\":1,\"role\":\"assistant\",\"at\":null,\"text\":\"…\"}"
  ]
}
```

| Field     | Rule                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| --------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `session` | `<assistant>-<id>`: `gemini-` + the assistant's conversation id, lower-cased, `[a-z0-9-]` only (anything else is replaced; a collision is resolved by suffixing a short hash). Stable for the life of the conversation. `application` is the assistant's name (`gemini`).                                                                                                                                                                                                                                                                                     |
| `from`    | The position of the first line of `lines` in the conversation: line 0 is the `meta` line, turn _n_ is line _n+1_.                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| line 0    | Always a `meta` line, `v` 1: `title` (may be empty), `source` (`web`), `id` (the assistant's id). It is **not a turn** (no heading in the note) but **it is a line**: it takes position 0, so that turn _n_ is line _n + 1_. A non-empty `title` becomes the title of the note (Mnemarr masks it, makes it one line, cuts it at 200 characters; its source is `sender`, **no model is ever asked for another**; a person can still rewrite it). A later rename of the conversation is **not** sent (the position model cannot update a line; Q-07). |
| turn line | `v` 1, `role` (`user`/`assistant`; any other is skipped by Mnemarr), `at` (ISO-8601 UTC, or `null` when the product does not show one), `text` (plain text or Markdown as the assistant wrote it; never HTML; an empty one is skipped). A line that is not JSON, not an object or of another `v` is **skipped, never a failure**, and **it still takes its position**.                                                                                                                                                                                        |
| size      | A line is at most 1.5 MB, a batch at most 500 lines or 3 MB, and **Mnemarr cuts a turn at 20 000 characters** (`… [cut]`): a pasted file or a very long answer is not what a memory is made of. Geminarr need not cut, but a turn longer than that will be shorter in the note.                                                                                                                                                                                                                                                                               |
| not sent  | Attachments, images, audio and tool output: a turn that held only an attachment is sent with the text `[attachment]`, so that positions stay aligned with the product.                                                                                                                                                                                                                                                                                                                                                                                        |

Mnemarr masks secrets again on its side; **Geminarr masks first** (the same rules as the collector's, `tests/masking/samples.json` shared in spirit) so that nothing it sends carries a private key, token or password assignment.

### 5.3 Positions, idempotence, rewrites

- Before sending, Geminarr asks `GET /api/v1/ingest/positions?machine=<its machine>` (the parameter is required; at start and about hourly, like the collector) and **goes back to where Mnemarr is** when Mnemarr holds fewer lines than Geminarr believes it sent (a restored backup, a deleted machine).
- The response `{next, accepted}` moves `turns_sent`. Mnemarr skips an overlap and never fills a hole: Geminarr never sends a batch whose `from` is beyond `next`.
- **A turn rewritten after it was sent** (an edit, a regenerated answer) is **not** sent again: it is the known limit of formats that are documents (conversation-formats.md). Geminarr detects it (the hash of a known turn differs), counts it in `rewritten_turns` and shows it in the page; it never reorders or renumbers.

### 5.4 The heartbeat and the attention signal (M-3, delivered: Mnemarr's ADR 0041 and 0042)

At the end of every pass, even one that sent nothing: `POST /api/v1/ingest/heartbeat` with Mnemarr's existing `{version, pendingLines, error, paused}`, plus one optional field:

```json
{
  "version": "0.3.0.123",
  "pendingLines": 0,
  "error": "The session has expired.",
  "paused": false,
  "attention": { "code": "needs-login", "url": "https://geminarr.homelab.example/connection" }
}
```

- `attention.code` is from a **closed list in Mnemarr**: `needs-login`, `reader-broken`. A satellite never invents one: an unknown code is ignored and the rest of the heartbeat is kept.
- `attention.url` is where the maintainer can answer (the sign-in page of Geminarr, from `GEMINARR__PUBLICURL`). Mnemarr keeps it **only if** it is an `https` address (or `http` to a loopback address, for a sandbox) with a host, no credentials, no space or control character, at most 512 characters; anything else is dropped. It is shown on the machines page as a link with its host visible.
- A heartbeat **with** `attention` makes the machine `failing` (an alert, for an always-on machine) and Mnemarr shows **its own sentence** for the code, and the link. The **next heartbeat without it ends the episode**; the episode belongs to the machine, so going from one code to another is the same episode.
- **The mail** (when Mnemarr's notifications are on): one mail when an episode begins, then a reminder at most once a day for a few days, nothing when it ends; stored, so that a restart does not send again. It is sent from Mnemarr's own mailbox to its own configured recipient, holds **Mnemarr's sentence and the address of Mnemarr's Machines page**, and **never the link or any text that Geminarr wrote** (D-20): the person opens Mnemarr, where they are signed in, and follows the link from there. Geminarr's `error` sentence is shown on the page, never in the mail.

### 5.5 What Mnemarr does with a Geminarr machine

It is `always-on` (state `silent` after 30 minutes without a heartbeat), its conversations are filed `gemini/gemini/<day>-<session>.md` (the first folder of a note is the machine, so a search can include or exclude them with `topic`), they are indexed for search by meaning (a search can also leave them out with `exclude_topic` over MCP), and **not consolidated**: the default of any format but Claude Code's is _not consolidated_, and the maintainer can set it per machine (the Manage button, `POST /api/v1/collectors/{machine}/consolidate`). Reading them needs `conversations.read`, as for every conversation.

---

## 6. The reader

> **D-30 (ADR 0022).** The web reader is an **extension in the browser** that a person signed in to: it reads the pages and pushes the list and the turns to `POST /api/v1/extension/push`, and `ExtensionReader` serves the pass from what arrived. The three ports below are unchanged; where this section says "browser", "one page" or "selectors" it is the extension's (round, background tabs, `extension/content.js`). A session that is gone is what the extension says (`signedIn: false`); a browser that does not speak is `extension-silent`.

### 6.1 Ports

```text
IConversationReader                          IConversationSink
  CheckSession()      → SessionCheck           Positions()                 → map session → next
  ListRecent(limit)   → ConversationHeader[]   Send(session, from, lines)  → { next, accepted }
  Open(id)            → Turn[]                 Heartbeat(state)            → void
```

`ConversationHeader` = `{ id, title?, rank, activityHint? }` (the list is ordered by last activity). `Turn` = `{ role, at?, text }`. One real implementation (D-15), the **web reader** (the extension); a fake reader (in-memory conversations that grow) serves the demo of vertical 2 and the tests of the pipeline.

### 6.2 Deciding what to open 🧪

Gemini's list is ordered by last activity, so a conversation whose rank improved or that is new has changed (**to be confirmed by the spike**, Q-02). Per pass:

1. `ListRecent(MaxListed)` (default 40).
2. A conversation is a **candidate** if it is not in `conversations`, or its rank is better than last time, or its title changed.
3. Open at most `MaxOpenPerPass` (default 5) candidates, best rank first; the others wait for the next pass (their rank is not stored as "seen", so they stay candidates).
4. After `Open`, compare: if `turns_known` grew, or the hash of the last known turn differs, there is something to send; positions decide what.
5. **`Open` reads as little as it needs** ([ADR 0025](adr/0025-a-conversation-is-read-from-its-end-as-far-as-geminarr-needs.md)): for a conversation that Geminarr holds whole, the reader gives the end of it, from where it joins what was sent (`ConversationContent.First`), found by the **anchor** (a hash of the last three turns that were sent, a column of `conversations`); a conversation that is not held, has no anchor, or whose end does not join is read whole. What is queued is always what Mnemarr does not hold, from its position.

### 6.3 Backfill

The first visit has a whole history to read. **Backfill is a mode of the same pass** ([ADR 0024](adr/0024-the-history-is-walked-slowly-and-its-end-is-told-by-the-list.md), its pace superseded by [ADR 0029](adr/0029-the-whole-history-is-read-as-fast-as-the-browser-reads-it.md)): each answer to a list also asks for up to `BackfillPerPass` (default 20, 25 at most, what an answer opens) conversations **below** the ones that a pass looks at (`MaxListed`) that were never seen, in the order of the list, newest first; the pass takes the whole list. There is **no stored flag**: once none is left to ask for, nothing more is asked, and the progress (listed, seen) is told from the last list and from what was seen. The list is read in a window that is shown, waits for its first conversation and is scrolled until ten scrolls in a row (about seventeen seconds) bring nothing, nudged from the third on; it is sent whole, and says whether it ends there (a list still growing when the 14 minutes of a reading ran out is not the whole history). **The walk goes as fast as the browser reads**: while the last list asked for conversations of the history, the next round comes after `HistoryRoundMinutes` (1) instead of `RoundMinutes`, and the extension opens no list while a page of its own is open. Each list says how it was read (`end`, `time`, `empty`, the first conversation after how long, the scrolls, whether the page was shown), and Geminarr logs it.

### 6.4 Politeness and failure

- **One browser, one list at a time**, the conversations of an answer opened one after the other, at most three pages open at once (what the browser holds, ADR 0031), and within 40 minutes (what Geminarr remembers having asked) with a random pause of 1–4 s between two; a pass never lasts more than `PassTimeoutMinutes` (default 5).
- **Every wait is bounded and has a reason** (no fixed sleeps): wait for the list to appear, for the turns to render, for the scroll to stop loading.
- **Backoff**: a pass that fails (page changed, rate limit, network) doubles the interval up to `MaxBackoffMinutes` (default 360); a success resets it.
- **Failure classes**, each a named state with a reason code (§7.2, §10.3): session invalid → `needs-login`; the page does not look like what the reader knows (a selector or a call failed on the first conversation of the pass) → `reader-broken`; a block or captcha → `rate-limited` and the reader stops for `RateLimitPauseHours` (default 6); the product or the network is down → `unreachable`.
- **`reader-broken` is loud**: Geminarr stops opening conversations, keeps the outbox, signals `attention: reader-broken`, and writes in the run **which step** failed (never the page content). The fix is a new version of the reader.

### 6.5 Masking and the text

The text is extracted as the assistant wrote it (Markdown when the product exposes it, otherwise the rendered text), never as HTML. Masking (§5.2) runs before the outbox. Nothing of a conversation is written to the log, in any level (§11).

---

## 7. The session and the browser container

### 7.1 The browser container

The browser profile (cookies, local storage) of the account that is signed in is the **session**, and **it lives in the browser's own container, on its own volume, mode `0700`**: Geminarr never mounts it and never sees it (D-30, ADR 0022). It is excluded from every clear backup and from every snapshot of Geminarr's database. The browser's policy switches off sync, the password manager and the browser's own sign-in; the only extension is Geminarr's reader.

The session (cookies, local storage) of the account that is signed in is held by **a browser container of its own** (ADR 0016): an ordinary Chromium with a web desktop, a third party's image pinned by digest (Q-18), with **a volume of its own** for its profile, excluded from every backup in the clear. It is not in Geminarr's image or data folder. **A person signs in to it by hand**, in its web desktop; Geminarr never launches it, never types a credential, never hides that a program relays it. It has no debugging port (D-29); the web desktop is on the loopback of the network namespace that the two containers share (a pod; `network_mode: service:browser`), in no Service and no published port.

### 7.2 The states of the connection

```text
 not-connected ──(a pass finds a sign-in page)──▶ needs-login ◀──(session invalid ×N, default 3)── connected ◀──────┐
      ▲                                                │                                              │  │ │            │ success
      │ disconnect (clears the cookies)                │ a person signs in by hand,                   │  │ └─ failure ──▶ degraded(unreachable | rate-limited | reader-broken | browser-failed)
      └────────────────────────────────────────────────┴─ the next pass finds the session ────────────┘  │
                                                                                            pause ──▶ paused ── resume ──▶ (what it was)
```

| State           | Meaning                                                                                                                                                    | Passes                                                                      | Signal to Mnemarr                           |
| --------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------- | ------------------------------------------- |
| `not-connected` | No browser configured, or the connection was just disconnected: nothing is read until a pass finds the browser                                             | none                                                                        | `error: "Not connected."`                   |
| `connected`     | Signed in and reading                                                                                                                                      | yes                                                                         | healthy                                     |
| `degraded`      | Signed in but the last pass failed: reason `unreachable`, `rate-limited`, `reader-broken` or `browser-failed` (the browser container could not be reached) | backoff (§6.4)                                                              | `error` (+ `attention` for `reader-broken`) |
| `needs-login`   | Nobody is signed in to the browser, or the session is gone (N consecutive "not signed in"): a person signs in by hand                                      | a pass checks the session, and steps aside while a tab is on a sign-in page | `error` + `attention: needs-login`          |
| `paused`        | The operator asked for quiet (until a time or until resumed)                                                                                               | none                                                                        | `paused: true`                              |

A **network error is never "not signed in"**: only an explicit sign-in redirect or page counts towards `needs-login`. A browser that cannot be reached is `browser-failed`, which asks nobody to sign in.

A pause **takes a state over and gives it back**: the record keeps the state, its reason and its count before `paused`, and goes back to them when the pause ends (what Mnemarr is told meanwhile is that state, with `paused: true`: a heartbeat without the attention would end the episode that asked for the sign-in). The moves that a pass makes are ignored while the passes are paused, and a pass that began before a _Disconnect_ says nothing after it.

### 7.3 Signing in (F-LGN, F-CON-05)

1. The page _Connection_ says who is signed in (or that nobody is) and has a **Sign in** button. The click opens a window and asks Geminarr (`POST /connection/desktop`) for the address of the web desktop of the browser container (an **origin of its own**, a second port, opened by a ticket of the operator's session: D-25, D-27, no second login); the window goes there. The same call tells Geminarr that a person is about to sign in.
2. The person signs in **by hand** to the account of their choice in that desktop (approving on their phone), once, and again whenever the provider asks.
3. **The extension of the browser says what the session is** (ADR 0022): at each round it opens the assistant's page in a tab of its own, reads whether somebody is signed in and the label of the account button (`"Google Account: Jane Doe (jane@example.org)"`, parsed by Geminarr, kept in memory, shown to the operator only, never logged; the only trace of it that leaves is the part before the `@`, which names the machine of the account in Mnemarr, §8.1), and pushes it. A word of "signed in" is `connected`; a word of "nobody" counts towards `needs-login`.
4. **The sign-in is noticed within a minute**, not at the next round: the extension says that it is there every half minute (`hello`); while the operator's sign-in is waited for (ten minutes after the button, until somebody is signed in) Geminarr answers that a round is wanted when what it heard last is more than twenty seconds old, and the page says "Signing in…". _Run now_ asks for a round the same way, and so does a Geminarr that has just started and knows nothing (one round at once, the next after the interval, never at the pace of the sign-in).
5. _Disconnect_ asks the extension (it is told at its next `hello`, and the operator's state is `not-connected` at once) to **delete the cookies of its browser** (the permission `browsingData`: it deletes, it reads nothing; the browser holds no other account), which ends the session of the account, and to look at the page again. A session that is gone because the operator asked is **not a login that expired**: the connection stays `not-connected`, no sign-in is asked for and Mnemarr is not mailed, A sign-out that the extension does not confirm (the browser is off, or it refused) stays pending, said on the page (\"Signing out of the browser…\"), asked again and kept across a restart (the record says `disconnected`), until the extension confirms it or the operator cancels it with *Cancel the sign-out* (`POST /connection/disconnect/cancel`); opening the desktop does not cancel it.

until somebody signs in again. A sign-out that the extension does not confirm (the browser is off, or it refused) stays pending, said on the page ("Signing out of the browser…"), asked again and kept across a restart (the record says `disconnected`), until the extension confirms it or the operator cancels it with _Cancel the sign-out_ (`POST /connection/disconnect/cancel`); opening the desktop does not cancel it.

There is no debugging port (ADR 0021): the state of the session, the account, the end of a sign-in and the sign-out are all the extension's word and doing.

---

## 8. Accounts

D-34 and D-35. The maintainer signs in to one Google account, lets it be read, signs it out, signs in to another one that stays signed in: what each account said goes to a machine of its own in Mnemarr, and the two never mix.

### 8.1 Account, workspace, machine

- The **account** is the one that is signed in to the browser, read from the label of the account button of the page (§7.3). It is told apart by a **key**: the hash of its address, lower-cased (16 hexadecimal characters). The address itself is kept in memory for the page and is not written to disk (the name of the machine keeps the part before the `@`, below). The key is an unsalted hash: whoever holds the data folder can confirm a guessed address, which the machine name, in Mnemarr and on disk, already tells in part.
- The **workspace** is the folder `accounts/<key>/` of the data folder: the database of the account (conversations, outbox, runs, destination: §4) and its Mnemarr key (`mnemarr/key`). The root database keeps what is not an account's (the state of the connection). A key is hexadecimal only: no path comes from a page.
- The **machine** is the Mnemarr machine of the account (§5). Its name is `geminarr-` and the part of the address before the `@`, in lower case, every character that is not a letter or a digit made a hyphen, cut at 40 characters; if another account already has that name, the first four characters of its key are added after a hyphen. Nobody types it: the page shows it.
- The **active account** is that of the session of the extension while somebody is signed in; when the session ends without the operator asking (it expired), it is the account that was signed in last, until the operator presses *Disconnect* (so that its machine still tells Mnemarr, which mails the person); none otherwise. A session that is signed in to an account that cannot be named (the label of the page says nothing) is no account: nothing is read for it. **A pass that sees another account sign in while it reads stops** (`account-changed`) and keeps nothing of what the reader gave after the switch.

### 8.2 Rules

1. **A pass works on one workspace**, the one of the active account at its start; a sign-out or a switch during a pass never writes to another workspace.
2. **With no active account** the stores answer from an empty database that is thrown away: the pages show nothing, a write that an operator asks for is refused (409), the pass is skipped and says that it waits for a sign-in.
3. **A workspace is made the first time its account is seen signed in.** Nothing is read for it until its machine is paired: no text waits with nowhere to go (§6.2).
4. **Pairing** is the pairing by asking of §5.1, for the active account, with the name above. The address of Mnemarr is one for all accounts: the setting, or the one that was typed on the page, which an account that has none takes from the accounts that have it (the first one in the order of their keys when two differ). A key that the deployment gives (`GEMINARR__MNEMARR__KEYFILE`) is one key for one machine: it serves the one account that exists, and a second account is not linked to it (the log says why; it pairs instead).
5. **Two accounts never share a machine name.** Within this Geminarr a short suffix of the key is added to the second. Beyond it (an account that was forgotten, another Geminarr on the same Mnemarr) Mnemarr is the judge: each account is a "computer" of its own for it (`computerId`, the hash of the key, 64 hexadecimal digits, sent at the pairing and at the enrolment, carrying no address), and Mnemarr refuses to give a machine that is enrolled on one computer to another (`409`: choose another name, or remove it first). The same account asks for its own machine again without trouble.
6. **Only the active account sends a heartbeat** (§5.4). What waits in the outbox of an account that is signed out (Mnemarr was down when the operator disconnected) is sent by the pass of the account that is signed in, as that account (its key, its machine), with no run and no heartbeat of its own: sending needs no session. A failure leaves it waiting for the next pass. The machine of an account that is often signed out is better made *intermittent* when it is approved in Mnemarr: it then never raises an alert when it is silent (the runbook says so).
7. **Switching is _Disconnect_, then _Sign in_ to the other account**: *Disconnect* deletes the cookies of the browser (§7.3), so every account is signed out. Two accounts signed in at once are not supported.
8. **Forgetting an account** deletes its workspace (database and key) after a confirmation; what Mnemarr holds is not touched, and the account, if it signs in again, starts as a new one.
9. **No account is forbidden** (D-34) and none is "the" account: no check, no sentence.
10. **A first start waits for a sign-in**: while nothing was ever read and nobody is signed in, the connection says so as information (*Waiting for a sign-in*), never as *Degraded* nor as an expired session.

### 8.3 What each page shows

| Page | What it shows of accounts |
|---|---|
| Connection | The active account (name and address, from memory), its machine and the state of the connection; the sign-in; under it the **accounts that are known**: machine, signed in or out, last read, lines waiting, *Forget*. An account that has no machine yet says it, with a link to the Mnemarr page. |
| Mnemarr | The address of Mnemarr (one), then **one row per account**: machine, linked or not, last sign of life, lines waiting. *Pair* and *Unlink* are for the account that is signed in (the sign-in of another account comes first); an account that is signed out can be *Forgotten*; the approval in Mnemarr as in §5.1. |
| Conversations | A **selector of the account** (by the name of its machine), the active one by default, with the progress of its history and its table. The accounts that are signed out are read-only. |
| Runs | The passes of the active account, its machine named at the top. |
| Overview | A line with the machine of the active account. |

## 9. Feature catalog

Priority: **M** must (the MVP) · **S** should · **C** could. Vertical: see [ROADMAP.md](ROADMAP.md).

| Id         | Feature                                                                                                                                                                                                                                                                                                                                                                        | Pri. | Vertical                                                                                                                                                                                                                                   |
| ---------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ---- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **F-SYS**  | **System**                                                                                                                                                                                                                                                                                                                                                                     |      |                                                                                                                                                                                                                                            |
| F-SYS-01   | Version, runtime, uptime; liveness and readiness probes                                                                                                                                                                                                                                                                                                                        | M    | 0 ✅                                                                                                                                                                                                                                       |
| F-SYS-02   | Health with reason codes (§10.3), shown on the page                                                                                                                                                                                                                                                                                                                            | M    | 1 ✅                                                                                                                                                                                                                                       |
| F-SYS-03   | Effective settings (read-only, secrets hidden)                                                                                                                                                                                                                                                                                                                                 | S    | 1 ✅                                                                                                                                                                                                                                       |
| F-SYS-04   | Identity of the environment (name, picture, version) in the menu                                                                                                                                                                                                                                                                                                               | S    | 1b ✅                                                                                                                                                                                                                                      |
| **F-ACC**  | **Operator access**                                                                                                                                                                                                                                                                                                                                                            |      |                                                                                                                                                                                                                                            |
| F-ACC-01   | The operator: a name and a password file (D-19, ADR 0011); a session cookie; the header of writes; the outcome of each sign-in in the log, never what was typed                                                                                                                                                                                                                | M    | 1 ✅                                                                                                                                                                                                                                       |
| F-ACC-02   | Behind Geminarr's own login, and the proxy's single sign-on if there is one (nothing is reachable anonymously except the probes; the browser's desktop is reached only through Geminarr, D-25)                                                                                                                                                                                 | M    | 1 ✅                                                                                                                                                                                                                                       |
| F-ACC-03   | The API description (`/openapi`) behind the sign-in; `AllowedHostNames` restricted to the loopback names and the host of `PUBLICURL` (a DNS-rebinding page must not reach the loopback address)                                                                                                                                                                                | M    | 1 ✅                                                                                                                                                                                                                                       |
| F-ACC-04   | The server **enforces** the `X-Geminarr-Request` header on every write that is not a GET, HEAD or OPTIONS, with a test, before the first write endpoint ships                                                                                                                                                                                                                  | M    | 1 ✅                                                                                                                                                                                                                                       |
| **F-LNK**  | **The link to Mnemarr**                                                                                                                                                                                                                                                                                                                                                        |      |                                                                                                                                                                                                                                            |
| F-LNK-01   | Pair with a Mnemarr by asking, or enrol with a code, or use a provided key file                                                                                                                                                                                                                                                                                                | M    | 2 ✅                                                                                                                                                                                                                                       |
| F-LNK-02   | Heartbeat at every pass; state and `attention` (§5.4)                                                                                                                                                                                                                                                                                                                          | M    | 2 ✅                                                                                                                                                                                                                                       |
| F-LNK-03   | Resume from Mnemarr's positions (§5.3); the outbox survives a restart                                                                                                                                                                                                                                                                                                          | M    | 2 ✅                                                                                                                                                                                                                                       |
| F-LNK-04   | Show the destination, its state and its last error; unlink                                                                                                                                                                                                                                                                                                                     | S    | 2 ✅                                                                                                                                                                                                                                       |
| **F-CON**  | **The connection to the assistant**                                                                                                                                                                                                                                                                                                                                            |      |                                                                                                                                                                                                                                            |
| F-CON-01   | The connection state machine (§7.2) and its page                                                                                                                                                                                                                                                                                                                               | M    | 3 ✅                                                                                                                                                                                                                                       |
| F-CON-02   | Sign in by hand in the browser container's page (§7.3): the **Sign in** button opens that page in a window and the browser, which opens on the assistant (a person who is not signed in is sent to the provider's sign-in page); the page shows "Signing in…" while that tab is open, and closes the window when the connection says it is done; disconnect clears its session | M    | 3 built; awaiting the real target (spike S1)                                                                                                                                                                                               |
| F-CON-03   | Pause and resume                                                                                                                                                                                                                                                                                                                                                               | S    | 3 ✅                                                                                                                                                                                                                                       |
| F-CON-04   | Detect an expired session and ask to sign in again (`needs-login`, `attention`)                                                                                                                                                                                                                                                                                                | M    | 3 built; awaiting the real target; for an assistant that sends a signed-out visitor to a sign-in page; for Gemini's guest mode a signed-in account is told by the names of its cookies (ADR 0016), measured on the real target in spike S1 |
| F-CON-05   | The Connection page says **who** the browser is signed in as (from the label of the account button, by the extension) and notices within a minute that a sign-in is finished (§7.3).                                                                                                                                                                                           | M    | 3 ✅                                                                                                                                                                                                                                       |
| **F-RDR**  | **The reader**                                                                                                                                                                                                                                                                                                                                                                 |      |                                                                                                                                                                                                                                            |
| F-RDR-01   | `IConversationReader`/`IConversationSink` and the pipeline with a demonstration reader and a real sink                                                                                                                                                                                                                                                                         | M    | 2 ✅                                                                                                                                                                                                                                       |
| F-RDR-02   | The web reader: session check, list, open, extract turns (§6)                                                                                                                                                                                                                                                                                                                  | M    | 4                                                                                                                                                                                                                                          |
| F-RDR-03   | Incremental passes: candidates, positions, outbox, batches                                                                                                                                                                                                                                                                                                                     | M    | 4                                                                                                                                                                                                                                          |
| F-RDR-04   | Backfill of the whole history at a slow pace (§6.3)                                                                                                                                                                                                                                                                                                                            | S    | 4                                                                                                                                                                                                                                          |
| F-RDR-05   | `reader-broken` and `rate-limited` handling, backoff (§6.4)                                                                                                                                                                                                                                                                                                                    | M    | 4                                                                                                                                                                                                                                          |
| F-RDR-06   | Masking of secrets before the outbox                                                                                                                                                                                                                                                                                                                                           | M    | 3                                                                                                                                                                                                                                          |
| F-RDR-07   | "Run now"                                                                                                                                                                                                                                                                                                                                                                      | S    | 4                                                                                                                                                                                                                                          |
| **F-ACT**  | **Accounts** (§8)                                                                                                           | | |
| F-ACT-01   | The account that is signed in selects a workspace of its own (conversations, outbox, runs, destination, key)                | M | 8 |
| F-ACT-02   | One machine per account, named from its address, paired by asking; nothing is read before it is paired                      | M | 8 |
| F-ACT-03   | The Connection, Mnemarr and Conversations pages know the accounts; *Forget* an account                                      | M | 8 |
| F-ACT-04   | A first start waits for a sign-in as information, not as a defect                                                           | S | 8 |
| **F-VIEW** | **What the operator sees**                                                                                                                                                                                                                                                                                                                                                     |      |                                                                                                                                                                                                                                            |
| F-VIEW-01  | Overview: connection, destination, last runs, "run now"                                                                                                                                                                                                                                                                                                                        | M    | 2 ✅                                                                                                                                                                                                                                       |
| F-VIEW-02  | Conversations: state, turns known/sent, rewritten turns (metadata only, never text)                                                                                                                                                                                                                                                                                            | S    | 4                                                                                                                                                                                                                                          |
| F-VIEW-03  | Runs: outcome, counts, reason                                                                                                                                                                                                                                                                                                                                                  | S    | 4                                                                                                                                                                                                                                          |
| **F-OPS**  | **Operating it**                                                                                                                                                                                                                                                                                                                                                               |      |                                                                                                                                                                                                                                            |
| F-OPS-01   | Deployment as code: Compose and Kubernetes examples, GitOps folder shape                                                                                                                                                                                                                                                                                                       | M    | 0 ✅                                                                                                                                                                                                                                       |
| F-OPS-02   | Runbook: signed-out, reader broken, Mnemarr refused, recover a lost profile                                                                                                                                                                                                                                                                                                    | M    | 6                                                                                                                                                                                                                                          |
| F-OPS-03   | Production deployment on the cluster, by GitOps                                                                                                                                                                                                                                                                                                                                | M    | 6                                                                                                                                                                                                                                          |

---

## 10. API, settings and health

### 10.1 REST API (`/api/v1`)

Every call but the probes needs the operator's session (D-19: an unknown path is a 401 too, a 404 only once signed in); every write carries the `X-Geminarr-Request` header (a cross-site form cannot set it). Errors are `application/problem+json`; an unknown path under `/api` is a 404, never the HTML shell.

| Resource                                       | Verbs             | Purpose                                                                                                                                                              | Vertical    |
| ---------------------------------------------- | ----------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------- |
| `/system/status`                               | GET               | Version, runtime, uptime                                                                                                                                             | 0 ✅        |
| `/health`                                      | GET               | The checks with their reason codes                                                                                                                                   | 1 ✅        |
| `/auth/login`, `/auth/logout`, `/auth/session` | POST/POST/GET     | The operator's session (429 and `Retry-After` when a name is locked)                                                                                                 | 1 ✅        |
| `/mnemarr`                                     | GET, PUT, DELETE  | The destination of the **active account**: address, machine (made from its address, §8), state, last sign of life, lines waiting; the address (PUT, unless the deployment gives it); unlink (DELETE). 409 with no account signed in |                |
| `/mnemarr/pairing`                             | POST, GET, DELETE | Start pairing for the active account (409 with none) (returns the code and the approval address), the pairing that waits, give it up                                                                        | 2 ✅        |
| `/mnemarr/pairing/check`                       | POST              | Ask Mnemarr what became of the pairing; the key is kept when it was approved                                                                                         | 2 ✅        |
| `/connection`                                  | GET               | State, since, last ok, reason, which reader, whether a browser reads, until when it is paused, who is signed in (the operator only), whether a sign-in is waited for | 2 ✅ / 3 ✅ |
| `/connection/pause`, `/connection/resume`      | POST              | Pause (a number of hours, or until resumed) and resume                                                                                                               | 3 ✅        |
| `/connection/desktop`                          | POST              | The address of the browser's desktop, on its own origin, with a single-use ticket (400 when no desktop is configured or the session is not open)                     | 3 ✅        |
| `/connection/disconnect`                       | POST              | Sign the account out of the browser by the extension (it deletes the cookies of its browser at its next `hello`) and forget the connection                           | 3 ✅        |
| `/connection/disconnect/cancel` | POST | Give up a sign-out that the extension has not confirmed | 3 ✅ |
| `/runs`                                        | GET, POST         | List runs; start one now                                                                                                                                             | 2 ✅        |
| `/accounts`                                    | GET               | The accounts that are known: an opaque `id` (not the address), machine, active or not, linked or not, last sign of life, lines waiting, conversations, last read |  |
| `/accounts/{id}`                               | DELETE            | Forget an account: its workspace is deleted (409 for the active one) |  |
| `/conversations`                               | GET               | List with state and counts (no text)                                                                                                                                 | 4           |
| `/settings`                                    | GET               | Effective settings (a secret is `set` or `not set`)                                                                                                                  | 1 ✅        |

OpenAPI is served at `/openapi/v1.json`.

### 10.2 Settings

Environment variables prefixed `GEMINARR__` (a double underscore is a level), or files for secrets (`…FILE`). Defaults in bold. Settings that arrive with a vertical are marked.

| Setting      | Default       | Purpose                                 |
| ------------ | ------------- | --------------------------------------- |
| `DATAFOLDER` | **`/config`** | Database, settings, outbox, Mnemarr key |

| `BROWSER__DESKTOPPORT`, `BROWSER__DESKTOPPUBLICURL` | `8283`, none | The port of the desktop's own origin (ADR 0019), and the address that a proxy gives it (an origin, no path) |
| `BROWSER__DESKTOPURL` | none | The web desktop of the browser container, which Geminarr relays on a port of its own (both loopback addresses of a shared namespace, refused otherwise: the first is the key to the session, the second has no sign-in of its own) |
| `BROWSER__ALLOWEDOPENPORTS` | none | Ports that other containers of the pod open on purpose off the loopback (a mesh proxy, an exporter), not to be taken for the browser being exposed; never the desktop's or the debugging port |
| `PUBLICURL` | none | The address of Geminarr's page as the operator reaches it (http or https, a host, no credentials); its host is allowed, and it is the address that goes in the `attention` signal |
| `ALLOWEDHOSTNAMES` | **`localhost;127.0.0.1;[::1]`** | The names the page may be reached by (commas, semicolons or spaces; ports ignored; `*` for every name): any other `Host` is refused, the probes excepted. **Not** the `AllowedHosts` key of ASP.NET, which stays `*` |
| `AUTH__ADMINUSER`, `AUTH__ADMINPASSWORDFILE` | none, none | The operator: a name that is not obvious, and a file with a password of `AUTH__MINPASSWORDLENGTH` characters or more, twelve by default (read at each sign-in; set together or not at all; without them nobody can sign in) |
| `AUTH__COOKIESECURITY` | **`Always`** | `Always`: the cookie is `Secure` and `__Host-` prefixed; `SameAsRequest`: a plain-HTTP sandbox only |
| `AUTH__SESSIONHOURS` | **12** | How long a session lasts, used or not (1 to 720) |
| `MNEMARR__URL` | none | The Mnemarr to send to (HTTPS); when not set, the operator gives it on the page |
| `MNEMARR__MACHINE` | **`gemini`** | The name asked for when a one-time code is exchanged (the first account of a deployment as code); otherwise each account's machine is named from its address (§8.1) |
| `MNEMARR__KEYFILE`, `MNEMARR__ENROLMENTCODEFILE` | per account (`<data>/accounts/<key>/mnemarr/key`), none | See §5.1 |
| `MNEMARR__ALLOWINSECUREHTTP` | **`false`** | A sandbox only |
| `READER__KIND` | **`None`** | `None`, `Web` (the extension, ADR 0022) or `Demo` (a sandbox only: invented conversations that grow, ADR 0014) |

| `READER__KIND` | **`None`** | `None`; `Web` (the extension of the browser container reads the assistant, ADR 0022); or `Demo` (a sandbox only: invented conversations that grow, ADR 0014) |
| `READER__DEMOGROWSECONDS` | **60** | The demonstration reader only: seconds between two new turns of the conversation that is active |
| `READER__POLLMINUTES` | **20** | Interval between passes (±20 % jitter) |
| `READER__MAXLISTED`, `READER__MAXOPENPERPASS` | **40**, **5** | §6.2 |
| `READER__BACKFILLPERPASS` _(5)_ | **20** | §6.3 (0 turns backfill off, 25 at most) |
| `READER__PASSTIMEOUTMINUTES` (reading), `READER__MAXBACKOFFMINUTES` | **5**, **360** | §6.4 |
| `READER__RATELIMITPAUSEHOURS` _(5)_ | **6** | §6.4 |
| `READER__LOGINFAILURES` | **3** | Consecutive "not signed in" before `needs-login` |
| `EXTENSION__TOKENFILE` | none | The file with the token that the extension presents (32 characters or more, a mounted secret); without it nothing the extension sends is accepted |
| `EXTENSION__PACKAGEFOLDER` | **`extension`** | Where the signed package and its `extension.json` are (the image carries them) |
| `EXTENSION__PUBLICURL` | none | The address by which the browser reaches Geminarr, when it is not the one of the request (a proxy that ends TLS): the update manifest names the package by it |
| `EXTENSION__SILENTAFTERMINUTES` | **45** | Minutes without a word of the extension about the assistant's page (a heartbeat is not one) before `extension-silent`, or `unreachable` when the extension still says that it is there (1 to 1 440) |
| `EXTENSION__ROUNDMINUTES` | **15** | Minutes between two rounds that Geminarr asks of the extension (1 to 1 440, below `SILENTAFTERMINUTES`) |
| `EXTENSION__HISTORYROUNDMINUTES` | **1** | Minutes between two rounds while the history is walked (1 to `ROUNDMINUTES`, §6.3) |
| `EXTENSION__TESTROUNDSECONDS` | none | For a test stack only: the seconds between two rounds, 2 to 60 (ADR 0032) |
| `RETENTION__RUNSDAYS` | **90** | How long runs are kept |

Every limit and interval above comes from configuration with that default; none is a literal in the code. The exceptions are fixed security policy and an internal cache window that no operator needs to tune: the lockout (five failures, fifteen minutes, 1 000 names tracked), the 100 sessions at most, the 12-character minimum of the password, the longest name (100), password (1 024) and password file (4 KB) that are looked at, and the 15 seconds during which the readiness probe reuses its result (the Kubernetes example's `periodSeconds: 15` follows it). Also fixed, because they bound what an extension can make this hold and are not a choice an operator tunes (D-30): a list of at most 20 000 items (what a body holds; the extension sends no more, the most recent first, and says that the list is then not complete), 2 million characters in a conversation (a turn may be all of it), a body of 8 MiB, 200 conversations and 20 million characters waiting for a pass, for an hour at most, a token of at least 32 characters, a page of the extension that lives fifteen minutes and twenty-five conversations for one answer but at most three pages open at once (what the browser holds, ADR 0031; opened one after the other, a pause of one to four seconds between two), a list read for fourteen minutes at most (a first conversation waited for thirty seconds, ten scrolls, about seventeen seconds, that bring nothing for its end, nudged from the third, ADR 0029), and how a conversation is read (ADR 0022's amendment and ADR 0025): a window of 1 000 by 800, a step of 0.7 of the screen, a third of a second to wait for each, fourteen minutes at most, ten turns for the end that is read first, and three turns for the anchor, and the rule that three conversations in a row that show no turn (with none read in between) say that the page is not what the extension knows, while one or two are conversations with nothing to read and are not asked for again for an hour. Also fixed, because they are what Mnemarr's own contract (the heartbeat: a pass at least every 10 minutes, since Mnemarr calls a machine silent after 30; reading follows the poll interval apart from it) or the container's safety say and not a choice: the limits of a batch (500 lines, 3 MB), a title (200 characters) and an attention address (512), the 30 seconds and the 16 MiB of a call to Mnemarr, the hour after which Mnemarr's positions are asked for again and after which the outbox is said to grow, the 20 batches read from the outbox at a time, the range of a pairing's life (30 to 3 600 seconds, Mnemarr gives it), and the 1 000 turns at which the demonstration reader stops growing. They are part of D-19 and ADR 0011, not something an operator tunes.

### 10.3 Health and reason codes

`GET /health/live` (the process answers), `GET /health/ready` (it can do its job: the data folder is writable). `GET /api/v1/health` (authenticated) lists the checks; each has a stable `reason` code, and the page maps codes to sentences (it does not parse English).

| Check         | Reason codes                                                                                                                        |
| ------------- | ----------------------------------------------------------------------------------------------------------------------------------- |
| `data-folder` | `data-folder-missing`, `data-folder-read-only`                                                                                      |
| `database`    | `database-unreadable`, `database-step-unknown`                                                                                      |
| `profile`     | _(none: Geminarr holds no profile, D-30)_                                                                                           |
| `connection`  | `not-connected`, `needs-login`, `reader-broken`, `extension-silent`, `rate-limited`, `unreachable` (`paused` comes with vertical 4) |

| `browser` | `browser-failed` (the browser container could not be reached), `browser-exposed` (a port of the shared namespace listens off the loopback: the desktop is closed, D-25), `egress-unguarded` (the egress guard is missing: a connection to an address on no list was not refused at once; the desktop and the reading are closed, D-28), `not-connected` (the reader is `Web` and no `BROWSER__DESKTOPURL`); `browser-exposed` and `egress-unguarded` apply whatever the reader |
| `connection` | `not-connected`, `needs-login`, `reader-broken`, `rate-limited`, `unreachable`, `paused` |
| `mnemarr` | `mnemarr-not-linked`, `mnemarr-refused`, `mnemarr-unreachable`, `mnemarr-insecure-address`, `mnemarr-rejected` (Mnemarr said no to what was sent) |
| `outbox` | `outbox-growing` (older than one hour) |

A degraded check never makes `ready` fail (the container is still useful to look at); only a check that says the container cannot keep anything does: the **data folder** and, from the vertical that adds it, the **database** (`database-unreadable`, `database-step-unknown`).

---

## 11. Security and privacy

### 11.1 Assets, by value

1. **The browser profile** = the session of a Google account. Whoever holds it is that account, 2-step verification included.
2. **The Mnemarr key** (ingest-only, bound to the machine).
3. **The conversations** in flight (the outbox) and, in Mnemarr, at rest.
4. The operator's session on Geminarr's page.

### 11.2 Rules that follow (D-08, D-09)

- **The account that is signed in is the maintainer's choice** (D-34): any account, the main one included. The session of an account is valid across all of its services, so it stays in the browser's volume and nowhere else, and an account that is signed out is not read; a leak of this container reaches what the signed-in account can reach, which is why the profile is protected as it is (below).
- **The profile** is the browser container's, on its own volume: Geminarr never reads its files, nothing of the session (the extension of the browser says what it is, ADR 0021); never in logs, an API response, a health page, a crash dump, a command line or an environment dump; excluded from clear backups; the browser is meant to have no extension, sync or password manager: **today nothing enforces it** (the managed policy of the browser returns with the extension reader, R-24-248), so a person who signs in must refuse the browser's offers to sign in to the browser or to save the password. _Disconnect_ is done by the extension, which deletes the cookies of its browser (ADR 0022).
- **Geminarr's page is the only page**, behind its own login (and the proxy's single sign-on if there is one). The browser container has no address, no Service and no sign-in of its own: its web desktop is relayed on an origin of its own behind a cookie that a ticket of the operator's session gives (ADR 0019), and it has no debugging port. **The operator's password is therefore the key to the session** (D-25, ADR 0017).
- **Network egress is a list** ([network.md](network.md)): the assistant's origin, the account provider's sign-in origin, the configured Mnemarr. The pod's network policy holds the list for the browser (a policy knows addresses, not names); **Geminarr's own process is limited to Mnemarr by its user, by rules of the shared namespace that a container of their own sets** (D-28, ADR 0020), and what it asks of the browser is the browser's reach.
- **Geminarr's container** runs non-root, with a read-only root file system, no capabilities, no service-account token. **The browser container** is a third party's image that starts as root for its init: it drops every capability but the six its init needs, takes no new privilege, and has memory, ephemeral-storage and shared-memory limits ([DEPLOYMENT.md](DEPLOYMENT.md), Q-18).
- **Nothing of a conversation is ever logged**; the logs carry ids, counts, durations and reason codes.

### 11.3 Threats

| Threat                                               | Control                                                                                                                                                                                                                                                                                                                                                                                                  |
| ---------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Theft of the profile (volume read, container escape) | The session is the browser's own volume, read by nobody else; volume permissions; no clear backup; disconnect; revocation from the account's device list                                                                                                                                                                                                                                                         |
| Takeover of the browser container (its screen)       | No address of its own: the screen only through Geminarr's relay on an origin of its own, opened by a ticket of the sign-in (lockout, session, single-use ticket, origin check of the WebSocket, no cookie in either direction, its pages never on the operator's origin); the debugging port on the loopback of a shared namespace, in no Service and no policy; the profile is on a volume of its own and the session is that of the signed-in account only |
| Leak through a log or an error message               | Reason codes only; tests that grep the logs of a run for the text of a turn and for cookie names                                                                                                                                                                                                                                                                                                         |
| Theft or misuse of the Mnemarr key                   | Ingest-only, machine-bound, file mode `0600`, revocable in Mnemarr; HTTPS only                                                                                                                                                                                                                                                                                                                           |
| SSRF through the Mnemarr address                     | HTTPS, no redirects, timeouts, the address is operator configuration, never request input                                                                                                                                                                                                                                                                                                                |
| The provider locks or limits the account             | Read-only, sequential, slow, jittered; backoff; `rate-limited` pause; a lock or a limit of the account is the maintainer's to bear, and the reading says so (the page asks to sign in again)                                                                                                                                                                                                                                                                                 |
| A compromised browser binary or dependency           | Pinned versions and digests; Dependabot with a cooldown; no new dependency without the maintainer (ADR 0008, as Mnemarr's 0014)                                                                                                                                                                                                                                                                          |

### 11.4 Which account is signed in (D-34)

Any Google account may be signed in to the browser, the maintainer's main one included: that is the maintainer's choice, and the product asks for none. What it keeps is what the session is: the signed-in profile of that account is valid across all of its services, so it stays in the browser container's volume, is never logged, never returned, never in a backup in the clear, and an account that is not signed in is not read. The maintainer signs an account out (the *Disconnect* of the Connection page deletes the cookies) when it is done being read.

### 11.5 Accepted

Reading a consumer product by automation is against the provider's terms of use. The risk is accepted by the maintainer, on the account that he chooses to sign in.

---

## 12. Non-functional requirements

| Area          | Requirement                                                                                                                                                           |
| ------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Footprint     | Idle (no browser): ≤ 100 MiB. A pass: browser ≤ 700 MiB, ≤ 1 CPU, ≤ 5 minutes. Container limit 1.5 GiB (Chromium included).                                           |
| Concurrency   | One browser, one pass at a time; "run now" during a pass is refused with a clear message.                                                                             |
| Resilience    | Kill at any point loses nothing: the outbox is durable before the browser closes; positions are re-read from Mnemarr.                                                 |
| Idempotence   | Sending the same batch twice changes nothing (Mnemarr skips the overlap).                                                                                             |
| Time          | `TimeProvider` everywhere; no real sleep in tests.                                                                                                                    |
| Observability | Structured logs (ids, counts, codes); the page shows the last runs.                                                                                                   |
| Upgrade       | Schema steps are forward-only and tried on a copy in the tests; the profile format is the browser's: a browser upgrade is a version of the image with a runbook line. |
| Portability   | Image for `linux/amd64` and `linux/arm64`; the browser binary is chosen by `TARGETARCH` (Dockerfile).                                                                 |

---

## 13. Question register

| Id   | Question                                                                                                                                           | Status                                                                                       |
| ---- | -------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| Q-01 | Can the web product be read from the container with a profile created by hand (no immediate block, no repeated challenge from the container's IP)? | ✅ yes, by an extension in a browser a person signed in to (D-30); tried on the real account |

| Q-01 | Can the web product be read by a program that attaches to the browser container, in a session that a person signed in to by hand (no immediate block, no repeated challenge from the container's IP)? | 🧪 spike S1 (= Q-17) |
| Q-02 | Is the list ordered by last activity, and does it give anything usable to detect a change without opening (a count, a timestamp)? | 🧪 S1 |
| Q-03 | Read the page (DOM) or the internal calls of the web application? Which is less fragile, and is it stable across a week? | ✅ the page (DOM); stability across weeks is learned by running, and `broken` says when it fails |
| Q-04 | How long does the session last, and does the provider bind cookies to the device in a way that breaks a profile kept in a container? | 🧪 S1 (needs days) |
| Q-05 | Do voice conversations appear in the web history **with their text**? Are images and audio references only? | 🧪 S1 |
| Q-07 | Rename of a conversation after its first send: ignore (proposed), or let the sender set a title through a Mnemarr API? | ❓ |
| Q-08 | Live view: screencast of the browser over CDP with relayed input (proposed), or a VNC-type view in the container? Lightest that works. | 🧪 S1 |
| Q-10 | What does the browser's sandbox need in a restricted pod (user namespaces, `--no-sandbox` with a seccomp profile)? | ❓ now the question of the browser's container, not of Geminarr's; the examples take what the image needs |
| Q-11 | Quality of the search by meaning on informal, spoken-style conversations (the model was measured on project documentation). | 🧪 after vertical 4 |
| Q-12 | Does Mnemarr's start-of-session thread (ADR 0037/0038) stay free of `gemini` conversations once M-2 exists? | ❓ to check in Mnemarr |
| Q-13 | License and visibility of this repository (proposed: public, GPL-3.0-or-later, like the family; the reader code names the product's pages, not its secrets). | ❓ maintainer |
| Q-14 | A browser that stays silent for days (off, a policy lost, a token that does not match): `extension-silent` is a sentence on Mnemarr's machines page, never a mail. Should a long silence become an `attention` code (Mnemarr's closed list, M-3), or is a page that says it enough? | ❓ decide with the first weeks of running |

| Q-14 | Does the account provider accept a sign-in from the headless shell of Chromium? **Answered on 2026-11-15, no**: on the first real try the sign-in page said "Couldn't sign you in: this browser or app may not be secure" (the provider's refusal of a browser it reads as automated; not a certificate problem). The way forward was decided on the same day (D-24, ADR 0016): the browser is a container of its own that a person signs in to by hand | ✅ answered, ✅ decided |
| Q-15 | _Withdrawn with the live view_ (the sign-in host is no longer filtered by Geminarr). | — |
| Q-16 | _Withdrawn with the live view_ (Geminarr no longer filters the frames of a page). | — |
| Q-17 | Does the provider accept a read that a program drives (attached to the browser) in a browser where a person signed in by hand, and for how long? | ❓ (spike S1) |
| Q-18 | Which image for the browser container, pinned by which digest (LinuxServer's `chromium` with its Selkies web desktop was the one tried on 2026-11-15, and it worked for a manual sign-in)? And how far can it be hardened (it starts as root)? | ❓ maintainer |

---

## 14. Glossary

| Term                  | Meaning                                                                                          |
| --------------------- | ------------------------------------------------------------------------------------------------ |
| **Pass**              | One visit to the assistant: session check, list, open the changed conversations, send, heartbeat |
| **Reader**            | The component that turns the assistant's pages (or an archive) into turns                        |
| **Sink**              | The component that takes turns away (Mnemarr)                                                    |
| **Profile**           | The browser's folder holding the signed-in session                                               |
| **Live view**         | The remote screen of the container's browser, used once to sign in                               |
| **Outbox**            | Batches read but not yet acknowledged by Mnemarr                                                 |
| **Position**          | The index of a line in a conversation; the unit of idempotence                                   |
| **Attention**         | A signal to Mnemarr that a person must act (sign in again)                                       |
| **Workspace** | The folder of an account in the data folder: its database and its Mnemarr key (§8)                  |
| **Machine** | The Mnemarr machine of an account, named from its address (§8.1)                                     |
| **Account** | The Google account that is signed in to the browser: the one that is read                           |

---

## 15. Changelog

| Date       | Change                                                                                                                                                                                                                                              |
| ---------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 2026-11-11 | v0.1: first draft after the discussion of the day (questions only).                                                                                                                                                                                 |
| 2026-11-11 | v0.2: import ladder (D-10), main-account exception.                                                                                                                                                                                                 |
| 2026-11-11 | v0.3: full functional and technical specification: decisions D-01 to D-18, architecture, data model, contract with Mnemarr (`chat-turns`, attention), reader, session and live view, Takeout, features, API, settings, health, security, questions. |
| 2026-11-20 | v0.11: D-35, one account signed in is one machine of notes: workspaces per account, the machine named from the address, §8 Accounts, F-ACT, `/accounts`, the pages that know the accounts (ADR 0026). |
| 2026-11-20 | v0.10: D-09 and D-10 withdrawn, D-34: no import of the past (it was never asked for) and no account is forbidden; the one that is signed in is read. §8 and the import's features, API and settings are removed. |
| 2026-11-19 | v0.9: D-33, a conversation is read from its end as far back as Geminarr needs (the anchor, the part, `ConversationContent`; ADR 0025); and, from the comparison with the real conversations, the whole of a conversation is read in a window of its own without what is for a screen reader (ADR 0022's amendment). |
| 2026-11-19 | v0.8: D-32, the history is walked slowly (backfill as a mode of the pass, `BACKFILLPERPASS`, no stored flag, the list says whether it ends there, the pages of an answer are opened one after the other) and the *Conversations* and *Runs* pages (ADR 0024). |
| 2026-11-19 | v0.7: D-31, what changes is pushed to the screens (a SignalR channel, ADR 0023) and an order of the operator reaches the extension at once (a request that waits); the closed list of the pages that the browser's policy lets through (amendment of ADR 0022). |
| 2026-11-18 | v0.6: D-30, the reader is an extension in the browser that a person signed in to (ADR 0022), which supersedes D-16; the `Web` reader, the push route, the package served by Geminarr, `extension-silent`.                                           |
| 2026-11-13 | v0.5: vertical 2 built: D-22 (the pass, the outbox, Mnemarr's positions, the key is a file, the demonstration reader), the schema versioned by `PRAGMA user_version`, the API and settings of the link, `mnemarr-rejected`.                         |

| 2026-11-13 | v0.4: Mnemarr's side delivered (0.4.0): the contract of §5 aligned with what it does (a title of the sender, 20 000-character turns, the attention rules, the mail that points to Mnemarr, the consolidate switch, `positions?machine=`); D-19 (one operator, a session in memory), D-20 (the mail is Mnemarr's); the verticals renumbered (access, link, session, reader, import, production); vertical 1 built. |
| 2026-11-13 | v0.5: vertical 2 built: D-22 (the pass, the outbox, Mnemarr's positions, the key is a file, the demonstration reader), the schema versioned by `PRAGMA user_version`, the API and settings of the link, `mnemarr-rejected`. |
| 2026-11-13 | v0.6: vertical 3 built as an embedded browser with a live view (D-23). _Withdrawn on 2026-11-15._ |
| 2026-11-15 | v0.7: Google refuses a browser that a program drives at sign-in (Q-14, measured); D-24: the browser is a container of its own that a person signs in to by hand and Geminarr attaches to ([ADR 0016](adr/0016-the-browser-is-a-container-of-its-own.md)); section 7 rewritten; the `BROWSER__*` settings, the `browser` check and the deployment files updated in the same change. |
| 2026-11-15 | v0.8: D-25: the browser is for Geminarr alone (no port, no address, no sign-in of its own) and Geminarr relays its web desktop under `/browser/` behind the operator's sign-in; `BROWSER__PAGEURL` becomes `BROWSER__DESKTOPURL` ([ADR 0017](adr/0017-the-browser-is-for-geminarr-alone-and-geminarr-relays-its-screen.md)). |
| 2026-11-17 | v0.9: D-26 (a guard may be lightened in a sandbox by a setting, strict by default); F-CON-05 (who is signed in); the Sign in button, the watcher of the sign-in and `POST /connection/sign-in` (§7.3, §10.1); `BROWSER__SIGNINURL`; D-08 amended for the sign-in page |
| 2026-11-17 | v0.10: D-27: the desktop has an origin of its own (a second port), opened by a ticket of the operator's session; `POST /connection/desktop`; `BROWSER__DESKTOPPORT`, `BROWSER__DESKTOPPUBLICURL`; D-26 amended (a browser needs the strict password) |
| 2026-11-17 | v0.11: D-28: Geminarr's own egress is limited by its user in the shared namespace (the egress guard, and its check) |
| 2026-12-01 | D-37: the whole history is read, as fast as the browser reads it (the list in a window that is shown, waited for and read to its end, sent whole; `EXTENSION__HISTORYROUNDMINUTES`; `BACKFILLPERPASS` 20; the bounds that stay are physical; each list says how it was read) (ADR 0029) |
| 2026-12-01 | D-38: the reader opens the side panel when it is closed and closes it again; the policy sets `override_update_url`, and the extension loads itself again when a new version is there (ADR 0030) |
| 2026-12-02 | D-39: at most three pages open at once; a conversation that shows no turn says what its page looked like (ADR 0031) |
| 2026-12-21 | D-40: the end-to-end journey runs before a release and on demand, not at every push; a test stack may set the rounds in seconds (ADR 0032) |
