import { Component, ElementRef, afterRenderEffect, inject, input, signal } from '@angular/core';
import type { Link, ListData } from './content';

/** The pages beside a page; the part with the current page is open. The links are plain ones, because a namespace has hundreds of them. */
@Component({
  selector: 'docs-contents',
  template: `
    <nav class="contents" [attr.aria-label]="list().label">
      <button type="button" class="open-contents" [attr.aria-expanded]="open()" (click)="open.set(!open())">All pages</button>
      <div>
        @for (group of list().groups; track group.title) {
          <details [open]="has(group.links)"><summary>{{ group.title }}</summary><ul>
            @for (link of group.links; track link.to) { <li><a [href]="link.to" [attr.aria-current]="link.to === path() ? 'page' : null">{{ link.text }}</a></li> }
          </ul></details>
        }
      </div>
    </nav>
  `,
})
export class Contents {
  readonly list = input.required<ListData>();
  readonly path = input.required<string>();
  protected readonly open = signal(false);

  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    afterRenderEffect(() => {
      this.path();
      this.open.set(false);
      const list = host.querySelector<HTMLElement>('.contents');
      const current = host.querySelector<HTMLElement>('[aria-current]');
      if (!list || !current) return;
      const at = current.offsetTop - list.scrollTop;
      if (at < 0 || at > list.clientHeight - 40) list.scrollTop = current.offsetTop - list.clientHeight / 2;
    });
  }

  protected has(links: readonly Link[]): boolean {
    return links.some(link => link.to === this.path());
  }
}
