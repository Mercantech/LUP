const test = require('node:test');
const assert = require('node:assert/strict');
const { randomUUID } = require('node:crypto');
const { mkdtempSync, writeFileSync, unlinkSync, rmdirSync } = require('node:fs');
const { join } = require('node:path');
const { tmpdir } = require('node:os');
const { databaseUrl } = require('../docker-entrypoint.cjs');
const { AuthService } = require('../dist/auth/auth.service.js');
const { PublicService } = require('../dist/public/public.service.js');
const { EvaluationsService } = require('../dist/evaluations/evaluations.service.js');
const { TemplatesService } = require('../dist/templates/templates.service.js');

test('database URL respects an explicit override and escapes private credentials', t => {
  const directory = mkdtempSync(join(tmpdir(), 'eval-'));
  const passwordFile = join(directory, 'password');
  const password = randomUUID() + '?@#:\u00e6%;/+ ';
  writeFileSync(passwordFile, password + '\r\n');
  t.after(() => { unlinkSync(passwordFile); rmdirSync(directory); });
  const env = {
    EVAL_DATABASE_HOST: 'db:5432', EVAL_DATABASE_NAME: 'lup_evaluering',
    POSTGRES_USER: 'eval@lup', POSTGRES_PASSWORD: randomUUID(),
    POSTGRES_PASSWORD_FILE: passwordFile,
  };
  const url = new URL(databaseUrl(env));
  assert.equal(decodeURIComponent(url.username), env.POSTGRES_USER);
  assert.equal(decodeURIComponent(url.password), password);
  assert.equal(url.host, env.EVAL_DATABASE_HOST);
  assert.equal(url.pathname, '/lup_evaluering');
  assert.equal(url.searchParams.get('schema'), 'public');
  delete env.POSTGRES_PASSWORD_FILE;
  assert.equal(new URL(databaseUrl(env)).password, env.POSTGRES_PASSWORD);
  assert.equal(databaseUrl({ DATABASE_URL: 'override' }), 'override');
  assert.throws(() => databaseUrl({ ...env, POSTGRES_PASSWORD: '' }));
});

test('only teacher roles with a sub can reach the database and email never binds a legacy account', async () => {
  const sub = randomUUID();
  const claims = { sub, email: randomUUID() + '@example.invalid', exp: 2_000_000_000 };
  let created;
  const auth = new AuthService({ teacher: {
    async findUnique({ where, select }) {
      assert.deepEqual(where, { externalId: sub });
      assert.deepEqual(select, { id: true });
      return created && { id: 'existing' };
    },
    async create({ data }) { created = data; return { id: 'new' }; },
  } });
  await assert.rejects(auth.ensureFromClaims({ ...claims, role: 'Elev' }), { status: 403 });
  await assert.rejects(auth.ensureFromClaims({ ...claims, role: 'Admin', sub: '' }), { status: 401 });
  await assert.rejects(auth.ensureFromClaims({
    ...claims, role: 'Admin', sub: '00000000-0000-0000-0000-000000000000',
  }), { status: 401 });
  await assert.rejects(auth.ensureFromClaims({ ...claims, role: 'Admin', exp: undefined }), { status: 401 });
  assert.equal(created, undefined);
  assert.deepEqual(await auth.ensureFromClaims({ ...claims, role: 'Underviser' }), { id: 'new' });
  assert.equal(created.externalId, sub);
  assert.notEqual(created.email, claims.email);
  assert.equal(created.passwordHash, undefined);
  for (const role of [{ role: 'ADMIN' }, { roles: ['elev', 'Teacher'] }, { 'urn:x/role': 'instructor' }]) {
    assert.deepEqual(await auth.ensureFromClaims({ ...claims, ...role }), { id: 'existing' });
  }
});

test('evaluation, results, AI and template copies require the same owner', async () => {
  const db = { evaluation: {
    async findUnique({ where }) {
      assert.deepEqual(where, { id: 'other', createdBy: 'teacher' });
      return null;
    },
  } };
  const templates = new TemplatesService(db);
  const service = new EvaluationsService(db, templates, {});
  for (const key of ['getOne', 'summary', 'listResponses', 'aiTextsRecap', 'aiFullReport', 'aiBuilderChat']) {
    await assert.rejects(service[key]('teacher', 'other'), { status: 404 });
  }
  await assert.rejects(templates.createFromEvaluation('teacher', 'other', {}), { status: 404 });
});

test('hidden answers cannot open later branches, stale questions and duplicate rows are rejected', async () => {
  const questions = [
    { id: 'q1', type: 'YES_NO', required: true, stableKey: 'first' },
    { id: 'q2', type: 'TEXT', required: true, stableKey: 'second',
      showWhen: { sourceKey: 'first', op: 'choiceEquals', choiceIndexes: [0] } },
    { id: 'q3', type: 'TEXT', required: true, stableKey: 'third',
      showWhen: { sourceKey: 'second', op: 'answered' } },
  ];
  const tx = {
    $queryRaw: async () => [{ id: 'eval' }],
    evaluation: { findUnique: async () => ({ id: 'eval', status: 'OPEN', sections: [{ questions }] }) },
    response: { create: async ({ data }) => {
      assert.deepEqual(data, { evaluationId: 'eval', answers: { create: [
        { questionId: 'q1', choiceIndexes: [1], scaleValue: null, matrixItemIndex: null, textValue: null },
      ] } });
      return { id: 'ok', submittedAt: 'now' };
    } },
  };
  const service = new PublicService({ $transaction: operation => operation(tx) });
  const submit = (...answers) => service.submit('CODE', { answers });
  const no = { questionId: 'q1', choiceIndexes: [1] };
  assert.deepEqual(await submit(no, { questionId: 'q2', textValue: 'hidden' }), { id: 'ok', submittedAt: 'now' });
  await assert.rejects(submit({ ...no, choiceIndexes: [0] }), { status: 400 });
  await assert.rejects(submit(no, no), { status: 400 });
  await assert.rejects(submit(no, { questionId: 'stale', textValue: 'ignored' }), { status: 400 });
  await assert.rejects(submit({ ...no, textValue: 'invalid' }), { status: 400 });
});
