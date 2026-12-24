import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, renameSync } from 'node:fs';
import { join } from 'node:path';
import ffmpegPath from 'ffmpeg-static';
import { MsEdgeTTS, OUTPUT_FORMAT } from 'msedge-tts';

/** The narrator's voice (series.md): Andrew for men, Ava for women. */
export const Voices = { Andrew: 'en-US-AndrewNeural', Ava: 'en-US-AvaNeural' } as const;

/** A narration line, spoken: the file and how long it plays. */
export interface Spoken {
  file: string;
  durationMs: number;
}

/** The path of the ffmpeg that ffmpeg-static downloaded into node_modules. */
export function ffmpeg(): string {
  if (!ffmpegPath) {
    throw new Error('ffmpeg-static has no binary for this platform.');
  }
  return ffmpegPath;
}

/** How long a media file plays, from ffmpeg's report. */
export function durationOf(file: string): number {
  let report = '';
  try {
    execFileSync(ffmpeg(), ['-hide_banner', '-i', file], { stdio: 'pipe' });
  } catch (error) {
    // ffmpeg with no output file reports the input and exits with an error
    report = String((error as { stderr?: Buffer }).stderr ?? '');
  }
  const match = /Duration: (\d+):(\d+):(\d+(?:\.\d+)?)/.exec(report);
  if (!match) {
    throw new Error(`No duration for ${file}`);
  }
  return Math.round((Number(match[1]) * 3600 + Number(match[2]) * 60 + Number(match[3])) * 1000);
}

/**
 * Speaks `text` with the free Edge neural voice (the Read Aloud service), cached by voice and text so a re-recording
 * downloads only the lines that changed. The service sometimes closes the stream early, at times for a minute or so:
 * it is asked again, waiting longer each time.
 */
export async function speak(text: string, voice: string, cacheDir: string): Promise<Spoken> {
  const key = createHash('sha1').update(`${voice}\n${text}`).digest('hex').slice(0, 16);
  const file = join(cacheDir, `${key}.mp3`);
  if (!existsSync(file)) {
    const work = join(cacheDir, `${key}.tmp`);
    mkdirSync(work, { recursive: true });
    let lastError: unknown;
    for (let attempt = 1; attempt <= 8 && !existsSync(file); attempt++) {
      const tts = new MsEdgeTTS();
      try {
        await tts.setMetadata(voice, OUTPUT_FORMAT.AUDIO_24KHZ_48KBITRATE_MONO_MP3);
        const { audioFilePath } = await tts.toFile(work, text);
        renameSync(audioFilePath, file);
      } catch (error) {
        lastError = error;
        await new Promise((resolve) => setTimeout(resolve, 2000 * attempt));
      } finally {
        tts.close();
      }
    }
    if (!existsSync(file)) {
      throw new Error(`The voice could not speak "${text.slice(0, 40)}…": ${String(lastError)}`);
    }
  }
  return { file, durationMs: durationOf(file) };
}
