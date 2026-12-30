import { DOCUMENT, Injectable, inject, signal } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';

/** What the parts around a page share. */
@Injectable({ providedIn: 'root' })
export class Shell {
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  /** The address of the page, without what comes after "#". */
  readonly path = signal('');
  /** What a screen reader is told when something changes that has no focus. */
  readonly said = signal('');
  readonly searching = signal(false);
  /** Every version of the site; empty until it is known. */
  readonly versions = signal<readonly string[]>([]);

  constructor() {
    let first = true;
    this.router.events.subscribe(event => {
      if (!(event instanceof NavigationEnd)) return;
      const path = event.urlAfterRedirects.split(/[?#]/)[0]!.replace(/^\/|\/$/g, '');
      const moved = !first && path !== this.path();
      first = false;
      this.path.set(path === '' ? '' : path + '/');
      // The page is another one, so reading goes on at its beginning.
      if (moved) setTimeout(() => this.document.getElementById('content')?.focus({ preventScroll: true }));
    });
  }

  /** Links in the content are plain ones. A click on one that leads to a page of this version changes the page without loading it. */
  follow(event: MouseEvent): void {
    const link = (event.target as Element).closest('a');
    if (!link || event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || link.hasAttribute('download') || link.target) return;
    const base = new URL(this.document.baseURI);
    const to = new URL(link.href, base);
    if (to.origin !== base.origin || !to.pathname.startsWith(base.pathname) || !(to.pathname === base.pathname || to.pathname.endsWith('/'))) return;
    // The browser itself goes to a place on the same page.
    if (to.hash && to.pathname === this.document.location.pathname) return;
    event.preventDefault();
    // The router takes a slash at the end for one more part of the address. TrailingSlashPathLocationStrategy puts it back.
    void this.router.navigateByUrl('/' + to.pathname.slice(base.pathname.length).replace(/\/$/, '') + to.hash);
  }

  async loadVersions(): Promise<void> {
    try {
      const answer = await fetch(new URL('../versions.json', this.document.baseURI));
      if (answer.ok) this.versions.set(await answer.json() as string[]);
    } catch { /* The number stays. */ }
  }
}

export const folderOf = (version: string) => `../${version === 'next' ? version : 'v' + version}/`;
