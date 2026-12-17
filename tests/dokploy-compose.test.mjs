import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const script = 'scripts/dokploy-compose.mjs';
const base = 'docker-compose.yml';
const overlay = 'docker-compose.production.yml';
const targets = ['api', 'converter', 'previews', 'web', 'release-news', 'collaboration', 'eval-api'];
const digests = Object.fromEntries(targets.map((key, index) => [key, 'sha256:' + String(index + 1).repeat(64)]));

function fixture(t) {
  const cwd = mkdtempSync(join(tmpdir(), 'lup-dokploy-'));
  t.after(() => rmSync(cwd, { force: true, recursive: true }));
  mkdirSync(join(cwd, 'scripts'));
  for (const file of [base, overlay, script]) copyFileSync(join(root, file), join(cwd, file));
  // An invalid local dotenv file would fail parsing if Compose tried to load it.
  writeFileSync(join(cwd, '.env'), 'this is not a valid .env file!');
  const output = join(cwd, 'out');
  function run(input = digests) {
    writeFileSync(join(cwd, 'digests.json'), JSON.stringify(input));
    return spawnSync(process.execPath, [script, 'digests.json', 'out'], {
      cwd, encoding: 'utf8', windowsHide: true, timeout: 65_000,
      env: { ...process.env, COMPOSE_ENV_FILES: '.env', MINIO_ROOT_PASSWORD: 'do-not-copy-test-secret' },
    });
  }
  return { cwd, output, run };
}

test('only two Compose files are shipped, with all built services pinned to their digests', t => {
  const { output, run } = fixture(t);
  const result = run();
  assert.equal(result.status, 0, result.stderr);
  assert.deepEqual(readdirSync(output).sort(), [overlay, base]);
  assert.deepEqual(readFileSync(join(output, overlay)), readFileSync(join(root, overlay)));
  const text = readFileSync(join(output, base), 'utf8');
  assert.doesNotMatch(text, /^\s*build:|do-not-copy-test-secret|storage-test-password/m);
  assert.equal(text.match(/image: ghcr\.io\/mercantech\/lup@/g).length, targets.length + 2);
  for (const name of [...targets, 'release-news-init', 'notion-init']) {
    const target = ({ 'release-news-init': 'release-news', 'notion-init': 'collaboration' })[name] ?? name;
    assert.ok(text.includes(`  ${name}:\n    image: ghcr.io/mercantech/lup@${digests[target]}\n`), name);
  }
  assert.ok(text.includes('${MINIO_ROOT_PASSWORD:-minioadmin}'));
  assert.ok(text.includes('$$POSTGRES_USER'));
  assert.ok(text.includes('${COMPOSE_PROJECT_NAME}'));
});

test('invalid, missing and unexpected image digests cannot produce a deployment', t => {
  const { output, run } = fixture(t);
  for (const input of [
    { ...digests, web: undefined }, { ...digests, extra: digests.api },
    ...['latest', 'sha256:ff', 'sha256:' + 'g'.repeat(64), digests.api + '\n    build: .', [digests.api]]
      .map(api => ({ ...digests, api })),
  ]) {
    const result = run(input);
    assert.notEqual(result.status, 0);
    assert.match(result.stderr, /digest/);
    assert.equal(existsSync(output), false);
  }
});

test('a different Dockerfile target must not silently use the previous image', t => {
  const { cwd, output, run } = fixture(t);
  const path = join(cwd, base);
  writeFileSync(path, readFileSync(path, 'utf8').replace('target: storage-worker', 'target: preview-worker'));
  const result = run();
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, /previews/);
  assert.equal(existsSync(output), false);
});

test('existing output is never overwritten', t => {
  const { output, run } = fixture(t);
  mkdirSync(output);
  writeFileSync(join(output, base), 'original');
  assert.notEqual(run().status, 0);
  assert.equal(readFileSync(join(output, base), 'utf8'), 'original');
  assert.equal(existsSync(join(output, overlay)), false);
});
