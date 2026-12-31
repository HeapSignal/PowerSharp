<script lang="ts">
  import { saveFile } from '../api/blobImage';
  import type { ArtifactSummary } from '../api/types';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Icon from '../shell/Icon.svelte';
  import { notices } from '../shell/noticeList.svelte';

  // The file that the agent made, where it says so. The list of all files is in the dialog for exports.
  let { workspace, artifact }: { workspace: string; artifact: ArtifactSummary } = $props();

  const { api } = getApp();
  let isLoading = $state(false);

  async function download(): Promise<void> {
    isLoading = true;
    try {
      saveFile(await api.artifact(workspace, artifact.id), artifact.name);
    } catch (thrown) {
      notices.add(t('files.failed'), thrown);
    } finally {
      isLoading = false;
    }
  }
</script>

<button type="button" class="button" aria-disabled={isLoading} onclick={download} aria-label={t('action.downloadOf', { name: artifact.name })}><Icon name="download" /><bdi>{artifact.name}</bdi></button>

<style>
  .button {
    max-inline-size: 100%;
    margin-block-start: var(--space-1);
    margin-inline-start: 1.75rem;
    overflow-wrap: anywhere;
  }
</style>
