/**
 * What the recordings draw on top of a page (series.md): the caption at the bottom, highlights around what the
 * narration names, and a mouse pointer (a headless browser records none). Installed in every page of a recorded
 * context with `addInitScript`; the director calls `window.__demo` and re-applies the caption after a page load.
 */

/** A box to draw, in the page's viewport coordinates. */
export interface Box {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** The functions the recorded pages get, on `window.__demo`. */
export interface DemoOverlay {
  caption(text: string | null): void;
  highlight(boxes: Box[]): void;
  pointerTo(x: number, y: number, ms: number): void;
  press(): void;
}

declare global {
  interface Window {
    __demo?: DemoOverlay;
  }
}

/** Runs in the page (serialized by Playwright): it may use nothing from this module. */
export function installOverlay(): void {
  if (window.__demo) {
    return;
  }
  const style = `
    #demo-layer { position: fixed; inset: 0; pointer-events: none; z-index: 2147483647; font-family: 'Segoe UI', Roboto, sans-serif; }
    #demo-caption { position: absolute; left: 50%; bottom: 44px; transform: translateX(-50%); width: max-content; max-width: 1500px;
      padding: 14px 28px; border-radius: 12px; background: rgba(15, 23, 42, 0.88); border: 1px solid rgba(255, 255, 255, 0.22); color: #fff; font-size: 30px;
      line-height: 1.3; text-align: center; box-shadow: 0 8px 30px rgba(0,0,0,.35); opacity: 0; transition: opacity .35s; }
    #demo-caption.on { opacity: 1; }
    .demo-box { position: absolute; border: 4px solid #ffb300; border-radius: 10px;
      box-shadow: 0 0 0 6px rgba(255,179,0,.25), 0 0 24px rgba(255,179,0,.55); opacity: 0; transition: opacity .3s; }
    .demo-box.on { opacity: 1; }
    #demo-pointer { position: absolute; left: 0; top: 0; width: 34px; height: 34px; transform: translate(960px, 540px);
      transition-property: transform; transition-timing-function: cubic-bezier(.3,.7,.3,1); filter: drop-shadow(0 2px 3px rgba(0,0,0,.45)); }
    #demo-press { position: absolute; width: 46px; height: 46px; margin: -23px 0 0 -23px; border-radius: 50%;
      border: 3px solid #ffb300; opacity: 0; transform: scale(.4); }
    #demo-press.go { animation: demo-press .5s ease-out; }
    @keyframes demo-press { 0% { opacity: .9; transform: scale(.4); } 100% { opacity: 0; transform: scale(1.6); } }
    #demo-pointer:not(.moved) { opacity: 0; }
    /* The app's development tools (TanStack Router and Query) are not part of what a viewer sees */
    .TanStackRouterDevtools, .tsqd-parent-container, .tsqd-open-btn-container { display: none !important; }`;
  let layer: HTMLDivElement | null = null;
  let point = { x: 960, y: 540 };
  let moved = false;
  const ready = (): HTMLDivElement => {
    if (layer && layer.isConnected) {
      return layer;
    }
    const sheet = document.createElement('style');
    sheet.textContent = style;
    layer = document.createElement('div');
    layer.id = 'demo-layer';
    layer.innerHTML = `<div id="demo-caption"></div><div id="demo-press"></div>
      <svg id="demo-pointer" viewBox="0 0 24 24"><path d="M3 2l17 9.5-7.2 1.6L9.6 20z" fill="#fff" stroke="#111" stroke-width="1.4" stroke-linejoin="round"/></svg>`;
    document.documentElement.append(sheet, layer);
    const pointer = layer.querySelector<SVGElement>('#demo-pointer')!;
    pointer.style.transform = `translate(${point.x}px, ${point.y}px)`;
    if (moved) {
      pointer.classList.add('moved');
    }
    return layer;
  };
  window.__demo = {
    caption(text) {
      const caption = ready().querySelector<HTMLDivElement>('#demo-caption')!;
      if (text) {
        caption.textContent = text;
        caption.classList.add('on');
      } else {
        caption.classList.remove('on');
      }
    },
    highlight(boxes) {
      const root = ready();
      root.querySelectorAll('.demo-box').forEach((box) => box.remove());
      for (const b of boxes) {
        const box = document.createElement('div');
        box.className = 'demo-box';
        Object.assign(box.style, { left: `${b.x - 8}px`, top: `${b.y - 8}px`, width: `${b.width + 16}px`, height: `${b.height + 16}px` });
        root.append(box);
        requestAnimationFrame(() => box.classList.add('on'));
      }
    },
    pointerTo(x, y, ms) {
      const pointer = ready().querySelector<SVGElement>('#demo-pointer')!;
      pointer.style.transitionDuration = `${ms}ms`;
      pointer.style.transform = `translate(${x}px, ${y}px)`;
      // Shown once it first moves, so a page that is never pointed at (a slide) shows none
      pointer.classList.add('moved');
      moved = true;
      point = { x, y };
    },
    press() {
      const press = ready().querySelector<HTMLDivElement>('#demo-press')!;
      Object.assign(press.style, { left: `${point.x + 4}px`, top: `${point.y + 4}px` });
      press.classList.remove('go');
      void press.offsetWidth;
      press.classList.add('go');
    },
  };
  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', () => ready());
  } else {
    ready();
  }
}
