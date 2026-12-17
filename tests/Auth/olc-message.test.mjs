import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { runInNewContext } from 'node:vm';

const source = await readFile(new URL('../../web/wwwroot/js/olc-message.js', import.meta.url), 'utf8');
const insertEmoji = runInNewContext(source.replace('export function', 'function') + '\ninsertEmoji', { document: {}, Event });

function field(value, start = value.length, end = start) {
    return {
        value, maxLength: 140, selectionStart: start, selectionEnd: end, events: [],
        focus() {},
        setSelectionRange(from, to) { this.selectionStart = from; this.selectionEnd = to; },
        setRangeText(text, from, to, mode) {
            assert.equal(mode, 'end');
            this.value = this.value.slice(0, from) + text + this.value.slice(to);
        },
        dispatchEvent(event) { this.events.push(event.type); }
    };
}

test('a picked emoji replaces the selection while preserving surrounding words and Unicode', () => {
    const input = field('Hej alle 👋', 4, 8);
    assert.ok(insertEmoji(input, 'lupp_wave'));
    assert.equal(input.value, 'Hej :lupp_wave: 👋');
    assert.deepEqual(input.events, ['input']);
    const middle = field('Påøen', 2);
    assert.ok(insertEmoji(middle, 'vatson'));
    assert.equal(middle.value, 'På :vatson: øen');
});

test('a shortcode must fit in full, including any separator', () => {
    const input = field('a'.repeat(132));
    assert.equal(insertEmoji(input, 'vatson'), false);
    assert.equal(input.value, 'a'.repeat(132));
    assert.deepEqual(input.events, []);
    input.setSelectionRange(131, 132);
    assert.ok(insertEmoji(input, 'vatson'));
    assert.equal(input.value, 'a'.repeat(131) + ' :vatson:');
    assert.equal(input.value.length, 140);
});
