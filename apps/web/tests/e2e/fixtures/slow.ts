import { expect, type Page } from '@playwright/test';

export interface Held {
  /** Lets the answer go to the page. */
  release(): void;
  /** Waits until the server has answered, and the page does not know it yet; or until the page has asked. */
  arrived(): Promise<void>;
}

/** Holds the next answer to an address back, as a slow line does; or the request, for a file, whose bytes WebKit does not hand on here. */
export async function hold(page: Page, url: RegExp, method = '*', what: 'answer' | 'request' = 'answer'): Promise<Held> {
  const released = Promise.withResolvers<void>();
  let hasArrived = false;
  let isTaken = false;
  await page.route(url, async (route) => {
    if (isTaken || (method !== '*' && route.request().method() !== method)) return route.fallback();
    isTaken = true;
    if (what === 'request') {
      hasArrived = true;
      await released.promise;
      return route.continue().catch(() => undefined);
    }
    const response = await route.fetch();
    hasArrived = true;
    await released.promise;
    // The page may have called the request off.
    await route.fulfill({ response }).catch(() => undefined);
  });
  return { release: () => released.resolve(), arrived: () => expect.poll(() => hasArrived).toBe(true) };
}

/** Lets the next requests to an address fail with a problem of the server. */
export async function refuse(page: Page, url: RegExp, options: { method?: string; times?: number; code?: string } = {}): Promise<void> {
  const { method = '*', times = 1, code = 'PSA4109' } = options;
  let left = times;
  await page.route(url, async (route) => {
    if (left === 0 || (method !== '*' && route.request().method() !== method)) return route.fallback();
    left--;
    await route.fulfill({ status: 503, contentType: 'application/problem+json', json: { title: 'x', status: 503, detail: 'Not now.', code } });
  });
}
