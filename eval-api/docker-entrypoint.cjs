const { readFileSync } = require('node:fs');
const { spawnSync } = require('node:child_process');

function databaseUrl(env) {
  if (env.DATABASE_URL) return env.DATABASE_URL;
  const host = env.EVAL_DATABASE_HOST;
  const database = env.EVAL_DATABASE_NAME;
  const user = env.POSTGRES_USER;
  const password = env.POSTGRES_PASSWORD_FILE
    ? readFileSync(env.POSTGRES_PASSWORD_FILE, 'utf8').replace(/[\r\n]+$/, '')
    : env.POSTGRES_PASSWORD;
  if (!host || !/^[a-z0-9._-]+(?::\d+)?$/i.test(host) || !database || !user || !password) {
    throw new Error('Ufuldstændig databasekonfiguration for Evaluering');
  }
  const credentials = encodeURIComponent(user) + ':' + encodeURIComponent(password);
  return `postgresql://${credentials}@${host}/${encodeURIComponent(database)}?schema=public`;
}

module.exports = { databaseUrl };
if (require.main === module) {
  process.env.DATABASE_URL = databaseUrl(process.env);
  delete process.env.POSTGRES_PASSWORD;
  // Only deploy schema migrations. Production evaluation data is migrated separately.
  const migrate = spawnSync(process.execPath, ['node_modules/prisma/build/index.js', 'migrate', 'deploy'], {
    stdio: 'inherit',
  });
  if (migrate.status !== 0) process.exit(1);
  require('./dist/main.js');
}
