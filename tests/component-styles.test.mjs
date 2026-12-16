import test from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { classifyCaptureRequest } from '../release-news/capture.mjs';

const web = fileURLToPath(new URL('../web/', import.meta.url));
const index = join(web, 'wwwroot', 'index.html');
const prepare = join(web, 'version-styles.mjs');

async function workspace(t) {
  const temp = await mkdtemp(join(tmpdir(), 'lup-component-styles-'));
  t.after(() => rm(temp, { recursive: true, force: true }));
  const release = join(temp, 'release.json');
  const output = join(temp, 'index.html');
  return async (revision, input = index) => {
    await writeFile(release, JSON.stringify({ revision }));
    execFileSync(process.execPath, [prepare, input, release, output], { stdio: 'pipe' });
    return readFile(output, 'utf8');
  };
}

test('returning browsers request a different component stylesheet for each release', async t => {
  const render = await workspace(t);
  const template = await readFile(index, 'utf8');
  const previous = 'Mercantec.Tech.Web.styles.css?v=project-covers-20261216';
  const cached = new Map([[previous, 'old stylesheet']]);
  for (const revision of ['a'.repeat(64), 'b'.repeat(64)]) {
    const html = await render(revision);
    const href = html.match(/href="([^"]+\.styles\.css[^"]*)"/)?.[1];
    assert.equal(href, 'Mercantec.Tech.Web.styles.css?v=' + revision);
    assert.ok(!cached.has(href));
    assert.equal(classifyCaptureRequest({ url: 'https://test.invalid/' + href }, 'https://test.invalid'), 'static');
    assert.equal(html, template.replace(/Mercantec\.Tech\.Web\.styles\.css\?v=[\w.-]+/, href));
    cached.set(href, revision);
  }
  assert.equal(await readFile(index, 'utf8'), template);
});

test('missing release ID or missing or duplicate stylesheet links stop the build', async t => {
  const render = await workspace(t);
  await assert.rejects(render('invalid'), /Invalid web release revision/);
  const folder = await mkdtemp(join(tmpdir(), 'lup-index-'));
  t.after(() => rm(folder, { recursive: true, force: true }));
  const input = join(folder, 'index.html');
  for (const html of ['<html></html>', '<link href="Mercantec.Tech.Web.styles.css">'.repeat(2)]) {
    await writeFile(input, html);
    await assert.rejects(render('a'.repeat(64), input), /Expected exactly one/);
  }
});
