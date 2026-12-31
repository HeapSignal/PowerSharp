<script lang="ts">
  import { toApiError, type ApiError } from '../api/problem';
  import type { WorkspaceInfo } from '../api/types';
  import { keepDraft } from '../chat/drafts';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import { lifetime } from '../shell/lifetime';
  import { notices } from '../shell/noticeList.svelte';

  let { workspace, ondeleted, onclose }: { workspace: WorkspaceInfo; ondeleted: () => void; onclose: () => void } = $props();

  const { api } = getApp();
  let isSending = $state(false);
  let error = $state.raw<ApiError | null>(null);
  const life = lifetime();

  async function remove(): Promise<void> {
    const { id, title } = workspace;
    const deleted = ondeleted;
    isSending = true;
    error = null;
    try {
      await api.deleteWorkspace(id).catch((thrown: unknown) => {
        // Another tab was faster, and the deck is gone all the same.
        if (toApiError(thrown).status !== 404) throw thrown;
      });
      keepDraft(id, { text: '', attachments: [] });
      if (!life.isOver) onclose();
      deleted();
    } catch (thrown) {
      if (life.isOver) notices.add(t('decks.deleteFailed', { title }), thrown);
      else error = toApiError(thrown);
    } finally {
      isSending = false;
    }
  }
</script>

<Dialog title={t('delete.title', { title: workspace.title })} {onclose}>
  <p>{t('delete.what', { count: workspace.slideCount })}</p>
  {#if error !== null}<div class="problem" role="alert"><Failure {error} /></div>{/if}
  <div class="row">
    <button type="button" class="button danger main" aria-disabled={isSending} onclick={remove}>{t('delete.yes')}</button>
    <button type="button" class="button" onclick={onclose}>{t('delete.no')}</button>
  </div>
</Dialog>
