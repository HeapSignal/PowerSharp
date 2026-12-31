import { Component, DestroyRef, ElementRef, afterNextRender, computed, inject, input, linkedSignal, signal, viewChild } from '@angular/core';
import { DomSanitizer, Meta, type SafeResourceUrl } from '@angular/platform-browser';
import type { PlayData } from './content';
import { highlight } from './highlight';
import { type Answer, type Outcome, Runner } from './runner';

type Phase = 'new' | 'loading' | 'running' | 'idle';
interface Shown { readonly outcome?: Outcome; readonly slides: readonly string[]; readonly show?: string; readonly files: readonly { readonly name: string; readonly url: string; readonly size: string }[] }

const nothing: Shown = { slides: [], files: [] };

/** An editor beside the slide that comes of it. Until the visitor agrees to the download, the slide is the one that was made while the site was built. */
@Component({
  selector: 'docs-playground',
  host: { '(window:hashchange)': 'follow()' },
  template: `
    @let page = data();
    <main id="content" class="play" tabindex="-1">
      <h1>{{ page.heading }}</h1>
      <p class="lead">{{ page.kind === 'code' ? 'Change the code, run it, and see the slide that it makes. The deck that the code saves is the deck that you see.' : 'Edit the JSON operations or the Markdown, run them, and see the deck.' }}
        There is also the <a [href]="page.other.to">{{ page.other.text }}</a>.</p>
      <nav class="examples" aria-label="Examples">
        @if (ready()) {
          <div class="themes" role="group" aria-label="Themes">
            @for (item of themes(); track item.name) { <button type="button" [attr.aria-pressed]="item.name === theme()" (click)="open(item.name)">{{ item.name }} <small>{{ item.count }}</small></button> }
          </div>
        }
        <ul #film>
          @for (item of page.examples; track item.id) {
            <li [hidden]="ready() && item.group !== theme()"><a [id]="item.id" [href]="page.path + '#' + item.id" [attr.aria-current]="item === example() ? 'true' : null" (click)="choose($event, item.id)">
              <img [src]="item.picture" width="1280" height="720" [alt]="item.pictureText" loading="lazy">{{ item.name }}@if (item.show) { <small>moves</small> }</a></li>
          }
        </ul>
      </nav>
      <div class="about">
        <div><h2>{{ example().name }}</h2><p>{{ example().about }} <a [href]="example().guide.to">Read the guide: {{ example().guide.text }}</a></p></div>
        <div class="step"><button type="button" [disabled]="!ready()" (click)="step(-1)">Previous</button><button type="button" [disabled]="!ready()" (click)="step(1)">Next</button></div>
      </div>
      <div class="bench">
        <section class="input" aria-label="Input">
          @if (phase() === 'new') {
            <section class="warning" aria-labelledby="warning">
              <h2 id="warning">Running this uses WebAssembly</h2>
              <ul>
                <li>It downloads about <b>{{ page.megabytes }} MB</b> once: {{ page.kind === 'code' ? '.NET, PowerSharp and the C# compiler' : '.NET and PowerSharp' }}. Think of that on a mobile connection.</li>
                <li>The large files come from Cloudflare, which sees your address on the internet as GitHub does for this site.</li>
                <li>The first result can take 20 seconds or more. After that it takes a few seconds.</li>
                <li>It needs a lot of memory. A phone or an old computer may not manage it.</li>
                <li>{{ page.kind === 'code' ? 'The code runs in this tab, on your computer. Nothing is sent anywhere. Paste only code that you trust.' : 'Everything stays in this tab. Nothing is sent anywhere.' }}</li>
              </ul>
              <button type="button" class="button" [disabled]="!ready() || !isThere()" (click)="run()" #agree>Download {{ page.megabytes }} MB and run</button>
              <p class="unscripted">The playground needs scripts. The examples are explained in the <a href="guides/getting-started/">guides</a>.</p>
            </section>
          }
          <div class="bar">
            <b>{{ example().kind === 'code' ? 'Program.cs' : example().kind === 'markdown' ? 'document.md' : 'operations.json' }}</b>
            @if (example().hasTwin) { <a class="twin" [href]="page.other.to + '#' + example().id">{{ page.kind === 'code' ? 'See it as JSON' : 'See it in C#' }}</a> }
            @if (changed()) { <button type="button" (click)="reset()">Undo my changes</button> }
            <button type="button" (click)="copy()">Copy</button>
            @if (busy()) { <button type="button" class="go" (click)="stop()">Stop</button> }
            @else if (phase() === 'idle') { <button type="button" class="go" [disabled]="!isThere()" aria-keyshortcuts="Control+Enter Meta+Enter" (click)="run()">Run</button> }
          </div>
          <div class="write">
            <div class="paper">
              <pre class="lines" aria-hidden="true">{{ lines() }}</pre>
              <pre class="colors" aria-hidden="true"><code [innerHTML]="colors()"></code></pre>
              <textarea [value]="text()" [readOnly]="!ready() || !isThere()" (input)="write(field.value)" (keydown)="key($event)" [attr.aria-label]="'Edit the example: ' + example().name" aria-describedby="keys" spellcheck="false" autocapitalize="off" autocomplete="off" wrap="off" #field></textarea>
            </div>
          </div>
          <p class="keys" id="keys">Ctrl+Enter runs it. Tab indents; press Escape first to leave the editor with Tab.</p>
        </section>
        <section class="result" aria-label="Result">
          <figure>
            @if (show(); as show) { <iframe class="show" sandbox="allow-scripts" allow="fullscreen" [src]="show" [title]="'Slide show: ' + example().pictureText"></iframe> }
            @else if (shown().slides[at()]; as slide) { <img [src]="slide" width="1280" height="720" [alt]="'Slide ' + (at() + 1) + (shown().outcome?.slides?.[at()] ? ': ' + shown().outcome?.slides?.[at()] : '')"> }
            @else if (!shown().outcome) { <img [src]="example().picture" width="1280" height="720" [alt]="example().pictureText"> }
            @else { <div class="blank">{{ busy() ? 'Drawing' : 'No slide' }}</div> }
          </figure>
          @if (hasShow() && !plays()) { <button type="button" class="again" (click)="plays.set(true)">Play the show</button> }
          @if (shown().slides.length > 1) {
            <div class="strip" role="group" aria-label="Slides">
              @for (slide of shown().slides; track slide) { <button type="button" [attr.aria-pressed]="!show() && $index === at()" [attr.aria-label]="'Show slide ' + ($index + 1)" (click)="at.set($index); plays.set(false)"><img [src]="slide" width="1280" height="720" alt=""></button> }
            </div>
          }
          <p class="state" role="status" [class.busy]="busy()">{{ state() }}</p>
          @if (phase() === 'loading' && total()) { <progress [value]="done()" [max]="total()" aria-label="Download"></progress> }
          @if (shown().outcome?.problems; as problems) {
            @if (problems.length) {
              <ul class="problems">
                @for (problem of problems; track $index) {
                  <li><span class="tag" [class.error]="problem.severity === 'error'">{{ problem.severity }}</span>
                    @if (problem.line) { <button type="button" (click)="go(problem.line)">Line {{ problem.line }}</button> } @else if (problem.operation) { <span>Operation {{ problem.operation }}</span> }
                    @if (problem.code) { <code>{{ problem.code }}</code> } {{ problem.message }}</li>
                }
              </ul>
            }
          }
          @if (shown().files.length) {
            <ul class="made" aria-label="Files that were made">
              @for (file of shown().files; track file.url) { <li><a [href]="file.url" [download]="file.name">{{ file.name }}</a> {{ file.size }}</li> }
            </ul>
          }
          @if (output(); as output) { <h2>{{ page.kind === 'code' ? 'Console' : 'Answer' }}</h2><pre class="output" tabindex="0">{{ output }}</pre> }
        </section>
      </div>
    </main>
  `,
})
export class Playground {
  readonly data = input.required<PlayData>();
  protected readonly phase = signal<Phase>('new');
  protected readonly ready = signal(false);
  protected readonly busy = computed(() => this.phase() === 'loading' || this.phase() === 'running');
  private readonly chosen = signal('');
  protected readonly example = computed(() => this.data().examples.find(item => item.id === this.chosen()) ?? this.data().examples[0]!);
  protected readonly themes = computed(() => [...new Set(this.data().examples.map(item => item.group))].map(name => ({ name, count: this.data().examples.filter(item => item.group === name).length })));
  /** The theme whose examples are in the strip: that of the example, until the visitor opens another one. */
  protected readonly theme = linkedSignal(() => this.example().group);
  /** What the visitor made of each example, as long as the page is open. */
  private readonly drafts = new Map<string, string>();
  /** The texts that are files of their own, by the example, as far as they are loaded. */
  private readonly sources = signal<ReadonlyMap<string, string>>(new Map());
  private readonly original = computed(() => this.example().source ? this.sources().get(this.example().id) : this.example().text);
  /** Whether the text of the example is there. */
  protected readonly isThere = computed(() => this.original() !== undefined);
  protected readonly text = linkedSignal(() => this.drafts.get(this.example().id) ?? this.original() ?? '');
  protected readonly changed = computed(() => this.isThere() && this.text() !== this.original());
  protected readonly colors = computed(() => highlight(this.text(), this.example().kind) + '\n');
  protected readonly lines = computed(() => this.text().split('\n').map((_, index) => index + 1).join('\n'));
  protected readonly shown = signal(nothing);
  protected readonly at = signal(0);
  /** Whether the visitor sees the show, when there is one, and not the picture of a slide. */
  protected readonly plays = signal(true);
  private readonly address = computed(() => this.shown().outcome ? this.shown().show : this.example().show);
  protected readonly hasShow = computed(() => this.address() !== undefined);
  private readonly sanitizer = inject(DomSanitizer);
  /** The show has a script, and the code of the visitor made it. The frame has no access to the page: it has an origin of its own. */
  protected readonly show = computed<SafeResourceUrl | undefined>(() => {
    const address = this.address();
    return address && this.plays() ? this.sanitizer.bypassSecurityTrustResourceUrl(address) : undefined;
  });
  protected readonly done = signal(0);
  protected readonly total = signal(0);
  protected readonly message = signal('');
  protected readonly state = computed(() => this.message() || (this.shown().outcome ? '' : 'This slide was made when the site was built. Run the example to make your own.'));
  protected readonly output = computed(() => {
    const output = this.shown().outcome?.output ?? '';
    if (this.data().kind === 'code' || output === '') return output;
    try { return JSON.stringify(JSON.parse(output), undefined, 2); } catch { return output; }
  });
  private readonly field = viewChild.required<ElementRef<HTMLTextAreaElement>>('field');
  private readonly film = viewChild.required<ElementRef<HTMLUListElement>>('film');
  private readonly agree = viewChild<ElementRef<HTMLButtonElement>>('agree');
  private readonly runner = new Runner();
  /** The number of the last run. What an earlier one still sends is not shown. */
  private turn = 0;
  private began = 0;
  private took = 0;
  private leaves = false;

  constructor() {
    const meta = inject(Meta);
    afterNextRender(() => {
      meta.updateTag({ name: 'description', content: this.data().description });
      this.chosen.set(decodeURIComponent(location.hash.slice(1)));
      this.ready.set(true);
      void this.load();
    });
    inject(DestroyRef).onDestroy(() => {
      this.turn += 1;
      this.runner.stop();
      this.forget();
    });
  }

  protected choose(event: MouseEvent, id: string): void {
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    this.take(id);
  }

  /** The example before or after this one, around the end. */
  protected step(by: number): void {
    const all = this.data().examples;
    const { id } = all[(all.indexOf(this.example()) + by + all.length) % all.length]!;
    this.take(id);
    this.theme.set(this.example().group);
    // The strip shows the theme only after the page was drawn again.
    requestAnimationFrame(() => {
      const film = this.film().nativeElement;
      const card = film.querySelector<HTMLElement>('[aria-current]')!;
      film.scrollTo({ left: card.offsetLeft - (film.clientWidth - card.offsetWidth) / 2 });
    });
  }

  protected open(theme: string): void {
    this.theme.set(theme);
    this.film().nativeElement.scrollTo({ left: 0 });
  }

  /** Somebody came by a link to another example of the page, or changed the address. */
  protected follow(): void {
    const id = decodeURIComponent(location.hash.slice(1));
    if (id !== this.example().id && this.data().examples.some(item => item.id === id)) this.take(id);
  }

  private take(id: string): void {
    if (this.busy()) this.stop();
    this.chosen.set(id);
    history.replaceState(history.state, '', `${location.pathname}#${id}`);
    this.display(nothing);
    this.message.set('');
    void this.load();
  }

  /** Loads the text of the example when it is a file of its own. */
  private async load(): Promise<void> {
    const { id, source } = this.example();
    if (!source || this.sources().has(id)) return;
    try {
      const answer = await fetch(new URL(source, document.baseURI));
      if (!answer.ok) throw new Error(`${answer.status}`);
      const text = await answer.text();
      this.sources.update(sources => new Map(sources).set(id, text));
    } catch {
      if (id === this.example().id) this.message.set('The text of the example could not be loaded. Choose it again.');
    }
  }

  protected write(text: string): void {
    this.text.set(text);
    this.drafts.set(this.example().id, text);
  }

  protected reset(): void {
    this.write(this.original()!);
    this.field().nativeElement.focus();
  }

  protected async copy(): Promise<void> {
    let said = 'Copied';
    try { await navigator.clipboard.writeText(this.text()); } catch { said = 'It was not copied. Select it and copy it by hand.'; }
    this.message.set(said);
  }

  protected run(): void {
    if (this.busy() || !this.isThere()) return;
    const example = this.example();
    const turn = this.turn += 1;
    this.phase.set(this.phase() === 'new' ? 'loading' : 'running');
    this.message.set(this.phase() === 'loading' ? 'Downloading' : 'Running');
    this.began = performance.now();
    this.took = 0;
    this.runner.run(example.kind, this.text(), example.deck, answer => { if (turn === this.turn) this.hear(answer); });
  }

  protected stop(): void {
    this.turn += 1;
    this.runner.stop();
    this.phase.set('idle');
    this.message.set('Stopped. The next run starts .NET again, which takes longer.');
  }

  private hear(answer: Answer): void {
    switch (answer.type) {
      case 'loading':
        this.phase.set('loading');
        this.done.set(answer.done);
        this.total.set(answer.total);
        this.message.set('Downloading');
        break;
      case 'ready':
        // The first run is the slow one, because .NET has to get going.
        this.message.set(this.phase() === 'loading' ? 'Running for the first time, which takes a while' : 'Running');
        this.phase.set('running');
        break;
      case 'outcome':
        this.display({ outcome: answer.outcome, slides: [], files: answer.files.map(file => ({ name: file.name, url: URL.createObjectURL(new Blob([file.bytes])), size: `${Math.max(1, Math.round(file.bytes.length / 1024))} KB` })) });
        if (answer.outcome.slides.length > 0) this.message.set('Drawing');
        break;
      case 'slide':
        this.shown.update(shown => ({ ...shown, slides: [...shown.slides, URL.createObjectURL(new Blob([answer.svg], { type: 'image/svg+xml' }))] }));
        break;
      case 'show':
        this.shown.update(shown => ({ ...shown, show: URL.createObjectURL(new Blob([answer.html], { type: 'text/html' })) }));
        this.took = performance.now() - this.began;
        this.message.set('It plays. The small pictures of the slides follow');
        break;
      case 'done':
        this.phase.set('idle');
        this.message.set(this.summary());
        break;
      case 'failed':
        this.phase.set('idle');
        this.display({ ...nothing, outcome: { problems: [{ severity: 'error', code: '', message: answer.message, line: 0, operation: 0 }], output: '', deck: null, slides: [] } });
        this.message.set('It did not run.');
        break;
    }
  }

  private summary(): string {
    const { outcome, slides } = this.shown();
    const errors = outcome?.problems.filter(problem => problem.severity === 'error').length ?? 0;
    const seconds = ((this.took || performance.now() - this.began) / 1000).toFixed(1);
    if (errors > 0) return errors === 1 ? '1 error' : `${errors} errors`;
    if (!outcome?.deck) return 'It ran, but it saved no deck. End the code with deck.Save("deck.pptx") to see the slides.';
    const all = outcome.slides.length;
    if (all === 0) return `${outcome.deck} has no slides.`;
    return `${all === 1 ? '1 slide' : `${all} slides`} in ${seconds} seconds${slides.length > 0 && slides.length < all ? `; the first ${slides.length} are shown` : ''}`;
  }

  private display(shown: Shown): void {
    this.forget();
    this.at.set(0);
    this.plays.set(true);
    this.shown.set(shown);
  }

  private forget(): void {
    const { show } = this.shown();
    for (const url of [...this.shown().slides, ...(show ? [show] : []), ...this.shown().files.map(file => file.url)]) URL.revokeObjectURL(url);
  }

  /** Puts the cursor into a line that has a problem. */
  protected go(line: number): void {
    const field = this.field().nativeElement;
    const before = this.text().split('\n').slice(0, line - 1);
    const start = before.reduce((sum, text) => sum + text.length + 1, 0);
    field.focus();
    field.setSelectionRange(start, start + (this.text().split('\n')[line - 1]?.length ?? 0));
    const paper = field.closest('.write')!;
    paper.scrollTo({ top: field.scrollHeight * (line - 1) / this.text().split('\n').length - paper.clientHeight / 2 });
  }

  protected key(event: KeyboardEvent): void {
    const field = this.field().nativeElement;
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      // Nothing is downloaded before the warning was read.
      if (this.phase() === 'new') this.agree()?.nativeElement.focus();
      else this.run();
    } else if (event.key === 'Tab' && !this.leaves && !event.shiftKey && !event.ctrlKey && !event.altKey) {
      event.preventDefault();
      this.type(this.data().kind === 'code' ? '    ' : '  ');
    } else if (event.key === 'Enter' && !event.isComposing) {
      event.preventDefault();
      this.type('\n' + /^[ \t]*/.exec(field.value.slice(field.value.lastIndexOf('\n', field.selectionStart - 1) + 1, field.selectionStart))![0]);
    }
    this.leaves = event.key === 'Escape';
  }

  /** As if it were typed, so the browser can undo it. */
  private type(text: string): void {
    // Deprecated, but nothing else keeps the history of the field.
    document.execCommand('insertText', false, text);
  }
}
