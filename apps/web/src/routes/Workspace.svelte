<script lang="ts">
  import { untrack } from 'svelte';
  import { toApiError, type ApiError } from '../lib/api/problem';
  import Canvas from '../lib/canvas/Canvas.svelte';
  import { takeOver } from '../lib/commands/handover';
  import type { Finding } from '../lib/api/types';
  import Chat from '../lib/chat/Chat.svelte';
  import { ChatSession } from '../lib/chat/chatSession.svelte';
  import { DeckEditor } from '../lib/edits/deckEditor.svelte';
  import ExportMenu from '../lib/exports/ExportMenu.svelte';
  import { damaged, wasRepaired } from '../lib/files/repaired';
  import { around, t } from '../lib/i18n/t';
  import { fixRequest } from '../lib/lint/fixRequests.v1';
  import LintPanel from '../lib/lint/LintPanel.svelte';
  import { comeback } from '../lib/shell/comeback.svelte';
  import ConflictNotice from '../lib/shell/ConflictNotice.svelte';
  import ConnectionStatus from '../lib/shell/ConnectionStatus.svelte';
  import { getApp } from '../lib/shell/context';
  import Failure from '../lib/shell/Failure.svelte';
  import { goOn, heading, messageField } from '../lib/shell/focus';
  import Icon from '../lib/shell/Icon.svelte';
  import { notices } from '../lib/shell/noticeList.svelte';
  import Shell from '../lib/shell/Shell.svelte';
  import Tabs from '../lib/shell/Tabs.svelte';
  import { EventStream, type ConnectionState } from '../lib/state/eventStream';
  import { pauseWhileHidden } from '../lib/state/hiddenTab';
  import { StateStore } from '../lib/state/store.svelte';
  import SlideStrip from '../lib/strip/SlideStrip.svelte';
  import HistoryControls from '../lib/toolbar/HistoryControls.svelte';
  import { createTransport } from '../lib/transport/createTransport';
  import VersionView from '../lib/versions/VersionView.svelte';
  import { DeckView } from '../lib/workspaces/deckView.svelte';
  import { keepPlace, placeOf } from '../lib/workspaces/lastPlace';

  // One deck. The page makes a new component for another deck, so the ID stays.
  let { id: given, onopen }: { id: string; /** Goes to another deck. */ onopen: (id: string) => void } = $props();
  const id = untrack(() => given);
  const { api } = getApp();

  const store = new StateStore(
    () => api.state(id),
    (error) => notices.add(t('deck.stateFailed'), error),
  );
  const view = new DeckView(() => store.current, placeOf(id));
  const session = new ChatSession(id, api, store, () => createTransport((path, init) => api.send(path, init)), () => view.toClient());

  const editor = new DeckEditor(id, api, store);

  const [codeBefore, codeAfter] = around('failure.code', 'code');
  let side = $state<'chat' | 'lint' | 'versions'>('chat');
  let connection = $state.raw<ConnectionState>({ name: 'connecting' });
  let error = $state.raw<ApiError | null>(null);
  const deck = $derived(store.current);
  const canAsk = $derived(session.isLoaded && !session.isStreaming && deck?.run?.state !== 'running' && deck?.interactions.length === 0);

  function askToFix(finding: Finding): void {
    side = 'chat';
    // The button of the finding is hidden with its panel.
    void goOn(messageField);
    void session.ask(fixRequest(finding));
  }

  async function open(): Promise<void> {
    error = null;
    try {
      await store.reload();
      await session.open();
    } catch (thrown) {
      error = toApiError(thrown);
      return;
    }
    if (wasRepaired(id)) notices.add(t('repaired.what', { name: store.current?.workspace.title ?? '' }), damaged());
    const request = takeOver(id);
    if (request !== null) void session.ask(request);
  }

  let wasLost = false;
  let stream: EventStream | null = null;
  $effect(() => {
    void open();
    const events = new EventStream((after, signal) => api.events(id, after, signal), {
      snapshot: (state) => store.snapshot(state),
      patch: (patch) => store.patch(patch),
      connection: (state) => {
        if (state.name === 'lost') wasLost = true;
        else if (state.name === 'live' && wasLost) {
          wasLost = false;
          comeback.count++;
          if (error !== null) void open();
        }
        connection = state;
      },
    });
    stream = events;
    const stopLooking = pauseWhileHidden(events);
    void events.run();
    const retry = () => events.retry();
    window.addEventListener('online', retry);
    return () => {
      window.removeEventListener('online', retry);
      stopLooking();
      events.stop();
      // A run goes on when the person looks at another page: only a closed stream would end it.
    };
  });

  $effect(() => {
    if (view.slide !== null) keepPlace(id, { ref: view.slide.ref, index: view.slide.index - 1 });
  });

  // The page goes along with the agent.
  const focus = $derived(deck?.run?.state === 'running' && deck.focus !== null ? deck.focus.slide : null);
  $effect(() => {
    const target = focus;
    if (target !== null) untrack(() => view.follow(target));
  });

  // A run that this page did not start, or did not see to its end, changes the conversation too.
  const ended = $derived(deck?.run === null || deck?.run === undefined || deck.run.state === 'running' ? null : `${deck.run.id} ${deck.run.state}`);
  $effect(() => {
    if (ended === null) return;
    untrack(() => {
      if (session.isLoaded && !session.isStreaming && session.thread === deck?.run?.threadId) session.reload().catch((thrown: unknown) => notices.add(t('chat.loadFailed'), thrown));
    });
  });
</script>

<svelte:head><title>{deck === null ? t('app.name') : t('page.title', { page: deck.workspace.title })}</title></svelte:head>

{#if deck === null}
  <main class="start">
    <a class="button plain" href="#/"><Icon name="back" />{t('decks.all')}</a>
    {#if error?.status === 404}
      <h1 {@attach heading}>{t('deck.none')}</h1>
      <p>{t('deck.noneHint')}</p>
      <p class="hint">{codeBefore}<span class="code">{error.code}</span>{codeAfter}</p>
    {:else if error !== null}
      <h1 {@attach heading}>{t('deck.openFailed')}</h1>
      <Failure {error} />
      <div><button type="button" class="button main" onclick={open}>{t('action.tryAgain')}</button></div>
    {:else}
      <p role="status">{t('deck.opening')}</p>
    {/if}
  </main>
{:else}
  <Shell>
    {#snippet header()}
      <a class="button plain icon" href="#/" aria-label={t('decks.all')} title={t('decks.all')}><Icon name="back" /></a>
      <h1 dir="auto" title={deck.workspace.title} {@attach heading}>{deck.workspace.title}</h1>
      <span class={['hint', 'saved', { problem: deck.workspace.error !== null }]}>
        {#if deck.workspace.error !== null}{t('deck.notSaved')} <span class="code">{deck.workspace.error}</span>{:else}{deck.workspace.saved ? t('deck.saved') : t('deck.saving')}{/if}
      </span>
      <div class="tools">
        <HistoryControls state={deck} {editor} />
        <ExportMenu workspace={id} state={deck} />
      </div>
    {/snippet}
    {#snippet banner()}
      {#if editor.conflict !== null}<ConflictNotice conflict={editor.conflict} onclose={() => (editor.conflict = null)} />{/if}
      <ConnectionStatus {connection} onretry={() => stream?.retry()} />
      {#if error !== null}<div class="problem open" role="alert"><Failure what={t('chat.loadFailed')} {error} /><button type="button" class="button" onclick={open}>{t('action.tryAgain')}</button></div>{/if}
    {/snippet}
    {#snippet strip()}<SlideStrip workspace={id} state={deck} {view} {editor} />{/snippet}
    {#snippet canvas()}<Canvas workspace={id} state={deck} {view} {editor} />{/snippet}
    {#snippet chat()}
      <Tabs
        label={t('side.name')}
        tabs={[
          { id: 'chat', name: t('side.chat'), note: deck.interactions.length > 0 && side !== 'chat' ? t('side.asked') : null },
          { id: 'lint', name: t('side.lint') },
          { id: 'versions', name: t('side.versions') },
        ]}
        bind:current={side}
      >
        {#snippet panel(tab)}
          {#if tab === 'chat'}
            <Chat workspace={id} state={deck} chat={session} {view} {onopen} />
          {:else if tab === 'lint'}
            <LintPanel workspace={id} state={deck} {view} {editor} isShown={side === 'lint'} {canAsk} onask={askToFix} />
          {:else}
            <VersionView workspace={id} state={deck} {view} {editor} isShown={side === 'versions'} />
          {/if}
        {/snippet}
      </Tabs>
    {/snippet}
  </Shell>
{/if}

<style>
  .start {
    display: grid;
    justify-items: start;
    gap: var(--space-4);
    max-inline-size: 44rem;
    margin-inline: auto;
    padding: var(--space-6) var(--space-4);
  }

  h1 {
    min-inline-size: 0;
    font-size: var(--size-large);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  /* Its sign stands under nothing, and its words in line with the rest. */
  .start > .button {
    margin-inline-start: calc(var(--space-3) * -1);
  }

  .start h1 {
    font-size: var(--size-page);
    white-space: normal;
  }

  .tools {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--space-1) var(--space-2);
    margin-inline-start: auto;
  }

  @media (max-width: 47.99rem) {
    /* A long name keeps its line, beside the way back. */
    h1 {
      flex: 1 1 6rem;
    }
  }

  .open {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: var(--space-3);
    padding: var(--space-2) var(--space-4);
  }
</style>
