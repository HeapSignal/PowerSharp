import { Component, ElementRef, computed, effect, inject, signal, viewChild } from '@angular/core';
import { Content, type Entry } from './content';
import { most, search } from './rank';
import { Shell } from './shell';

@Component({
  selector: 'docs-search',
  // No shortcut of a single character: speech input would press it in the middle of a word.
  host: { '(document:keydown)': 'shortcut($event)' },
  template: `
    <dialog class="search" aria-label="Search" #dialog (close)="shell.searching.set(false)" (click)="$event.target === dialog && dialog.close()" (keydown)="move($event)">
      <form (submit)="first($event)">
        <input type="search" placeholder="Search guides, types and codes" aria-label="Search guides, types and codes" autocomplete="off" spellcheck="false" #field (input)="text.set(field.value)">
        <button type="button" (click)="dialog.close()">Close</button>
      </form>
      <p class="hint" role="status">{{ hint() }}</p>
      <ul (click)="open($event)">
        @for (hit of hits(); track hit.page + hit.title) {
          <li><a [href]="hit.page"><b>{{ hit.title }}</b><small>{{ hit.kind }}</small>@if (hit.about) { <span>{{ hit.about }}</span> }</a></li>
        }
      </ul>
    </dialog>
  `,
})
export class Search {
  protected readonly shell = inject(Shell);
  private readonly content = inject(Content);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly field = viewChild.required<ElementRef<HTMLInputElement>>('field');
  protected readonly text = signal('');
  private readonly entries = signal<readonly Entry[]>([]);
  private readonly failed = signal(false);
  protected readonly hits = computed(() => search(this.entries(), this.text()));
  protected readonly hint = computed(() => {
    const count = this.hits().length;
    if (this.failed()) return 'The list of the pages could not be loaded. Close the search and open it again.';
    if (this.text().trim() === '') return 'Try a type such as Presentation, a code such as PS0411, or a word such as animation.';
    if (this.entries().length === 0) return 'Loading the list of the pages.';
    return count === 0 ? `Nothing found for “${this.text().trim()}”. Try a shorter word.` : count === most ? `The ${most} best results` : count === 1 ? '1 result' : `${count} results`;
  });

  constructor() {
    effect(() => { if (this.shell.searching()) void this.show(); });
  }

  private async show(): Promise<void> {
    const dialog = this.dialog().nativeElement;
    if (!dialog.open) dialog.showModal();
    this.field().nativeElement.select();
    this.failed.set(false);
    try {
      this.entries.set((await this.content.read<Entry[]>('search.json')) ?? []);
    } catch {
      this.failed.set(true);
    }
  }

  protected shortcut(event: KeyboardEvent): void {
    if (event.key !== 'k' || !(event.metaKey || event.ctrlKey)) return;
    event.preventDefault();
    this.shell.searching.set(true);
  }

  protected open(event: MouseEvent): void {
    if (!(event.target as Element).closest('a')) return;
    this.shell.follow(event);
    this.dialog().nativeElement.close();
  }

  protected first(event: Event): void {
    event.preventDefault();
    this.dialog().nativeElement.querySelector<HTMLAnchorElement>('ul a')?.click();
  }

  protected move(event: KeyboardEvent): void {
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
    event.preventDefault();
    const links = [...this.dialog().nativeElement.querySelectorAll<HTMLAnchorElement>('ul a')];
    const next = links.indexOf(this.dialog().nativeElement.ownerDocument.activeElement as HTMLAnchorElement) + (event.key === 'ArrowDown' ? 1 : -1);
    (links[next] ?? (next < 0 ? this.field().nativeElement : links.at(-1)))?.focus();
  }
}
