import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/problem';
import type { AgentUiState, ThreadMessage } from '../api/types';
import { recordings, stateOf } from '../testing/recordings';
import { toAgentEvent, type AgentEvent, type AgentRequest } from '../transport/AgentTransport';
import type { Kept } from './drafts';
import { ChatSession, toHistory, toItems } from './chatSession.svelte';

const at = '2026-12-24T10:00:00Z';
const stored: ThreadMessage[] = [
  { role: 'user', id: 'u1', createdAt: at, text: 'Make a deck', uploads: ['f1'] },
  { role: 'assistant', id: 'a0', createdAt: at, text: 'Rewound', toolCalls: [], isDetached: true },
  { role: 'assistant', id: 'a1', createdAt: at, text: '', toolCalls: [{ id: 'c1', name: 'build_from_outline', arguments: '{}' }] },
  { role: 'interaction', id: 'i1', createdAt: at, interactionId: 'x', kind: 'outlineReview', title: 'Build this outline?', status: 'resolved', response: '{"approved":true,"editedArgs":{}}' },
  { role: 'tool', id: 't1', createdAt: at, toolCallId: 'c1', result: '{"slides":[1,2]}' },
  { role: 'assistant', id: 'a2', createdAt: at, text: 'Done.', toolCalls: [] },
];

describe('a stored conversation', () => {
  it('is shown without what was rewound', () => {
    expect(toItems(stored)).toEqual([
      { kind: 'user', id: 'u1', text: 'Make a deck', uploads: ['f1'] },
      { kind: 'tool', id: 'c1', call: { id: 'c1', name: 'build_from_outline', args: '{}', result: '{"slides":[1,2]}', isError: false } },
      { kind: 'answer', id: 'i1', title: 'Build this outline?', answer: 'You approved this with your changes.' },
      { kind: 'text', id: 'a2', text: 'Done.' },
    ]);
  });

  it('is named in full with the next request', () => {
    expect(toHistory(stored).map((message) => message.id)).toEqual(['u1', 'a1', 't1', 'a2']);
  });

  it.each([
    [{ kind: 'approval', response: '{"approved":false,"comment":"Too long"}' }, 'You declined this. “Too long”'],
    [{ kind: 'approval', status: 'cancelled' }, 'You cancelled this.'],
    [{ kind: 'approval', status: 'cancelled', isExpired: true }, 'Nobody answered in time.'],
    [{ kind: 'choice', response: '{"choice":"board"}' }, 'You chose “board”.'],
    [{ kind: 'input', response: '{"speaker":"Ada","handout":true}' }, 'Ada, yes'],
    [{ kind: 'signOff', response: '{"by":[1]}' }, 'You answered this.'],
  ])('says the answer %j in words', (changes, words) => {
    const item = { role: 'interaction', id: 'i', createdAt: at, interactionId: 'x', title: 'T', status: 'resolved', ...changes } as ThreadMessage;
    expect(toItems([item])).toMatchObject([{ answer: words }]);
  });
});

it('a choice is told in the words of its button', () => {
  const ask = (args: string): ThreadMessage[] => [
    { role: 'assistant', id: 'a', createdAt: at, text: '', toolCalls: [{ id: 'c', name: 'ask_user', arguments: args }] },
    { role: 'interaction', id: 'i', createdAt: at, interactionId: 'x', kind: 'choice', title: 'T', status: 'resolved', response: '{"choice":"board"}', toolCallId: 'c' },
  ];
  const answer = (args: string) => toItems(ask(args)).find((item) => item.kind === 'answer')?.answer;
  expect(answer('{"options":[{"id":"team","label":"The team"},{"id":"board","label":"The board"}]}')).toBe('You chose “The board”.');
  expect(answer('{"options":[{"id":"team","label":"The team"}]}')).toBe('You chose “board”.');
  expect(answer('{"options":7}')).toBe('You chose “board”.');
  expect(answer('{"opt')).toBe('You chose “board”.');
});

function setUp(segments: AgentEvent[][], fail?: unknown, storage: Kept | null = null) {
  const store = { current: null as AgentUiState | null, snapshot: vi.fn(), patch: vi.fn(), reload: vi.fn() };
  const requests: AgentRequest[] = [];
  const api = {
    threads: vi.fn(() => Promise.resolve([])),
    createThread: vi.fn(() => Promise.resolve({ id: 'new', createdAt: at, updatedAt: at, messageCount: 0 })),
    thread: vi.fn((_: string, id: string) => Promise.resolve({ thread: { id, createdAt: at, updatedAt: at, messageCount: 0 }, messages: stored, files: [{ id: 'f1', name: 'notes.txt' }] })),
    cancelRun: vi.fn(() => Promise.resolve()),
    deleteUpload: vi.fn(() => Promise.resolve()),
  };
  let id = 0;
  const chat = new ChatSession(
    'w',
    api,
    store,
    () =>
      Promise.resolve({
        run: (request, onEvent) => {
          requests.push(request);
          segments.shift()?.forEach(onEvent);
          return fail === undefined ? Promise.resolve() : Promise.reject(fail);
        },
      }),
    () => ({ selection: ['slide:256/shape:2'] }),
    () => 'id' + ++id,
    storage,
  );
  return { chat, api, store, requests };
}

/** The storage of a tab. */
function tab() {
  const all = new Map<string, string>();
  return { all, getItem: (key: string) => all.get(key) ?? null, setItem: (key: string, value: string) => void all.set(key, value), removeItem: (key: string) => void all.delete(key) };
}

describe('ChatSession', () => {
  it('keeps a refused message and what was written after it', async () => {
    const { chat } = setUp([[]], new ApiError('Busy', { status: 409 }));
    await chat.open();
    chat.draft = 'First';
    chat.attachments = [{ id: 'f1', name: 'one.md' } as (typeof chat.attachments)[number]];
    const sent = chat.send();
    chat.draft = 'Second';
    chat.attachments = [{ id: 'f2', name: 'two.md' } as (typeof chat.attachments)[number]];
    await sent;
    expect(chat.draft).toBe('First\nSecond');
    expect(chat.attachments.map((file) => file.id)).toEqual(['f1', 'f2']);
  });

  it('has what was written and not sent when the page is loaded again', async () => {
    const storage = tab();
    const file = { id: 'f1', name: 'one.md' } as ChatSession['attachments'][number];
    const before = setUp([], undefined, storage).chat;
    before.draft = 'Half a thought';
    before.attachments = [file];
    const { chat } = setUp([[{ type: 'started' }, { type: 'finished', outcome: 'success' }]], undefined, storage);
    expect(chat.draft).toBe('Half a thought');
    expect(chat.attachments).toEqual([file]);
    await chat.send();
    expect(storage.all.size).toBe(0);
  });

  it('keeps a message that nobody took, also for a page that comes before the answer', async () => {
    const storage = tab();
    const { chat } = setUp([], new ApiError('Busy', { status: 409 }), storage);
    chat.draft = 'Hello';
    const sent = chat.send();
    expect(chat.draft).toBe('');
    expect(setUp([], undefined, storage).chat.draft).toBe('Hello');
    await sent;
    expect(setUp([], undefined, storage).chat.draft).toBe('Hello');
  });

  it('writes on when the browser keeps nothing', () => {
    const full = () => {
      throw new DOMException('full', 'QuotaExceededError');
    };
    const { chat } = setUp([], undefined, { getItem: full, setItem: full, removeItem: full });
    chat.draft = 'Hello';
    expect(chat.draft).toBe('Hello');
  });

  it('calls the files of stored messages by their names', async () => {
    const { chat } = setUp([]);
    chat.thread = 't';
    await chat.reload();
    expect(chat.names.get('f1')).toBe('notes.txt');
  });

  it('gives the place of a file back that is taken out of the message', () => {
    const { chat, api } = setUp([]);
    const file = { id: 'f1', name: 'one.md' } as ChatSession['attachments'][number];
    chat.attachments = [file];
    chat.detach(file);
    expect(chat.attachments).toEqual([]);
    expect(api.deleteUpload).toHaveBeenCalledWith('w', 'f1');
  });

  it.each([
    ['failed', 't', ['PSA4109']],
    ['failed', 'another', []],
    ['completed', 't', []],
  ])('says why the last run failed to a page that was not there (%s, conversation %s)', async (state, threadId, codes) => {
    const { chat, store } = setUp([]);
    const failure = { code: 'PSA4109', message: 'The model failed.', hint: 'Try again.' };
    store.current = stateOf(1, { run: { id: 'r1', threadId, state, failure } as AgentUiState['run'] });
    chat.thread = 't';
    await chat.reload();
    await chat.reload();
    expect(chat.items.filter((item) => item.kind === 'failure').map((item) => item.error.code)).toEqual(codes);
  });

  it('stays in the conversation of a message that was sent while the conversations were loaded', async () => {
    const { chat, api, requests } = setUp([[{ type: 'started' }, { type: 'finished', outcome: 'success' }]]);
    let answer: (threads: { id: string; createdAt: string; updatedAt: string; messageCount: number }[]) => void = () => undefined;
    api.threads.mockImplementation((() => new Promise((resolve) => (answer = resolve))) as unknown as typeof api.threads);
    const opened = chat.open();
    expect(await chat.ask('Hello')).toBe(true);
    answer([{ id: 'old', createdAt: at, updatedAt: at, messageCount: 2 }]);
    await opened;
    expect(requests[0]?.threadId).toBe('new');
    expect(chat.thread).toBe('new');
  });

  it('sends a message in a new conversation with what the person points at', async () => {
    const { chat, api, requests } = setUp([[{ type: 'started' }, { type: 'finished', outcome: 'success' }]]);
    await chat.open();
    expect(chat.isLoaded).toBe(true);
    chat.draft = ' Make a deck ';
    await chat.send();
    expect(api.createThread).toHaveBeenCalledTimes(1);
    expect(requests).toMatchObject([{ threadId: 'new', messages: [{ role: 'user', text: 'Make a deck' }], client: { selection: ['slide:256/shape:2'] } }]);
    expect(chat.draft).toBe('');
    // Then it has the messages of the server, and names them all with the next one.
    expect(chat.items).toHaveLength(4);
    chat.draft = 'More';
    await chat.send();
    expect(requests[1]?.messages.map((message) => message.id)).toEqual(['u1', 'a1', 't1', 'a2', 'id3']);
  });

  it('gives the text back when the server refuses it', async () => {
    const { chat, api } = setUp([], new ApiError('A run is going on.', { status: 409, code: 'PSA4102' }));
    const file = { id: 'f', name: 'a.png', type: 'image' as const, mediaType: 'image/png', size: 1 };
    chat.draft = 'Hello';
    chat.attachments = [file];
    await chat.send();
    expect(chat.draft).toBe('Hello');
    expect(chat.attachments).toEqual([file]);
    expect(chat.items).toMatchObject([{ kind: 'failure', error: { code: 'PSA4102' } }]);
    expect(api.thread).not.toHaveBeenCalled();
    expect(chat.isStreaming).toBe(false);
  });

  it('shows what streams in, and gives the state to the store', async () => {
    for (const segments of recordings.values()) {
      const events = segments.map((segment) => segment.map((event) => toAgentEvent(event as unknown as Record<string, unknown>)).filter((event) => event !== null));
      const { chat, api, store } = setUp([...events]);
      api.thread.mockRejectedValue(new Error('down')); // What streamed in stays on the page.
      chat.draft = 'x';
      await chat.send();
      const text = events[0] ?? [];
      expect(chat.items.filter((item) => item.kind === 'text')).toHaveLength(text.filter((event) => event.type === 'textStarted').length);
      expect(chat.items.filter((item) => item.kind === 'tool')).toHaveLength(text.filter((event) => event.type === 'toolStarted').length);
      expect(chat.items.filter((item) => item.kind === 'failure')).toHaveLength(text.filter((event) => event.type === 'failed').length);
      expect(store.snapshot).toHaveBeenCalledTimes(text.filter((event) => event.type === 'state').length);
      expect(store.patch).toHaveBeenCalledTimes(text.filter((event) => event.type === 'patch').length);
    }
  });

  it('keeps what a question says as plain text', async () => {
    const surface = { type: 'ACTIVITY_SNAPSHOT', messageId: 'q1_a2ui', activityType: 'powersharp:a2ui', replace: true, content: { surfaceId: 'q1', interactionId: 'q1', text: 'Sign it off?', messages: [] } };
    const { chat } = setUp([[{ type: 'started' }, toAgentEvent(surface)!, { type: 'finished', outcome: 'interrupt' }]]);
    chat.draft = 'x';
    await chat.send();
    expect([...chat.questionTexts]).toEqual([['q1', 'Sign it off?']]);
  });

  it('answers questions without a message', async () => {
    const { chat, requests } = setUp([[{ type: 'started' }, { type: 'finished', outcome: 'success' }]]);
    chat.thread = 't';
    await chat.open();
    expect(await chat.resume([{ interruptId: 'i', status: 'cancelled' }])).toBe(true);
    expect(requests).toMatchObject([{ threadId: 't', resume: [{ interruptId: 'i', status: 'cancelled' }] }]);
    expect(requests[0]?.messages.at(-1)?.id).toBe('a2');
  });

  it('stops the run at the server', async () => {
    const { chat, api, store } = setUp([]);
    store.current = stateOf(1, { run: { id: 'r1' } as AgentUiState['run'] });
    await chat.stop();
    expect(api.cancelRun).toHaveBeenCalledWith('r1');
    expect(chat.isStopping).toBe(false);
  });

  describe('before the run of the message is known', () => {
    /** A chat whose request goes on until the test ends it or the chat gives it up. */
    const streaming = async (before: AgentUiState['run'] = null) => {
      let send: (event: AgentEvent) => void = () => {};
      let end: () => void = () => {};
      const { api, store } = setUp([]);
      store.current = stateOf(1, { run: before });
      const chat = new ChatSession(
        'w',
        api,
        store,
        () =>
          Promise.resolve({
            run: (_, onEvent, signal) =>
              new Promise<void>((resolve, reject) => {
                send = onEvent;
                end = resolve;
                signal.addEventListener('abort', () => reject(new DOMException('Stopped.', 'AbortError')));
              }),
          }),
        () => ({ selection: [] }),
      );
      const asked = chat.ask('Go');
      await vi.waitFor(() => expect(api.createThread).toHaveBeenCalled());
      await Promise.resolve();
      return { chat, api, store, asked, send: (event: AgentEvent) => send(event), end: () => end() };
    };

    it.each([null, { id: 'r0', state: 'completed' } as AgentUiState['run']])('a stop waits for it and then ends that one (before: %j)', async (before) => {
      const { chat, api, store, asked, send, end } = await streaming(before);
      await chat.stop();
      expect(api.cancelRun).not.toHaveBeenCalled();
      expect(chat.isStopping).toBe(true);
      send({ type: 'started' });
      expect(api.cancelRun).not.toHaveBeenCalled();
      store.current = stateOf(2, { run: { id: 'r1', state: 'running' } as AgentUiState['run'] });
      send({ type: 'state', state: store.current });
      send({ type: 'state', state: store.current });
      expect(api.cancelRun).toHaveBeenCalledExactlyOnceWith('r1');
      expect(chat.isStopping).toBe(true);
      end();
      expect(await asked).toBe(true);
      expect(chat.isStopping).toBe(false);
    });

    it('a stop ends the request when the server does not answer', async () => {
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
      try {
        const { chat, api, asked } = await streaming();
        await chat.stop();
        await vi.advanceTimersByTimeAsync(2900);
        expect(chat.isStreaming).toBe(true);
        await vi.advanceTimersByTimeAsync(200);
        expect(await asked).toBe(false);
        expect(api.cancelRun).not.toHaveBeenCalled();
        expect(chat).toMatchObject({ isStreaming: false, isStopping: false });
      } finally {
        vi.useRealTimers();
      }
    });
  });
});
