/** How long a tab is hidden before it lets its connection go. Whoever only looks up something else comes back to a page that never left. */
const PATIENCE = 5000;

interface Watched {
  readonly visibilityState: DocumentVisibilityState;
  addEventListener(type: 'visibilitychange', listener: () => void): void;
  removeEventListener(type: 'visibilitychange', listener: () => void): void;
}

/** Pauses something while nobody can see the page. A page that begins in the background, such as one of several that are opened at once, waits until somebody looks. Returns what ends it. */
export function pauseWhileHidden(target: { pause(): void; resume(): void }, page: Watched = document): () => void {
  let timer: ReturnType<typeof setTimeout> | undefined;
  const look = () => {
    clearTimeout(timer);
    if (page.visibilityState === 'hidden') timer = setTimeout(() => target.pause(), PATIENCE);
    else target.resume();
  };
  if (page.visibilityState === 'hidden') target.pause();
  page.addEventListener('visibilitychange', look);
  return () => {
    clearTimeout(timer);
    page.removeEventListener('visibilitychange', look);
  };
}
