import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, realpathSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = realpathSync(fileURLToPath(import.meta.url));
export const skillRoot = dirname(dirname(here));
export const lupRoot = resolve(skillRoot, '../..');
const targetId = 'mercantech/lup';
const known = [targetId, 'mercantech/sql-h1'];

export function githubId(url) {
  // Compare the entire GitHub remote, never just the folder name or a suffix.
  const match = /^(?:https:\/\/github\.com\/|git@github\.com:|ssh:\/\/git@github\.com\/)([a-z0-9-]+\/[a-z0-9_.-]+?)\/?$/i.exec(url);
  return match?.[1].toLowerCase().replace(/\.git$/, '') ?? null;
}

function git(cwd, ...args) {
  try {
    return execFileSync('git', ['-C', cwd, ...args], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] }).trim();
  } catch {
    return '';
  }
}

export function project(cwd) {
  const root = git(cwd, 'rev-parse', '--show-toplevel');
  return {
    root: realpathSync(root || cwd),
    id: root ? githubId(git(root, 'remote', 'get-url', 'origin')) : null,
  };
}

export function verifyTarget(root) {
  const target = project(root);
  const push = git(root, 'remote', 'get-url', '--push', '--all', 'origin').split(/\r?\n/);
  if (target.root !== realpathSync(root) || target.id !== targetId || push.length !== 1 || githubId(push[0]) !== targetId)
    throw new Error('Kontrollér LUP-mappen og både hente- og udgivelsesadressen for origin. Ingen filer må ændres.');
  if (git(root, 'branch', '--show-current') !== 'main')
    throw new Error('Den valgte LUP-mappe skal være på main. Brug det korrekte checkout uden at flytte andres arbejde.');
  return target;
}

// Local additions live outside Git and are shared by Codex and Claude Code.
function extraProjects(home) {
  const file = join(home, '.lup-slides', 'projects.json');
  if (!existsSync(file)) return [];
  const list = JSON.parse(readFileSync(file, 'utf8'));
  if (!Array.isArray(list) || !list.every(id => typeof id === 'string' && /^[a-z0-9-]+\/[a-z0-9_.-]+$/i.test(id)))
    throw new Error('Brug en JSON-liste med GitHub-navne som ["Mercantech/SQL-H1"] i ' + file);
  return list.map(id => id.toLowerCase());
}

export function route({ cwd = process.cwd(), explicit = false, target = lupRoot, home = homedir() } = {}) {
  const source = project(cwd);
  if (!explicit && ![...known, ...extraProjects(home)].includes(source.id))
    return { active: false, reason: 'Brug kun LUP Slides her ved en eksplicit bestilling.' };
  const destination = verifyTarget(target);
  if (source.id === targetId && source.root !== destination.root) {
    const common = dir => git(dir, 'rev-parse', '--path-format=absolute', '--git-common-dir');
    if (!common(source.root) || common(source.root) !== common(destination.root))
      throw new Error('Kilden og den installerede skill peger på forskellige LUP-kloner. Afklar destinationen før ændringer.');
  }
  return { active: true, source, destination, catalog: join(destination.root, 'api', 'Slides', 'catalog.json') };
}

if (process.argv[1] && realpathSync(process.argv[1]) === here) {
  try {
    const args = process.argv.slice(2);
    if (args.length > 1 || (args.length && args[0] !== '--explicit')) throw new Error('Brug route.mjs [--explicit]');
    console.log(JSON.stringify(route({ explicit: args.length === 1 }), null, 2));
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
