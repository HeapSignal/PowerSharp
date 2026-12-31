import { Component, ElementRef, afterNextRender, inject, input, signal, viewChild } from '@angular/core';
import { DomSanitizer, Meta } from '@angular/platform-browser';
import type { FrontData } from './content';
import { House } from './house';
import { Mix } from './mix';
import { Prose } from './prose';

/** The first page. Every slide, file and size on it was made by the code that the page shows. */
@Component({
  selector: 'docs-front',
  imports: [House, Mix, Prose],
  template: `
    <div class="front">
      <main id="content" tabindex="-1">
        <section class="hero">
          <div class="say">
            <h1>Make PowerPoint decks in C#</h1>
            <p>PowerSharp creates, reads, edits and draws presentations on Windows, macOS and Linux. It needs no Office, and it is free under the MIT license.</p>
            <p class="actions"><a class="button" href="guides/getting-started/">Get started</a> <a class="button quiet" href="playground/">Try it in the browser</a></p>
          </div>
          <docs-house [data]="data().house" />
        </section>
        <section class="mixer">
          <h2>What would you like?</h2>
          <docs-mix [data]="data().mix" />
        </section>
        <section class="game">
          <h2>This meeting is a PowerPoint file. Get out of it.</h2>
          <p>Click on things in the room. The clicks, the ways between the slides and all that moves are in the deck, so it plays here and in PowerPoint. <a href="files/meeting.pptx" download>Take it to your next meeting</a></p>
          <figure class="stage">
            @if (joined()) { <iframe [src]="game" title="A game: escape the meeting" sandbox="allow-scripts" allow="fullscreen"></iframe> }
            @else {
              <img src="slides/meeting.svg" width="1280" height="720" [alt]="data().game" loading="lazy">
              <button type="button" class="button" [disabled]="!ready()" (click)="joined.set(true)">Join the meeting</button>
            }
          </figure>
        </section>
        <section class="making">
          <h2>A slide is a few lines of code</h2>
          <p>Point at a part of the slide to find the lines that make it.</p>
          <div class="editor">
            <figure class="canvas"><div class="slide" (pointerleave)="picked.set('')">
              <img src="slides/harbor.svg" width="1280" height="720" alt="A slide with the title The harbor is busiest before seven, over a skyline of slim glowing columns, one for each quarter of an hour. A line leads from the highest to the number 38.">
              @for (pick of data().picks; track pick.name) {
                <button type="button" class="pick" [attr.aria-pressed]="picked() === pick.name" [attr.aria-label]="'Show the code of: ' + pick.name" [style.left.%]="pick.left" [style.top.%]="pick.top" [style.width.%]="pick.width" [style.height.%]="pick.height"
                  (pointerenter)="find(pick.name)" (focus)="find(pick.name)" (click)="find(pick.name)"></button>
              }
            </div></figure>
            <div class="script" tabindex="0" role="group" aria-label="The code that makes the slide" #script>
              @for (part of data().code; track $index) {
                <pre [attr.data-shape]="part.shape" [class.on]="part.shape && part.shape === picked()" (pointerenter)="picked.set(part.shape ?? '')"><code [docsProse]="part.html"></code></pre>
              }
            </div>
          </div>
        </section>
        <section class="sorter">
          <h2>What fits on a slide</h2>
          <p>There is no picture on any of these. The mountains are shapes, the glow is an effect, the chart keeps its workbook. <a href="files/gallery.html">Watch them as a show</a>, or <a href="files/gallery.pptx" download>take them apart in PowerPoint</a>.</p>
          <ol>
            @for (item of data().sheet; track item.name) {
              <li><a [href]="item.guide"><img [src]="item.picture" width="1280" height="720" [alt]="item.pictureText" loading="lazy"><b>{{ item.name }}</b></a><code>{{ item.code }}</code></li>
            }
          </ol>
        </section>
        <section class="formats">
          <h2>One deck, every format</h2>
          <p>The harbor slide, saved by the same library. Open the files and see for yourself.</p>
          <ul>
            @for (file of data().files; track file.extension) {
              <li><a [href]="'files/harbor.' + file.extension" download><b>.{{ file.extension }}</b><span>{{ file.meaning }}</span><code>{{ file.call }}</code><em>{{ file.kilobytes }} KB</em></a></li>
            }
          </ul>
        </section>
        <section class="agents">
          <div class="say">
            <h2>A model edits the deck, the library checks the edit</h2>
            <p>An agent reads a deck as compact JSON, sends a batch of operations, and gets a picture back to look at. A batch is applied completely or not at all, and it is refused when the deck has changed since the agent read it.</p>
            <p>The slide beside this text is the harbor slide after this request.</p>
            <p><a href="guides/agents/">Let an agent edit a deck</a></p>
          </div>
          <div class="request" [docsProse]="data().request"></div>
          <figure class="canvas"><img src="slides/harbor-changed.svg" width="1280" height="720" alt="The same slide with a new title, on dark plum." loading="lazy"></figure>
        </section>
        <section class="doors">
          <h2>Pick up where your work is</h2>
          <ul>
            <li><a href="guides/cli/">Convert files from a shell</a><span>The <code>powersharp</code> tool converts, checks and compares decks without a line of code.</span></li>
            <li><a href="guides/template-binding/">Fill a template with data</a><span>Keep the design in PowerPoint and bind text, tables and charts to JSON.</span></li>
            <li><a href="guides/markdown-to-deck/">Turn Markdown into slides</a><span>Headings become slides, lists and tables find their placeholders.</span></li>
            <li><a href="guides/deployment-profiles/">Run it on a server</a><span>Trimming, NativeAOT, containers, and limits for files that you do not trust.</span></li>
          </ul>
        </section>
      </main>
    </div>
  `,
})
export class Front {
  readonly data = input.required<FrontData>();
  protected readonly ready = signal(false);
  protected readonly joined = signal(false);
  protected readonly picked = signal('');
  protected readonly game = inject(DomSanitizer).bypassSecurityTrustResourceUrl('files/meeting.html');
  private readonly script = viewChild.required<ElementRef<HTMLElement>>('script');

  constructor() {
    inject(Meta).updateTag({ name: 'description', content: 'Create, read, edit and draw PowerPoint decks in C#, on every system and without Office.' });
    afterNextRender(() => this.ready.set(true));
  }

  protected find(shape: string): void {
    this.picked.set(shape);
    const script = this.script().nativeElement;
    const part = script.querySelector<HTMLElement>(`pre[data-shape="${shape}"]`);
    if (part) script.scrollTo({ top: part.offsetTop - 24, behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth' });
  }
}
