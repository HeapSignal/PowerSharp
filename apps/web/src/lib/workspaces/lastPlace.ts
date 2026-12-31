import { tabStorage } from '../chat/drafts';
import type { Place } from './deckView.svelte';

// The slide that a person looked at last, by deck. The tab keeps it, so that a reload or a look at the list of decks does not lead back to the first of a hundred slides.

const keyOf = (workspace: string): string => `powersharp.slide.${workspace}`;

/** Gets the slide where the person was, or null. */
export function placeOf(workspace: string, storage = tabStorage()): Place | null {
  try {
    const { ref, index } = JSON.parse(storage?.getItem(keyOf(workspace)) ?? '{}') as Partial<Place>;
    return typeof ref === 'string' && Number.isSafeInteger(index) && index! >= 0 ? { ref, index: index! } : null;
  } catch {
    return null;
  }
}

/** Keeps the slide where the person is. */
export function keepPlace(workspace: string, { ref, index }: Place, storage = tabStorage()): void {
  try {
    storage?.setItem(keyOf(workspace), JSON.stringify({ ref, index }));
  } catch {
    // The browser keeps no more. The next page begins with the first slide.
  }
}
