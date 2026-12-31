import type { UploadInfo } from '../api/types';

// What a person has written to the agent and not sent yet. It is kept for the tab, by deck, so that a look at another deck, a reload and a new sign-in lose nothing. The server
// does not have it, and it goes with the tab.

export interface Draft {
  text: string;
  attachments: readonly UploadInfo[];
}

export type Kept = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;

const keyOf = (workspace: string): string => `powersharp.draft.${workspace}`;
const NOTHING: Draft = { text: '', attachments: [] };

/** The storage of the tab, or null where the browser has none, such as in a page that may not keep anything. */
export function tabStorage(): Kept | null {
  try {
    return globalThis.sessionStorage ?? null;
  } catch {
    return null;
  }
}

/** Gets what was written for a deck. */
export function draftOf(workspace: string, storage = tabStorage()): Draft {
  try {
    const kept: unknown = JSON.parse(storage?.getItem(keyOf(workspace)) ?? 'null');
    if (typeof kept !== 'object' || kept === null) return NOTHING;
    const { text, attachments } = kept as Partial<Draft>;
    return { text: typeof text === 'string' ? text : '', attachments: Array.isArray(attachments) ? attachments : [] };
  } catch {
    return NOTHING;
  }
}

/** Keeps what is written for a deck. Nothing written leaves nothing behind. */
export function keepDraft(workspace: string, draft: Draft, storage = tabStorage()): void {
  try {
    if (draft.text === '' && draft.attachments.length === 0) storage?.removeItem(keyOf(workspace));
    else storage?.setItem(keyOf(workspace), JSON.stringify(draft));
  } catch {
    // The browser keeps no more. The text is still in its field.
  }
}
