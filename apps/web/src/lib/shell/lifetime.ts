import { onDestroy } from 'svelte';

/** Says whether a component is still on the page. An answer that comes after a dialog was closed closes no other one, and has to be told elsewhere. */
export function lifetime(): { readonly isOver: boolean } {
  let isOver = false;
  onDestroy(() => (isOver = true));
  return {
    get isOver() {
      return isOver;
    },
  };
}
