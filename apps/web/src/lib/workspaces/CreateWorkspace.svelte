<script lang="ts">
  import { onDestroy } from 'svelte';
  import { ApiError, toApiError } from '../api/problem';
  import type { TemplateInfo, WorkspaceInfo } from '../api/types';
  import { noteRepaired } from '../files/repaired';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import { bytes } from '../shell/words';

  let { oncreated, oncalledoff, onclose }: { oncreated: (workspace: WorkspaceInfo) => void; /** The dialog was closed after the server had made the deck, and the deck is gone again. */ oncalledoff: () => void; onclose: () => void } = $props();

  const { api, config } = getApp();
  let start = $state<'empty' | 'template' | 'upload'>('empty');
  let title = $state('');
  let templates = $state.raw<TemplateInfo[]>([]);
  let template = $state('');
  let file = $state.raw<File | null>(null);
  let isSending = $state(false);
  let error = $state.raw<ApiError | null>(null);
  /** The deck that the server has made of the file, when it could not be named. The next try only names it. */
  let made: { file: File; workspace: WorkspaceInfo } | null = null;
  let isClosed = false;

  onDestroy(() => {
    isClosed = true;
    if (made !== null) void callOff(made.workspace, oncalledoff);
  });

  /** Whoever closes the dialog wants no deck. */
  async function callOff(workspace: WorkspaceInfo, done: () => void): Promise<void> {
    await api.deleteWorkspace(workspace.id).catch(() => {
      // It is in the list then, and can be deleted there.
    });
    done();
  }

  /** Makes the deck. */
  async function make(name: string): Promise<WorkspaceInfo> {
    if (start !== 'upload' || file === null) return api.createWorkspace({ ...(name === '' ? {} : { title: name }), ...(start === 'template' ? { templateId: template } : {}) });
    const most = config.limits.deckUploadBytes;
    if (file.size > most) throw new ApiError(t('upload.tooLarge', { size: bytes(file.size), most: bytes(most) }), { code: 'TOO-LARGE' });
    const chosen = file;
    const before = made;
    if (before !== null && before.file !== chosen) {
      made = null;
      await callOff(before.workspace, oncalledoff);
    }
    const workspace = made?.workspace ?? (await api.createWorkspaceFrom(chosen));
    if (workspace.wasRepaired === true) noteRepaired(workspace.id);
    if (name === '' || isClosed) return workspace;
    made = { file: chosen, workspace };
    const named = await api.renameWorkspace(workspace.id, name);
    return named;
  }

  api.templates().then(
    (list) => {
      templates = list;
      template = list[0]?.id ?? '';
    },
    (thrown: unknown) => (error = toApiError(thrown)),
  );

  async function create(): Promise<void> {
    if (start === 'upload' && file === null) {
      error = new ApiError(t('create.noFile'), { code: 'NO-FILE' });
      return;
    }
    isSending = true;
    error = null;
    try {
      const calledOff = oncalledoff;
      const workspace = await make(title.trim());
      if (isClosed) {
        // The deck that was only named is called off already.
        if (made === null) await callOff(workspace, calledOff);
        return;
      }
      made = null;
      oncreated(workspace);
    } catch (thrown) {
      error = toApiError(thrown);
    } finally {
      isSending = false;
    }
  }
</script>

<Dialog title={t('decks.new')} {onclose}>
  <form
    class="stack"
    onsubmit={(event) => {
      event.preventDefault();
      void create();
    }}
  >
    <div class="field">
      <label for="new-title">{t('decks.name')} <span class="hint">{t('field.optional')}</span></label>
      <input id="new-title" class="input" dir="auto" maxlength="200" bind:value={title} />
    </div>
    <fieldset class="stack">
      <legend class="unseen">{t('create.start')}</legend>
      <label class="row"><input type="radio" value="empty" bind:group={start} />{t('create.empty')}</label>
      {#if templates.length > 0}
        <label class="row"><input type="radio" value="template" bind:group={start} />{t('create.fromTemplate')}</label>
        {#if start === 'template'}
          <div class="field inner">
            <label for="new-template">{t('create.template')}</label>
            <select id="new-template" class="input" bind:value={template}>
              {#each templates as item (item.id)}<option value={item.id}>{item.name}</option>{/each}
            </select>
          </div>
        {/if}
      {/if}
      <label class="row"><input type="radio" value="upload" bind:group={start} />{t('create.mine')}</label>
      {#if start === 'upload'}
        <div class="field inner">
          <label for="new-file">{t('create.file')} <span class="hint">{t('create.fileKinds', { most: bytes(config.limits.deckUploadBytes) })}</span></label>
          <input id="new-file" type="file" class="input" onchange={(event) => (file = event.currentTarget.files?.[0] ?? null)} />
        </div>
      {/if}
    </fieldset>
    {#if error !== null}<div class="problem" role="alert"><Failure {error} /></div>{/if}
    <div class="row">
      <button type="submit" class="button main" aria-disabled={isSending}>{isSending ? t('create.sending') : t('create.send')}</button>
      <button type="button" class="button plain" onclick={onclose}>{t('action.cancel')}</button>
    </div>
  </form>
</Dialog>

<style>
  .inner {
    padding-inline-start: calc(1.15rem + var(--space-2));
  }
</style>
