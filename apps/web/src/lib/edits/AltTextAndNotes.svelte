<script lang="ts">
  import type { Operation, Ref, ShapeNode } from '../api/types';
  import { t } from '../i18n/t';
  import { announcer } from '../shell/announcer.svelte';
  import { lifetime } from '../shell/lifetime';
  import type { DeckEditor, Failed } from './deckEditor.svelte';
  import { Draft } from './draft.svelte';
  import EditDialog, { first } from './EditDialog.svelte';
  import { altTextOf, editAltText, editNotes, type AltText } from './operations';

  // What a slide has besides its picture: the description of an element for people who cannot see it, and the notes for the person who speaks.
  type Target = { kind: 'altText'; shape: ShapeNode | null } | { kind: 'notes'; slide: Ref; notes: string };
  let { target, isGone, version, shown, editor, onclose }: { target: Target; /** What this belongs to is no longer in the deck. */ isGone: boolean; version: number; /** The version of the deck on the page: the contents can be behind it for a moment. */ shown: number; editor: DeckEditor; onclose: () => void } = $props();

  const id = $props.id();
  let last: AltText = { altText: '', isDecorative: false };
  const altText = $derived.by(() => (target.kind === 'altText' && target.shape !== null ? (last = altTextOf(target.shape)) : last));
  const notes = $derived(target.kind === 'notes' ? target.notes : '');
  const isNotes = $derived(target.kind === 'notes');
  const draft = new Draft(() => ({ text: isNotes ? notes : altText.altText, isDecorative: !isNotes && altText.isDecorative }));
  const words = $derived(
    isNotes
      ? { title: t('notes.title'), label: t('notes.label'), hint: t('notes.hint'), failed: t('notes.failed'), done: t('notes.done'), most: 100_000 }
      : { title: t('altText.title'), label: t('altText.label'), hint: t('altText.hint'), failed: t('altText.failed'), done: t('altText.done'), most: 4000 },
  );
  const now = $derived(isNotes ? notes : altText.isDecorative ? t('altText.decorative') : altText.altText);
  let failure = $state.raw<Failed | null>(null);
  let isSaving = $state(false);
  const life = lifetime();

  function operations(): Operation[] {
    if (target.kind === 'notes') return editNotes(target.slide, notes, draft.value.text);
    return target.shape === null ? [] : editAltText(target.shape, { altText: draft.value.text, isDecorative: draft.value.isDecorative });
  }

  async function save(): Promise<void> {
    if (isGone || isSaving) return;
    if (operations().length === 0) return onclose();
    isSaving = true;
    const { failed: failedWhat, done } = words;
    const seen = now;
    // The changes before this one can have changed the same text. Then the person looks at it first.
    const outcome = await editor.attempt(words.failed, shown, { version: () => version, operations: () => (isGone || now !== seen ? null : operations()) });
    isSaving = false;
    if (life.isOver) return editor.tell(failedWhat, done, outcome);
    if (outcome === null) return;
    failure = 'result' in outcome ? null : outcome;
    if ('result' in outcome) {
      announcer.say(words.done);
      onclose();
    }
  }
</script>

<EditDialog title={words.title} {isGone} isStale={draft.isStale} {now} {failure} isSending={isSaving} failedWhat={words.failed} onsave={save} ontake={() => draft.take()} {onclose}>
  <div class="field">
    <label for="{id}-text">{words.label}</label>
    <textarea
      id="{id}-text"
      class="input"
      dir="auto"
      rows={isNotes ? 8 : 4}
      maxlength={words.most}
      aria-describedby="{id}-hint"
      disabled={draft.value.isDecorative}
      bind:value={() => draft.value.text, (text) => (draft.value = { ...draft.value, text })}
      {@attach first}
    ></textarea>
    <p class="hint" id="{id}-hint">{words.hint}</p>
  </div>
  {#if !isNotes}
    <label class="row"><input type="checkbox" bind:checked={() => draft.value.isDecorative, (isDecorative) => (draft.value = { ...draft.value, isDecorative })} />{t('altText.decorative')}</label>
  {/if}
</EditDialog>

<style>
  label.row {
    font-weight: 400;
  }
</style>
