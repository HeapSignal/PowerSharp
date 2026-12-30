import { Directive, ElementRef, effect, inject, input } from '@angular/core';
import { Shell } from './shell';

/** The text of a page. It is written by tools/DocsSite from the files of the repository, so it is put in as it is. */
@Directive({ selector: '[docsProse]', host: { '(click)': 'copy($event)' } })
export class Prose {
  readonly docsProse = input.required<string>();
  private readonly shell = inject(Shell);

  constructor() {
    const element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    let shown: string | undefined;
    effect(() => {
      const html = this.docsProse();
      // The first page is in the document already.
      if (html !== shown && !(shown === undefined && element.childNodes.length > 0)) element.innerHTML = html;
      shown = html;
    });
  }

  protected async copy(event: Event): Promise<void> {
    const button = (event.target as Element).closest<HTMLButtonElement>('.copy');
    if (!button) return;
    try {
      await navigator.clipboard.writeText(button.parentElement?.querySelector('code')?.textContent ?? '');
      button.textContent = 'Copied';
      this.shell.said.set('Copied');
    } catch {
      button.textContent = 'Select and copy by hand';
      this.shell.said.set('The code was not copied. Select it and copy it by hand.');
    }
    setTimeout(() => { button.textContent = 'Copy'; this.shell.said.set(''); }, 1800);
  }
}
