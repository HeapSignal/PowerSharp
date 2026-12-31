<script lang="ts">
  import { ApiError } from '../api/problem';
  import type { UploadInfo } from '../api/types';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Icon from '../shell/Icon.svelte';
  import { notices } from '../shell/noticeList.svelte';
  import { damaged } from './repaired';
  import { bytes } from '../shell/words';

  let {
    workspace,
    disabled,
    onattached,
    sending = $bindable(0),
    onfailed = (name, error) => notices.add(t('attach.failed', { name }), error),
  }: {
    workspace: string;
    disabled: boolean;
    onattached: (file: UploadInfo) => void;
    /** How many files are on their way. */
    sending?: number;
    /** Shows a failure where the person looks: a dialog covers the notices of the page. */
    onfailed?: (name: string, error: unknown) => void;
  } = $props();

  const { api, config } = getApp();
  let input = $state<HTMLInputElement>();

  /** Takes files from the button, from a drop and from the clipboard. */
  export async function add(files: Iterable<File>): Promise<void> {
    for (const file of files) {
      sending++;
      try {
        // The server says the same, but only after all of the file has gone there.
        const most = config.limits.fileUploadBytes;
        if (file.size > most) throw new ApiError(t('upload.tooLarge', { size: bytes(file.size), most: bytes(most) }), { code: 'TOO-LARGE' });
        const taken = await api.upload(workspace, file);
        onattached(taken);
        if (taken.wasRepaired === true) notices.add(t('repaired.what', { name: file.name }), damaged());
      } catch (error) {
        onfailed(file.name, error);
      } finally {
        sending--;
      }
    }
  }
</script>

<input
  bind:this={input}
  type="file"
  multiple
  hidden
  data-testid="attach-input"
  onchange={(event) => {
    const files = [...(event.currentTarget.files ?? [])];
    event.currentTarget.value = '';
    void add(files);
  }}
/>
<button type="button" class="button plain icon" aria-disabled={disabled} onclick={() => input?.click()} aria-label={t('attach.title')} title={t('attach.title')}><Icon name="attach" /></button>
{#if sending > 0}<span class="hint" role="status">{t('attach.sending')}</span>{/if}
