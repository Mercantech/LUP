import { lstatSync, mkdirSync, realpathSync, symlinkSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { lupRoot, verifyTarget } from './route.mjs';

// A personal link per agent. Changes to the checked-out skill take effect in both.
export function installLinks(entries) {
  const missing = entries.filter(({ source, path }) => {
    realpathSync(join(source, 'SKILL.md'));
    if (!lstatSync(path, { throwIfNoEntry: false })) return true;
    if (realpathSync(path) === realpathSync(source)) return false;
    throw new Error('Der findes allerede en anden installation i ' + path + '. Ingen filer er erstattet.');
  });
  for (const { source, path } of missing) {
    mkdirSync(dirname(path), { recursive: true });
    symlinkSync(source, path, process.platform === 'win32' ? 'junction' : 'dir');
  }
  for (const { source, path } of entries) {
    if (realpathSync(join(path, 'SKILL.md')) !== realpathSync(join(source, 'SKILL.md')))
      throw new Error('Kunne ikke bekræfte installationen i ' + path);
  }
  return missing.map(entry => entry.path);
}

if (process.argv[1] && realpathSync(process.argv[1]) === realpathSync(fileURLToPath(import.meta.url))) {
  try {
    verifyTarget(lupRoot);
    // Keep the same physical entry when both project and personal discovery are active.
    const entries = [
      { source: join(lupRoot, '.agents', 'skills', 'html-slides'), path: join(homedir(), '.agents', 'skills', 'html-slides') },
      { source: join(lupRoot, '.claude', 'skills', 'html-slides'), path: join(process.env.CLAUDE_CONFIG_DIR || join(homedir(), '.claude'), 'skills', 'html-slides') },
    ];
    const added = installLinks(entries);
    for (const { path } of entries) console.log((added.includes(path) ? 'Installeret' : 'Bekræftet') + '  ' + path);
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
