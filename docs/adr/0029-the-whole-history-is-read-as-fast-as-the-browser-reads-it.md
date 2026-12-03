# 0029 — The whole history is read, as fast as the browser reads it

- **Status**: accepted; its "25 windows an answer" bound is amended by [0031](0031-at-most-three-pages-are-open-at-once.md) (three pages at once)
- **Date**: 2026-12-01
- **Spec**: D-37 (supersedes the pace and the bounds of [0024](0024-the-history-is-walked-slowly-and-its-end-is-told-by-the-list.md); SPEC §6.3, §6.4)

## Context

The first real deployment, on an account with years of history, sent nothing. Every round of the extension came back with an empty list said to be complete. On the real page, the list of conversations is there as soon as the account shows, and its conversations come two to five seconds later. The extension scrolled once, waited a second and a half, saw nothing come and took that for the end. It read the list in a tab in the background, which is hidden and whose timers the browser slows down, so it lost that race every time. It only worked when a person had the browser's desktop open.

The same deployment showed what the conversations are for: they are the raw material of Mnemarr's memory, searched by meaning, and the maintainer wants all of them (2026-12-01). He asked that every bound of Geminarr be challenged: a bound has a reason only when something physical needs it. ADR 0024 walked the history **slowly on purpose**: ten conversations a pass, a round every fifteen minutes, a list cut at 500 conversations and 30 scrolls. A few hundred conversations took days, and a longer history was never read past its first 500.

## Decision

1. **The list is read in a window that is shown, until it is filled and until it ends.** Like a conversation (ADR 0025), the list opens in a window of its own that is not focused, never in a hidden tab. The extension waits for a first conversation, up to 30 seconds, before it believes that a list is empty. It scrolls the element that holds the list (the page has another one, for the conversation that is shown) and brings the last conversation into view. The list ends when ten scrolls in a row (about seventeen seconds, the nudge pauses included) brought nothing: the page brings the older conversations in batches of twenty and one batch can be slow, so that three looks (4.5 s), which this ADR first said, called a list of 663 the end at 403, 463, 543 or 643 (amended 2026-12-02, after reading the real list several times in production). After two quiet looks, the list is nudged at each look (scrolled up a little, then down again after a pause), since a page that brings a batch in when the end of its list shows does it again only when the end shows again.
2. **The whole list is sent, however long.** There is no count of conversations or of scrolls. The reading is bounded by its time only, 14 minutes, a little under the 15 minutes after which the worker closes a page that hangs. A list that was still growing then is sent as it is and said not to be complete. Geminarr takes up to 20 000 conversations in a list, which is what one request holds, not a bound on the history.
3. **The history is walked as fast as the browser reads it.** An answer asks for up to 25 conversations, the recent ones first and then the history (`BackfillPerPass`, 20 by default, 25 at most). While the last list asked for conversations of the history that were never read, the next round comes after `HistoryRoundMinutes` (1) instead of `RoundMinutes` (15). The extension opens no list while a page of its own is still open, so a round comes as soon as the last conversations were read. Once every conversation of the list is known, the usual pace comes back. The pass takes the whole list, no longer its first 540.
4. **The bounds that stay are physical, and each says so.**
   - **25 windows for an answer**: each is a page of the browser, which has the memory for a few at once.
   - **2 000 000 characters for a conversation**: the body of a request (8 MB) in a container with little memory. A turn is no longer bounded on its own, since a long turn is cut further on and must not get the whole conversation refused.
   - **The time of a reading.**
   - **The pause of one to four seconds** between two windows, and a single list at a time.
5. **Each list says how it was read.** The extension sends a report with each list:
   - how long the first conversation took;
   - how many scrolls;
   - why the reading stopped (`end`, `time` or `empty`);
   - whether the page was shown, and how wide it was.

   Geminarr writes it in its log, words of its own and numbers only, never a title or an id. A list that comes back empty says why.

## Alternatives considered

- **Keep the slow pace and raise the bounds a little**: a long history would still take weeks, for a pace that a person reading their own history would not keep either. The guard against a block is Geminarr's own (`rate-limited`, a pause of hours), not the pace.
- **Read the list in a hidden tab with longer waits**: the page fills it late and the browser slows the timers of a hidden page, so the reading becomes a guess about delays. A shown window is what a person has.
- **An import of an export of the account**: refused by [0027](0027-any-account-may-be-signed-in-and-there-is-no-import.md).

## Consequences

- **Supersedes the pace and the bounds of ADR 0024.** No longer true: "slowly, on purpose", "30 scrolls at most, 500 conversations at most", "a few hundred conversations take days", and "the window of the list is 500 conversations". The rest holds: backfill is a mode of the same pass, no flag says that it is done, and the list says whether it ends there.
- A long history on a main account comes in hours, not weeks: some 25 conversations a round, a round as soon as the last one was read.
- If the provider asks for a verification, the reader stops by itself (`rate-limited`, §6.4), and the operator can slow the walk down with `GEMINARR__READER__BACKFILLPERPASS` or `GEMINARR__EXTENSION__HISTORYROUNDMINUTES`.
- Every window shows on the browser's desktop for as long as it is read, as the conversations already did.
