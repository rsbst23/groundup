import { copyFileSync, existsSync, mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import type { Browser, BrowserContext, Locator, Page } from '@playwright/test';
import { assemble, type Piece } from './assemble';
import { speak, type Spoken, Voices } from './narration';
import { installOverlay, type Box } from './overlay';
import { ADDRESS_BAR, HEIGHT, WIDTH } from './size';

export { ADDRESS_BAR, HEIGHT, WIDTH } from './size';

const sleep = (ms: number) => new Promise((done) => setTimeout(done, ms));

/** Where everything of the demos is written, under `demo/`. */
const DEMO = resolve(process.cwd(), 'demo');

/**
 * One browser of a recording: a person in the app, the Keycloak console, or the slides. Its own recorded context, so
 * its own video file; the director cuts the parts shown into the final video. Its time starts when its page opens.
 */
export class Actor {
  private readonly started: number;
  private captionText: string | null = null;
  /** The page's addresses over its recording, for the address bar. */
  readonly addresses: { at: number; url: string }[] = [];

  private constructor(
    readonly name: string,
    readonly context: BrowserContext,
    readonly page: Page,
    readonly showsAddress: boolean,
  ) {
    this.started = Date.now();
    page.on('framenavigated', (frame) => {
      if (frame === page.mainFrame()) {
        this.addresses.push({ at: this.now(), url: frame.url() });
      }
    });
    // A full page load (Keycloak, another host) loses the overlay's state: put the caption back
    page.on('load', () => {
      void this.page.evaluate((text) => window.__demo?.caption(text), this.captionText).catch(() => undefined);
    });
  }

  static async open(browser: Browser, dir: string, name: string, showsAddress: boolean): Promise<Actor> {
    const size = { width: WIDTH, height: showsAddress ? HEIGHT - ADDRESS_BAR : HEIGHT };
    const context = await browser.newContext({
      viewport: size,
      recordVideo: { dir: join(dir, name), size },
      baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    });
    await context.addInitScript(installOverlay);
    const page = await context.newPage();
    return new Actor(name, context, page, showsAddress);
  }

  /** Milliseconds since this browser's recording started. */
  now(): number {
    return Date.now() - this.started;
  }

  /** The caption at the bottom (null: none). */
  async caption(text: string | null): Promise<void> {
    this.captionText = text;
    await this.page.evaluate((t) => window.__demo?.caption(t), text);
  }

  /** Draws boxes around the elements (none: clears them). */
  async highlight(...targets: Locator[]): Promise<void> {
    // The first one in view (a section further down the page); the boxes are in the viewport's coordinates
    await targets[0]?.scrollIntoViewIfNeeded();
    const boxes: Box[] = [];
    for (const target of targets) {
      const box = await target.boundingBox();
      if (box) {
        boxes.push(box);
      }
    }
    await this.page.evaluate((b) => window.__demo?.highlight(b), boxes);
  }

  /** On a slide: highlights its parts by `data-id`, or code lines by number. */
  async highlightSlide(...parts: (string | number)[]): Promise<void> {
    await this.highlight(...parts.map((p) => this.page.locator(typeof p === 'number' ? `[data-line="${p}"]` : `[data-id="${p}"]`)));
  }

  /** Moves the pointer to the element, as a person would, then clicks it. */
  async click(target: Locator): Promise<void> {
    await this.pointAt(target);
    await this.page.evaluate(() => window.__demo?.press());
    await sleep(150);
    await target.click();
  }

  /** Moves the pointer over the element and waits there a moment. */
  async pointAt(target: Locator, ms = 650): Promise<void> {
    await target.scrollIntoViewIfNeeded();
    const box = await target.boundingBox();
    if (box) {
      await this.page.evaluate(([x, y, t]) => window.__demo?.pointerTo(x!, y!, t!), [box.x + box.width / 2, box.y + box.height / 2, ms]);
      await sleep(ms + 100);
    }
  }

  /** Types into the field at a readable speed. */
  async type(target: Locator, text: string): Promise<void> {
    await this.click(target);
    await target.pressSequentially(text, { delay: 55 });
  }

  /** Shows a slide (a whole page from slides.ts). */
  async show(html: string): Promise<void> {
    await this.page.setContent(html, { waitUntil: 'load' });
    await this.page.evaluate((t) => window.__demo?.caption(t), this.captionText);
  }

  async pause(ms: number): Promise<void> {
    await sleep(ms);
  }
}

/** What a scene gives its action: cuts and switches between browsers while the narration goes on. */
export class SceneRun {
  readonly pieces: Piece[] = [];
  private current: { actor: Actor; from: number } | null = null;

  constructor(
    actor: Actor,
    /** How long the narration plays, and the silence before it. */
    readonly narrationMs: number,
    readonly leadMs: number,
  ) {
    this.open(actor);
  }

  /** Waits until the narration is at `fraction` of its length (0 to 1), on screen; at once if it is past that. */
  async at(fraction: number): Promise<void> {
    const wait = this.leadMs + fraction * this.narrationMs - this.shownMs();
    if (wait > 0) {
      await sleep(wait);
    }
  }

  private open(actor: Actor): void {
    this.current = { actor, from: actor.now() };
  }

  /** Ends what is on screen now. */
  close(): void {
    if (this.current) {
      this.pieces.push({ actor: this.current.actor, from: this.current.from, to: this.current.actor.now() });
      this.current = null;
    }
  }

  /** Time on screen so far. */
  shownMs(): number {
    const done = this.pieces.reduce((sum, p) => sum + (p.to - p.from), 0);
    return done + (this.current ? this.current.actor.now() - this.current.from : 0);
  }

  /** Does `work` off camera (the video skips it), then goes on in `then` (the same browser by default). */
  async cut(work: () => Promise<void>, then?: Actor): Promise<void> {
    const next = then ?? this.current?.actor;
    this.close();
    await work();
    if (next) {
      this.open(next);
    }
  }

  /** Goes on in another browser. */
  switchTo(actor: Actor): void {
    this.close();
    this.open(actor);
  }
}

/** A narrated scene: what the voice says, the browser it starts in, and what happens. */
export interface Scene {
  narration: string;
  on: Actor;
  /** Silence before the voice starts. */
  leadMs?: number;
  /** Time after the voice, before the next scene. */
  tailMs?: number;
}

/**
 * Records one video (series.md): its browsers, its narrated scenes in order, then the cut. Between scenes, and inside
 * `cut`, work is off camera. `finish` closes the browsers and writes `demo/videos/{id}.mp4`.
 */
export class Director {
  private readonly actors: Actor[] = [];
  private readonly pieces: Piece[] = [];
  private readonly dir: string;

  constructor(
    private readonly browser: Browser,
    readonly id: string,
    private readonly voice: string = Voices.Andrew,
  ) {
    this.dir = join(DEMO, '.recordings', id);
    rmSync(this.dir, { recursive: true, force: true });
    mkdirSync(this.dir, { recursive: true });
  }

  /** A browser of the recording; `showsAddress` for an app's (the address bar is drawn above it). */
  async actor(name: string, showsAddress = true): Promise<Actor> {
    const actor = await Actor.open(this.browser, this.dir, name, showsAddress);
    this.actors.push(actor);
    return actor;
  }

  /** Speaks the lines of the video first, so a scene knows how long it lasts. */
  async voiceOf(text: string): Promise<Spoken> {
    return speak(text, this.voice, join(DEMO, '.narration'));
  }

  /** A scene: on screen at least as long as its narration, plus its lead and tail. */
  async scene(scene: Scene, action: (run: SceneRun) => Promise<void>): Promise<void> {
    const spoken = await this.voiceOf(scene.narration);
    const lead = scene.leadMs ?? 400;
    const tail = scene.tailMs ?? 700;
    for (const actor of this.actors) {
      await actor.caption(null).catch(() => undefined);
      await actor.highlight().catch(() => undefined);
    }
    const run = new SceneRun(scene.on, spoken.durationMs, lead);
    await action(run);
    const left = lead + spoken.durationMs + tail - run.shownMs();
    if (left > 0) {
      await sleep(left);
    }
    run.close();
    const [first, ...rest] = run.pieces;
    if (first) {
      this.pieces.push({ ...first, narration: spoken, leadMs: lead }, ...rest);
    }
  }

  /** Closes every browser (the videos are written then) and cuts the video; returns its path. */
  async finish(): Promise<string> {
    const videos = new Map<Actor, string>();
    for (const actor of this.actors) {
      const video = actor.page.video();
      await actor.context.close();
      if (video) {
        videos.set(actor, await video.path());
      }
    }
    const font = join(this.dir, 'font.ttf');
    for (const candidate of ['C:/Windows/Fonts/segoeui.ttf', 'C:/Windows/Fonts/arial.ttf', '/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf']) {
      if (existsSync(candidate)) {
        copyFileSync(candidate, font);
        break;
      }
    }
    const out = join(DEMO, 'videos', `${this.id}.mp4`);
    mkdirSync(join(DEMO, 'videos'), { recursive: true });
    writeFileSync(join(this.dir, 'pieces.json'), JSON.stringify(this.pieces.map((p) => ({ ...p, actor: p.actor.name })), null, 2));
    assemble(this.pieces, videos, this.dir, out);
    return out;
  }
}
