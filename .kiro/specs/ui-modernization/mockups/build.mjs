// Builds the UI modernization mockups (GU-163): one HTML page per option and screen, from the same proposed
// navigation and data, so the options differ only in their visual design. No dependencies: `node build.mjs`.
// The PNGs are made from these pages with Playwright (see README.md).
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const out = join(here, 'html');
mkdirSync(out, { recursive: true });

// ---------------------------------------------------------------- icons (Lucide-style strokes, 24x24)
const paths = {
  search: '<circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/>',
  inbox: '<path d="M22 12h-6l-2 3h-4l-2-3H2"/><path d="M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z"/>',
  clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
  star: '<path d="m12 3 2.8 5.7 6.2.9-4.5 4.4 1 6.2L12 17.3 6.5 20.2l1-6.2L3 9.6l6.2-.9z"/>',
  list: '<path d="M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01"/>',
  layers: '<path d="m12 2 10 5-10 5L2 7z"/><path d="m2 17 10 5 10-5M2 12l10 5 10-5"/>',
  settings: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/>',
  plus: '<path d="M12 5v14M5 12h14"/>',
  chevronDown: '<path d="m6 9 6 6 6-6"/>',
  chevronRight: '<path d="m9 6 6 6-6 6"/>',
  filter: '<path d="M3 5h18l-7 8v6l-4 2v-8z"/>',
  sort: '<path d="M3 6h13M3 12h9M3 18h5M17 10l3-3 3 3M20 7v12"/>',
  users: '<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.9M16 3.1a4 4 0 0 1 0 7.8"/>',
  mail: '<rect x="2" y="4" width="20" height="16" rx="2"/><path d="m22 7-10 6L2 7"/>',
  shield: '<path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/>',
  key: '<circle cx="7.5" cy="15.5" r="4.5"/><path d="m10.7 12.3 9.8-9.8M17 6l3 3M15 8l2 2"/>',
  sliders: '<path d="M4 21v-7M4 10V3M12 21v-9M12 8V3M20 21v-5M20 12V3M1 14h6M9 8h6M17 16h6"/>',
  activity: '<path d="M22 12h-4l-3 9L9 3l-3 9H2"/>',
  file: '<path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><path d="M14 2v6h6M8 13h8M8 17h5"/>',
  login: '<path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4M10 17l5-5-5-5M15 12H3"/>',
  arrowLeft: '<path d="M19 12H5M12 19l-7-7 7-7"/>',
  more: '<circle cx="5" cy="12" r="1"/><circle cx="12" cy="12" r="1"/><circle cx="19" cy="12" r="1"/>',
  folder: '<path d="M4 20h16a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.7-.9l-.8-1.2A2 2 0 0 0 7.9 3H4a2 2 0 0 0-2 2v13c0 1.1.9 2 2 2z"/>',
  building: '<rect x="4" y="2" width="16" height="20" rx="2"/><path d="M9 22v-4h6v4M8 6h.01M16 6h.01M12 6h.01M12 10h.01M12 14h.01M16 10h.01M16 14h.01M8 10h.01M8 14h.01"/>',
  flag: '<path d="M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1zM4 22v-7"/>',
  user: '<circle cx="12" cy="8" r="4"/><path d="M4 21v-1a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v1"/>',
  grid: '<rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/>',
  help: '<circle cx="12" cy="12" r="9"/><path d="M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3M12 17h.01"/>',
};
const icon = (name, size = 16) =>
  `<svg class="i" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">${paths[name]}</svg>`;

// ---------------------------------------------------------------- data
const people = {
  ada: { name: 'Ada Admin', initials: 'AA', color: '#6366f1' },
  ana: { name: 'Ana Ruiz', initials: 'AR', color: '#0ea5e9' },
  leo: { name: 'Leo Park', initials: 'LP', color: '#f59e0b' },
  mia: { name: 'Mia Chen', initials: 'MC', color: '#10b981' },
};
const issues = [
  ['WEB-48', 'story', 'Checkout: save the card for the next purchase', 'Payments', 'progress', 'high', 'ada', 'Jan 9', '2h ago', false],
  ['WEB-47', 'bug', 'Search results flicker on slow networks', 'Frontend', 'todo', 'highest', 'leo', 'Dec 28', '3h ago', true],
  ['WEB-46', 'task', 'Upgrade the image CDN configuration', 'Infrastructure', 'done', 'medium', 'ana', '', 'Yesterday', false],
  ['WEB-45', 'story', 'Share a wishlist by link', 'Frontend', 'todo', 'medium', null, '', 'Yesterday', false],
  ['WEB-44', 'bug', 'Coupon total rounds the wrong way', 'Payments', 'progress', 'high', 'ada', 'Dec 30', 'Dec 21', false],
  ['WEB-43', 'epic', 'Accessibility audit fixes', '', 'progress', 'medium', 'mia', 'Feb 1', 'Dec 20', false],
  ['WEB-42', 'task', 'Write the release notes for 2.4', 'Docs', 'todo', 'low', 'leo', 'Jan 15', 'Dec 19', false],
  ['WEB-41', 'bug', 'Safari: the date picker opens off screen', 'Frontend', 'done', 'medium', 'ana', '', 'Dec 18', false],
  ['WEB-40', 'story', 'Filters on the order history', 'Frontend', 'todo', 'medium', 'mia', '', 'Dec 17', false],
  ['WEB-39', 'task', 'Rotate the API signing keys', 'Infrastructure', 'done', 'high', 'ada', '', 'Dec 15', false],
];
const members = [
  ['Ada Admin', 'ada@acme.com', 'AA', '#6366f1', ['Tenant Admin'], 'active', 'Dec 23, 2026', 'Today'],
  ['Ana Ruiz', 'ana.ruiz@acme.com', 'AR', '#0ea5e9', ['Developer'], 'active', 'Dec 23, 2026', 'Today'],
  ['Leo Park', 'leo.park@acme.com', 'LP', '#f59e0b', ['Developer', 'Project Lead'], 'active', 'Dec 23, 2026', 'Yesterday'],
  ['Mia Chen', 'mia.chen@acme.com', 'MC', '#10b981', ['Developer'], 'active', 'Dec 22, 2026', '3 days ago'],
  ['Omar Haddad', 'omar.haddad@acme.com', 'OH', '#ec4899', ['Viewer'], 'active', 'Dec 22, 2026', 'Last week'],
];
const statusLabel = { todo: 'To Do', progress: 'In Progress', done: 'Done' };
const priorityLabel = { highest: 'Highest', high: 'High', medium: 'Medium', low: 'Low' };
const typeLabel = { bug: 'Bug', story: 'Story', task: 'Task', epic: 'Epic' };

// ---------------------------------------------------------------- the options
/**
 * Each option: its design tokens, and the few layout choices that differ (where a project's pages are, the density).
 * Everything else (the navigation, the data) is the same for all.
 */
const options = {
  a: {
    name: 'Option A: Clean',
    note: 'Light, calm and dense, in the style of Linear and Height. Grey sidebar, one indigo accent, thin borders.',
    font: "'Inter', 'Segoe UI', system-ui, sans-serif",
    size: 13,
    row: 38,
    radius: 6,
    projectNav: 'sidebar',
    t: {
      bg: '#ffffff', sidebar: '#f7f7f8', sidebarText: '#3f3f46', sidebarMuted: '#71717a', sidebarHover: '#ececee', sidebarActive: '#e7e7ea',
      surface: '#ffffff', subtle: '#fafafa', border: '#e7e7ea', text: '#18181b', muted: '#71717a', accent: '#5e6ad2', accentText: '#ffffff',
      accentSoft: '#eef0fb', topbar: '#ffffff', shadow: '0 1px 2px rgba(0,0,0,.04)',
    },
  },
  b: {
    name: 'Option B: Midnight',
    note: 'Dark first, high contrast, in the style of Vercel and Linear\'s dark theme. A violet accent; a light theme comes with it.',
    font: "'Inter', 'Segoe UI', system-ui, sans-serif",
    size: 13,
    row: 38,
    radius: 8,
    projectNav: 'sidebar',
    dark: true,
    t: {
      bg: '#0b0c0f', sidebar: '#0b0c0f', sidebarText: '#d4d6dd', sidebarMuted: '#7c8394', sidebarHover: '#16181d', sidebarActive: '#1b1e25',
      surface: '#111318', subtle: '#14161c', border: '#23262e', text: '#eceef3', muted: '#8a91a3', accent: '#7c5cff', accentText: '#ffffff',
      accentSoft: '#211b3d', topbar: '#0b0c0f', shadow: 'none',
    },
  },
  c: {
    name: 'Option C: Friendly',
    note: 'Warm and roomy, in the style of Notion and Asana. Larger text, rounder corners, colored project icons, a teal accent.',
    font: "'Segoe UI', system-ui, sans-serif",
    size: 14,
    row: 46,
    radius: 10,
    projectNav: 'sidebar',
    t: {
      bg: '#ffffff', sidebar: '#f7f6f3', sidebarText: '#37352f', sidebarMuted: '#8a877f', sidebarHover: '#efede8', sidebarActive: '#e9e6df',
      surface: '#ffffff', subtle: '#fbfaf8', border: '#ebe8e2', text: '#2b2a27', muted: '#7d7a72', accent: '#0f9488', accentText: '#ffffff',
      accentSoft: '#e5f4f2', topbar: '#ffffff', shadow: '0 1px 3px rgba(55,53,47,.06)',
    },
  },
  d: {
    name: 'Option D: Enterprise',
    note: 'Familiar to enterprise buyers, in the style of Atlassian and Microsoft Fluent. Navy sidebar, a blue accent, a project header with tabs.',
    font: "'Segoe UI', system-ui, sans-serif",
    size: 13.5,
    row: 42,
    radius: 4,
    projectNav: 'tabs',
    t: {
      bg: '#f4f6f9', sidebar: '#0f2341', sidebarText: '#dbe4f3', sidebarMuted: '#8fa3c4', sidebarHover: '#1a3258', sidebarActive: '#234272',
      surface: '#ffffff', subtle: '#f8fafc', border: '#dfe3ea', text: '#172b4d', muted: '#5e6c84', accent: '#0c66e4', accentText: '#ffffff',
      accentSoft: '#e9f2ff', topbar: '#ffffff', shadow: '0 1px 2px rgba(9,30,66,.08)',
    },
  },
};

// ---------------------------------------------------------------- pieces
function css(o) {
  const t = o.t;
  const dark = o.dark;
  return `
  * { box-sizing: border-box; }
  html, body { margin: 0; height: 100%; }
  body { font-family: ${o.font}; font-size: ${o.size}px; color: ${t.text}; background: ${t.bg}; -webkit-font-smoothing: antialiased; }
  .i { flex: none; }
  .app { display: grid; grid-template-columns: 248px 1fr; height: 100vh; }
  /* sidebar */
  .side { background: ${t.sidebar}; color: ${t.sidebarText}; border-right: 1px solid ${o === options.d ? 'transparent' : t.border}; display: flex; flex-direction: column; padding: 10px 10px 12px; gap: 2px; }
  .ws { display: flex; align-items: center; gap: 10px; padding: 8px; border-radius: ${o.radius}px; margin-bottom: 6px; }
  .ws:hover { background: ${t.sidebarHover}; }
  .ws-logo { width: 26px; height: 26px; border-radius: ${Math.min(o.radius, 7)}px; background: ${o === options.d ? '#ffffff' : t.accent}; color: ${o === options.d ? t.sidebar : '#fff'}; display: grid; place-items: center; font-weight: 700; font-size: 13px; }
  .ws-name { font-weight: 600; flex: 1; }
  .ws-sub { font-size: 11px; color: ${t.sidebarMuted}; display: block; font-weight: 400; }
  .search { display: flex; align-items: center; gap: 8px; padding: 7px 9px; border-radius: ${o.radius}px; color: ${t.sidebarMuted}; border: 1px solid ${o === options.d ? '#2a4470' : t.border}; background: ${o === options.d ? '#16305a' : dark ? '#111318' : '#ffffff'}; margin: 0 0 10px; }
  .kbd { margin-left: auto; font-size: 11px; border: 1px solid ${o === options.d ? '#2a4470' : t.border}; border-radius: 4px; padding: 0 5px; color: ${t.sidebarMuted}; }
  .nav { display: flex; align-items: center; gap: 10px; padding: 0 9px; height: ${Math.round(o.row * 0.82)}px; border-radius: ${o.radius}px; color: ${t.sidebarText}; text-decoration: none; }
  .nav:hover { background: ${t.sidebarHover}; }
  .nav.on { background: ${t.sidebarActive}; font-weight: 600; ${o === options.d ? 'box-shadow: inset 3px 0 0 #579dff;' : ''} }
  .nav .count { margin-left: auto; font-size: 11px; color: ${t.sidebarMuted}; }
  .nav .ic { color: ${t.sidebarMuted}; display: flex; }
  .nav.on .ic { color: ${o === options.d ? '#ffffff' : t.accent}; }
  .sec { display: flex; align-items: center; justify-content: space-between; font-size: 11px; font-weight: 600; letter-spacing: .04em; text-transform: uppercase; color: ${t.sidebarMuted}; padding: 14px 9px 6px; }
  .proj-dot { width: 18px; height: 18px; border-radius: ${o === options.c ? 6 : 4}px; display: grid; place-items: center; font-size: 10px; font-weight: 700; color: #fff; }
  .sub { padding-left: 37px; }
  .side .grow { flex: 1; }
  .me { display: flex; align-items: center; gap: 10px; padding: 8px; border-radius: ${o.radius}px; border-top: 1px solid ${o === options.d ? '#1f3a63' : t.border}; margin-top: 6px; padding-top: 12px; }
  .me small { display: block; color: ${t.sidebarMuted}; font-size: 11px; }
  /* main */
  .main { display: flex; flex-direction: column; min-width: 0; background: ${t.bg}; }
  .top { height: 52px; display: flex; align-items: center; gap: 12px; padding: 0 24px; background: ${t.topbar}; border-bottom: 1px solid ${t.border}; }
  .crumbs { display: flex; align-items: center; gap: 6px; color: ${t.muted}; }
  .crumbs b { color: ${t.text}; font-weight: 600; }
  .top .spacer { flex: 1; }
  .btn { display: inline-flex; align-items: center; gap: 6px; height: 32px; padding: 0 12px; border-radius: ${o.radius}px; border: 1px solid ${t.border}; background: ${t.surface}; color: ${t.text}; font: inherit; font-weight: 500; }
  .btn.primary { background: ${t.accent}; border-color: ${t.accent}; color: ${t.accentText}; }
  .btn.ghost { border-color: transparent; background: transparent; color: ${t.muted}; padding: 0 8px; }
  .avatar { width: 24px; height: 24px; border-radius: 50%; display: inline-grid; place-items: center; font-size: 10px; font-weight: 700; color: #fff; flex: none; }
  .avatar.lg { width: 32px; height: 32px; font-size: 12px; }
  .content { padding: ${o === options.c ? 32 : 24}px ${o === options.c ? 40 : 28}px; overflow: hidden; }
  .phead { display: flex; align-items: flex-end; gap: 16px; margin-bottom: 18px; }
  .phead h1 { font-size: ${o === options.c ? 26 : 20}px; margin: 0; font-weight: ${o === options.c ? 700 : 600}; letter-spacing: -.01em; }
  .phead p { margin: 4px 0 0; color: ${t.muted}; }
  .phead .spacer { flex: 1; }
  /* project header with tabs (option D) */
  .projhead { background: ${t.surface}; border-bottom: 1px solid ${t.border}; padding: 18px 28px 0; }
  .projhead .title { display: flex; align-items: center; gap: 12px; }
  .projhead h1 { font-size: 20px; margin: 0; font-weight: 600; }
  .tabs { display: flex; gap: 22px; margin-top: 14px; }
  .tab { padding: 10px 2px; color: ${t.muted}; border-bottom: 2px solid transparent; font-weight: 500; }
  .tab.on { color: ${t.accent}; border-color: ${t.accent}; }
  /* toolbar */
  .toolbar { display: flex; align-items: center; gap: 8px; margin-bottom: 14px; flex-wrap: wrap; }
  .field { display: flex; align-items: center; gap: 8px; height: 32px; padding: 0 10px; border-radius: ${o.radius}px; border: 1px solid ${t.border}; background: ${t.surface}; color: ${t.muted}; width: 260px; }
  .chip { display: inline-flex; align-items: center; gap: 6px; height: 30px; padding: 0 10px; border-radius: ${o === options.c ? 999 : o.radius}px; border: 1px ${o === options.d ? 'solid' : 'dashed'} ${t.border}; color: ${t.muted}; background: ${t.surface}; }
  .chip.set { border-style: solid; color: ${t.text}; background: ${t.accentSoft}; border-color: transparent; }
  .chip.set b { color: ${t.accent}; font-weight: 600; }
  .toolbar .spacer { flex: 1; }
  .seg { display: inline-flex; border: 1px solid ${t.border}; border-radius: ${o.radius}px; overflow: hidden; }
  .seg span { padding: 0 10px; height: 30px; display: inline-flex; align-items: center; gap: 6px; color: ${t.muted}; background: ${t.surface}; }
  .seg span.on { background: ${t.accentSoft}; color: ${t.accent}; font-weight: 600; }
  /* table */
  .card { background: ${t.surface}; border: 1px solid ${t.border}; border-radius: ${o.radius + 2}px; box-shadow: ${t.shadow}; overflow: hidden; }
  table { width: 100%; border-collapse: collapse; }
  th { text-align: left; font-weight: 500; color: ${t.muted}; font-size: ${o.size - 1}px; height: 36px; padding: 0 12px; border-bottom: 1px solid ${t.border}; background: ${t.subtle}; white-space: nowrap; }
  td { height: ${o.row}px; padding: 0 12px; border-bottom: 1px solid ${t.border}; white-space: nowrap; }
  tr:last-child td { border-bottom: none; }
  tr.sel td { background: ${t.accentSoft}; }
  .key { color: ${t.muted}; font-variant-numeric: tabular-nums; font-size: ${o.size - 1}px; }
  .title-cell { display: flex; align-items: center; gap: 10px; max-width: 520px; }
  .title-cell span { overflow: hidden; text-overflow: ellipsis; color: ${t.text}; font-weight: 500; }
  .muted { color: ${t.muted}; }
  .pill { display: inline-flex; align-items: center; gap: 6px; height: 22px; padding: 0 8px; border-radius: ${o === options.d ? 3 : 999}px; font-size: 12px; font-weight: 600; }
  .dot { width: 7px; height: 7px; border-radius: 50%; }
  .pri { display: inline-flex; align-items: center; gap: 6px; }
  .who { display: inline-flex; align-items: center; gap: 8px; }
  .footer { display: flex; align-items: center; justify-content: space-between; padding: 10px 14px; color: ${t.muted}; border-top: 1px solid ${t.border}; background: ${t.subtle}; }
  .role { display: inline-flex; height: 22px; align-items: center; padding: 0 8px; border-radius: ${o === options.d ? 3 : 6}px; font-size: 12px; background: ${t.subtle}; border: 1px solid ${t.border}; margin-right: 4px; }
  /* settings layout */
  .settings { display: grid; grid-template-columns: 248px 1fr; height: 100vh; }
  .snav { background: ${t.sidebar}; color: ${t.sidebarText}; border-right: 1px solid ${o === options.d ? 'transparent' : t.border}; padding: 14px 10px; display: flex; flex-direction: column; gap: 1px; }
  .back { display: flex; align-items: center; gap: 8px; color: ${t.sidebarMuted}; padding: 6px 9px 14px; }
  .snav .sec { padding-top: 12px; }
  .scontent { overflow: hidden; background: ${t.bg}; }
  .scontent .inner { max-width: 1040px; padding: 36px 40px; }
  .tag { font-size: 10px; font-weight: 700; letter-spacing: .04em; padding: 1px 6px; border-radius: 4px; background: ${o === options.d ? '#1f3a63' : t.accentSoft}; color: ${o === options.d ? '#cfe0ff' : t.accent}; margin-left: auto; }
  .tabs2 { display: flex; gap: 4px; margin-bottom: 16px; border-bottom: 1px solid ${t.border}; }
  .tabs2 span { padding: 8px 12px; color: ${t.muted}; border-bottom: 2px solid transparent; margin-bottom: -1px; }
  .tabs2 span.on { color: ${t.text}; border-color: ${t.accent}; font-weight: 600; }
  .label { position: fixed; right: 16px; bottom: 14px; font: 600 12px 'Segoe UI', sans-serif; background: rgba(0,0,0,.72); color: #fff; padding: 6px 10px; border-radius: 6px; }
  `;
}

const typeIcon = (type, o) => {
  const c = { bug: '#e5484d', story: '#30a46c', task: '#3e63dd', epic: '#8e4ec6' }[type];
  const r = o === options.c ? 5 : 3;
  const glyph = { bug: '<circle cx="8" cy="8" r="3" fill="#fff"/>', story: '<path d="M5 4h6v8l-3-2-3 2z" fill="#fff"/>', task: '<path d="m5 8 2 2 4-4" stroke="#fff" stroke-width="1.8" fill="none" stroke-linecap="round"/>', epic: '<path d="M9 3 5 9h3l-1 4 4-6H8z" fill="#fff"/>' }[type];
  return `<svg width="16" height="16" viewBox="0 0 16 16" aria-label="${typeLabel[type]}"><rect width="16" height="16" rx="${r}" fill="${c}"/>${glyph}</svg>`;
};

function statusPill(s, o) {
  const dark = o.dark;
  const map = dark
    ? { todo: ['#1d2029', '#a3aabb', '#7c8394'], progress: ['#1a2440', '#8fb0ff', '#5b8cff'], done: ['#132a1f', '#6fd39b', '#3fbf7f'] }
    : o === options.d
      ? { todo: ['#dfe1e6', '#42526e', '#7a869a'], progress: ['#cce0ff', '#0055cc', '#0c66e4'], done: ['#dcfff1', '#216e4e', '#22a06b'] }
      : { todo: ['#f1f1f3', '#52525b', '#a1a1aa'], progress: ['#eaf0ff', '#2f4fc7', '#4f6bed'], done: ['#e9f8ef', '#1c7a46', '#2fb36b'] };
  const [bg, fg, dot] = map[s];
  const text = o === options.d ? statusLabel[s].toUpperCase() : statusLabel[s];
  return `<span class="pill" style="background:${bg};color:${fg};${o === options.d ? 'font-size:11px;letter-spacing:.02em' : ''}">${o === options.d ? '' : `<span class="dot" style="background:${dot}"></span>`}${text}</span>`;
}

function priority(p, o) {
  const color = { highest: '#e5484d', high: '#f76b15', medium: o.dark ? '#8a91a3' : '#a1a1aa', low: '#3e63dd' }[p];
  const bars = { highest: 4, high: 3, medium: 2, low: 1 }[p];
  const svg = `<svg width="14" height="14" viewBox="0 0 14 14">${[0, 1, 2, 3].map((k) => `<rect x="${k * 3.5}" y="${10 - k * 3}" width="2.4" height="${4 + k * 3}" rx="1" fill="${k < bars ? color : o.dark ? '#2a2e38' : '#e4e4e7'}"/>`).join('')}</svg>`;
  return `<span class="pri">${svg}<span class="muted">${priorityLabel[p]}</span></span>`;
}

const avatar = (p, cls = '') => `<span class="avatar ${cls}" style="background:${p.color}">${p.initials}</span>`;

function sidebar(o, { active }) {
  const t = o.t;
  const projects = [
    ['Website', 'WEB', '#6366f1', true],
    ['Mobile app', 'MOB', '#f59e0b', false],
    ['Billing', 'BIL', '#10b981', false],
    ['Data platform', 'DAT', '#ec4899', false],
  ];
  const projectNav =
    o.projectNav === 'sidebar'
      ? `<a class="nav sub on"><span class="ic">${icon('list')}</span>Issues</a>
         <a class="nav sub"><span class="ic">${icon('layers')}</span>Areas</a>
         <a class="nav sub"><span class="ic">${icon('settings')}</span>Project settings</a>`
      : '';
  return `<aside class="side">
    <div class="ws"><span class="ws-logo">A</span><span class="ws-name">Acme<span class="ws-sub">Enterprise organization</span></span><span style="color:${t.sidebarMuted}">${icon('chevronDown', 14)}</span></div>
    <div class="search">${icon('search', 15)}<span>Search or jump to…</span><span class="kbd">Ctrl K</span></div>
    <a class="nav ${active === 'foryou' ? 'on' : ''}"><span class="ic">${icon('inbox')}</span>For you<span class="count">4</span></a>
    <a class="nav"><span class="ic">${icon('clock')}</span>Recent</a>
    <a class="nav"><span class="ic">${icon('star')}</span>Starred</a>
    <div class="sec"><span>Projects</span><span style="display:flex">${icon('plus', 14)}</span></div>
    ${projects
      .map(
        ([name, key, color, open], k) => `<a class="nav ${open && o.projectNav === 'tabs' ? 'on' : ''}"><span class="proj-dot" style="background:${color}">${o === options.c ? ['🛒', '📱', '💳', '📊'][k] : key[0]}</span>${name}${open && o.projectNav === 'sidebar' ? `<span class="count">${icon('chevronDown', 14)}</span>` : `<span class="count">${key}</span>`}</a>${open ? projectNav : ''}`,
      )
      .join('')}
    <a class="nav"><span class="ic">${icon('grid')}</span>All projects</a>
    <div class="grow"></div>
    <a class="nav"><span class="ic">${icon('settings')}</span>Organization settings</a>
    <div class="me">${avatar(people.ada)}<span>Ada Admin<small>Tenant Admin</small></span><span style="margin-left:auto;color:${t.sidebarMuted}">${icon('more', 16)}</span></div>
  </aside>`;
}

function issuesTable(o) {
  return `<div class="card"><table>
    <thead><tr><th style="width:84px">Key</th><th>Title</th><th>Area</th><th>Status</th><th>Priority</th><th>Assignee</th><th>Due</th><th>Updated</th><th style="width:36px"></th></tr></thead>
    <tbody>${issues
      .map(([key, type, title, area, status, pri, who, due, updated, flagged], k) => {
        const p = who ? people[who] : null;
        return `<tr class="${k === 1 ? 'sel' : ''}">
          <td class="key">${key}</td>
          <td><div class="title-cell">${typeIcon(type, o)}<span>${title}</span>${flagged ? `<span style="color:#e5484d;display:flex">${icon('flag', 14)}</span>` : ''}</div></td>
          <td class="muted">${area || '—'}</td>
          <td>${statusPill(status, o)}</td>
          <td>${priority(pri, o)}</td>
          <td>${p ? `<span class="who">${avatar(p)}${p.name}</span>` : '<span class="muted">Unassigned</span>'}</td>
          <td class="${due === 'Dec 28' ? '' : 'muted'}" style="${due === 'Dec 28' ? 'color:#e5484d;font-weight:600' : ''}">${due || '—'}</td>
          <td class="muted">${updated}</td>
          <td class="muted">${icon('more', 16)}</td>
        </tr>`;
      })
      .join('')}</tbody></table>
    <div class="footer"><span>1–10 of 48 issues</span><span style="display:flex;gap:6px"><span class="btn">Previous</span><span class="btn">Next</span></span></div>
  </div>`;
}

function issuesPage(o) {
  const toolbar = `<div class="toolbar">
      <div class="field">${icon('search', 15)}Search title or key</div>
      <span class="chip set">Status: <b>To Do, In Progress</b></span>
      <span class="chip">${icon('plus', 13)}Assignee</span>
      <span class="chip">${icon('plus', 13)}Priority</span>
      <span class="chip">${icon('plus', 13)}Type</span>
      <span class="chip">${icon('plus', 13)}Area</span>
      <span class="spacer"></span>
      <span class="btn ghost">${icon('sort', 15)}Updated</span>
      <span class="btn ghost">${icon('sliders', 15)}Columns</span>
    </div>`;
  const header =
    o.projectNav === 'tabs'
      ? `<div class="projhead"><div class="title"><span class="proj-dot" style="background:#6366f1;width:28px;height:28px;font-size:13px">W</span><h1>Website</h1><span class="muted">WEB</span><span class="spacer" style="flex:1"></span><span class="btn">${icon('star', 15)}Star</span><span class="btn primary">${icon('plus', 15)}New issue</span></div>
         <div class="tabs"><span class="tab on">Issues</span><span class="tab">Areas</span><span class="tab">Members</span><span class="tab">Project settings</span></div></div>
         <div class="content">${toolbar}${issuesTable(o)}</div>`
      : `<div class="content"><div class="phead"><div><h1>Issues</h1><p>48 issues · 31 open</p></div><span class="spacer"></span><span class="btn">${icon('star', 15)}Star</span><span class="btn primary">${icon('plus', 15)}New issue</span></div>${toolbar}${issuesTable(o)}</div>`;
  return `<div class="app">${sidebar(o, { active: 'issues' })}
    <main class="main">
      <div class="top"><div class="crumbs">Acme ${icon('chevronRight', 14)} Projects ${icon('chevronRight', 14)} <b>Website</b>${o.projectNav === 'sidebar' ? ` ${icon('chevronRight', 14)} <b>Issues</b>` : ''}</div><span class="spacer"></span>${avatar(people.ada)}</div>
      ${header}
    </main></div>`;
}

function settingsNav(o) {
  const t = o.t;
  const group = (title, items) =>
    `<div class="sec"><span>${title}</span></div>${items.map(([label, ic, on, tag]) => `<a class="nav ${on ? 'on' : ''}"><span class="ic">${icon(ic)}</span>${label}${tag ? `<span class="tag">${tag}</span>` : ''}</a>`).join('')}`;
  return `<aside class="snav">
    <div class="back">${icon('arrowLeft', 15)}Back to Acme</div>
    <div class="ws" style="margin-bottom:0"><span class="ws-logo">A</span><span class="ws-name">Organization settings<span class="ws-sub">Acme</span></span></div>
    ${group('Organization', [['General', 'building'], ['Sign-in', 'login', false, 'ENTERPRISE'], ['Projects', 'folder']])}
    ${group('People', [['Members', 'users', true], ['Invitations', 'mail']])}
    ${group('Access control', [['Roles', 'shield'], ['Policies', 'key']])}
    ${group('Configuration', [['Settings', 'sliders']])}
    ${group('Activity', [['Audit log', 'file'], ['Events', 'activity']])}
    <div class="grow" style="flex:1"></div>
    ${group('Your account', [['Profile and sessions', 'user']])}
    <div style="color:${t.sidebarMuted};font-size:11px;padding:10px 9px 0">System administration is a separate area, for System Admins only.</div>
  </aside>`;
}

function membersPage(o) {
  return `<div class="settings">${settingsNav(o)}
    <main class="scontent"><div class="inner">
      <div class="phead"><div><h1>Members</h1><p>People in Acme and their roles. New people join through Acme's own sign-in, or by invitation.</p></div><span class="spacer"></span><span class="btn primary">${icon('plus', 15)}Invite people</span></div>
      <div class="toolbar"><div class="field">${icon('search', 15)}Search name or email</div><span class="chip">${icon('plus', 13)}Role</span><span class="spacer"></span><span class="btn ghost">${icon('sort', 15)}Name</span></div>
      <div class="card"><table>
        <thead><tr><th>Name</th><th>Roles</th><th>Status</th><th>Joined</th><th style="width:36px"></th></tr></thead>
        <tbody>${members
          .map(
            ([name, email, initials, color, roles, status, joined]) => `<tr>
            <td><span class="who"><span class="avatar lg" style="background:${color}">${initials}</span><span><span style="font-weight:600">${name}</span><br><span class="muted" style="font-size:12px">${email}</span></span></span></td>
            <td>${roles.map((r) => `<span class="role">${r}</span>`).join('')}</td>
            <td>${status === 'active' ? statusPill('done', o).replace('Done', 'Active').replace('DONE', 'ACTIVE') : statusPill('todo', o).replace('To Do', 'Invited').replace('TO DO', 'INVITED')}</td>
            <td class="muted">${joined}</td><td class="muted">${icon('more', 16)}</td></tr>`,
          )
          .join('')}</tbody></table>
        <div class="footer"><span>5 people · 1 invitation pending</span></div>
      </div>
    </div></main></div>`;
}

function pageHtml(o, title, body) {
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><title>${o.name}: ${title}</title><style>${css(o)}</style></head>
  <body style="${o.dark ? 'color-scheme: dark' : ''}">${body}<div class="label">${o.name} · ${title}</div></body></html>`;
}

// ---------------------------------------------------------------- the chosen design: option A's look, Jira's layout
/** Option A's dark theme, for the theme switch. */
const aDark = {
  ...options.a,
  name: 'Chosen: Option A, dark',
  dark: true,
  t: {
    bg: '#101012', sidebar: '#141416', sidebarText: '#d6d6db', sidebarMuted: '#8b8b94', sidebarHover: '#1d1d21', sidebarActive: '#232328',
    surface: '#161618', subtle: '#1a1a1d', border: '#2a2a2f', text: '#ededf0', muted: '#9a9aa3', accent: '#7b84e6', accentText: '#ffffff',
    accentSoft: '#22243a', topbar: '#141416', shadow: 'none',
  },
};
const aLight = { ...options.a, name: 'Chosen: Option A, light' };

function jiraCss(o) {
  const t = o.t;
  return `
  .japp { display: grid; grid-template-rows: 52px 1fr; height: 100vh; }
  .jtop { display: grid; grid-template-columns: 240px 1fr auto; align-items: center; background: ${t.topbar}; border-bottom: 1px solid ${t.border}; padding: 0 14px 0 10px; }
  .jbrand { display: flex; align-items: center; gap: 10px; }
  .jbrand .toggle { color: ${t.muted}; display: flex; padding: 6px; border-radius: ${o.radius}px; }
  .jorg { display: flex; align-items: center; gap: 8px; padding: 5px 8px; border-radius: ${o.radius}px; font-weight: 600; }
  .jorg:hover { background: ${t.sidebarHover}; }
  .jcenter { display: flex; align-items: center; justify-content: center; gap: 10px; }
  .jsearch { display: flex; align-items: center; gap: 8px; width: 560px; height: 34px; padding: 0 10px; border-radius: ${o.radius}px; border: 1px solid ${t.border}; background: ${o.dark ? '#1a1a1d' : '#fafafa'}; color: ${t.muted}; }
  .jsearch .kbd { margin-left: auto; font-size: 11px; border: 1px solid ${t.border}; border-radius: 4px; padding: 0 5px; }
  .jright { display: flex; align-items: center; gap: 6px; }
  .iconbtn { display: inline-grid; place-items: center; width: 32px; height: 32px; border-radius: ${o.radius}px; color: ${t.muted}; position: relative; }
  .iconbtn.on { background: ${t.sidebarActive}; color: ${t.text}; }
  .jbody { display: grid; grid-template-columns: 240px 1fr; min-height: 0; }
  .jside { background: ${t.sidebar}; border-right: 1px solid ${t.border}; padding: 10px; display: flex; flex-direction: column; gap: 2px; color: ${t.sidebarText}; }
  .jside .row-actions { margin-left: auto; display: flex; gap: 2px; color: ${t.sidebarMuted}; }
  .jside .collapse { color: ${t.sidebarMuted}; display: flex; align-items: center; gap: 8px; padding: 8px 9px 2px; font-size: 12px; }
  .jmain { min-width: 0; overflow: hidden; background: ${t.bg}; }
  .jproj { padding: 18px 28px 0; border-bottom: 1px solid ${t.border}; background: ${t.bg}; }
  .jproj .line { display: flex; align-items: center; gap: 10px; }
  .jproj h1 { font-size: 20px; margin: 0; font-weight: 600; letter-spacing: -.01em; }
  .jproj .tabs { display: flex; gap: 20px; margin-top: 12px; }
  .jproj .tab { padding: 9px 2px; color: ${t.muted}; border-bottom: 2px solid transparent; font-weight: 500; }
  .jproj .tab.on { color: ${t.text}; border-color: ${t.accent}; }
  .jcontent { padding: 18px 28px; }
  .menu { position: absolute; top: 46px; right: 0; width: 280px; background: ${t.surface}; border: 1px solid ${t.border}; border-radius: ${o.radius + 2}px; box-shadow: 0 12px 32px rgba(0,0,0,${o.dark ? '.5' : '.14'}); padding: 6px; z-index: 5; color: ${t.text}; text-align: left; }
  .menu .mh { font-size: 11px; font-weight: 600; letter-spacing: .04em; text-transform: uppercase; color: ${t.muted}; padding: 10px 10px 4px; }
  .menu .mi { display: flex; align-items: center; gap: 10px; padding: 7px 10px; border-radius: ${o.radius}px; }
  .menu .mi.hl { background: ${t.sidebarHover}; }
  .menu .mi .ic { color: ${t.muted}; display: flex; }
  .menu .mi small { margin-left: auto; color: ${t.muted}; font-size: 11px; }
  .menu hr { border: 0; border-top: 1px solid ${t.border}; margin: 6px 0; }
  .menu .who { padding: 8px 10px 10px; }
  .seg3 { display: flex; gap: 4px; padding: 4px 10px 8px; }
  .seg3 span { flex: 1; text-align: center; padding: 6px 0; border-radius: ${o.radius}px; border: 1px solid ${t.border}; color: ${t.muted}; font-size: 12px; }
  .seg3 span.on { border-color: ${t.accent}; color: ${t.accent}; background: ${t.accentSoft}; font-weight: 600; }
  .pmenu { position: absolute; left: 196px; top: 0; width: 210px; }
  `;
}

function jiraTop(o, menu = '') {
  return `<header class="jtop">
    <div class="jbrand"><span class="toggle">${icon('list', 18)}</span><span class="jorg"><span class="ws-logo" style="width:24px;height:24px;font-size:12px">A</span>Acme<span style="color:${o.t.muted};display:flex">${icon('chevronDown', 14)}</span></span></div>
    <div class="jcenter"><div class="jsearch">${icon('search', 15)}<span>Search issues, projects and pages</span><span class="kbd">/</span></div><span class="btn primary">${icon('plus', 15)}Create</span></div>
    <div class="jright" style="position:relative"><span class="iconbtn ${menu === 'gear' ? 'on' : ''}">${icon('settings', 18)}</span><span class="iconbtn ${menu === 'account' ? 'on' : ''}" style="width:auto;padding:0 2px">${avatar(people.ada)}</span>${menu === 'gear' ? gearMenu(o) : menu === 'account' ? accountMenu(o) : ''}</div>
  </header>`;
}

function jiraSide(o, { active = 'project', projectMenu = false } = {}) {
  const projects = [
    ['Website', 'WEB', '#6366f1'],
    ['Mobile app', 'MOB', '#f59e0b'],
    ['Billing', 'BIL', '#10b981'],
    ['Data platform', 'DAT', '#ec4899'],
  ];
  return `<aside class="jside">
    <a class="nav ${active === 'foryou' ? 'on' : ''}"><span class="ic">${icon('inbox')}</span>For you<span class="count">4</span></a>
    <a class="nav"><span class="ic">${icon('clock')}</span>Recent</a>
    <a class="nav"><span class="ic">${icon('star')}</span>Starred</a>
    <div class="sec"><span>Projects</span><span style="display:flex;gap:6px">${icon('plus', 14)}${icon('more', 14)}</span></div>
    ${projects
      .map(
        ([name, key, color], k) => `<div style="position:relative"><a class="nav ${k === 0 && active === 'project' ? 'on' : ''}"><span class="proj-dot" style="background:${color}">${key[0]}</span>${name}${k === 0 ? `<span class="row-actions">${icon('more', 15)}</span>` : `<span class="count">${key}</span>`}</a>${k === 0 && projectMenu ? projectMoreMenu(o) : ''}</div>`,
      )
      .join('')}
    <a class="nav"><span class="ic">${icon('grid')}</span>View all projects</a>
    <div class="grow" style="flex:1"></div>
    <div class="collapse">${icon('arrowLeft', 14)}Collapse sidebar<span class="kbd" style="margin-left:auto">Ctrl [</span></div>
  </aside>`;
}

function projectMoreMenu(o) {
  return `<div class="menu pmenu" style="top:30px;left:120px">
    <div class="mi">${'<span class="ic">' + icon('star') + '</span>'}Star project</div>
    <div class="mi hl"><span class="ic">${icon('settings')}</span>Project settings</div>
  </div>`;
}

function gearMenu(o) {
  const item = (label, ic, hl = false, small = '') => `<div class="mi ${hl ? 'hl' : ''}"><span class="ic">${icon(ic)}</span>${label}${small ? `<small>${small}</small>` : ''}</div>`;
  return `<div class="menu" style="width:300px">
    <div class="mh">Personal settings</div>
    ${item('Profile and sessions', 'user')}
    <hr>
    <div class="mh">Organization settings: Acme</div>
    ${item('General', 'building')}
    ${item('Members', 'users', true)}
    ${item('Invitations', 'mail')}
    ${item('Sign-in', 'login', false, 'Enterprise')}
    ${item('Roles and policies', 'shield')}
    ${item('Settings', 'sliders')}
    ${item('Audit log and events', 'file')}
    <hr>
    <div class="mh" style="opacity:.75">System (System Admins only)</div>
    ${item('System administration', 'key', false, 'hidden for Ada')}
  </div>`;
}

function accountMenu(o) {
  return `<div class="menu" style="width:290px">
    <div class="who"><span class="who">${avatar(people.ada, 'lg')}<span><b>Ada Admin</b><br><span class="muted" style="font-size:12px">ada@acme.com</span></span></span></div>
    <hr>
    <div class="mi"><span class="ic">${icon('user')}</span>Profile and sessions</div>
    <div class="mh">Theme</div>
    <div class="seg3"><span>Light</span><span class="on">Dark</span><span>System</span></div>
    <hr>
    <div class="mh">Switch organization</div>
    <div class="mi"><span class="proj-dot" style="background:#0ea5e9">B</span>Bigco<small>bigco.projecttracker.com</small></div>
    <div class="mi"><span class="proj-dot" style="background:#64748b">M</span>My Test Org</div>
    <div class="mi"><span class="ic">${icon('plus')}</span>Create an organization</div>
    <hr>
    <div class="mi"><span class="ic">${icon('login')}</span>Sign out</div>
  </div>`;
}

function jiraIssues(o, { menu = '', projectMenu = false } = {}) {
  const toolbar = `<div class="toolbar">
      <div class="field">${icon('search', 15)}Search title or key</div>
      <span class="chip set">Status: <b>To Do, In Progress</b></span>
      <span class="chip">${icon('plus', 13)}Assignee</span>
      <span class="chip">${icon('plus', 13)}Priority</span>
      <span class="chip">${icon('plus', 13)}Type</span>
      <span class="chip">${icon('plus', 13)}Area</span>
      <span class="spacer"></span>
      <span class="btn ghost">${icon('sort', 15)}Updated</span>
      <span class="btn ghost">${icon('sliders', 15)}Columns</span>
    </div>`;
  return `<div class="japp">${jiraTop(o, menu)}
    <div class="jbody">${jiraSide(o, { projectMenu })}
      <main class="jmain">
        <div class="jproj">
          <div class="crumbs" style="font-size:12px;margin-bottom:6px">Projects ${icon('chevronRight', 12)} Website</div>
          <div class="line"><span class="proj-dot" style="background:#6366f1;width:28px;height:28px;font-size:13px">W</span><h1>Website</h1><span class="muted">WEB</span><span style="color:${o.t.muted};display:flex">${icon('star', 16)}</span><span style="color:${o.t.muted};display:flex">${icon('more', 16)}</span></div>
          <div class="tabs"><span class="tab on">Issues</span></div>
        </div>
        <div class="jcontent">${toolbar}${issuesTable(o)}</div>
      </main></div></div>`;
}

function jiraSettings(o) {
  return `<div class="japp">${jiraTop(o)}
    <div class="jbody">${settingsNav(o).replace('class="snav"', 'class="snav" style="height:auto"')}
      <main class="jmain">${membersPage(o).replace(/^<div class="settings">[\s\S]*?<\/aside>/, '').replace(/<\/div>$/, '')}</main>
    </div></div>`;
}

function chosenPage(o, title, body) {
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><title>${o.name}: ${title}</title><style>${css(o)}${jiraCss(o)}</style></head>
  <body style="${o.dark ? 'color-scheme: dark' : ''}">${body}<div class="label">${o.name} · ${title}</div></body></html>`;
}

const written = [];
for (const [file, o, title, body] of [
  ['chosen-1-issues-light', aLight, 'A project\'s issues', jiraIssues(aLight)],
  ['chosen-2-issues-dark', aDark, 'The same page, dark', jiraIssues(aDark)],
  ['chosen-3-settings-menu', aLight, 'The settings gear', jiraIssues(aLight, { menu: 'gear' })],
  ['chosen-4-account-menu', aDark, 'The account menu: theme and organizations', jiraIssues(aDark, { menu: 'account' })],
  ['chosen-5-project-menu', aLight, 'A project\'s ••• menu', jiraIssues(aLight, { projectMenu: true })],
  ['chosen-6-organization-settings', aLight, 'Acme settings › Members', jiraSettings(aLight)],
]) {
  const path = join(out, `${file}.html`);
  writeFileSync(path, chosenPage(o, title, body));
  written.push(path);
}
for (const [id, o] of Object.entries(options)) {
  for (const [screen, title, render] of [
    ['issues', 'Project issues', issuesPage],
    ['members', 'Organization settings › Members', membersPage],
  ]) {
    const file = join(out, `option-${id}-${screen}.html`);
    writeFileSync(file, pageHtml(o, title, render(o)));
    written.push(file);
  }
}
writeFileSync(join(out, 'options.json'), JSON.stringify(Object.fromEntries(Object.entries(options).map(([id, o]) => [id, { name: o.name, note: o.note }])), null, 2));
console.log(written.join('\n'));
