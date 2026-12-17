import { spawnSync } from 'node:child_process';
import { existsSync, lstatSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';

const root = fileURLToPath(new URL('../', import.meta.url));
const base = 'docker-compose.yml';
const production = 'docker-compose.production.yml';
const registry = 'ghcr.io/mercantech/lup';

// Each initializer uses the very same image as its long-running service.
const services = new Map([
  ['api', ['api', 'api/Dockerfile']],
  ['converter', ['converter', 'api/Dockerfile', 'preview-worker']],
  ['previews', ['previews', 'api/Dockerfile', 'storage-worker']],
  ['web', ['web', 'web/Dockerfile']],
  ['release-news', ['release-news', 'release-news/Dockerfile']],
  ['release-news-init', ['release-news', 'release-news/Dockerfile']],
  ['collaboration', ['collaboration', 'Dockerfile', undefined, './collaboration']],
  ['eval-api', ['eval-api', 'Dockerfile', undefined, './eval-api']],
  ['notion-init', ['collaboration', 'Dockerfile', undefined, './collaboration']],
]);
const targets = [...new Set([...services.values()].map(([target]) => target))].sort();

function readDigests(path) {
  let digests;
  try { digests = JSON.parse(readFileSync(path, 'utf8')); }
  catch { throw new Error('Kan ikke læse JSON-filen med image-digests.'); }
  if (!digests || !isDeepStrictEqual(Object.keys(digests).sort(), targets))
    throw new Error(`Angiv præcis disse image-digests: ${targets.join(', ')}.`);
  for (const target of targets) {
    if (typeof digests[target] !== 'string' || !/^sha256:[a-f0-9]{64}$/.test(digests[target]))
      throw new Error(`Ugyldig SHA-256-digest til ${target}.`);
  }
  return digests;
}

// Never write resolved Compose output. It expands variables and consumes $$ escapes.
function configuration(source) {
  const { PATH, HOME, USERPROFILE, ProgramFiles, SystemRoot, DOCKER_CONFIG } = process.env;
  const result = spawnSync('docker', [
    'compose', '--project-name', 'lup-dokploy-check',
    '-f', '-', '-f', production, 'config', '--format', 'json',
  ], {
    cwd: root, input: source, encoding: 'utf8', windowsHide: true, timeout: 30_000,
    env: {
      PATH, HOME, USERPROFILE, ProgramFiles, SystemRoot, DOCKER_CONFIG,
      COMPOSE_DISABLE_ENV_FILE: 'true',
      MINIO_ROOT_USER: 'storage-test-user', MINIO_ROOT_PASSWORD: 'storage-test-password',
    },
  });
  if (result.status !== 0) throw new Error('Docker Compose kunne ikke validere produktionsopsætningen.');
  return JSON.parse(result.stdout);
}

function generate(digests) {
  const source = readFileSync(join(root, base), 'utf8').replaceAll('\r\n', '\n');
  const expected = configuration(source);
  const seen = new Set();
  const rendered = source.replace(/^  ([\w-]+):\n    build:\n(?:      .+\n)+/gm, (_, name) => {
    if (!services.has(name) || seen.has(name)) throw new Error(`Uventet build til ${name}.`);
    seen.add(name);
    const [target, dockerfile, stage, context = '.'] = services.get(name);
    const service = expected.services[name];
    const build = { context: resolve(root, context), dockerfile, ...(stage && { target: stage }) };
    if (!service || service.image || !isDeepStrictEqual(service.build, build))
      throw new Error(`Build til ${name} svarer ikke til det forventede GitHub-image.`);
    delete service.build;
    service.image = `${registry}@${digests[target]}`;
    return `  ${name}:\n    image: ${service.image}\n`;
  });
  if (seen.size !== services.size || Object.values(expected.services).some(service => service.build))
    throw new Error('Ikke alle build-sektioner kunne erstattes.');
  if (!isDeepStrictEqual(configuration(rendered), expected))
    throw new Error('Den genererede Compose-fil ændrer andre produktionsindstillinger.');
  return rendered;
}

function main([input, output, ...extra]) {
  if (!input || !output || extra.length)
    throw new Error('Brug node scripts/dokploy-compose.mjs <digests.json> <outputmappe>');
  if (existsSync(output) && (!lstatSync(output).isDirectory() || readdirSync(output).length))
    throw new Error('Outputmappen skal være ny eller tom.');
  const rendered = generate(readDigests(input));
  const overlay = readFileSync(join(root, production));
  mkdirSync(output, { recursive: true });
  writeFileSync(join(output, base), rendered, { flag: 'wx' });
  writeFileSync(join(output, production), overlay, { flag: 'wx' });
}

try { main(process.argv.slice(2)); }
catch (error) {
  console.error(error.message);
  process.exitCode = 1;
}
