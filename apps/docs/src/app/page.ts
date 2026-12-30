import { Component, DOCUMENT, afterRenderEffect, effect, inject, input, signal } from '@angular/core';
import { Meta } from '@angular/platform-browser';
import type { ListData, PageData } from './content';
import { Contents } from './contents';
import { Prose } from './prose';

/** A guide, a type, a group of codes, or a list of them. */
@Component({
  selector: 'docs-page',
  imports: [Contents, Prose],
  host: { '(window:scroll)': 'mark()' },
  template: `
    @if (found(); as found) {
      @let page = found.page;
      @if (found.list; as list) {
        <div class="frame">
          <docs-contents [list]="list" [path]="page.path" />
          <main id="content" tabindex="-1">
            <p class="where">{{ page.where }}</p>
            <h1>{{ page.heading }}</h1>
            <div [docsProse]="page.html"></div>
            @if (page.previous || page.next) {
              <nav class="next" aria-label="Next and previous page">
                @if (page.previous; as link) { <a rel="prev" [href]="link.to"><small>Previous</small>{{ link.text }}</a> }
                @if (page.next; as link) { <a rel="next" [href]="link.to"><small>Next</small>{{ link.text }}</a> }
              </nav>
            }
            @if (page.edit) { <p class="edit"><a [href]="page.edit">Improve this page</a></p> }
          </main>
          @if (page.onPage.length) {
            <nav class="on-page" aria-label="On this page"><h2>On this page</h2><ul>
              @for (link of page.onPage; track link.to) { <li><a [href]="page.path + '#' + link.to" [class.here]="here() === link.to" [attr.aria-current]="here() === link.to ? 'location' : null">{{ link.text }}</a></li> }
            </ul></nav>
          }
        </div>
      } @else {
        <main id="content" class="wide" tabindex="-1"><h1>{{ page.heading }}</h1><div [docsProse]="page.html"></div></main>
      }
    } @else {
      <main id="content" class="lost" tabindex="-1"><h1>This slide is not in the deck</h1><p>The page has moved or never existed. Search for it, or go back to the <a href="./">first page</a>.</p></main>
    }
  `,
})
export class Page {
  readonly found = input<{ page: PageData; list?: ListData }>();
  /** The heading that was passed last. */
  protected readonly here = signal('');
  private readonly document = inject(DOCUMENT);

  constructor() {
    const meta = inject(Meta);
    effect(() => { meta.updateTag({ name: 'description', content: this.found()?.page.description ?? 'This page does not exist.' }); });
    afterRenderEffect(() => { this.found(); this.mark(); });
  }

  protected mark(): void {
    const places = this.found()?.page.onPage ?? [];
    const passed = places.filter(place => (this.document.getElementById(place.to)?.getBoundingClientRect().top ?? Infinity) < 140).at(-1) ?? places[0];
    this.here.set(passed?.to ?? '');
  }
}
