<script lang="ts">
  import { untrack } from 'svelte';
  import type { ApiClient } from '../lib/api/client';
  import type { Config } from '../lib/api/types';
  import { t } from '../lib/i18n/t';
  import { browserHost, createRouter, type RouteDefinition } from '../lib/router';
  import { setApp } from '../lib/shell/context';
  import { heading, openPage } from '../lib/shell/focus';
  import { notices } from '../lib/shell/noticeList.svelte';
  import Workspace from './Workspace.svelte';
  import Workspaces from './Workspaces.svelte';

  let { api, config }: { api: ApiClient; config: Config } = $props();
  setApp(untrack(() => ({ api, config })));

  type RouteName = 'home' | 'workspace';

  const definitions: readonly RouteDefinition<RouteName>[] = [
    { name: 'home', pattern: '/' },
    { name: 'workspace', pattern: '/w/:workspaceId' },
  ];

  const router = createRouter(definitions, browserHost(window));
  let route = $state.raw(router.current());

  $effect(() =>
    router.subscribe((match) => {
      notices.clear();
      openPage();
      route = match;
      // The address has no place on the page, so a browser leaves the next page where this one was scrolled to.
      window.scrollTo(0, 0);
    }),
  );
</script>

{#if route === null}
  <main>
    <h1 {@attach heading}>{t('page.missing')}</h1>
    <p><a href="#/">{t('decks.all')}</a></p>
  </main>
{:else if route.name === 'home'}
  <Workspaces open={(id) => router.navigate(['w', id])} />
{:else}
  {const id = $derived(route.params['workspaceId'] ?? '')}
  {#key id}<Workspace {id} onopen={(other) => router.navigate(['w', other])} />{/key}
{/if}

<style>
  main {
    display: grid;
    gap: var(--space-4);
    max-inline-size: 60rem;
    margin-inline: auto;
    padding: var(--space-6) var(--space-4);
  }
</style>
