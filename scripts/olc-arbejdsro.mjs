// Original instrumental for the OLC classroom player. No recordings or samples.
// From the repository root, run node scripts/olc-arbejdsro.mjs with ffmpeg on PATH.
import { mkdirSync } from 'node:fs';
import { spawnSync } from 'node:child_process';

const rate = 44100, beat = 60 / 76, bars = 48, length = Math.round(rate * beat * 4 * bars);
const left = new Float32Array(length), right = new Float32Array(length);
let seed = 872;
function random() { seed = (1664525 * seed + 1013904223) >>> 0; return seed / 4294967296; }

function note(start, pitch, duration, level, pan, voice) {
  const hz = 440 * 2 ** ((pitch - 69) / 12);
  const step = Math.PI * 2 * hz / rate, offset = Math.round(start * beat * rate);
  const attack = voice === 'pad' ? .85 : voice === 'bass' ? .1 : .022;
  const decay = voice === 'pad' ? 8 : voice === 'bell' ? .73 : 1.65;
  const hold = duration * beat, release = voice === 'pad' ? 2 : 1.1;
  const phase = random() * Math.PI * 2;
  for (let i = 0; i < (hold + release) * rate; i++) {
    const t = i / rate, p = step * i;
    const gain = level * Math.min(1, t / attack) * Math.exp(-t / decay) *
      (.5 + .5 * Math.cos(Math.PI * Math.max(0, t - hold) / release));
    let wave;
    if (voice === 'pad') wave = .48 * Math.sin(p + phase) + .27 * Math.sin(p * .998) + .25 * Math.sin(p * 1.002);
    else if (voice === 'bass') wave = Math.sin(p) + .22 * Math.sin(2 * p);
    else wave = Math.sin(p + (voice === 'bell' ? .55 : .32) * Math.exp(-t * 5) * Math.sin(p * 2.002))
      + .18 * Math.sin(2 * p) + .045 * Math.sin(3 * p);
    const pos = (offset + i) % length;
    left[pos] += gain * wave * (1 - pan);
    right[pos] += gain * wave * (1 + pan);
  }
}

// Bass notes and open electric-piano voicings. The upper voice moves independently.
const chords = [
  [38,54,57,61,64], [37,52,57,59,64], [35,50,54,57,61], [31,50,54,57,59],
  [40,55,59,62,66], [33,52,55,59,62], [38,54,57,61,64], [33,52,57,59,64],
  [31,50,54,57,59], [33,52,57,59,61], [35,54,57,61,62], [42,52,57,61,66],
  [40,55,59,62,66], [31,54,57,59,62], [33,52,55,59,62], [33,52,55,59,61]
];
const phrases = [[73,76,78,76], [71,69,66,64], [67,71,74,71], [69,66,64,61],
  [71,74,78,76], [73,69,66,69], [66,67,71,74], [71,69,64,61]];
for (let bar = 0; bar < bars; bar++) {
  const t = bar * 4, [bass, ...keys] = chords[bar % 16], part = Math.floor(bar / 16);
  note(t, bass, 3.6, .11, 0, 'bass');
  if (bar % 4 === 2) note(t + 3, bass + 7, .65, .05, -.06, 'bass');
  keys.forEach((key, j) => {
    note(t + .042 * j, key, 3.7, .037, j % 2 ? .33 : -.33, 'pad');
    note(t + .028 * j, key, 2.7, .059 + random() * .012, (j - 1.5) * .14, 'keys');
  });
  if (part !== 2 || bar % 4 !== 3) {
    for (const [j, time] of (part === 1 ? [.78, 1.52, 2.27, 3.52] : [1.52, 2.76]).entries())
      note(t + time, keys[(bar + j * 3) % 4] + 12, .95, .029, j % 2 ? -.38 : .38, 'bell');
  }
  if (bar % 2 === 0 && (bar % 16 !== 0 || part === 1)) {
    const melody = phrases[(bar / 2) % 8];
    const starts = part === 1 ? [.52, 1.5, 3, 5.52] : [1, 2.52, 4, 5];
    starts.forEach((time, j) => {
      if (part === 2 && j === 1) return;
      note(t + time, melody[j], j === 3 ? 2.4 : 1.1, .063, -.09, 'keys');
    });
  }
}
const samples = new Float32Array(length * 2);
for (let i = 0; i < length; i++) {
  const a = (i + length - Math.round(rate * beat * .75)) % length;
  const b = (i + length - Math.round(rate * beat * 1.5)) % length;
  samples[i * 2] = .86 * (left[i] + .17 * right[a] + .08 * left[b]);
  samples[i * 2 + 1] = .86 * (right[i] + .17 * left[a] + .08 * right[b]);
}
mkdirSync('web/wwwroot/audio/olc', { recursive: true });
const result = spawnSync('ffmpeg', ['-nostdin', '-loglevel', 'error', '-y', '-f', 'f32le', '-ar', String(rate), '-ac', '2',
  '-i', 'pipe:0', '-codec:a', 'libmp3lame', '-b:a', '112k', '-metadata', 'title=Arbejdsro',
  'web/wwwroot/audio/olc/arbejdsro.mp3'], { input: Buffer.from(samples.buffer), stdio: ['pipe', 'inherit', 'inherit'] });
if (result.status !== 0) throw result.error ?? new Error('Audio encoding failed');
