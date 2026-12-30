<script lang="ts">
  import { t } from '../i18n/t';
  import Failure from './Failure.svelte';
  import { handOn, pageHeading } from './focus';
  import Icon from './Icon.svelte';
  import { notices } from './noticeList.svelte';

  let area = $state<HTMLElement>();

  function close(id: number): void {
    notices.remove(id);
    void handOn(() => area?.querySelector('button') ?? pageHeading());
  }
</script>

<div class="notices" role="alert" bind:this={area}>
  {#each notices.list as notice (notice.id)}
    <div class="notice">
      <Failure what={notice.what} error={notice.error} />
      <button type="button" class="button plain icon" aria-label={t('action.dismiss', { what: notice.what })} onclick={() => close(notice.id)}><Icon name="close" /></button>
    </div>
  {/each}
</div>

<style>
  .notices {
    position: fixed;
    z-index: 2;
    inset-block-end: var(--space-4);
    inset-inline-start: var(--space-4);
    display: grid;
    gap: var(--space-2);
    inline-size: min(26rem, calc(100vi - 2 * var(--space-4)));
  }

  .notice {
    display: flex;
    justify-content: space-between;
    gap: var(--space-2);
    padding: var(--space-3) var(--space-4);
    border: 1px solid var(--danger);
    border-radius: var(--radius);
    background: var(--danger-soft);
  }
</style>
