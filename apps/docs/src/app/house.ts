import { Component, DestroyRef, ElementRef, afterNextRender, computed, inject, input, signal, viewChild } from '@angular/core';
import type { FrontData } from './content';

type Story = FrontData['house']['stories'][number];

/** A deck as a flip book: whoever drags across the slide goes through a day of 48 slides, and finds a story by a click at the right place and time. It plays by itself until then. */
@Component({
  selector: 'docs-house',
  template: `
    <figure class="flip">
      <div class="reel" #reel (pointerdown)="grab($event)" (pointermove)="drag($event)" (pointerup)="look($event)">
        @for (time of data().times; track time) {
          @if ($index === 0 || ready()) { <img [src]="'slides/house/' + $index + '.svg'" width="1280" height="720" [alt]="$index === 0 ? data().picture : ''" [class.on]="$index === at()" [class.under]="$index === last()" draggable="false"> }
        }
        @for (story of now(); track story.name) {
          <button type="button" class="story" [class.found]="found().has(story.name)" [attr.aria-label]="found().has(story.name) ? story.text : 'Look closer: ' + story.name" [style.left.%]="story.left" [style.top.%]="story.top" [style.width.%]="story.width" [style.height.%]="story.height" (click)="$event.detail === 0 && find(story)"></button>
        }
      </div>
      <p class="tale" aria-live="polite"><b>{{ found().size }} of {{ data().stories.length }} stories</b> {{ said() }}</p>
      <div class="day">
        <button type="button" [disabled]="!ready()" (click)="plays() ? pause() : play()">{{ plays() ? 'Pause' : 'Play' }}</button>
        <input type="range" min="0" [max]="data().times.length - 1" [value]="at()" [disabled]="!ready()" aria-label="Time of day" [attr.aria-valuetext]="time()" (input)="turn(+$any($event.target).value)">
        <output>{{ time() }}</output>
      </div>
      <figcaption>48 slides from one deck, made in C#. PowerPoint plays it as a film. <a href="files/house.pptx" download>Take the deck</a></figcaption>
    </figure>
  `,
})
export class House {
  readonly data = input.required<FrontData['house']>();
  protected readonly at = signal(0);
  /** The slide before stays below the new one until that is drawn. */
  protected readonly last = signal(0);
  protected readonly ready = signal(false);
  protected readonly plays = signal(false);
  protected readonly time = computed(() => this.data().times[this.at()]);
  protected readonly found = signal<ReadonlySet<string>>(new Set());
  protected readonly said = signal('Drag across the house to change the time. When you see something odd, click on it.');
  /** What can be found at this time. */
  protected readonly now = computed(() => this.data().stories.filter(story => story.from <= this.at() && this.at() <= story.to));
  private from = 0;
  private readonly reel = viewChild.required<ElementRef<HTMLElement>>('reel');
  private clock: ReturnType<typeof setInterval> | undefined;

  constructor() {
    afterNextRender(async () => {
      this.ready.set(true);
      // The film begins when all of it is there.
      await new Promise(next => setTimeout(next));
      await Promise.allSettled([...this.reel().nativeElement.querySelectorAll('img')].map(image => image.decode()));
      if (this.at() === 0 && !matchMedia('(prefers-reduced-motion: reduce)').matches) this.play();
    });
    inject(DestroyRef).onDestroy(() => clearInterval(this.clock));
  }

  protected play(): void {
    this.pause();
    this.plays.set(true);
    this.clock = setInterval(() => { if (!document.hidden) this.show((this.at() + 1) % this.data().times.length); }, 420);
  }

  protected pause(): void {
    clearInterval(this.clock);
    this.plays.set(false);
  }

  protected turn(to: number): void {
    this.pause();
    this.show(to);
  }

  protected grab(event: PointerEvent): void {
    // A finger lets go of the slide by itself when the page scrolls.
    this.reel().nativeElement.setPointerCapture(event.pointerId);
    this.from = event.clientX;
    this.pause();
  }

  protected drag(event: PointerEvent): void {
    // A hand that shakes while it clicks does not change the time.
    if (!this.ready() || event.buttons === 0 || (this.from >= 0 && Math.abs(event.clientX - this.from) < 6)) return;
    this.from = -1;
    const { left, width } = this.reel().nativeElement.getBoundingClientRect();
    const count = this.data().times.length;
    this.turn(Math.max(0, Math.min(count - 1, Math.floor((event.clientX - left) / width * count))));
  }

  /** A click that did not become a drag: is there a story at this place? */
  protected look(event: PointerEvent): void {
    if (!this.ready() || this.from < 0) return;
    const { left, top, width, height } = this.reel().nativeElement.getBoundingClientRect();
    const [x, y] = [(event.clientX - left) / width * 100, (event.clientY - top) / height * 100];
    const inside = (story: Story) => story.left <= x && x <= story.left + story.width && story.top <= y && y <= story.top + story.height;
    const story = this.now().find(inside);
    if (story) this.find(story);
    else this.said.set(this.data().stories.some(other => inside(other) && !this.found().has(other.name)) ? 'Nothing here now. Come back at another time.' : 'Nothing to see here.');
  }

  protected find(story: Story): void {
    this.pause();
    this.found.update(found => new Set(found).add(story.name));
    this.said.set(story.text + (this.found().size === this.data().stories.length ? ' That was the last one. You know these people now.' : ''));
  }

  private show(to: number): void {
    if (to === this.at()) return;
    this.last.set(this.at());
    this.at.set(to);
  }
}
