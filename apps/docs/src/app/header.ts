import { Component, DOCUMENT, ElementRef, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { Content } from './content';
import { Shell, folderOf } from './shell';

@Component({
  selector: 'docs-header',
  host: { '(document:click)': 'outside($event)' },
  template: `
    <header class="top" (click)="shell.follow($event)">
      <!-- Two guides across, two down, and the shape that they hold. -->
      <a class="brand" href="./" [attr.aria-label]="site.title"><svg class="mark" viewBox="0 0 32 32" aria-hidden="true"><rect x="10" y="10" width="12" height="12" /><path d="M10 1v30M22 1v30M1 10h30M1 22h30" /></svg><span>{{ site.title }}</span></a>
      <nav aria-label="Site">
        @for (part of parts; track part.area) { <a [href]="part.link" [attr.aria-current]="part.area === area() ? 'true' : null">{{ part.text }}</a> }
      </nav>
      <button type="button" class="find" aria-haspopup="dialog" aria-label="Search" aria-keyshortcuts="Control+K Meta+K" (click)="shell.searching.set(true)">
        <svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="8.5" cy="8.5" r="5.5" /><path d="m13 13 5 5" /></svg><span>Search</span><kbd aria-hidden="true">{{ keys() }}</kbd>
      </button>
      @if (shell.versions().length > 1) {
        <!-- Links and not a <select>, which would leave the page as soon as an arrow key changes its value. The list at the end of the page is there on a narrow screen too. -->
        <details class="version" #choice (keydown.escape)="close()" (focusout)="left($event)">
          <summary [attr.aria-label]="'Version ' + site.version">{{ site.version }}</summary>
          <div>@for (version of shell.versions(); track version) { <a [href]="folderOf(version)" [attr.aria-current]="version === site.version ? 'true' : null">{{ version }}</a> }</div>
        </details>
      } @else { <span class="version">{{ site.version }}</span> }
      <a class="source" [href]="site.repository">GitHub</a>
      <button type="button" class="theme" aria-label="Switch between light and dark colors" (click)="turn()"><svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="10" cy="10" r="7.5" /><path d="M10 2.5a7.5 7.5 0 0 1 0 15z" /></svg></button>
    </header>
  `,
})
export class Header {
  protected readonly shell = inject(Shell);
  protected readonly site = inject(Content).site;
  protected readonly folderOf = folderOf;
  protected readonly parts = [
    { area: 'guides', link: 'guides/getting-started/', text: 'Guides' },
    { area: 'playground', link: 'playground/', text: 'Playground' },
    { area: 'api', link: 'api/', text: 'API' },
    { area: 'codes', link: 'codes/', text: 'Codes' },
  ];
  protected readonly area = computed(() => this.shell.path().split('/')[0]);
  protected readonly keys = signal('Ctrl K');
  private readonly document = inject(DOCUMENT);
  private readonly choice = viewChild<ElementRef<HTMLDetailsElement>>('choice');

  constructor() {
    afterNextRender(() => { if (/Mac|iPhone|iPad/.test(navigator.platform)) this.keys.set('\u2318 K'); });
  }

  protected turn(): void {
    const root = this.document.documentElement;
    const now = root.dataset['theme'] ?? (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    const next = now === 'dark' ? 'light' : 'dark';
    root.dataset['theme'] = next;
    try { localStorage.setItem('theme', next); } catch { /* It holds for this visit only. */ }
  }

  protected close(): void {
    const choice = this.choice()?.nativeElement;
    if (!choice?.open) return;
    choice.open = false;
    choice.querySelector('summary')?.focus();
  }

  protected left(event: FocusEvent): void {
    const choice = this.choice()?.nativeElement;
    if (choice && event.relatedTarget && !choice.contains(event.relatedTarget as Node)) choice.open = false;
  }

  protected outside(event: Event): void {
    const choice = this.choice()?.nativeElement;
    if (choice?.open && !choice.contains(event.target as Node)) choice.open = false;
  }
}
