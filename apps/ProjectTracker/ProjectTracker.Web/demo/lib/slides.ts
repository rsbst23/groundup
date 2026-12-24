import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import hljs from 'highlight.js/lib/core';
import csharp from 'highlight.js/lib/languages/csharp';
import plaintext from 'highlight.js/lib/languages/plaintext';

hljs.registerLanguage('csharp', csharp);
hljs.registerLanguage('plaintext', plaintext);

/**
 * The slides of the recordings (series.md): title and end cards, columns, lists and code. Each is a whole HTML page,
 * shown with `page.setContent` in the slides browser, 1920x1080. Parts the narration points at carry `data-id`, and
 * each code line `data-line` (from 1), for the director's highlights.
 */

const escapeHtml = (text: string) => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

/** Bold `**words**` in a slide's text, escaped otherwise. */
const rich = (text: string) => escapeHtml(text).replace(/\*\*(.+?)\*\*/g, '<b>$1</b>');

const codeTheme = () => readFileSync(join(process.cwd(), 'node_modules/highlight.js/styles/github-dark.css'), 'utf8');

const page = (body: string, extraCss = '') => `<!doctype html><html><head><meta charset="utf-8"><style>
  * { box-sizing: border-box; }
  html, body { margin: 0; width: 1920px; height: 1080px; overflow: hidden; }
  body { font-family: 'Segoe UI', Roboto, sans-serif; color: #e8eefc;
    background: radial-gradient(1200px 700px at 20% 10%, #1d3a6b 0%, transparent 60%), linear-gradient(160deg, #0b1220 0%, #101c33 100%); }
  .brand { position: absolute; left: 80px; top: 56px; font-size: 30px; font-weight: 700; letter-spacing: .5px; color: #9fb7e6; }
  .brand span { color: #ffb300; }
  .wrap { position: absolute; inset: 150px 120px 170px 120px; display: flex; flex-direction: column; justify-content: center; }
  h1 { font-size: 92px; margin: 0 0 28px; font-weight: 700; color: #fff; }
  h2 { font-size: 58px; margin: 0 0 48px; font-weight: 600; color: #fff; }
  .sub { font-size: 44px; color: #b9c9ea; }
  .cols { display: flex; gap: 60px; }
  .col { flex: 1; padding: 44px 48px; border-radius: 22px; background: rgba(255,255,255,.06); border: 1px solid rgba(255,255,255,.12); }
  .col h3 { font-size: 46px; margin: 0 0 28px; color: #ffb300; }
  ul { margin: 0; padding-left: 36px; } li { font-size: 36px; margin: 0 0 22px; line-height: 1.3; }
  li b, .sub b { color: #ffd166; }
  .code { border-radius: 18px; background: #0d1117; border: 1px solid #30363d; padding: 36px 44px; }
  .code .file { font-size: 26px; color: #8b949e; margin-bottom: 20px; font-family: 'Cascadia Code', Consolas, monospace; }
  pre { margin: 0; font-family: 'Cascadia Code', Consolas, monospace; font-size: 34px; line-height: 1.5; }
  .line { display: block; padding: 0 12px; border-radius: 8px; white-space: pre; }
  ${extraCss}
</style></head><body><div class="brand">Ground<span>Up</span></div>${body}</body></html>`;

/** A title card: the topic and what it is about. */
export function titleSlide(title: string, subtitle: string): string {
  return page(`<div class="wrap"><h1 data-id="title">${rich(title)}</h1><div class="sub" data-id="subtitle">${rich(subtitle)}</div></div>`);
}

/** The end card: the series' line and the next video. */
export function endSlide(next: string): string {
  return page(`<div class="wrap"><h1>Building blocks for enterprise software</h1><div class="sub">Next: ${rich(next)}</div></div>`);
}

/** Columns side by side, each with a heading and points (a column's `id` names it for highlights). */
export function columnsSlide(heading: string, columns: { id: string; title: string; items: string[] }[]): string {
  const cols = columns
    .map((c) => `<div class="col" data-id="${c.id}"><h3>${rich(c.title)}</h3><ul>${c.items.map((i) => `<li>${rich(i)}</li>`).join('')}</ul></div>`)
    .join('');
  return page(`<div class="wrap"><h2>${rich(heading)}</h2><div class="cols">${cols}</div></div>`);
}

/** A heading and points (each point's `data-id` is `item-1`, `item-2`, …). */
export function listSlide(heading: string, items: string[]): string {
  const list = items.map((item, i) => `<li data-id="item-${i + 1}">${rich(item)}</li>`).join('');
  return page(`<div class="wrap"><h2>${rich(heading)}</h2><ul>${list}</ul></div>`);
}

/** Code with a file name above it, highlighted, each line `data-line` from 1. */
export function codeSlide(heading: string, file: string, code: string, language: 'csharp' | 'plaintext' = 'csharp'): string {
  const source = code.replace(/\s+$/, '').split('\n');
  const lines = source
    .map((line, i) => `<span class="line" data-line="${i + 1}">${hljs.highlight(line || ' ', { language }).value}</span>`)
    .join('');
  // The longest line fits the box: about 1560px for code, a monospace character about 0.6em wide
  const longest = Math.max(...source.map((line) => line.length));
  const fontSize = Math.min(34, Math.floor(1560 / (longest * 0.6)));
  return page(
    `<div class="wrap"><h2>${rich(heading)}</h2><div class="code"><div class="file">${escapeHtml(file)}</div><pre style="font-size: ${fontSize}px">${lines}</pre></div></div>`,
    codeTheme(),
  );
}
