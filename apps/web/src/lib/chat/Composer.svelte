<script lang="ts">
  import { untrack } from 'svelte';
  import Attach from '../files/Attach.svelte';
  import { t } from '../i18n/t';
  import Icon from '../shell/Icon.svelte';
  import { notices } from '../shell/noticeList.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import type { ChatSession } from './chatSession.svelte';
  import GoesWith from './GoesWith.svelte';

  let {
    workspace,
    chat,
    view,
    isWorking,
    isAsked,
    invitation,
  }: {
    workspace: string;
    chat: ChatSession;
    view: DeckView;
    /** The agent works on the deck, for this page or for another. */
    isWorking: boolean;
    /** What the empty field says. */
    invitation: string;
    /** A question of the agent is open. */
    isAsked: boolean;
  } = $props();

  let attach = $state<Attach>();
  let field = $state<HTMLTextAreaElement>();
  /** Something was sent while the agent was working or a file was on its way. It goes out after that. */
  let isWaiting = $state(false);
  let uploads = $state(0);
  const hasText = $derived(chat.draft.trim() !== '' || chat.attachments.length > 0);
  const isFree = $derived(chat.isLoaded && !chat.isStreaming && !isWorking && !isAsked && uploads === 0);
  const blocked = $derived(isAsked ? t('composer.blocked') : null);

  $effect(() => {
    if (!isWaiting) return;
    if (isAsked || !hasText) isWaiting = false;
    else if (isFree) untrack(send);
  });

  export function add(files: Iterable<File>): void {
    void attach?.add(files);
  }

  function send(): void {
    if (isAsked || !hasText) return;
    isWaiting = !isFree;
    if (isWaiting) return;
    view.follows = true;
    void chat.send();
  }

  /** The person sends. A message that waited goes out by itself later, and takes the focus from nobody. */
  function submit(): void {
    send();
    field?.focus();
  }
</script>

<form
  onsubmit={(event) => {
    event.preventDefault();
    submit();
  }}
>
  <GoesWith {chat} {view} next={() => field} />
  <label class="unseen" for="message">{t('composer.label')}</label>
  <textarea
    id="message"
    bind:this={field}
    bind:value={chat.draft}
    rows="2"
    dir="auto"
    placeholder={blocked ?? invitation}
    aria-describedby={blocked === null ? undefined : 'message-blocked'}
    oninput={() => {
      // Whoever writes on is not done, so nothing goes out until it is sent again.
      isWaiting = false;
    }}
    onkeydown={(event) => {
      // Enter that takes a word of an input method sends nothing. Safari says so only with the old number of the key.
      if (event.key === 'Enter' && !event.shiftKey && !event.isComposing && event.keyCode !== 229) {
        event.preventDefault();
        submit();
      }
    }}
    onpaste={(event) => {
      const files = [...(event.clipboardData?.files ?? [])];
      if (files.length > 0) {
        event.preventDefault();
        add(files);
      }
    }}></textarea>
  {#if blocked !== null}<span id="message-blocked" class="unseen">{blocked}</span>{/if}
  <div class="bar">
    <Attach
      bind:this={attach}
      {workspace}
      disabled={false}
      bind:sending={uploads}
      onattached={(file) => {
        chat.names.set(file.id, file.name);
        chat.attachments = [...chat.attachments, file];
      }}
      onfailed={(name, error) => {
        // The message was meant to go with the file.
        isWaiting = false;
        notices.add(t('attach.failed', { name }), error);
      }}
    />
    <span class="hint" role="status">{isWaiting ? t(uploads > 0 ? 'composer.uploading' : chat.isLoaded ? 'composer.queued' : 'composer.loading') : ''}</span>
    <button type="submit" class="button main send" aria-disabled={isAsked || !hasText}><Icon name="send" />{t('composer.send')}</button>
  </div>
</form>

<style>
  form {
    display: grid;
    gap: var(--space-2);
    padding: var(--space-2);
    border: 1px solid var(--edge);
    border-radius: calc(var(--radius) * 1.5);
    background: var(--surface);
  }

  form:has(textarea:focus-visible) {
    border-color: var(--accent);
    box-shadow: 0 0 0 1px var(--accent);
  }

  textarea:focus-visible {
    outline: none;
  }

  textarea {
    field-sizing: content;
    inline-size: 100%;
    min-block-size: 3.25rem;
    max-block-size: 12rem;
    padding: var(--space-1) var(--space-2);
    border: 0;
    border-radius: var(--radius);
    background: transparent;
    resize: none;
  }

  textarea::placeholder {
    color: var(--muted);
    opacity: 1;
  }

  .bar {
    display: flex;
    align-items: center;
    gap: var(--space-2);
  }

  .send {
    margin-inline-start: auto;
  }
</style>
