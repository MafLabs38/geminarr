# 0030 — The reader opens the side panel it needs, and the browser takes its new versions

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-01
- **Spec**: D-38 (amends [0022](0022-the-reader-is-an-extension-in-the-browser-a-person-signed-in-to.md) and [0029](0029-the-whole-history-is-read-as-fast-as-the-browser-reads-it.md))

## Context

After ADR 0029, the first real deployment still sent no conversation. Two causes were found, both in the browser and not in Geminarr.

- **The extension never changed version.** The browser of the deployment still ran the version it had installed eleven days before, through two releases. Chrome takes the `update_url` of the policy to install a forced extension. To look for a new version, it takes the `update_url` of the extension's own manifest, and ours has none (the address of Geminarr is a setting of the deployment). The browser answered "no update" without asking Geminarr. And when it did download a new version, it would apply it only once the extension was idle. Ours never is: it keeps a request open to Geminarr for orders.
- **The side panel of the page can be closed.** When a person closes it, the account keeps that choice for every new window, and the page then leaves the conversations out of the panel entirely: there is nothing to read. A sandbox account with its panel open never showed it.

## Decision

1. **The policy says that its update URL is also the one for updates**: `"override_update_url": true` next to `update_url` in `ExtensionSettings` (the example policy, `DEPLOYMENT.md`).
2. **The extension loads itself again as soon as a new version is downloaded and no page of its own is being read** (`runtime.onUpdateAvailable`, then `runtime.reload` once its windows are closed: a reload forgets the windows it opened, which could then not be closed). No new list is opened while the new version waits. It also asks for a check every hour, as before. A release of Geminarr therefore reaches the browser within the hour, without a restart.
3. **The reader opens the side panel when it is closed, and closes it again once the list is read.** This is the one click of the extension besides the scroll of the list. It changes the person's choice only for the length of a reading.
   - It clicks the button that opens the panel and the one that closes it. It finds them by attributes that only they carry and that do not depend on the language of the page (they are not inside the panel on the real page), and waits for the panel and its button to be drawn.
   - It closes the panel again whatever ends the reading: a list, or a page with no list to scroll.
   - It never clicks anything that writes, sends or deletes.
   - Each list says how the panel was found (`open`, `opened`, `closed` when there was no button, `missing` when there was no panel) and the state of its window (`maximized`, `minimized`…). Geminarr logs both.

## Alternatives considered

- **Read the chat search page instead of the panel**: it shows the conversations whatever the panel. But it is an overlay whose items mix an icon and a relative date ("1 wk") with the title, so the title would change every week and every conversation would be read again. Its pages past the first are unknown.
- **Leave the panel open**: it would change for good how the person's account looks on every device, for a reader they never see.
- **A version in the manifest's `update_url`**: the address of Geminarr differs per deployment, and the package is signed once for all of them.
- **Restart the browser at every release**: it restarts the session of the account, and a restart did not apply the update either.

## Consequences

- **Amends SECURITY.md's "clicks nothing" and ADR 0024's "the scroll of the list is the one place where the extension acts on the page"**: the extension clicks the two buttons of the side panel, and nothing else.
- **How it reads with rule 4 of `CLAUDE.md` ("never writes to the assistant")**: the panel is how the page is shown, not a conversation or a setting of what the assistant does. The assistant keeps it for the account (neither a cookie nor the browser's storage holds it), so a reading changes it and changes it back. If the reading stops in the middle (the page hangs, the browser stops), the panel can stay open until the person closes it again.
- **A deployment adds `override_update_url: true` to its policy once.** Until then, the extension it runs stays at the version it first installed (the runbook says how to tell).
- **The first version with the reload is applied by one restart of the browser**, since the version running before it lacks the listener. Every later one applies itself.
- If the page changes its buttons, the panel stays closed and each list says `panel closed`: the log names the step that broke.
