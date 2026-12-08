/** Fictional Kagekaos scores for isolated captures; no requests leave the browser fixture. */
import { readFile } from 'node:fs/promises';

const runId = '00000931-0000-4000-8000-000000000001';
const rulesVersion = 'birthday-cake-1';
const response = (body, status = 200) => ({ status, contentType: 'application/json', body: JSON.stringify(body) });
let engineModule;
async function engine() {
  if (!engineModule) engineModule = (async () => {
    let source;
    try { source = await readFile(new URL('./birthday-cake-engine.mjs', import.meta.url), 'utf8'); }
    catch (error) {
      if (error.code !== 'ENOENT') throw error;
      source = await readFile(new URL('../web/wwwroot/js/birthday-cake-engine.js', import.meta.url), 'utf8');
    }
    return import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));
  })();
  return engineModule;
}

async function replay(body) {
  let request;
  try { request = typeof body === 'string' ? JSON.parse(body) : body; } catch { return null; }
  if (!request || request.rulesVersion !== rulesVersion || !Number.isSafeInteger(request.steps)
    || request.steps < 0 || request.steps > 180000 || !Array.isArray(request.inputs) || request.inputs.length > 50000
    || Object.keys(request).some(key => !['rulesVersion', 'steps', 'inputs'].includes(key))) return null;
  let previous = 0;
  for (const input of request.inputs) {
    if (!input || !Number.isSafeInteger(input.step) || input.step < previous || input.step > request.steps
      || input.action !== 'drop' || input.value != null) return null;
    previous = input.step;
  }
  const module = await engine(), game = module.createCakeGame({ seed: 42 });
  module.startCakeGame(game);
  let index = 0;
  for (let step = 0; step <= request.steps; step++) {
    while (index < request.inputs.length && request.inputs[index].step === step) {
      if (game.status !== 'running') return null;
      module.dropCakeLayer(game); index++;
    }
    if (step < request.steps) {
      if (game.status !== 'running') return null;
      module.stepCakeGame(game, 20);
    }
  }
  return game.status === 'gameover' ? { score: game.score, durationMs: request.steps * 20, level: game.stacked } : null;
}

function board(result) {
  const rows = [
    { displayName: 'Pixel-Maja', score: 620, durationMs: 48000, level: 18, isMe: false },
    { displayName: 'Kode-Karl', score: 350, durationMs: 35000, level: 12, isMe: false },
    { displayName: 'Loop-Liva', score: 180, durationMs: 24000, level: 8, isMe: false },
    ...(result ? [{ displayName: 'Underviser QA', ...result, isMe: true }] : [])
  ].sort((a, b) => b.score - a.score || a.durationMs - b.durationMs).map((row, index) => ({ rank: index + 1, ...row }));
  return { points: rows, me: rows.find(row => row.isMe) ?? null };
}

export function createCakeFixture() {
  let started = false, finished = null, savedBody = null;
  return async (urlLike, method = 'GET', body = null) => {
    const pathname = new URL(urlLike, 'http://fixture.invalid').pathname;
    if (['GET', 'HEAD'].includes(method) && pathname === '/api/arcade/cake/leaderboard') return response(board(finished));
    if (method === 'POST' && pathname === '/api/arcade/cake/runs') {
      started = true; finished = null; savedBody = null;
      return response({ id: runId, seed: 42, rulesVersion, expiresAt: '2050-01-01T00:00:00Z' });
    }
    if (method === 'POST' && pathname === '/api/arcade/cake/runs/' + runId + '/finish') {
      if (!started) return response({ error: 'run_not_found' }, 404);
      if (finished) return JSON.stringify(body) === savedBody ? response(finished) : response({ error: 'run_already_finished' }, 409);
      const result = await replay(body);
      if (!result) return response({ error: 'invalid_replay' }, 400);
      finished = result; savedBody = JSON.stringify(body);
      return response(result);
    }
    return null;
  };
}
