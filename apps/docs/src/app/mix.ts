import { Component, afterNextRender, computed, input, signal } from '@angular/core';
import type { FrontData } from './content';

/** A sentence with words to choose. There is a slide for every way to say it. */
@Component({
  selector: 'docs-mix',
  template: `
    <div class="mix">
      <p class="sentence">Make a slide about
        <select aria-label="What the slide is about" [disabled]="!ready()" (change)="topic.set(+$any($event.target).value)">@for (one of data().topics; track one.id) { <option [value]="$index" [selected]="$index === topic()">{{ one.name }}</option> }</select>, told by
        <select aria-label="Who tells it" [disabled]="!ready()" (change)="teller.set(+$any($event.target).value)">@for (one of data().tellers; track one.id) { <option [value]="$index" [selected]="$index === teller()">{{ one.name }}</option> }</select>, looking like
        <select aria-label="What it looks like" [disabled]="!ready()" (change)="look.set(+$any($event.target).value)">@for (one of data().looks; track one.id) { <option [value]="$index" [selected]="$index === look()">{{ one.name }}</option> }</select>.
      </p>
      <p class="actions"><button type="button" class="button" [disabled]="!ready()" (click)="surprise()">Surprise me</button> <a href="files/mix.pptx" download>Take all {{ data().pictures.length }} slides</a></p>
    </div>
    <figure class="canvas" aria-live="polite"><img [src]="picture()" width="1280" height="720" [alt]="text()" loading="lazy"></figure>
  `,
})
export class Mix {
  readonly data = input.required<FrontData['mix']>();
  protected readonly ready = signal(false);
  protected readonly topic = signal(0);
  protected readonly teller = signal(0);
  protected readonly look = signal(0);
  protected readonly picture = computed(() => `slides/mix/${this.data().topics[this.topic()]!.id}-${this.data().tellers[this.teller()]!.id}-${this.data().looks[this.look()]!.id}.svg`);
  protected readonly text = computed(() => this.data().pictures[(this.topic() * this.data().tellers.length + this.teller()) * this.data().looks.length + this.look()]!);

  constructor() {
    afterNextRender(() => this.ready.set(true));
  }

  /** Another look each time, because that changes the most. */
  protected surprise(): void {
    const { topics, tellers, looks } = this.data();
    this.topic.set(Math.floor(Math.random() * topics.length));
    this.teller.set(Math.floor(Math.random() * tellers.length));
    this.look.update(look => (look + 1 + Math.floor(Math.random() * (looks.length - 1))) % looks.length);
  }
}
