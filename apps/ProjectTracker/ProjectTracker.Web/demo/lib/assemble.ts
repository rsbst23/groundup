import { execFileSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import type { Actor } from './director';
import { ADDRESS_BAR, HEIGHT, WIDTH } from './size';
import { ffmpeg, type Spoken } from './narration';

/** A part of one browser's recording that is shown, in its own time; the first of a scene carries the narration. */
export interface Piece {
  actor: Actor;
  from: number;
  to: number;
  narration?: Spoken;
  leadMs?: number;
}

const seconds = (ms: number) => (ms / 1000).toFixed(3);

/** What the address bar shows: the host and path, as a browser does; a long query (an OAuth request) is cut. */
function shownAddress(url: string): string {
  try {
    const u = new URL(url);
    const search = u.search.length > 60 ? `?${u.search.slice(1, 40)}…` : u.search;
    return `${u.host}${u.pathname === '/' ? '' : u.pathname}${search}`;
  } catch {
    return url;
  }
}

/**
 * Cuts the video with ffmpeg: each piece trimmed from its browser's recording, an app's with the address bar drawn
 * above it (its addresses at the time), all joined in order; each scene's narration placed where its scene starts.
 * The filter graph goes in a file next to the recordings (so `fontfile` and `textfile` are short relative names).
 */
export function assemble(pieces: Piece[], videos: Map<Actor, string>, dir: string, out: string): void {
  const inputs: string[] = [];
  const filters: string[] = [];
  const labels: string[] = [];
  let at = 0;
  const voices: { file: string; startMs: number }[] = [];
  pieces.forEach((piece, i) => {
    const video = videos.get(piece.actor);
    if (!video) {
      throw new Error(`No recording of ${piece.actor.name}`);
    }
    inputs.push('-i', video);
    const length = piece.to - piece.from;
    let chain = `[${i}:v]trim=start=${seconds(piece.from)}:end=${seconds(piece.to)},setpts=PTS-STARTPTS,fps=30`;
    if (piece.actor.showsAddress) {
      chain += `,pad=${WIDTH}:${HEIGHT}:0:${ADDRESS_BAR}:color=0x202124,drawbox=x=14:y=6:w=${WIDTH - 28}:h=28:color=0x3c4043:t=fill`;
      // Each address the page had during the piece, from when it was current until the next one
      const addresses = piece.actor.addresses;
      addresses.forEach((address, k) => {
        const next = addresses[k + 1]?.at ?? Number.POSITIVE_INFINITY;
        const start = Math.max(address.at, piece.from);
        const end = Math.min(next, piece.to);
        if (end <= start) {
          return;
        }
        const text = `address-${i}-${k}.txt`;
        writeFileSync(join(dir, text), shownAddress(address.url));
        chain += `,drawtext=fontfile=font.ttf:textfile=${text}:expansion=none:fontcolor=0xe8eaed:fontsize=19:x=34:y=11:enable='between(t,${seconds(start - piece.from)},${seconds(end - piece.from)})'`;
      });
    } else {
      chain += `,scale=${WIDTH}:${HEIGHT}`;
    }
    filters.push(`${chain},format=yuv420p,setsar=1[v${i}]`);
    labels.push(`[v${i}]`);
    if (piece.narration) {
      voices.push({ file: piece.narration.file, startMs: at + (piece.leadMs ?? 0) });
    }
    at += length;
  });
  filters.push(`${labels.join('')}concat=n=${pieces.length}:v=1:a=0[vout]`);
  voices.forEach((voice, k) => {
    inputs.push('-i', voice.file);
    filters.push(`[${pieces.length + k}:a]adelay=${voice.startMs}|${voice.startMs}[a${k}]`);
  });
  if (voices.length > 0) {
    filters.push(`${voices.map((_, k) => `[a${k}]`).join('')}amix=inputs=${voices.length}:normalize=0:dropout_transition=0,apad[aout]`);
  }
  const script = join(dir, 'filters.txt');
  writeFileSync(script, filters.join(';\n'));
  const args = [
    '-y',
    '-hide_banner',
    '-loglevel',
    'error',
    ...inputs,
    '-filter_complex_script',
    'filters.txt',
    '-map',
    '[vout]',
    ...(voices.length > 0 ? ['-map', '[aout]'] : []),
    '-t',
    seconds(at),
    '-c:v',
    'libx264',
    '-preset',
    'medium',
    '-crf',
    '20',
    '-pix_fmt',
    'yuv420p',
    '-c:a',
    'aac',
    '-b:a',
    '160k',
    '-movflags',
    '+faststart',
    out,
  ];
  execFileSync(ffmpeg(), args, { cwd: dir, stdio: 'inherit' });
}
