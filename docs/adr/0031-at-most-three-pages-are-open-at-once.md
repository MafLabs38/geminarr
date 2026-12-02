# 0031 — At most three pages of the assistant are open at once

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-02
- **Spec**: D-39 (amends [0029](0029-the-whole-history-is-read-as-fast-as-the-browser-reads-it.md) point 4)

## Context

ADR 0029 named "25 windows an answer" as the physical bound of the history walk: what the browser holds at once. On the first real history (583 conversations), an answer asked for 25 conversations, the extension opened them one after the other with a pause, and each page stayed open until its conversation was read. The browser of the deployment, with 2 GiB, was killed for lack of memory (`OOMKilled`) after a few minutes, and again after each restart: the pages that were open were lost, and the walk stalled at 8 conversations.

The bound that matters is not how many conversations an answer names but **how many pages are open at the same time**. Three pages, read one after the other, kept the same browser at 450 to 950 MiB for 540 conversations in one night, with no restart.

Also, 122 of the 583 conversations were never read: the page showed no turn (`step: turns`) and the log did not say why.

## Decision

1. **At most three pages of the assistant are open at once** (`MAX_OPEN_PAGES`), whatever an answer asks. The conversations of an answer are opened as pages close, and the whole answer within 40 minutes (Geminarr forgets what it asked for after an hour, and a page lives 15 minutes): what is left is asked for again at the next round. Nothing more of an answer is opened once the account was signed out. The page of the list is closed before the first conversation opens, and no new list is opened while the pages of an answer are being opened.
2. **An answer may still name up to 25 conversations** (ADR 0029), since the extension takes them as slots free up. The history pace (`BACKFILLPERPASS`, `HISTORYROUNDMINUTES`) is a courtesy to the assistant, no longer a protection of the browser's memory.
3. **A conversation that shows no turn says what its page looked like**, in counts and booleans, never in words: whether the page was still the conversation's (a deleted one is sent elsewhere), how many turn elements it held, how many had a text, and whether it showed the account. Geminarr logs one line.

## Alternatives considered

- **Give the browser more memory only**: 3 GiB was given as a stopgap and held, but the number of pages was unbounded, so a longer history or a heavier conversation would find the next limit.
- **Lower `BACKFILLPERPASS` for good**: it bounds a burst, not the pages open at once, and it slows the walk when the pages are light.

## Consequences

- **Amends ADR 0029's physical bounds**: "25 windows an answer" becomes "three pages at once". The rest holds.
- A walk is slower than 25 at once and much steadier: three conversations in parallel, each read as fast as the page serves it.
- The deployment's stopgaps (`GEMINARR__READER__BACKFILLPERPASS=4`, a larger memory for the browser) are no longer needed; the memory stays at 3 GiB, which is a comfortable margin, not the protection.
