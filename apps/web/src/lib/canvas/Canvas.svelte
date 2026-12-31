<script lang="ts">
  import { untrack } from 'svelte';
  import { isAbort } from '../api/problem';
  import type { AgentUiState, HitMap, Ref } from '../api/types';
  import type { DeckEditor } from '../edits/deckEditor.svelte';
  import EditTools, { type EditForm } from '../edits/EditTools.svelte';
  import { hasText } from '../edits/operations';
  import { SlideReader } from '../edits/slideContents.svelte';
  import TransformHandles from '../edits/TransformHandles.svelte';
  import { t } from '../i18n/t';
  import StaticView from '../present/StaticView.svelte';
  import { comeback } from '../shell/comeback.svelte';
  import { getApp } from '../shell/context';
  import Icon from '../shell/Icon.svelte';
  import { notices } from '../shell/noticeList.svelte';
  import Picture from '../shell/Picture.svelte';
  import { percent, slideName } from '../shell/words';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import ElementList from './ElementList.svelte';
  import { entriesAt, HitCycle, nameEntries, toImagePoint, type Point } from './hitTest';
  import { fit, nextZoom, requestSize, ZOOM_STEPS } from './imageSizing';
  import SelectionOverlay from './SelectionOverlay.svelte';

  let { workspace, state: deck, view, editor }: { workspace: string; state: AgentUiState; view: DeckView; editor: DeckEditor } = $props();

  const { api } = getApp();
  let boxWidth = $state(0);
  let boxHeight = $state(0);
  let pixelRatio = $state(window.devicePixelRatio);
  let map = $state.raw<HitMap | null>(null);
  let scope = $state<'topLevel' | 'all'>('topLevel');
  let hovered = $state.raw<Ref | null>(null);
  let isPresenting = $state(false);
  let form = $state.raw<EditForm | null>(null);
  let area = $state<HTMLElement>();
  /** Counts the times that something of the slide is loaded again after a failure. */
  let attempt = $state(0);
  let isMapMissing = false;
  let tools = $state<EditTools>();
  const cycle = new HitCycle();
  const reader = new SlideReader(untrack(() => workspace), api, (error) => {
    notices.add(t('edit.readFailed'), error);
    // A form that waits for the contents does not come any more. The next press asks for them again.
    if (reader.current === null) form = null;
  });

  const slide = $derived(view.slide);
  const aspect = $derived(deck.workspace.deckSize.widthEmu / deck.workspace.deckSize.heightEmu);
  const shown = $derived.by(() => {
    const size = fit({ width: boxWidth, height: boxHeight }, aspect);
    return { width: size.width * view.zoom, height: size.height * view.zoom };
  });
  const asked = $derived(requestSize(shown, pixelRatio, aspect));
  const path = $derived(slide === null || boxWidth === 0 ? null : api.slideImagePath(workspace, slide, deck.workspace.etag, asked));
  // The regions do not depend on the size of the picture, so one size serves for each zoom.
  const mapKey = $derived(slide === null ? null : `${slide.ref} ${slide.rev} ${deck.workspace.etag.split('-')[0]} ${scope} ${attempt}`);

  $effect(() => {
    // The ratio changes when a window goes to another screen or the browser zooms.
    const query = window.matchMedia(`(resolution: ${pixelRatio}dppx)`);
    const change = () => (pixelRatio = window.devicePixelRatio);
    query.addEventListener('change', change);
    return () => query.removeEventListener('change', change);
  });

  $effect(() => {
    if (mapKey === null) {
      map = null;
      return;
    }
    const request = new AbortController();
    untrack(() => {
      const ref = slide!.ref;
      if (map?.slide !== ref) {
        map = null;
        hovered = null;
      }
      cycle.reset();
      isMapMissing = false;
      api.hitMap(workspace, ref, requestSize({ width: 1280, height: 1280 / aspect }, 1, aspect), scope, request.signal).then(
        (next) => {
          if (request.signal.aborted) return;
          map = next;
          view.keep(new Set(next.entries.map((entry) => entry.ref)));
        },
        (error: unknown) => {
          if (isAbort(error) || request.signal.aborted) return;
          isMapMissing = true;
          notices.add(t('canvas.mapFailed'), error);
        },
      );
    });
    return () => request.abort();
  });

  // Only an edit needs the texts and places, and it needs those of the deck as it is.
  // The form that is open decides which slide that is. The page can go to another one meanwhile, with the agent.
  const needed = $derived(form !== null ? form.slide : view.selection.length > 0 ? (slide?.ref ?? null) : null);
  const contentsKey = $derived(needed !== null && deck.slides.some((item) => item.ref === needed) ? `${needed} ${deck.workspace.etag} ${attempt}` : null);
  $effect(() => {
    if (contentsKey !== null) untrack(() => reader.read(needed));
    // A form that opens later begins with what the deck has then.
    else if (needed === null) untrack(() => reader.read(null));
  });
  $effect(() => {
    // What the lost connection held back.
    if (comeback.count > 0) untrack(() => (isMapMissing || reader.isFailed) && attempt++);
  });

  /** The list of the elements, where a person goes on when a selected one is gone. */
  const elements = (): HTMLElement | null => area?.querySelector('summary') ?? null;

  function edit(kind: EditForm['kind']): void {
    if (slide === null) return;
    const subject = kind === 'notes' ? slide.ref : view.selection[0];
    if (subject === undefined) return;
    if (reader.isFailed) attempt++;
    form = { kind, slide: slide.ref, subject };
  }
  // The elements of a group have places inside of the group, so only those on the slide itself have handles.
  const held = $derived.by(() => {
    const [ref] = view.selection;
    if (view.selection.length !== 1 || !/^slide:\d+\/shape:\d+$/.test(ref!) || reader.current?.slide !== slide?.ref) return null;
    const shape = reader.shape(ref!);
    return shape?.bounds === undefined ? null : { ...shape, bounds: shape.bounds };
  });
  const names = $derived(nameEntries(map?.entries ?? []));

  function pointOf(event: MouseEvent): Point {
    const box = (event.currentTarget as HTMLElement).getBoundingClientRect();
    return { x: event.clientX - box.left, y: event.clientY - box.top };
  }

  function press(event: MouseEvent): void {
    // The second click of a double click selects nothing else, and a key on a handle is no click at a place.
    if (map === null || event.detail === 0 || event.detail === 2) return;
    const hit = cycle.pick(map.entries, pointOf(event), shown, map);
    if (event.shiftKey || event.ctrlKey || event.metaKey) {
      if (hit !== null) view.toggle(hit.ref);
    } else view.select(hit === null ? [] : [hit.ref]);
  }

  function point(event: PointerEvent): void {
    if (map === null || event.pointerType === 'touch') return;
    hovered = entriesAt(map.entries, toImagePoint(pointOf(event), shown, map))[0]?.ref ?? null;
  }

  function keys(event: KeyboardEvent): void {
    // The dialogs of the edits are in here too, and what is typed there is no command for the slide.
    if ((event.target as Element).closest('dialog, input, textarea, select') !== null) return;
    const step = { PageDown: 1, PageUp: -1 }[event.key];
    if (step !== undefined) {
      event.preventDefault();
      view.step(step);
    } else if (event.key === 'Escape' && view.selection.length > 0) view.select([]);
    else if ((event.key === 'Delete' || event.key === 'Backspace') && view.selection.length > 0) {
      event.preventDefault();
      void tools?.remove();
    }
  }

  function open(): void {
    const group = map?.entries.find((entry) => view.selection.includes(entry.ref) && entry.kind === 'group');
    if (group !== undefined) scope = 'all';
    else if (held !== null && hasText(held)) edit('text');
  }
</script>

<!-- Keys that a control inside does not use. -->
<!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
<section aria-label={t('canvas.name')} onkeydown={keys} bind:this={area}>
  <div class={['stage', { zoomed: view.zoom > 1 }]} bind:clientWidth={boxWidth} bind:clientHeight={boxHeight}>
    {#if slide === null}
      <div class="empty">
        <p>{t('canvas.empty')}</p>
        <p class="hint">{t('canvas.emptyHint')}</p>
      </div>
    {:else}
      <!-- The list of elements below does the same for the keyboard. -->
      <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
      <div
        class="slide"
        data-testid="canvas"
        data-map={map === null ? 'loading' : `${map.slide} ${map.rev} ${map.scope}`}
        style:width="{shown.width}px"
        onclick={press}
        ondblclick={open}
        onpointermove={point}
        onpointerleave={() => (hovered = null)}
      >
        <Picture {path} {aspect} alt={slideName(slide)} subject={slide.ref} standIn={view.thumbnails.get(slide.ref) ?? null} />
        {#if map !== null}<SelectionOverlay {map} selection={view.selection} {hovered} />{/if}
        {#if held !== null}
          {#key held.ref}
            <TransformHandles
              shape={held}
              name={names.get(held.ref) ?? t('element.other')}
              slide={{ width: deck.workspace.deckSize.widthEmu, height: deck.workspace.deckSize.heightEmu }}
              {shown}
              version={reader.version}
              {editor}
              onopen={() => edit('place')}
              next={elements}
            />
          {/key}
        {/if}
      </div>
    {/if}
  </div>
  {#if slide !== null}
    <div class="bar">
      <div class="row">
        <button type="button" class="button plain icon" aria-label={t('canvas.previous')} aria-disabled={slide.index === 1} onclick={() => view.step(-1)}><Icon name="back" /></button>
        <span class="place">{t('canvas.place', { number: slide.index, count: deck.slides.length })}</span>
        <button type="button" class="button plain icon" aria-label={t('canvas.next')} aria-disabled={slide.index === deck.slides.length} onclick={() => view.step(1)}><Icon name="next" /></button>
      </div>
      <div class="row">
        <button type="button" class="button plain icon" aria-label={t('canvas.zoomOut')} aria-disabled={view.zoom <= ZOOM_STEPS[0]} onclick={() => (view.zoom = nextZoom(view.zoom, -1))}><Icon name="minus" /></button>
        <span class="place" data-testid="zoom">{percent(view.zoom)}</span>
        <button type="button" class="button plain icon" aria-label={t('canvas.zoomIn')} aria-disabled={view.zoom >= ZOOM_STEPS.at(-1)!} onclick={() => (view.zoom = nextZoom(view.zoom, 1))}><Icon name="plus" /></button>
        <button type="button" class="button plain icon" aria-label={t('canvas.fit')} title={t('canvas.fit')} aria-disabled={view.zoom === 1} onclick={() => (view.zoom = 1)}><Icon name="fit" /></button>
        <button type="button" class="button plain icon" aria-label={t('present.open')} title={t('present.open')} onclick={() => (isPresenting = true)}><Icon name="present" /></button>
      </div>
    </div>
    <EditTools bind:this={tools} state={deck} {slide} {view} {reader} {editor} {form} next={elements} onopen={edit} onclose={() => (form = null)} />
    <ElementList entries={map?.entries ?? []} isLoading={map === null} {view} bind:scope onpoint={(ref) => (hovered = ref)} />
  {/if}
</section>

{#if isPresenting && slide !== null}
  <StaticView {workspace} state={deck} {view} onclose={() => (isPresenting = false)} />
{/if}

<style>
  section {
    display: grid;
    grid-template-rows: minmax(0, 1fr) auto auto auto;
    gap: var(--space-2);
    min-inline-size: 0;
    min-block-size: 0;
    padding: var(--space-4);
  }

  .stage {
    display: grid;
    place-content: safe center;
    min-inline-size: 0;
    min-block-size: 0;
    overflow: hidden;
  }

  .stage.zoomed {
    overflow: auto;
  }

  .slide {
    position: relative;
    box-shadow: 0 0 0 1px var(--line);
    touch-action: manipulation;
  }

  .empty {
    display: grid;
    gap: var(--space-2);
    padding: var(--space-4);
    text-align: center;
  }

  .empty > :first-child {
    color: var(--muted);
    font-family: var(--font-title);
    font-size: var(--size-title);
  }

  .bar {
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    gap: var(--space-2);
  }

  .bar .row {
    flex-wrap: nowrap;
    gap: 0;
  }

  .place {
    min-inline-size: 3.5rem;
    text-align: center;
    font-size: var(--size-small);
    font-variant-numeric: tabular-nums;
    white-space: nowrap;
  }

  @media (max-width: 47.99rem) {
    section {
      padding: var(--space-3) var(--space-3) var(--space-2);
      grid-template-rows: auto auto auto auto;
    }

    .stage {
      block-size: min(56vi, 60dvb);
    }
  }
</style>
