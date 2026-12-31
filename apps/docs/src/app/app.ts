import { ViewportScroller } from '@angular/common';
import { Component, DOCUMENT, ElementRef, afterNextRender, inject, viewChild } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { Content } from './content';
import { Header } from './header';
import { Search } from './search';
import { Shell, folderOf } from './shell';

@Component({
  selector: 'docs-root',
  imports: [RouterOutlet, Header, Search],
  template: `
    <a class="skip" [href]="shell.path() + '#content'" (click)="skip($event)">Skip to the content</a>
    <docs-header />
    @if (site.version === 'next') {
      <p class="unreleased">This is the next version, as it stands on the main branch. It can change before it is released.
        @if (shell.versions().length > 1) { <a href="../latest/">Go to the latest release</a> }</p>
    }
    <div (click)="shell.follow($event)" #pages><router-outlet /></div>
    <footer class="bottom" (click)="shell.follow($event)">
      <p>{{ site.title }} is free software under the MIT license. It is a pre-release: its API can still change before 1.0.</p>
      <p>It is an independent project, not affiliated with or endorsed by Microsoft. PowerPoint and Office are trademarks of the Microsoft group of companies.</p>
      @if (shell.versions().length > 1) {
        <nav class="versions" aria-label="Versions">Versions:
          @for (version of shell.versions(); track version) { <a [href]="folderOf(version)" [attr.aria-current]="version === site.version ? 'true' : null">{{ version }}</a> }
        </nav>
      }
      <nav aria-label="More">
        <a [href]="site.repository">Source</a><a href="licenses.txt">Licenses</a><a href="llms.txt">llms.txt</a><a href="schemas/">Schemas</a><a href="performance/">Speed</a><a [href]="site.repository + '/issues'">Report a problem</a>
      </nav>
    </footer>
    <docs-search />
    <p class="said" role="status">{{ shell.said() }}</p>
  `,
})
export class App {
  protected readonly shell = inject(Shell);
  protected readonly site = inject(Content).site;
  protected readonly folderOf = folderOf;
  private readonly pages = viewChild.required<ElementRef<HTMLElement>>('pages');

  constructor() {
    const root = inject(DOCUMENT).documentElement;
    // The router scrolls by itself and does not know the room that the style sheet leaves for the header.
    inject(ViewportScroller).setOffset(() => [0, parseFloat(getComputedStyle(root).scrollPaddingTop) || 0]);
    afterNextRender(() => void this.shell.loadVersions());
  }

  protected skip(event: Event): void {
    event.preventDefault();
    const content = this.pages().nativeElement.querySelector<HTMLElement>('#content');
    content?.scrollIntoView();
    content?.focus({ preventScroll: true });
  }
}
