import { tick } from 'svelte';
import type { Attachment } from 'svelte/attachments';

// Where the focus is after an action (FR-AGT-420).
//
// A button that has nothing to do, or that waits for the server, has `aria-disabled` and not `disabled`: a browser takes the focus from a button that is switched off, and
// a person with a keyboard would begin again at the top of the page. `watchButtons` lets such a button do nothing.

/** The control that had the focus last, also when it is no longer on the page. */
let last: Element | null = null;
/** Whether the person works with the keyboard now. Whoever points needs no focus, and on a phone a field that gets it brings up the keyboard of the screen. */
let hasKeys = false;
/** Another page of the app was opened, and its heading has not been shown yet. */
let isNewPage = false;

/** Listens to the page. It has to run before anything of the app does. */
export function watchButtons(page: Document): void {
  page.addEventListener('focusin', (event) => (last = event.target as Element), { capture: true });
  page.addEventListener('keydown', () => (hasKeys = true), { capture: true });
  page.addEventListener(
    'pointerdown',
    () => {
      hasKeys = false;
      last = null;
    },
    { capture: true },
  );
  page.addEventListener(
    'click',
    (event) => {
      // Enter in a field comes here too, as a click on the button that sends the form.
      if (!(event.target instanceof Element) || event.target.closest('button[aria-disabled="true"]') === null) return;
      event.preventDefault();
      event.stopImmediatePropagation();
    },
    { capture: true },
  );
}

const isLost = (): boolean => document.activeElement === null || document.activeElement === document.body;

/** Gives the focus to a control when the one that had it is gone or hidden, for a person who works with the keyboard. */
export async function handOn(to: () => HTMLElement | null | undefined): Promise<void> {
  await tick();
  if (hasKeys && isLost()) to()?.focus();
}

/** Goes on elsewhere, for example after the panel with the pressed control was hidden. Whoever points stays where they are. */
export async function goOn(to: () => HTMLElement | null | undefined): Promise<void> {
  await tick();
  if (hasKeys) to()?.focus();
}

/** Marks a control, or an area with controls. When it leaves the page with the focus in it, another one gets the focus. */
export const handsOn =
  (to: () => HTMLElement | null | undefined): Attachment<HTMLElement> =>
  (element) =>
  () => {
    if (last !== null && element.contains(last)) void handOn(to);
  };

/** The field for a message to the agent: where a person goes on after a run or a question. */
export const messageField = (): HTMLElement | null => document.getElementById('message');

/** The heading of the page. */
export const pageHeading = (): HTMLElement | null => document.querySelector<HTMLElement>('h1[tabindex]');

/** Another page of the app is opened. */
export const openPage = (): void => void (isNewPage = true);

/** The heading of a page. After the way from another page it takes the focus, so that a screen reader tells the name of the page and the Tab key begins there. */
export const heading: Attachment<HTMLElement> = (element) => {
  element.tabIndex = -1;
  if (!isNewPage) return;
  isNewPage = false;
  void tick().then(() => {
    if (isLost()) element.focus({ preventScroll: true });
  });
};
