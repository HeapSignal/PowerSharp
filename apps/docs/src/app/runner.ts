import type { Language } from './highlight';

/** What came of an input: tools/DocsPlayground/Outcome.cs has the same names. */
export interface Problem { readonly severity: 'error' | 'warning'; readonly code: string; readonly message: string; readonly line: number; readonly operation: number }
export interface Outcome { readonly problems: readonly Problem[]; readonly output: string; readonly deck: string | null; readonly slides: readonly string[] }
export interface MadeFile { readonly name: string; readonly bytes: Uint8Array<ArrayBuffer> }
/** What tools/DocsPlayground/wwwroot/worker.js sends. */
export type Answer =
  | { readonly type: 'loading'; readonly done: number; readonly total: number }
  | { readonly type: 'ready' }
  | { readonly type: 'outcome'; readonly outcome: Outcome; readonly files: readonly MadeFile[] }
  | { readonly type: 'slide'; readonly index: number; readonly svg: string }
  | { readonly type: 'show'; readonly html: string }
  | { readonly type: 'done' }
  | { readonly type: 'failed'; readonly message: string };

/** Runs inputs in a worker. The runtime stays in it, so only the first run downloads something. */
export class Runner {
  private worker: Worker | undefined;

  run(kind: Language, text: string, deck: string | undefined, heard: (answer: Answer) => void): void {
    const worker = this.worker ??= new Worker(new URL('playground/app/worker.js', document.baseURI), { type: 'module' });
    worker.onmessage = (event: MessageEvent<Answer>) => heard(event.data);
    worker.onerror = event => {
      // A worker that could not be loaded does not come back.
      this.stop();
      heard({ type: 'failed', message: event.message || 'The files of the playground could not be loaded. Look at your connection and run it again.' });
    };
    worker.postMessage({ kind, text, deck: deck === undefined ? undefined : new URL(deck, document.baseURI).href });
  }

  /** Ends what runs, also a loop without an end. The next run starts .NET again. */
  stop(): void {
    this.worker?.terminate();
    this.worker = undefined;
  }
}
