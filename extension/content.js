// Reads the page of the assistant as a person sees it: whether somebody is signed in, the list of conversations, the turns of one conversation. It sends what it read to background.js and nothing else:
// it submits no prompt, clicks nothing but the button that opens the side panel when it is closed (and the one that closes it again once the list is read, ADR 0030), scrolls the list, and reads no other page. If the page changes shape, only these selectors change, and the extension says so (kind "broken", with the step) instead of
// guessing: a page that nobody is signed in to is told by what it shows (a sign-in link), never by the absence of the sign-out one.
const SELECTORS = {
  signedIn: 'a[href*="SignOutOptions"]',
  // The label of the account button says who is signed in ("Google Account: Jane Doe (jane@example.org)"): Geminarr reads it, and it is shown to the operator only.
  accountLabel: 'a[href*="SignOutOptions"][aria-label]',
  signedOut: 'a[href*="ServiceLogin"]',
  link: 'a[href]',
  // The list of conversations, and the element that scrolls it: the page has another one (the conversation that is shown), so the one that holds the list is taken first.
  list: 'conversations-list',
  scroller: 'infinite-scroller',
  // The side panel that holds the list. Closed, the page leaves the conversations out of it, and keeps that choice for the account (seen on the real page): the extension opens it to read the list and closes it again.
  sidePanel: 'bard-sidenav',
  openSidePanel: 'button[data-test-id="side-nav-sparkle-button"]',
  closeSidePanel: '.close-sidenav-button button',
  turn: 'user-query, model-response',
  turnText: 'user-query-content, message-content',
};
// The same bound as Geminarr's (an id of a conversation is at most 64 characters): a longer one is not a conversation of this page.
const ID_IN_LINK = /\/app\/([A-Za-z0-9_-]{1,64})$/;
const SCROLL_MS = 1500;
// The list of conversations fills in a few seconds after the account shows (two to five, seen on the real page): until a first conversation shows, the list is waited for this long, and only then is an empty list believed.
const LIST_FIRST_MS = 30 * 1000;
// The end of the list is when this many scrolls in a row brought nothing: a page that brings its older conversations in batches of twenty can take several seconds for one (a list of 663 came as 403, 463, 543 or 643 when
// three looks, 4.5 s, were enough to call it the end), so the end is believed after about seventeen quiet seconds (ten looks, the pauses of the nudge included).
const LIST_STEADY_LOOKS = 10;
// After this many quiet looks, the list is nudged at each look: scrolled up by this much, and down again after a short pause. A page that brings a batch in when the end of its list shows does it again only when the end
// shows again, and scrolling to a bottom that is already the bottom shows nothing again.
const LIST_NUDGE_FROM = 2;
const LIST_NUDGE_PX = 400;
const LIST_NUDGE_MS = 250;
// The list is read for this long at most, whatever its length: the worker closes a page after fifteen minutes (TAB_LIFETIME_MS). A list that was not read to its end in that time is sent as it is, and said not to be complete.
const LIST_READ_MS = 14 * 60 * 1000;
// The most conversations that Geminarr takes in one list: what one request holds (ExtensionService.MaxPushedItems), not a bound on the history. A longer list is cut here, the most recent first, and said not to be complete:
// sent whole, it would be refused at every round.
const MAX_ITEMS = 20_000;
const STABLE_ROUNDS = 6;
// A conversation is read from its end to its beginning, a window at a time: each step is this share of the height of the screen (the windows overlap), the page gets this long to show what it brings in, and the top must stay
// the top for a few looks. There is no bound on the length of a conversation, which is only text: a read is bounded by its time (the tab lives fifteen minutes), and by a page that stops answering the scroll.
const CHAT_STEP = 0.7;
const CHAT_SCROLL_MS = 300;
const CHAT_STEADY_LOOKS = 3;
const CHAT_STUCK_LOOKS = 5;
const CHAT_READ_MS = 14 * 60 * 1000;
// The end of a conversation that is read when Geminarr holds the rest: this many turns, enough for the last three that were sent (the anchor) and the ones that came after.
const END_TURNS = 10;
const POLL_MS = 500;
const MAX_POLLS = 40;
// The page takes time to say who is signed in: it is asked about for up to 30 seconds, and a sign-in link must have been there for 5 before it is believed.
const MAX_PAGE_POLLS = 60;
const SIGNED_OUT_POLLS = 10;

// At most this many labels are sent: the page links its account button more than once, and Geminarr takes no more than this many.
const MAX_LABELS = 4;

const wait = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
// The worker may have been restarted or the extension reloaded: a message that finds nobody is a read that is lost, not an error on the page.
const send = (message) => chrome.runtime.sendMessage(message).catch(() => {});

function accountLabels() {
  return [...document.querySelectorAll(SELECTORS.accountLabel)]
    .map((element) => element.getAttribute('aria-label') ?? '')
    .filter(Boolean)
    .slice(0, MAX_LABELS);
}

function conversationLinks() {
  return [...document.querySelectorAll(SELECTORS.link)]
    .map((link) => ({ link, match: ID_IN_LINK.exec(link.getAttribute('href') ?? '') }))
    .filter(({ match }) => match);
}

/** "in", "out" or "unknown": what the page shows after it had the time to show it. */
async function whoIsSignedIn() {
  for (let i = 0; i < MAX_PAGE_POLLS; i++) {
    if (document.querySelector(SELECTORS.signedIn)) return 'in';
    if (i >= SIGNED_OUT_POLLS && document.querySelector(SELECTORS.signedOut)) return 'out';
    await wait(POLL_MS); // NOSONAR S9382: a poll: each look at the page waits for the page to change
  }
  return 'unknown';
}

/** The element that scrolls the list of conversations: the one around the list, or inside it, or the first of the page. */
function scrollerOfTheList() {
  const list = document.querySelector(SELECTORS.list);
  return (
    list?.closest(SELECTORS.scroller) ??
    list?.querySelector(SELECTORS.scroller) ??
    document.querySelector(SELECTORS.scroller)
  );
}

/**
 * Opens the side panel when it is closed, and says how it was found: `open`, `opened` (this extension opened it, and closes it again once the list is read: the choice of the person is kept), `closed` (closed, and
 * no button to open it) or `missing` (no panel at all): the last two are a page that is not what this knows. The panel and its button are drawn a little after the account: they are asked for as long as it was. The
 * buttons are not inside the panel on the real page (the one that opens it is in the header): they are looked for by attributes that only they carry.
 */
async function openSidePanel() {
  for (let i = 0; i < MAX_PAGE_POLLS; i++) {
    const panel = document.querySelector(SELECTORS.sidePanel);
    if (panel && !panel.classList.contains('collapsed')) return 'open';
    const button = panel ? document.querySelector(SELECTORS.openSidePanel) : null;
    if (button) {
      button.click();
      return 'opened';
    }
    await wait(POLL_MS); // NOSONAR S9382: a poll: each look at the page waits for the page to change
  }
  return document.querySelector(SELECTORS.sidePanel) ? 'closed' : 'missing';
}

function closeSidePanel() {
  document.querySelector(SELECTORS.closeSidePanel)?.click();
}

/** The list that scrolls, or nothing: it shows a little after the account does (seen on the real page), so it is asked for as long as the account was. */
async function listThatScrolls() {
  for (let i = 0; i < MAX_PAGE_POLLS; i++) {
    const found = scrollerOfTheList();
    if (found) return found;
    await wait(POLL_MS); // NOSONAR S9382: a poll: each look at the page waits for the page to change
  }
  return null;
}

/**
 * Scrolls the list to its end and says how it went. The element that scrolls is scrolled to its bottom and the last conversation is brought into view: the page brings in the older ones when the end of the list is shown,
 * whichever of its elements scrolls. `report` says, without a word of what the page shows, how long the first conversation took, how many scrolls, why the reading stopped (`end`: the list stopped growing; `time`: it was
 * still growing when the time ran out; `empty`: no conversation showed), and whether the page was shown: what Geminarr logs, so that a list that comes back empty says why.
 */
async function scrollToTheEnd(scroller, panel) {
  const report = {
    panel,
    firstAfterMs: null,
    scrolls: 0,
    ended: 'end',
    visibility: document.visibilityState ?? null,
    width: typeof innerWidth === 'number' ? innerWidth : null,
  };
  let spent = 0;
  while (conversationLinks().length === 0 && spent < LIST_FIRST_MS) {
    await wait(POLL_MS); // NOSONAR S9382: a poll: each look at the list waits for the list to grow
    spent += POLL_MS;
  }
  if (conversationLinks().length === 0) return { ...report, ended: 'empty' };
  report.firstAfterMs = spent;
  for (let steady = 0; steady < LIST_STEADY_LOOKS;) {
    if (spent >= LIST_READ_MS) return { ...report, ended: 'time' };
    const links = conversationLinks();
    // The panel may have been drawn again since it was opened: the element that scrolls the list is asked for again.
    const target = scrollerOfTheList() ?? scroller;
    if (steady >= LIST_NUDGE_FROM) {
      target.scrollTop = Math.max(0, target.scrollHeight - LIST_NUDGE_PX);
      await wait(LIST_NUDGE_MS); // NOSONAR S9382: the scroll is paced: each step waits for the page to load what it scrolled to
      spent += LIST_NUDGE_MS;
    }
    target.scrollTop = target.scrollHeight;
    links.at(-1)?.link.scrollIntoView?.({ block: 'end' });
    report.scrolls++;
    await wait(SCROLL_MS); // NOSONAR S9382: the scroll is paced: each step waits for the page to load what it scrolled to
    spent += SCROLL_MS;
    steady = conversationLinks().length === links.length ? steady + 1 : 0;
  }
  return report;
}

async function readList() {
  const who = await whoIsSignedIn();
  // One word per page: a page that nobody is signed in to says so and has no list; a page of an account sends its list, which says as much; a page that is neither is not what this knows.
  if (who === 'unknown') return send({ kind: 'broken', step: 'page' });
  if (who === 'out') return send({ kind: 'state', signedIn: false });
  const panel = await openSidePanel();
  let read;
  try {
    read = await readTheOpenList(panel);
  } finally {
    // Read or not: the panel is closed again if this extension opened it, whatever happened (closing it takes the conversations out of the page, so it comes after the read).
    if (panel === 'opened') closeSidePanel();
  }
  return send(read);
}

/** What the list of an open panel holds, as a message: the list, or the word that the page has no list to scroll. */
async function readTheOpenList(panel) {
  const scroller = await listThatScrolls();
  if (!scroller) return { kind: 'broken', step: 'list' };
  // The whole list is sent, up to what Geminarr takes: a list that was still growing when the time ran out, or that was cut, is not the whole history, and Geminarr is told which it is.
  const report = await scrollToTheEnd(scroller, panel);
  const items = conversationLinks().map(({ link, match }) => ({ id: match[1], title: (link.innerText ?? '').trim() }));
  // The same conversation can be linked twice on a page: the first place is its place.
  const seen = new Set();
  const unique = items.filter((item) => !seen.has(item.id) && seen.add(item.id));
  return {
    kind: 'list',
    items: unique.slice(0, MAX_ITEMS),
    complete: report.ended !== 'time' && unique.length <= MAX_ITEMS,
    labels: accountLabels(),
    report,
  };
}

// What the page says to a screen reader only (the label "You said", a summary of the message): it is not what was said, and it would come first in the text of a turn.
const SCREEN_READER_ONLY = /visually-hidden|sr-only/;

/** The text of an element as a person sees it: what the page shows to a screen reader only is left out (it is hidden for the length of the read, and shown again). */
function visibleText(element) {
  const hidden = [...element.querySelectorAll('*')].filter((node) =>
    SCREEN_READER_ONLY.test(node.getAttribute('class') ?? ''),
  );
  const before = hidden.map((node) => node.style.display);
  for (const node of hidden) node.style.setProperty('display', 'none');
  try {
    return element.innerText.trim();
  } finally {
    hidden.forEach((node, index) => node.style.setProperty('display', before[index]));
  }
}

function readTurns() {
  return [...document.querySelectorAll(SELECTORS.turn)]
    .map((element) => ({
      role: element.tagName === 'USER-QUERY' ? 'user' : 'assistant',
      text: visibleText(element.querySelector(SELECTORS.turnText) ?? element),
    }))
    .filter((turn) => turn.text);
}

const sameTurn = (a, b) => a.role === b.role && a.text === b.text;

/** The turns that the page showed earlier in the conversation, put before the ones that were already read: the two windows overlap by the turns that both showed. */
function joinEarlier(earlier, later) {
  const most = Math.min(earlier.length, later.length);
  for (let overlap = most; overlap > 0; overlap--) {
    if (earlier.slice(-overlap).every((turn, index) => sameTurn(turn, later[index])))
      return [...earlier.slice(0, -overlap), ...later];
  }
  return [...earlier, ...later];
}

/** The element that scrolls the conversation: the first ancestor of a turn that has more to show than its height. */
function chatScroller() {
  for (let node = document.querySelector(SELECTORS.turn)?.parentElement; node; node = node.parentElement) {
    if (
      node.scrollHeight > node.clientHeight + 1 &&
      /auto|scroll/.test(document.defaultView.getComputedStyle(node).overflowY)
    )
      return node;
  }
  return null;
}

/**
 * The page keeps in the document only the turns near the screen, and brings the older ones in as the conversation is scrolled up: what is shown when the page has loaded is the end of the conversation.
 * It is read from the end towards the beginning, a window at a time (each overlapping the last). It stops when the beginning was reached (`top`), or as soon as `wanted` turns are held (only the end was asked for).
 * `have` is what a previous call read (it goes on from there). Gives nothing (null) when the page stopped following the scroll, or the time of the read was over: a conversation that was not read to where it was
 * asked for is never handed over as if it were whole.
 */
async function readFromEnd({ wanted = Infinity, have = null } = {}) {
  let turns = have ? joinEarlier(readTurns(), have) : readTurns();
  const scroller = chatScroller();
  // Nothing scrolls: what is shown is the whole of the conversation.
  if (!scroller) return { turns, top: true };
  let steady = 0;
  let stuck = 0;
  const until = Date.now() + CHAT_READ_MS;
  while (turns.length < wanted && Date.now() < until) {
    const height = scroller.scrollHeight;
    const before = scroller.scrollTop;
    scroller.scrollTop = Math.max(0, before - Math.floor(scroller.clientHeight * CHAT_STEP));
    await wait(CHAT_SCROLL_MS);
    turns = joinEarlier(readTurns(), turns);
    // At the top, older turns may still come in: the end is a top that stays the top for a few looks.
    steady = scroller.scrollTop === 0 && scroller.scrollHeight === height ? steady + 1 : 0;
    if (steady >= CHAT_STEADY_LOOKS) return { turns, top: true };
    // A page that does not follow the scroll (it is not where the position goes up) is not a long conversation: it is given up.
    stuck = before > 0 && scroller.scrollTop === before ? stuck + 1 : 0;
    if (stuck >= CHAT_STUCK_LOOKS) return null;
  }
  return turns.length >= wanted ? { turns, top: false } : null;
}

/**
 * Hands a conversation over. When Geminarr holds it already, its end is enough: the last turns are sent as a part, and Geminarr says whether they join what it holds (then the page is done) or not (an answer was
 * regenerated, a turn was removed): then the whole conversation is read and sent. A conversation that Geminarr does not hold is read whole.
 */
async function handOver(id) {
  const title = document.title;
  let read = null;
  if (await chrome.runtime.sendMessage({ kind: 'probe?' }).catch(() => false)) {
    read = await readFromEnd({ wanted: END_TURNS });
    if (read && !read.top) {
      const answer = await send({ kind: 'part', id, title, turns: read.turns });
      if (answer?.taken) return send({ kind: 'done' });
    }
  }

  // From where the end was read, so that nothing is read twice; the beginning could not be reached: nothing is handed over, and Geminarr is told (it marks the conversation and does not ask again for some hours).
  const whole = read?.top ? read : await readFromEnd({ have: read?.turns ?? null });
  return whole ? send({ kind: 'conversation', id, title, turns: whole.turns }) : send({ kind: 'unfinished', id });
}

/**
 * What a page that shows no turn looks like, without a word of what it says: whether it is still the page of the conversation (a deleted or unreachable one is sent elsewhere), how many turn elements it holds, how many of them
 * hold a text, and whether it shows the account. Counts and booleans, so that Geminarr can log why a conversation could not be read.
 */
function pageFacts(id) {
  const here = ID_IN_LINK.exec(location.pathname);
  return {
    moved: here?.[1] !== id,
    elements: document.querySelectorAll(SELECTORS.turn).length,
    turns: readTurns().length,
    signedIn: Boolean(document.querySelector(SELECTORS.signedIn)),
  };
}

// A conversation is read when what it shows has stopped changing: the page fills in as it loads (a partial answer is never handed over).
async function readConversation(id) {
  let last = '';
  let stable = 0;
  for (let i = 0; i < MAX_POLLS; i++) {
    await wait(POLL_MS);
    const turns = readTurns();
    const snapshot = JSON.stringify(turns);
    stable = turns.length > 0 && snapshot === last ? stable + 1 : 0;
    last = snapshot;
    if (stable >= STABLE_ROUNDS) return handOver(id);
  }
  // One that shows nothing is a conversation with nothing to read (or, if several do, a page that changed: Geminarr counts); one that never stops changing is read at the next round, and its page is closed now.
  return send(last === '[]' ? { kind: 'broken', step: 'turns', id, facts: pageFacts(id) } : { kind: 'giveup' });
}

/**
 * A page of this extension takes no input: whatever window it is in and whichever window has the focus, what a person types, pastes or drops goes nowhere. The extension never submits a prompt (rule 4), and a person at
 * the desktop (signing in) must not be able to write one by accident into a conversation that is being read. The prompt box is also let go of.
 */
function refuseInput() {
  const swallow = (event) => {
    event.preventDefault();
    event.stopImmediatePropagation();
  };
  for (const type of ['keydown', 'keypress', 'beforeinput', 'input', 'paste', 'cut', 'drop', 'compositionstart'])
    document.addEventListener(type, swallow, true);
  document.activeElement?.blur?.();
}

// Only the pages that the worker opened are read: a page that a person opened is theirs, and is neither scrolled nor read.
async function start() {
  const mine = await chrome.runtime.sendMessage({ kind: 'mine?' }).catch(() => false);
  if (!mine) return;
  refuseInput();
  const conversation = ID_IN_LINK.exec(location.pathname);
  if (conversation) await readConversation(conversation[1]);
  else if (location.pathname === '/app') await readList();
}

// A content script is not a module: it cannot await at the top level (S7785), so the start is not awaited.
void start(); // NOSONAR
