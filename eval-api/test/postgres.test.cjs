const test = require('node:test');
const assert = require('node:assert/strict');
const { createServer } = require('node:http');
const { generateKeyPairSync, randomUUID, sign } = require('node:crypto');
const { NestFactory } = require('@nestjs/core');
const { ValidationPipe } = require('@nestjs/common');
const { AppModule } = require('../dist/app.module.js');
const { PrismaService } = require('../dist/prisma/prisma.service.js');
const { AiService } = require('../dist/ai/ai.service.js');

const database = process.env.EVAL_TEST_DATABASE_URL;
const fixture = { sections: [
  { title: 'Undervisning', questions: [
    { type: 'TEXT', text: 'Hvordan gik det?' },
    { type: 'SCALE', text: 'Vurdér', matrixItems: ['Tid', 'Indhold'] },
    { type: 'YES_NO', text: 'Fik du hjælp?', stableKey: 'help' },
  ] },
  { title: 'Ekstra', showWhen: { sourceKey: 'help', op: 'choiceEquals', choiceIndexes: [0] }, questions: [
    { type: 'MULTI_CHOICE', text: 'Fra hvem?', choiceOptions: ['Klasse', 'Underviser'] },
    { type: 'SINGLE_CHOICE', text: 'Hvornår?', choiceOptions: ['Før', 'Efter'] },
  ] },
] };

// Use a local test issuer. No network access to Mercantec Auth or OpenAI.
async function issuer(t) {
  const { privateKey, publicKey } = generateKeyPairSync('rsa', { modulusLength: 2048 });
  const kid = randomUUID();
  const key = { ...publicKey.export({ format: 'jwk' }), alg: 'RS256', use: 'sig', kid };
  const server = createServer((_, res) => {
    res.setHeader('content-type', 'application/json');
    res.end(JSON.stringify({ keys: [key] }));
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  t.after(() => server.close());
  const iss = 'http://127.0.0.1:' + server.address().port;
  const aud = 'test-evaluation';
  Object.assign(process.env, {
    DATABASE_URL: database, AUTH_ISSUER: iss, AUTH_AUDIENCE: aud, JWKS_URI: iss + '/jwks',
  });
  const encode = obj => Buffer.from(JSON.stringify(obj)).toString('base64url');
  return (claims, header = {}) => {
    const payload = { iss, aud, exp: Math.floor(Date.now() / 1000) + 600, role: 'Teacher', ...claims };
    const body = encode({ alg: 'RS256', kid, ...header }) + '.' + encode(payload);
    return body + '.' + sign('RSA-SHA256', Buffer.from(body), privateKey).toString('base64url');
  };
}

test('PostgreSQL and HTTP integration', { skip: !database && 'Set EVAL_TEST_DATABASE_URL' }, async t => {
  const token = await issuer(t);
  const app = await NestFactory.create(AppModule, { logger: false, abortOnError: false });
  t.after(() => app.close());
  app.useGlobalPipes(new ValidationPipe({ whitelist: true, transform: true, forbidNonWhitelisted: true }));
  await app.listen(0, '127.0.0.1');
  const base = await app.getUrl();
  const prisma = app.get(PrismaService);
  const calls = [];
  app.get(AiService).chat = async (messages, options) => {
    calls.push(messages);
    return options?.json ? JSON.stringify({ reply: 'Forslag', proposal: fixture }) : 'Opsummering';
  };
  const sub = randomUUID();
  const other = randomUUID();
  const email = sub + '@example.invalid';
  const teacher = token({ sub, email, role: 'Underviser' });
  const admin = token({ sub: other, email, role: undefined, roles: ['Admin'] });
  const legacy = await prisma.teacher.create({ data: { name: 'Test migration', email } });
  // Only remove these unique fixtures. Evaluation relations cascade from their owner.
  t.after(async () => {
    const users = await prisma.teacher.findMany({
      where: { externalId: { in: [sub, other] } }, select: { id: true },
    });
    const ids = users.map(u => u.id);
    await prisma.template.deleteMany({ where: { createdBy: { in: ids } } });
    await prisma.teacher.deleteMany({ where: { id: { in: [...ids, legacy.id] } } });
  });

  async function request(method, path, auth, body, expected = method === 'POST' ? 201 : 200) {
    const headers = {};
    if (auth) headers.authorization = 'Bearer ' + auth;
    if (body) headers['content-type'] = 'application/json';
    const response = await fetch(base + path, { method, headers, body: body ? JSON.stringify(body) : undefined });
    const result = await response.json();
    if (expected !== null) assert.equal(response.status, expected, method + ' ' + path + ' ' + response.status);
    return expected === null ? response.status : result;
  }

  await t.test('JWT signature, issuer, audience, expiry, kid, sub and role checks', async () => {
    await request('GET', '/health');
    for (const bad of [null, teacher + 'bad', token({ sub, exp: 1 }), token({ sub, exp: undefined }),
      token({ sub, aud: 'wrong' }), token({ sub, iss: 'wrong' }), token({ sub: 'incorrect' }),
      token({ sub }, { kid: undefined }), token({ sub }, { kid: randomUUID() })]) {
      await request('GET', '/evaluations', bad, null, 401);
    }
    await request('GET', '/templates', token({ sub, role: 'Elev' }), null, 403);
    assert.equal(await prisma.teacher.count({ where: { externalId: sub } }), 0);
    await Promise.all([request('GET', '/evaluations', teacher), request('GET', '/templates', teacher)]);
    await request('GET', '/evaluations', admin);
    assert.equal(await prisma.teacher.count({ where: { externalId: { in: [sub, other] } } }), 2);
    assert.equal((await prisma.teacher.findUnique({ where: { id: legacy.id } })).externalId, null);
  });

  const metadata = { title: 'Test med æøå', classLabel: 'Testhold' };
  const evaluation = await request('POST', '/evaluations', teacher, metadata);
  const path = '/evaluations/' + evaluation.id;
  const copy = '/templates/from-evaluation/' + evaluation.id;
  const lookup = '/public/evaluations/by-code/' + evaluation.code.toLowerCase();
  const submit = '/public/evaluations/' + evaluation.code + '/responses';
  const builder = { messages: [{ role: 'user', content: 'Lav spørgsmål' }] };
  const template = { name: 'Spørgsmål' };
  assert.match(evaluation.code, /^[A-HJ-NP-Z2-9]{6}$/);
  assert.equal((await request('GET', lookup)).open, false);
  await request('PATCH', path + '/status', teacher, { status: 'OPEN' }, 400);
  await request('PUT', path + '/structure', teacher, fixture);
  await request('PATCH', path + '/status', teacher, { status: 'OPEN' });

  await t.test('even another administrator cannot read, change, copy or run AI on the evaluation', async () => {
    assert.deepEqual(await request('GET', '/evaluations', admin), []);
    for (const part of ['', '/results/summary', '/results/responses']) {
      await request('GET', path + part, admin, null, 404);
    }
    await request('PATCH', path, admin, metadata, 404);
    await request('PUT', path + '/structure', admin, fixture, 404);
    await request('PATCH', path + '/status', admin, { status: 'CLOSED' }, 404);
    await request('DELETE', path, admin, null, 404);
    await request('POST', copy, admin, template, 404);
    for (const part of ['texts', 'report', 'builder-chat']) {
      await request('POST', path + '/ai/' + part, admin, part === 'builder-chat' ? builder : null, 404);
    }
    assert.equal(calls.length, 0);
  });

  const survey = await request('GET', lookup);
  assert.equal(survey.open, true);
  assert.ok(!('createdBy' in survey) && !('responses' in survey));
  const [text, scale, yesNo, multi, single] = survey.questions;
  const answers = [
    { questionId: text.id, textValue: 'Godt' },
    { questionId: scale.id, matrixItemIndex: 0, scaleValue: 3 },
    { questionId: scale.id, matrixItemIndex: 1, scaleValue: 4 },
    { questionId: yesNo.id, choiceIndexes: [0] },
    { questionId: multi.id, choiceIndexes: [0, 1] },
    { questionId: single.id, choiceIndexes: [1] },
  ];

  await t.test('anonymous validation, branching, status and answer preservation', async () => {
    for (const invalid of [{ answers, email }, { answers: answers.slice(0, 4) },
      { answers: answers.filter((_, i) => i !== 2) }, { answers: [...answers, answers[1]] }]) {
      await request('POST', submit, null, invalid, 400);
    }
    const receipt = await request('POST', submit, null, { answers });
    assert.deepEqual(Object.keys(receipt).sort(), ['id', 'submittedAt']);
    await request('PUT', path + '/structure', teacher, fixture, 400);
    await request('PATCH', path, teacher, { title: 'Nyt navn' });
    const summary = await request('GET', path + '/results/summary', teacher);
    assert.equal(summary.totalResponses, 1);
    assert.equal(summary.title, 'Nyt navn');
    const [saved] = await request('GET', path + '/results/responses', teacher);
    assert.deepEqual(Object.keys(saved).sort(), ['answers', 'evaluationId', 'id', 'submittedAt']);
    assert.equal(saved.answers.length, answers.length);
    assert.equal(saved.answers.find(a => a.questionId === text.id).textValue, 'Godt');
    await request('PATCH', path + '/status', teacher, { status: 'CLOSED' });
    assert.equal((await request('GET', lookup)).open, false);
    await request('POST', submit, null, { answers }, 400);
  });

  await t.test('AI and shared templates copy questions without responses', async () => {
    const texts = await request('POST', path + '/ai/texts', teacher);
    const report = await request('POST', path + '/ai/report', teacher);
    const proposal = await request('POST', path + '/ai/builder-chat', teacher, builder);
    assert.equal(texts.content, 'Opsummering');
    assert.equal(report.content, 'Opsummering');
    assert.equal(proposal.proposal.sections.length, 2);
    assert.equal(calls.length, 3);
    const saved = await request('POST', copy, teacher, template);
    const shared = await request('GET', '/templates/' + saved.id, admin);
    assert.ok(!JSON.stringify(shared.structure).includes('Godt'));
    const clone = await request('POST', '/evaluations', admin, { ...metadata, templateId: shared.id });
    assert.equal(clone._count.responses, 0);
    assert.equal(clone._count.questions, 5);
    await request('DELETE', '/templates/' + saved.id, teacher);
    await request('DELETE', '/evaluations/' + clone.id, admin);
  });

  await t.test('a simultaneous first submission and structure edit cannot both commit', async () => {
    const fresh = await request('POST', '/evaluations', teacher, metadata);
    const url = '/evaluations/' + fresh.id;
    const structure = { sections: [fixture.sections[0]] };
    const changed = await request('PUT', url + '/structure', teacher, structure);
    await request('PATCH', url + '/status', teacher, { status: 'OPEN' });
    const payload = { answers: answers.slice(0, 4).map((a, i) => ({
      ...a, questionId: changed.sections[0].questions[[0, 1, 1, 2][i]].id,
    })) };
    const [sent, edited] = await Promise.all([
      request('POST', '/public/evaluations/' + fresh.code + '/responses', null, payload, null),
      request('PUT', url + '/structure', teacher, structure, null),
    ]);
    assert.ok((sent === 201 && edited === 400) || (sent === 400 && edited === 200));
    const saved = await request('GET', url + '/results/responses', teacher);
    assert.equal(saved.length, sent === 201 ? 1 : 0);
    if (saved.length) assert.equal(saved[0].answers.length, 4);
  });
  await request('DELETE', path, teacher);
  await request('GET', lookup, null, null, 404);
});
