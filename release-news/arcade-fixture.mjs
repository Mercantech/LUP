/** Local fictional API for the real, normally played Logo Stack capture. No network or credentials. */
import { readFile } from 'node:fs/promises';

const runId = '00000930-0000-4000-8000-000000000001';
const rulesVersion = 'logo-stack-1';
const seed = 42;
const response = (body, status = 200) => ({ status, contentType: 'application/json', body: JSON.stringify(body) });
let engineModule;

async function engine() {
  if (!engineModule) engineModule = (async () => {
    let source;
    // Docker carries a build-time copy of the exact canonical engine. Local
    // development reads the same repository file; fetched website code is never evaluated.
    try { source = await readFile(new URL('./arcade-stack-engine.mjs', import.meta.url), 'utf8'); }
    catch (error) {
      if (error.code !== 'ENOENT') throw error;
      source = await readFile(new URL('../web/wwwroot/js/logo-stack-engine.js', import.meta.url), 'utf8');
    }
    return await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));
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
      || !['left', 'right', 'rotate', 'down', 'drop'].includes(input.action) || input.value != null) return null;
    previous = input.step;
  }
  const module = await engine();
  const game = module.createLogoStack({ random: module.createStackRandom(seed) });
  module.startStack(game);
  let index = 0;
  for (let step = 0; step <= request.steps; step++) {
    while (index < request.inputs.length && request.inputs[index].step === step) {
      switch (request.inputs[index++].action) {
        case 'left': module.moveStack(game, -1); break;
        case 'right': module.moveStack(game, 1); break;
        case 'rotate': module.rotateStack(game); break;
        case 'down': module.softDropStack(game); break;
        case 'drop': module.hardDropStack(game); break;
      }
    }
    if (step < request.steps) {
      if (game.status !== 'running') return null;
      module.stepStack(game);
    }
  }
  return game.status === 'gameover' ? { score: game.score, durationMs: request.steps * 20, level: game.level } : null;
}

function board(result) {
  const previous = { score: 40, durationMs: 90000, level: 1 };
  const own = result && (result.score > previous.score || result.score === previous.score && result.durationMs < previous.durationMs)
    ? result : previous;
  const rows = [
    { displayName: 'Anna Nielsen', score: 320, durationMs: 42000, level: 2, isMe: false },
    { displayName: 'Noor Ali', score: 150, durationMs: 57000, level: 1, isMe: false },
    { displayName: 'Emil Hansen', score: 80, durationMs: 65000, level: 1, isMe: false },
    { displayName: 'Underviser QA', ...own, isMe: true }
  ].sort((a, b) => b.score - a.score || a.durationMs - b.durationMs).map((row, index) => ({ rank: index + 1, ...row }));
  return { points: rows, me: rows.find(row => row.isMe) };
}

export function createArcadeFixture() {
  let started = false, finished = null, savedBody = null;
  return async (urlLike, method = 'GET', body = null) => {
    const url = new URL(urlLike, 'http://fixture.invalid');
    const pathname = url.pathname;
    if (['GET', 'HEAD'].includes(method)) {
      if (pathname === '/api/arcade/stack/leaderboard') return response(board(finished));
      if (pathname === '/api/arcade/breaker/leaderboard') return response({ points: [], me: null });
      if (pathname === '/api/arcade/snake/leaderboard') return response({ points: [], times: [], me: null });
      return null;
    }
    if (method === 'POST' && pathname === '/api/arcade/stack/runs') {
      started = true; finished = null; savedBody = null;
      return response({ id: runId, seed, rulesVersion, expiresAt: '2050-01-01T00:00:00Z' });
    }
    if (method === 'POST' && pathname === '/api/arcade/stack/runs/' + runId + '/finish') {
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
