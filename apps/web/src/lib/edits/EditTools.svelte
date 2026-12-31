<script lang="ts" module>
  /** The form that is open. It stays with what it was opened for, also when the page goes to another slide meanwhile. */
  export interface EditForm {
    kind: 'text' | 'altText' | 'place' | 'notes';
    slide: Ref;
    /** The element, or the slide for its notes. */
    subject: Ref;
  }
</script>

<script lang="ts">
  import type { AgentUiState, Ref, SlideSummary } from '../api/types';
  import { t } from '../i18n/t';
  import { handsOn } from '../shell/focus';
  import Icon from '../shell/Icon.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import AltTextAndNotes from './AltTextAndNotes.svelte';
  import type { DeckEditor } from './deckEditor.svelte';
  import { deleteElements, hasText } from './operations';
  import Place from './Place.svelte';
  import type { SlideReader } from './slideContents.svelte';
  import TextEdit from './TextEdit.svelte';

  // The edits of what is selected, and of the notes of the slide. Whoever cannot drag or see the handles finds all of them here (FR-AGT-420).
  let {
    state: deck,
    slide,
    view,
    reader,
    editor,
    form,
    onopen,
    onclose,
    next,
  }: {
    state: AgentUiState;
    slide: SlideSummary;
    view: DeckView;
    reader: SlideReader;
    editor: DeckEditor;
    form: EditForm | null;
    onopen: (kind: EditForm['kind']) => void;
    onclose: () => void;
    /** What has the focus when the selection is gone. */
    next: () => HTMLElement | null | undefined;
  } = $props();

  const selected = $derived(view.selection.length === 1 ? reader.shape(view.selection[0]!) : null);
  /** Whether the slide of the form was deleted. What was written stays in the form. */
  const isGone = $derived(form !== null && !deck.slides.some((item) => item.ref === form.slide));
  const edited = $derived(form === null || isGone ? null : reader.shape(form.subject));
  // The form needs what the slide has now, and with a slow server that takes a moment.
  const isShown = $derived(form !== null && reader.current?.slide === form.slide);
  /** The version of the deck on the page. The contents of the slide for it can still be on their way, and a form that is saved then waits for them. */
  const shown = $derived(Math.max(reader.version, deck.workspace.version));
  const isReady = $derived(reader.current !== null && !editor.isSending);

  /** The elements whose deletion is on its way: a second press deletes nothing twice. */
  let removing: Ref[] = [];

  export async function remove(): Promise<void> {
    const refs = view.selection.filter((ref) => !removing.includes(ref));
    if (refs.length === 0) return;
    removing = [...removing, ...refs];
    // The contents of the slide may still be on their way. The person sees the slide of the state then.
    const version = reader.current?.slide === slide.ref ? reader.version : deck.workspace.version;
    await editor.change(t('edit.deleteFailed'), version, deleteElements(refs), t('edit.deleted', { count: refs.length }));
    removing = removing.filter((ref) => !refs.includes(ref));
  }
</script>

<div class="row tools" role="group" aria-label={t('edit.tools')}>
  {#if view.selection.length > 0}
    {#if selected !== null}
      {#if hasText(selected)}<button type="button" class="button plain" aria-disabled={!isReady} onclick={() => onopen('text')}>{t('edit.text')}</button>{/if}
      <button type="button" class="button plain" aria-disabled={!isReady} onclick={() => onopen('altText')}>{t('edit.altText')}</button>
      {#if selected.bounds !== undefined && /^slide:\d+\/shape:\d+$/.test(selected.ref)}<button type="button" class="button plain" aria-disabled={!isReady} onclick={() => onopen('place')}>{t('edit.place')}</button>{/if}
    {/if}
    <button type="button" class="button plain icon" aria-label={t('edit.delete', { count: view.selection.length })} title={t('edit.delete', { count: view.selection.length })} aria-disabled={editor.isSending} {@attach handsOn(next)} onclick={remove}><Icon name="trash" /></button>
  {/if}
  <button type="button" class="button plain" onclick={() => onopen('notes')}>{t('edit.notes')}</button>
  {#if form !== null && !isShown}<span class="hint" role="status">{t('state.loading')}</span>{/if}
</div>

{#if form !== null && isShown}
  {#if form.kind === 'text'}
    <TextEdit shape={edited} version={reader.version} {shown} {editor} {onclose} />
  {:else if form.kind === 'altText'}
    <AltTextAndNotes target={{ kind: 'altText', shape: edited }} isGone={edited === null} version={reader.version} {shown} {editor} {onclose} />
  {:else if form.kind === 'place'}
    <Place shape={edited} version={reader.version} {shown} {editor} {onclose} />
  {:else}
    <AltTextAndNotes target={{ kind: 'notes', slide: form.slide, notes: reader.notes }} {isGone} version={reader.version} {shown} {editor} {onclose} />
  {/if}
{/if}

<style>
  .tools {
    gap: 0;
  }
</style>
