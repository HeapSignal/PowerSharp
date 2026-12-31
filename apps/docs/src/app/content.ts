import { Injectable, InjectionToken, inject } from '@angular/core';

/** What tools/DocsSite writes: PageData.cs has the same names. Addresses begin at the root of the site and end with a slash. */
export interface Link { readonly to: string; readonly text: string }
export interface PageData {
  readonly path: string;
  readonly title: string;
  readonly description: string;
  readonly area: string;
  readonly heading: string;
  readonly html: string;
  readonly where?: string;
  readonly list?: string;
  readonly onPage: readonly Link[];
  readonly previous?: Link;
  readonly next?: Link;
  readonly edit?: string;
}
export interface ListData { readonly label: string; readonly groups: readonly { readonly title: string; readonly links: readonly Link[] }[] }
/** A word of the sentence on the first page. */
export interface Choice { readonly id: string; readonly name: string }
export interface FrontData {
  readonly house: { readonly times: readonly string[]; readonly picture: string; readonly stories: readonly { readonly name: string; readonly left: number; readonly top: number; readonly width: number; readonly height: number; readonly from: number; readonly to: number; readonly text: string }[] };
  readonly mix: { readonly topics: readonly Choice[]; readonly tellers: readonly Choice[]; readonly looks: readonly Choice[]; readonly pictures: readonly string[] };
  readonly game: string;
  readonly picks: readonly { readonly name: string; readonly left: number; readonly top: number; readonly width: number; readonly height: number }[];
  readonly code: readonly { readonly shape?: string; readonly html: string }[];
  readonly sheet: readonly { readonly name: string; readonly guide: string; readonly picture: string; readonly pictureText: string; readonly code: string }[];
  readonly files: readonly { readonly extension: string; readonly meaning: string; readonly call: string; readonly kilobytes: number }[];
  readonly request: string;
}
/** A page of the playground, and its examples with the slides that came of them while the site was built. */
export interface PlayData {
  readonly path: string;
  readonly title: string;
  readonly description: string;
  readonly heading: string;
  readonly kind: 'code' | 'operations';
  readonly megabytes: number;
  readonly examples: readonly { readonly id: string; readonly name: string; readonly about: string; readonly kind: 'code' | 'operations' | 'markdown'; readonly text: string; readonly source?: string; readonly picture: string; readonly pictureText: string; readonly group: string; readonly show?: string; readonly guide: Link; readonly deck?: string; readonly hasTwin: boolean }[];
  readonly other: Link;
}
export interface Site { readonly title: string; readonly repository: string; readonly version: string }
/** Title, address, what it is, a sentence, further words. */
export type Entry = readonly [title: string, page: string, kind: string, about: string, words: string];

/** Reads a file of the folder "content". The browser fetches it; while the site is built it comes from the disk. */
export type Read = (path: string) => Promise<unknown>;
export const READ = new InjectionToken<Read>('READ', {
  providedIn: 'root',
  factory: () => async path => {
    const answer = await fetch(new URL('content/' + path.split('/').map(encodeURIComponent).join('/'), document.baseURI));
    if (answer.status === 404) return undefined;
    if (!answer.ok) throw new Error(`${path}: ${answer.status}`);
    return answer.json();
  },
});

@Injectable({ providedIn: 'root' })
export class Content {
  private readonly source = inject(READ);
  private readonly known = new Map<string, Promise<unknown>>();
  site: Site = { title: 'PowerSharp', repository: '', version: '' };

  /** The content of a file, or undefined when there is none. */
  read<T>(path: string): Promise<T | undefined> {
    let content = this.known.get(path);
    if (!content) {
      content = this.source(path);
      this.known.set(path, content);
      content.catch(() => this.known.delete(path));
    }
    return content as Promise<T | undefined>;
  }

  async start(): Promise<void> {
    this.site = (await this.read<Site>('site.json')) ?? this.site;
  }
}
