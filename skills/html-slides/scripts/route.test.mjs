import test from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join } from 'node:path';
import { githubId, route } from './route.mjs';
import { installLinks } from './install.mjs';

function fixture(t) {
  const parent = realpathSync(tmpdir());
  const root = mkdtempSync(join(parent, 'lup-slides-'));
  t.after(() => {
    assert.equal(dirname(realpathSync(root)), parent);
    assert.ok(basename(root).startsWith('lup-slides-'));
    rmSync(root, { recursive: true, force: true });
  });
  return root;
}

function git(cwd, ...args) {
  execFileSync('git', ['-C', cwd, ...args], { windowsHide: true, stdio: 'pipe' });
}

function repo(home, name, id) {
  const path = join(home, name);
  mkdirSync(path);
  git(path, 'init', '-b', 'main');
  git(path, 'remote', 'add', 'origin', 'https://github.com/' + id + '.git');
  return path;
}

test('GitHub identities are exact and independent of transport', () => {
  for (const url of ['git@github.com:Mercantech/LUP.git', 'https://github.com/Mercantech/LUP/', 'ssh://git@github.com/mercantech/lup.git'])
    assert.equal(githubId(url), 'mercantech/lup');
  for (const url of ['https://other.invalid/Mercantech/LUP.git', 'https://github.com.attacker.invalid/Mercantech/LUP', 'git@github.com:someone/other/Mercantech/LUP'])
    assert.equal(githubId(url), null);
});

test('one LUP target for repo, subject, explicit and locally added projects', t => {
  const home = fixture(t);
  const target = repo(home, 'target', 'Mercantech/LUP');
  const course = repo(home, 'course', 'Mercantech/SQL-H1');
  const unknown = repo(home, 'SQL-H1', 'example/other');
  const nested = join(course, 'lessons');
  mkdirSync(nested);
  for (const cwd of [target, nested]) {
    const result = route({ cwd, home, target });
    assert.equal(result.active, true);
    assert.equal(result.destination.root, target);
    assert.equal(result.source.root, cwd === nested ? course : target);
    assert.equal(result.catalog, join(target, 'api', 'Slides', 'catalog.json'));
  }
  assert.equal(route({ cwd: unknown, home, target }).active, false);
  assert.equal(route({ cwd: unknown, home, target, explicit: true }).active, true);
  assert.equal(route({ cwd: home, home, target }).active, false);
  mkdirSync(join(home, '.lup-slides'));
  writeFileSync(join(home, '.lup-slides', 'projects.json'), '["example/other"]');
  assert.equal(route({ cwd: unknown, home, target }).active, true);
  assert.equal(existsSync(join(course, 'api')), false);
});

test('rejects ambiguous targets, foreign remotes, non-main branches and multiple push URLs', t => {
  const home = fixture(t);
  const target = repo(home, 'first', 'Mercantech/LUP');
  const duplicate = repo(home, 'second', 'Mercantech/LUP');
  const course = repo(home, 'course', 'Mercantech/SQL-H1');
  assert.throws(() => route({ cwd: duplicate, home, target }), /kloner/);
  assert.throws(() => route({ cwd: target, home, target: course }), /origin/);
  git(duplicate, 'symbolic-ref', 'HEAD', 'refs/heads/another');
  assert.throws(() => route({ cwd: course, home, target: duplicate }), /main/);
  git(target, 'remote', 'set-url', '--push', 'origin', 'https://github.com/example/other.git');
  assert.throws(() => route({ cwd: course, home, target }), /origin/);
  git(target, 'remote', 'set-url', '--add', '--push', 'origin', 'https://github.com/Mercantech/LUP.git');
  assert.throws(() => route({ cwd: course, home, target }), /origin/);
});

test('personal links are repeatable and collisions leave both destinations unchanged', t => {
  const home = fixture(t);
  const skillRoot = join(home, 'source');
  mkdirSync(skillRoot);
  writeFileSync(join(skillRoot, 'SKILL.md'), 'common');
  const paths = ['.agents', '.claude'].map(folder => join(home, folder, 'skills', 'html-slides'));
  const links = items => items.map(path => ({ source: skillRoot, path }));
  assert.deepEqual(installLinks(links(paths)), paths);
  assert.deepEqual(installLinks(links(paths)), []);
  for (const link of paths)
    assert.equal(realpathSync(join(link, 'SKILL.md')), join(skillRoot, 'SKILL.md'));
  const other = join(home, 'mine');
  const newPath = join(home, 'new');
  mkdirSync(other);
  writeFileSync(join(other, 'SKILL.md'), 'personal');
  assert.throws(() => installLinks(links([newPath, other])), /allerede/);
  assert.equal(existsSync(newPath), false);
  assert.equal(readFileSync(join(other, 'SKILL.md'), 'utf8'), 'personal');
});
