import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';
import { questionHint } from '../src/knowledge-check-coaching.ts';

const templates = new URL('../../api/KnowledgeChecks/CharacterTemplates.json', import.meta.url);
const { drafts } = JSON.parse(await readFile(templates, 'utf8'));

test('each published character question has its own hint using only student-visible fields', () => {
  const found = new Set();
  for (const { characterSlug, draft } of drafts) {
    for (const { id, kind, prompt, options } of draft.questions) {
      const question = { id, kind, prompt, options };
      const hint = questionHint(characterSlug, question);
      assert.notEqual(hint, questionHint(undefined, question), prompt);
      assert.ok(!found.has(hint), prompt);
      found.add(hint);
    }
  }
});

test('changed questions and unknown hosts never reuse a hint from a different revision', () => {
  const { characterSlug, draft } = drafts.find(row => row.characterSlug === 'knud');
  const question = draft.questions[0];
  const fallback = questionHint(undefined, question);
  assert.equal(questionHint('other', question), fallback);
  assert.equal(questionHint(characterSlug, { ...question, prompt: 'En anden tekst' }), fallback);
  assert.equal(questionHint(characterSlug, { ...question, options: ['Et nyt svar'] }), fallback);
  assert.equal(new Set(['boolean', 'multiple', 'short', 'single'].map(kind =>
    questionHint(undefined, { ...question, kind }))).size, 4);
});
