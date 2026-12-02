import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { describe, it } from 'node:test';
import vm from 'node:vm';

const ORIGIN = 'https://assistant.example';
const SOURCE = readFileSync(new URL('../../../extension/background.js', import.meta.url), 'utf8').replaceAll(
  '__ASSISTANT_ORIGIN__',
  ORIGIN,
);
// What the worker built lives in another realm: a plain copy is what is compared.
const plain = (value) => JSON.parse(JSON.stringify(value));
const flush = async () => {
  for (let i = 0; i < 5; i++) await new Promise((resolve) => setImmediate(resolve));
};

/** The worker, loaded with a stand-in for the browser: its storage, its tabs, its alarms, and the address that Geminarr's calls go to. */
async function load({
  managed = { geminarrUrl: 'https://geminarr.example/', token: 'the-token' },
  answer = () => ({ ok: true, json: async () => ({ open: [] }) }),
  alarms = {},
  openTabs = [],
  failToOpen = false,
  holdTimers = false,
  answerOpenMs = null,
} = {}) {
  const session = new Map();
  const calls = {
    delays: [],
    held: [],
    order: [],
    fetch: [],
    reloads: 0,
    created: [],
    removed: [],
    alarmsCreated: [],
    updateChecks: 0,
    cleared: [],
    queried: [],
    reloaded: [],
  };
  const listeners = {};
  let nextTab = 100;
  const chrome = {
    storage: {
      managed: { get: async () => managed },
      session: {
        get: async (keys) =>
          keys === null
            ? Object.fromEntries(session)
            : Object.fromEntries(
                [keys]
                  .flat()
                  .filter((key) => session.has(key))
                  .map((key) => [key, session.get(key)]),
              ),
        set: async (values) => Object.entries(values).forEach(([key, value]) => session.set(key, value)),
        remove: async (keys) => [keys].flat().forEach((key) => session.delete(key)),
      },
    },
    tabs: {
      create: async (options) => {
        if (failToOpen) throw new Error('refused');
        calls.created.push(options);
        return { id: nextTab++ };
      },
      remove: async (id) => {
        calls.order.push(`remove ${id}`);
        calls.removed.push(id);
      },
      query: async (filter) => {
        calls.queried.push(filter);
        return openTabs;
      },
      reload: async (id) => calls.reloaded.push(id),
    },
    windows: {
      create: async (options) => {
        if (failToOpen) throw new Error('refused');
        calls.created.push(options);
        calls.order.push(`create ${options.url.slice(ORIGIN.length)}`);
        return { tabs: [{ id: nextTab++ }] };
      },
      get: async (id) => {
        if (id === 'gone') throw new Error('No window with id');
        return { id, state: 'maximized' };
      },
    },
    browsingData: {
      remove: async (options, types) => {
        if (calls.refuse) throw new Error('refused');
        calls.cleared.push([options, types]);
      },
    },
    alarms: {
      get: async (name) => alarms[name],
      create: (name, info) => calls.alarmsCreated.push([name, info.periodInMinutes]),
      onAlarm: { addListener: (fn) => (listeners.alarm = fn) },
    },
    runtime: {
      getManifest: () => ({ version: '1.2.3' }),
      requestUpdateCheck: () => {
        calls.updateChecks++;
        return Promise.reject(new Error('throttled'));
      },
      onMessage: { addListener: (fn) => (listeners.message = fn) },
      onInstalled: { addListener: (fn) => (listeners.installed = fn) },
      onStartup: { addListener: (fn) => (listeners.startup = fn) },
      onUpdateAvailable: { addListener: (fn) => (listeners.updateAvailable = fn) },
      reload: () => calls.reloads++,
    },
  };
  chrome.tabs.onUpdated = { addListener: (fn) => (listeners.updated = fn) };
  const context = vm.createContext({
    chrome,
    fetch: async (url, init) => {
      calls.fetch.push({ url, init });
      return answer(url, init);
    },
    JSON,
    setTimeout: (fn, ms) => {
      calls.delays.push(ms);
      // A test that holds the timers decides when the pauses end.
      if (holdTimers) calls.held.push(fn);
      else setImmediate(fn);
    },
    AbortSignal,
    crypto,
    Promise,
    Date,
    Number,
    Object,
    String,
  });
  const source =
    answerOpenMs === null
      ? SOURCE
      : SOURCE.replace('const ANSWER_OPEN_MS = 40 * 60 * 1000;', `const ANSWER_OPEN_MS = ${answerOpenMs};`);
  // S1523 (code-eval), by design: this runs the extension's own file, read from this repository, in a context that holds nothing but stand-ins.
  // eslint-disable-next-line sonarjs/code-eval -- the extension's own source, in a vm context with stand-ins
  vm.runInContext(source, context); // NOSONAR
  await flush();
  return { calls, listeners, session };
}

describe('what the extension sends', () => {
  it('sends to the address of its policy only, with the token, the header of a write and its version', async () => {
    const { calls, listeners } = await load();

    listeners.message({ kind: 'state', signedIn: false }, {});
    await flush();

    assert.equal(calls.fetch.length, 1);
    assert.equal(calls.fetch[0].url, 'https://geminarr.example/api/v1/extension/push');
    assert.equal(calls.fetch[0].init.headers.authorization, 'Bearer the-token');
    assert.equal(calls.fetch[0].init.headers['x-geminarr-request'], '1');
    assert.deepEqual(JSON.parse(calls.fetch[0].init.body), { kind: 'state', signedIn: false, version: '1.2.3' });
  });

  it('sends nothing, and opens nothing, without an address and a token', async () => {
    const { calls, listeners } = await load({ managed: { geminarrUrl: 'https://geminarr.example' } });

    listeners.message({ kind: 'state', signedIn: false }, {});
    listeners.startup();
    await flush();

    assert.deepEqual([calls.fetch.length, calls.created.length], [0, 0]);
  });

  it('is not troubled by a Geminarr that refuses or does not answer', async () => {
    for (const answer of [() => ({ ok: false }), () => Promise.reject(new Error('down'))]) {
      const { calls, listeners } = await load({ answer });

      listeners.message({ kind: 'list', items: [] }, {});
      await flush();

      assert.equal(calls.created.length, 0);
    }
  });
});

describe('what the extension opens and closes', () => {
  it('opens a page in the background to read the list when a round starts, and remembers that the page is its own', async () => {
    const { calls, listeners, session } = await load();

    listeners.startup();
    await flush();

    assert.deepEqual(plain(calls.created), [{ url: `${ORIGIN}/app`, focused: false, width: 1000, height: 800 }]);
    assert.deepEqual([...session.keys()], ['workTab:100']);
  });

  it('opens the conversations that Geminarr asks for, and only ids that are ids, and closes the page of the list', async () => {
    const { calls, listeners, session } = await load({
      answer: () => ({
        ok: true,
        json: async () => ({ open: ['abc', 'has space', '../x', 'a'.repeat(65), 'def_-1'] }),
      }),
    });
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    await flush();

    assert.deepEqual(
      calls.created.map((tab) => tab.url),
      [`${ORIGIN}/app/abc`, `${ORIGIN}/app/def_-1`],
    );
    assert.deepEqual(calls.removed, [100]);
    assert.ok(!session.has('workTab:100'));
  });

  it('says in the report of a list the state of its window, and nothing when the window is gone', async () => {
    const { calls, listeners } = await load();

    listeners.message({ kind: 'list', items: [], report: { ended: 'end' } }, { tab: { id: 100, windowId: 7 } });
    await flush();
    listeners.message({ kind: 'list', items: [], report: { ended: 'end' } }, { tab: { id: 101, windowId: 'gone' } });
    await flush();

    const reports = calls.fetch.map((call) => JSON.parse(call.init.body).report);
    assert.deepEqual(reports, [
      { ended: 'end', window: 'maximized' },
      { ended: 'end', window: null },
    ]);
  });

  /** Lets the pages that were opened say that they are done, one after the other, as many times as it takes: what an answer asks for is opened as pages close. */
  async function finishThePages(calls, listeners, rounds = 60) {
    const done = new Set();
    for (let turn = 0; turn < rounds; turn++) {
      await flush();
      for (let tab = 101; tab < 101 + calls.created.length; tab++) {
        if (!done.has(tab)) {
          done.add(tab);
          listeners.message({ kind: 'done' }, { tab: { id: tab } });
        }
      }
    }
  }

  it('opens at most twenty-five conversations for one answer, whatever the answer says', async () => {
    const many = Array.from({ length: 30 }, (_, i) => `c${i}`);
    const { calls, listeners } = await load({ answer: () => ({ ok: true, json: async () => ({ open: many }) }) });
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    await finishThePages(calls, listeners);

    assert.equal(calls.created.length, 25);
  });

  it('never has more than three pages open at once: the others of the answer wait for one to close', async () => {
    const five = ['a1', 'b2', 'c3', 'd4', 'e5'];
    const { calls, listeners, session } = await load({
      answer: () => ({ ok: true, json: async () => ({ open: five }) }),
    });
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    for (let turn = 0; turn < 10; turn++) await flush();
    assert.deepEqual(
      calls.created.map((window) => window.url.slice(-2)),
      ['a1', 'b2', 'c3'],
      'three pages, the page of the list closed first',
    );
    assert.equal([...session.keys()].filter((key) => key.startsWith('workTab:')).length, 3);

    listeners.message({ kind: 'done' }, { tab: { id: 101 } });
    for (let turn = 0; turn < 10; turn++) await flush();
    assert.equal(calls.created.length, 4, 'a page closed: the fourth opens');
    assert.equal([...session.keys()].filter((key) => key.startsWith('workTab:')).length, 3);

    await finishThePages(calls, listeners);
    assert.equal(calls.created.length, 5);
  });

  it('opens no new list in the gap between two pages of an answer, when none is open for a moment', async () => {
    const { calls, listeners } = await load({
      holdTimers: true,
      answer: () => ({ ok: true, json: async () => ({ open: ['a1', 'b2'] }) }),
    });
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    for (let turn = 0; turn < 10; turn++) await flush();
    assert.equal(calls.created.length, 1, 'the first page is open, the pause before the second is held');
    // The page of the first conversation is done: no page is open, and the second is waiting for its pause to end.
    listeners.message({ kind: 'done' }, { tab: { id: 101 } });
    for (let turn = 0; turn < 5; turn++) await flush();
    calls.created.length = 0;

    listeners.startup();
    for (let turn = 0; turn < 5; turn++) await flush();

    assert.equal(calls.created.length, 0, 'a list now would be opened over the answer that is still being opened');
  });

  it('closes the page of the list before it opens the first conversation', async () => {
    const { calls, listeners } = await load({ answer: () => ({ ok: true, json: async () => ({ open: ['a1'] }) }) });
    listeners.startup();
    await flush();
    calls.order.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    for (let turn = 0; turn < 10; turn++) await flush();

    assert.deepEqual(calls.order, ['remove 100', 'create /app/a1']);
  });

  it('gives up the rest of an answer when no page closes within the time of the answer, and opens a list again afterwards', async () => {
    const { calls, listeners } = await load({
      // Long enough to open three pages, short enough to be over while the fourth waits (the poll timers fire at once here).
      answerOpenMs: 200,
      answer: () => ({ ok: true, json: async () => ({ open: ['a1', 'b2', 'c3', 'd4'] }) }),
    });
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    // Real time: the answer's 200 ms must be over for the fourth page to give up.
    await new Promise((resolve) => setTimeout(resolve, 400));
    for (let turn = 0; turn < 10; turn++) await flush();
    assert.equal(calls.created.length, 3, 'three pages, the fourth gave up');

    for (const tab of [101, 102, 103]) listeners.message({ kind: 'done' }, { tab: { id: tab } });
    for (let turn = 0; turn < 5; turn++) await flush();
    calls.created.length = 0;
    listeners.startup();
    for (let turn = 0; turn < 5; turn++) await flush();

    assert.deepEqual(
      calls.created.map((window) => window.url),
      [`${ORIGIN}/app`],
      'the guard is lifted: a list opens at the next round',
    );
  });

  it('opens nothing more of an answer once the account was signed out', async () => {
    const { calls, listeners, session } = await load({
      holdTimers: true,
      answer: () => ({ ok: true, json: async () => ({ open: ['a1', 'b2'] }) }),
    });
    listeners.startup();
    await flush();
    calls.created.length = 0;
    calls.held.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    for (let turn = 0; turn < 10; turn++) await flush();
    assert.equal(calls.created.length, 1, 'the first page is open, the pause before the second is held');

    // The operator disconnects during that pause: the cookies are deleted, and what the pages would read is refused anyway.
    // A stamp deliberately ahead of the clock: it must count as "after the answer began" however fast the test runs.
    session.set('signOutAt', Date.now() + 1000);
    listeners.message({ kind: 'done' }, { tab: { id: 101 } });
    for (const release of calls.held.splice(0)) release();
    for (let turn = 0; turn < 10; turn++) await flush();

    assert.equal(calls.created.length, 1, 'the second page is not opened for a session that was ended');
  });

  it('opens the pages of one answer one after the other, with a pause of one to four seconds between two', async () => {
    const { calls, listeners } = await load({
      answer: () => ({ ok: true, json: async () => ({ open: ['a1', 'b2', 'c3'] }) }),
    });
    listeners.startup();
    await flush();
    calls.created.length = 0;
    calls.delays.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    for (let turn = 0; turn < 5; turn++) await flush();

    assert.equal(calls.created.length, 3);
    const pauses = calls.delays.filter((ms) => ms >= 1000 && ms < 4000);
    assert.equal(pauses.length, 2, 'one pause between two pages, none before the first');
  });

  it('reads a conversation in a window of its own that is not focused, and the list in a tab that is not active', async () => {
    const { calls, listeners, session } = await load({
      answer: () => ({ ok: true, json: async () => ({ open: ['abc'] }) }),
    });
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    for (let turn = 0; turn < 5; turn++) await flush();

    const [conversation] = plain(calls.created);
    assert.equal(conversation.url, `${ORIGIN}/app/abc`);
    assert.equal(conversation.focused, false);
    assert.equal(conversation.active, undefined, 'a window, not a tab that a person is looking at');
    assert.ok(
      [...session.keys()].some((key) => key.startsWith('workTab:')),
      'it is one of the pages of this extension itself, read and closed',
    );
  });

  it('opens nothing, and still closes its page, when the answer asks for nothing', async () => {
    const { calls, listeners } = await load({ answer: () => ({ ok: true, json: async () => ({}) }) });
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    await flush();

    assert.deepEqual([calls.created.length, calls.removed], [0, [100]]);
  });

  it('opens nothing and still closes its page when the answer is not what Geminarr says', async () => {
    for (const answer of [
      () => ({ ok: true, json: async () => ({ open: 'abc' }) }),
      () => ({ ok: true, json: async () => Promise.reject(new Error('not json')) }),
    ]) {
      const { calls, listeners } = await load({ answer });
      listeners.startup();
      await flush();
      calls.created.length = 0;

      listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
      await flush();

      assert.deepEqual([calls.created.length, calls.removed], [0, [100]]);
    }
  });

  it('closes the page of a conversation that gives up without telling Geminarr anything', async () => {
    const { calls, listeners } = await load();
    listeners.startup();
    await flush();

    listeners.message({ kind: 'giveup' }, { tab: { id: 100 } });
    await flush();

    assert.deepEqual([calls.fetch.length, calls.removed], [0, [100]]);
  });

  it('does not start a round while the last one is still reading', async () => {
    const { calls, listeners } = await load();

    listeners.startup();
    await flush();
    listeners.startup();
    listeners.startup();
    await flush();

    assert.equal(calls.created.length, 1);
  });

  it('closes a page that it opened once it has said what it had to say, whatever it said', async () => {
    for (const message of [
      { kind: 'conversation', id: 'abc', turns: [] },
      { kind: 'state', signedIn: false },
      { kind: 'broken', step: 'page' },
    ]) {
      const { calls, listeners } = await load();
      listeners.startup();
      await flush();

      listeners.message(message, { tab: { id: 100 } });
      await flush();

      assert.deepEqual(calls.removed, [100], message.kind);
    }
  });

  it('leaves alone the page that a person opened', async () => {
    const { calls, listeners } = await load();

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 7 } });
    await flush();

    assert.equal(calls.fetch.length, 1, 'what it read is still handed over');
    assert.deepEqual(calls.removed, []);
  });

  it('closes a page that has not answered in fifteen minutes, and keeps the others', async () => {
    const { calls, listeners, session } = await load();
    session.set('workTab:7', Date.now() - 16 * 60 * 1000);
    session.set('workTab:8', Date.now() - 14 * 60 * 1000);
    session.set('somethingElse', 0);

    listeners.alarm({ name: 'sweep' });
    await flush();

    assert.deepEqual(calls.removed, [7]);
    assert.deepEqual([...session.keys()].sort(), ['somethingElse', 'workTab:8']);
  });

  it('loads itself again as soon as a new version is there: the browser would wait for it to be idle, and it never is', async () => {
    const { calls, listeners } = await load();

    listeners.updateAvailable({ version: '9.9.9' });
    await flush();

    assert.equal(calls.reloads, 1);
  });

  it('waits for the pages it is reading before it loads its new version, and opens no new list meanwhile', async () => {
    const { calls, listeners } = await load();
    listeners.startup();
    await flush();
    calls.created.length = 0;

    listeners.updateAvailable({ version: '9.9.9' });
    await flush();
    assert.equal(calls.reloads, 0, 'a reload would forget the page of the list, which could then not be closed');
    listeners.alarm({ name: 'hello' });
    listeners.startup();
    await flush();
    assert.deepEqual(calls.created, [], 'no new round while the new version waits');

    listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    await flush();
    assert.equal(calls.reloads, 1, 'the page of the list is done and closed');
  });

  it('asks the browser for a new version of itself, and is not troubled by an answer that says no', async () => {
    const { calls, listeners } = await load();

    listeners.alarm({ name: 'update' });
    await flush();

    assert.equal(calls.updateChecks, 1);
  });
});

describe('a conversation that Geminarr holds whole', () => {
  const json = (body) => ({ ok: true, json: async () => body });
  const bodyOf = (init) => JSON.parse(init.body);
  const turns = [
    { role: 'user', text: 'a' },
    { role: 'assistant', text: 'b' },
  ];

  /** The extension has asked for the list, and Geminarr answered with two conversations of which the first can be read from its end. */
  async function listed(answerToPart) {
    const context = await load({
      answer: (url, init) => {
        const body = bodyOf(init);
        if (body.kind === 'list') return json({ open: ['abc', 'def'], anchored: ['abc'] });
        if (body.kind === 'conversation') return json(answerToPart(body));
        return json({});
      },
    });
    context.listeners.startup();
    await flush();
    context.listeners.message({ kind: 'list', items: [] }, { tab: { id: 100 } });
    for (let turn = 0; turn < 5; turn++) await flush();
    return context;
  }

  const ask = async (listeners, kind, tab, message = {}) => {
    let answer;
    listeners.message({ kind, ...message }, { tab }, (value) => (answer = value));
    for (let turn = 0; turn < 3; turn++) await flush();
    return answer;
  };

  it('lets the page of the conversation that is anchored read its end, and no other page', async () => {
    const { listeners } = await listed(() => ({}));

    // The list was tab 100, the two conversations were windows (tabs 101 and 102).
    assert.equal(await ask(listeners, 'probe?', { id: 101 }), true);
    assert.equal(await ask(listeners, 'probe?', { id: 102 }), false);
    assert.equal(await ask(listeners, 'probe?', { id: 7 }), false);
  });

  it('hands over the end of a conversation to Geminarr, with the mark that it is a part, and says whether it took it', async () => {
    const taken = await listed(() => ({ accepted: true }));
    const answer = await ask(taken.listeners, 'part', { id: 101 }, { id: 'abc', title: 'T', turns });
    assert.deepEqual(plain(answer), { taken: true });
    const sent = taken.calls.fetch.map((call) => bodyOf(call.init)).find((body) => body.kind === 'conversation');
    assert.deepEqual([sent.id, sent.complete, sent.turns], ['abc', false, turns]);

    const refused = await listed(() => ({ more: true }));
    const refusal = await ask(refused.listeners, 'part', { id: 101 }, { id: 'abc', title: 'T', turns });
    assert.deepEqual(plain(refusal), { taken: false });
  });

  it('hands over no end for a page of its own that was not marked to read the end of its conversation', async () => {
    const { calls, listeners } = await listed(() => ({}));
    const before = calls.fetch.length;

    assert.deepEqual(plain(await ask(listeners, 'part', { id: 102 }, { id: 'def', title: 'T', turns })), {
      taken: false,
    });
    assert.equal(calls.fetch.length, before);
  });

  it('hands over nothing for a page that is not its own', async () => {
    const { calls, listeners } = await listed(() => ({}));
    const before = calls.fetch.length;

    assert.deepEqual(plain(await ask(listeners, 'part', { id: 7 }, { id: 'abc', title: 'T', turns })), {
      taken: false,
    });
    assert.equal(calls.fetch.length, before);
  });

  it('hands over nothing of an end that a page read before the account was signed out', async () => {
    const { calls, listeners, session } = await listed(() => ({}));
    const before = calls.fetch.length;
    session.set('signOutAt', Date.now() + 60_000);

    assert.deepEqual(plain(await ask(listeners, 'part', { id: 101 }, { id: 'abc', title: 'T', turns })), {
      taken: false,
    });
    assert.equal(calls.fetch.length, before);
  });

  it('closes the page that says that it is done, and says nothing to Geminarr', async () => {
    const { calls, listeners } = await listed(() => ({}));
    const before = calls.fetch.length;

    listeners.message({ kind: 'done' }, { tab: { id: 101 } });
    await flush();

    assert.equal(calls.fetch.length, before);
    assert.ok(calls.removed.includes(101));
  });
});

describe('which pages are its own', () => {
  const ask = async (listeners, tab) => {
    let answer;
    const kept = listeners.message({ kind: 'mine?' }, { tab }, (value) => (answer = value));
    await flush();
    return [kept, answer];
  };

  it('says yes to a page that it opened, and no to any other, and keeps the channel open to answer', async () => {
    const { listeners } = await load();
    listeners.startup();
    await flush();

    assert.deepEqual(await ask(listeners, { id: 100 }), [true, true]);
    assert.deepEqual(await ask(listeners, { id: 7 }), [true, false]);
    assert.deepEqual(await ask(listeners, undefined), [true, false]);
  });
});

describe('what the extension does when Geminarr asks', () => {
  const answering = (body) => () => ({ ok: true, json: async () => body });

  it('says that it is there at an alarm, and looks at once when Geminarr asks for a round', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: true, signOut: false }) });

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.deepEqual(JSON.parse(calls.fetch[0].init.body), { kind: 'hello', version: '1.2.3' });
    assert.deepEqual(plain(calls.created), [{ url: `${ORIGIN}/app`, focused: false, width: 1000, height: 800 }]);
  });

  it('asks for nothing of its own accord when Geminarr asks for nothing', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: false, signOut: false }) });

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.equal(calls.created.length, 0);
  });

  it('keeps the alarm of the heartbeat, every half minute', async () => {
    const { calls } = await load();

    assert.ok(calls.alarmsCreated.some(([name, period]) => name === 'hello' && period === 0.5));
  });

  it('signs the account out by deleting the cookies of its browser, nothing else, once in a while only, and looks at what the page shows after', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: false, signOut: true }) });

    listeners.alarm({ name: 'hello' });
    await flush();
    listeners.alarm({ name: 'hello' });
    await flush();

    assert.deepEqual(plain(calls.cleared), [[{ since: 0 }, { cookies: true }]]);
    assert.ok(
      calls.fetch.some(
        (call) => JSON.parse(call.init.body).kind === 'state' && JSON.parse(call.init.body).signedIn === false,
      ),
      'it says that nobody is signed in once the cookies are gone',
    );
    assert.deepEqual(
      plain(calls.created),
      [{ url: `${ORIGIN}/app`, focused: false, width: 1000, height: 800 }],
      'a round follows, to see what the page shows',
    );
  });

  it('loads again the tabs of the assistant that a person has open, once the cookies are gone', async () => {
    const { calls, listeners } = await load({
      answer: answering({ open: [], round: false, signOut: true }),
      openTabs: [{ id: 7 }, { id: 8 }],
    });

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.deepEqual(plain(calls.queried), [{ url: `${ORIGIN}/*` }]);
    assert.deepEqual(plain(calls.reloaded), [7, 8], 'they showed the account that was signed in');
  });

  it('does not reload anything when the browser refuses to delete the cookies', async () => {
    const { calls, listeners } = await load({
      answer: answering({ open: [], round: false, signOut: true }),
      openTabs: [{ id: 7 }],
    });
    calls.refuse = true;

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.deepEqual(plain(calls.reloaded), []);
  });

  it('tells Geminarr at once when a page of the assistant that a person has open has loaded, once in a few seconds, and not for its own pages', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: true, signOut: false }) });
    const kinds = () => calls.fetch.map((call) => JSON.parse(call.init.body).kind);

    listeners.updated(5, { status: 'loading' }, { url: `${ORIGIN}/app` });
    listeners.updated(5, { status: 'complete' }, { url: 'https://elsewhere.example/app' });
    await flush();
    assert.deepEqual(kinds(), [], 'neither a page that is still loading nor another origin');

    listeners.updated(5, { status: 'complete' }, { url: `${ORIGIN}/app` });
    await flush();
    listeners.updated(5, { status: 'complete' }, { url: `${ORIGIN}/app/abc` });
    await flush();
    assert.deepEqual(kinds(), ['page'], 'the second load is too close to the first');
    assert.equal(calls.created.length, 1, 'and what Geminarr answers is acted on: a round');
  });

  it('does not tell Geminarr about a page that it opened itself', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: false, signOut: false }) });
    listeners.alarm({ name: 'sweep' });
    await listeners.startup();
    await flush();
    const opened = 100;
    calls.fetch.length = 0;

    listeners.updated(opened, { status: 'complete' }, { url: `${ORIGIN}/app` });
    await flush();

    assert.deepEqual(calls.fetch, []);
  });

  it('keeps one request open to Geminarr and does what it answers, at once, then asks again', async () => {
    let calls = 0;
    const managed = { geminarrUrl: 'https://geminarr.example/', token: 'the-token' };
    const { calls: seen, listeners } = await load({
      managed,
      answer: () => {
        calls++;
        // The third request is the last: the loop ends when the settings are gone.
        if (calls >= 3) delete managed.token;
        return {
          ok: true,
          json: async () => ({ open: [], round: false, signOut: calls === 1 }),
        };
      },
    });

    listeners.alarm({ name: 'listen' });
    for (let i = 0; i < 40 && seen.fetch.length < 3; i++) await flush();

    const kinds = seen.fetch.map((call) => JSON.parse(call.init.body).kind);
    assert.equal(kinds[0], 'listen');
    assert.deepEqual(
      plain(seen.cleared),
      [[{ since: 0 }, { cookies: true }]],
      'the sign-out it was told about was done',
    );
    assert.ok(kinds.filter((kind) => kind === 'listen').length >= 2, 'and it asks again');
  });

  it('goes on asking when a round cannot open its page', async () => {
    let calls = 0;
    const managed = { geminarrUrl: 'https://geminarr.example/', token: 'the-token' };
    const { calls: seen, listeners } = await load({
      managed,
      answer: () => {
        calls++;
        if (calls >= 3) delete managed.token;
        return { ok: true, json: async () => ({ open: [], round: true, signOut: false }) };
      },
      failToOpen: true,
    });

    listeners.alarm({ name: 'listen' });
    for (let i = 0; i < 40 && seen.fetch.length < 3; i++) await flush();

    assert.equal(seen.fetch.filter((call) => JSON.parse(call.init.body).kind === 'listen').length, 3);
  });

  it('gives every request a bound, and a longer one to the request that waits', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: false, signOut: false }) });

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.ok(calls.fetch[0].init.signal instanceof AbortSignal, 'a request that never answers is given up');
  });

  it('starts only one request that waits, whatever wakes the worker', async () => {
    const managed = { geminarrUrl: 'https://geminarr.example/', token: 'the-token' };
    const { calls, listeners } = await load({
      managed,
      answer: () => {
        // One request, then the settings are gone: if a second loop had started it would have asked too.
        delete managed.token;
        return { ok: true, json: async () => ({ open: [], round: false, signOut: false }) };
      },
    });

    listeners.alarm({ name: 'listen' });
    listeners.alarm({ name: 'listen' });
    for (let i = 0; i < 10; i++) await flush();

    assert.equal(calls.fetch.filter((call) => JSON.parse(call.init.body).kind === 'listen').length, 1);
  });

  it('does not ask without an address and a token', async () => {
    const { calls, listeners } = await load({ managed: {}, answer: answering({ open: [] }) });

    listeners.alarm({ name: 'listen' });
    await flush();

    assert.equal(calls.fetch.length, 0);
  });

  it('signs out once when the same order is answered to two requests at once', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: false, signOut: true }) });

    listeners.alarm({ name: 'hello' });
    listeners.alarm({ name: 'hello' });
    await flush();

    assert.equal(calls.cleared.length, 1);
  });

  it('does not sign out without an address and a token', async () => {
    const { calls, listeners } = await load({
      managed: {},
      answer: answering({ open: [], round: false, signOut: true }),
    });

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.equal(calls.cleared.length, 0);
  });

  it('does nothing that an answer does not say with the word true', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: 'yes', signOut: 1 }) });

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.equal(calls.created.length, 0);
  });

  it('says nothing of a sign-out that did not happen when the browser refused to delete the cookies', async () => {
    const { calls, listeners } = await load({ answer: answering({ open: [], round: false, signOut: true }) });
    calls.refuse = true;

    listeners.alarm({ name: 'hello' });
    await flush();

    assert.equal(calls.fetch.filter((call) => JSON.parse(call.init.body).kind === 'state').length, 0);
    assert.equal(calls.created.length, 0, 'and no round follows');
  });

  it('starts a round when it is installed, like when the browser starts', async () => {
    const { calls, listeners } = await load();

    listeners.installed();
    await flush();

    assert.deepEqual(plain(calls.created), [{ url: `${ORIGIN}/app`, focused: false, width: 1000, height: 800 }]);
  });

  it('hands over nothing that a page read before the account was signed out', async () => {
    const { calls, listeners, session } = await load();
    listeners.startup();
    await flush();
    session.set('signOutAt', Date.now() + 60_000);

    listeners.message({ kind: 'list', items: [{ id: 'abc', title: 'T' }] }, { tab: { id: 100 } });
    await flush();

    assert.equal(calls.fetch.length, 0, 'a round that began before the cookies were deleted is not pushed');
    assert.deepEqual(plain(calls.removed), [100], 'and its page is closed');
  });
});
