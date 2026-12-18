import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { runInNewContext } from 'node:vm';

const source = await readFile(new URL('../../web/wwwroot/js/olc-audio.js', import.meta.url), 'utf8');

function display({ blocked = false, locks } = {}) {
    const window = new EventTarget();
    const label = {};
    const button = Object.assign(new EventTarget(), {
        dataset: {}, querySelector: () => label, setAttribute() {}
    });
    let media;
    class Audio extends EventTarget {
        paused = true;
        plays = 0;
        constructor() { super(); media = this; }
        async play() {
            if (++this.plays === 1 && blocked) throw new DOMException('Gesture required', 'NotAllowedError');
            this.paused = false;
            this.dispatchEvent(new Event('playing'));
        }
        pause() { this.paused = true; this.dispatchEvent(new Event('pause')); }
        removeAttribute(name) { delete this[name]; }
        load() {}
    }
    const mount = runInNewContext(source.replace('export function', 'function') + '\nmount',
        { Audio, AbortController, window, navigator: { locks } });
    const control = mount(button, '/audio/olc/arbejdsro.mp3', 20);
    const click = () => button.dispatchEvent(new Event('click'));
    return { window, button, label, media, control, click };
}

test('blocked autoplay can be unlocked locally and remote volume does not override pause', async () => {
    const { button, label, media, control, click } = display({ blocked: true });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(button.dataset.state, 'blocked');
    assert.equal(label.textContent, 'Aktivér lyd');
    assert.equal(media.volume, .2);
    assert.ok(media.loop);
    click();
    assert.equal(button.dataset.state, 'playing');
    click();
    assert.equal(button.dataset.state, 'paused');
    control.volume(37);
    assert.equal(media.volume, .37);
    assert.ok(media.paused);
    assert.equal(media.plays, 2);
    control.dispose();
    click();
    assert.equal(media.src, undefined);
    assert.equal(media.plays, 2);
});

test('a stopped duplicate tab cannot start playback after the first tab exits', async () => {
    let acquire;
    const locks = { request: async (_, options, start) => { acquire = start; } };
    const { window, button, media } = display({ locks });
    assert.equal(button.dataset.state, 'waiting');
    assert.equal(media.src, undefined);
    window.dispatchEvent(new Event('pagehide'));
    await acquire();
    assert.equal(media.plays, 0);
});

test('leaving the display releases the audio file and speaker lock', async () => {
    let released;
    const locks = { request: (_, options, start) => released = start() };
    const { window, media, control } = display({ locks });
    assert.equal(media.paused, false);
    window.dispatchEvent(new Event('pagehide'));
    await released;
    assert.ok(media.paused);
    assert.equal(media.src, undefined);
    control.dispose();
});
