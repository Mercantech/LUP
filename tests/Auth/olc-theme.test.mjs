import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { runInNewContext } from 'node:vm';

const moduleText = await readFile(new URL('../../web/wwwroot/js/olc-theme.js', import.meta.url), 'utf8');

function screen(initial) {
    const saved = new Map(initial ? [['lup-theme', initial]] : []);
    const events = {}, calls = [];
    let active, timeout, menu;
    const listen = (event, fn, { signal }) => { events[event] = (...args) => !signal.aborted && fn(...args); };
    const storage = {
        getItem: key => saved.get(key), setItem: (key, value) => saved.set(key, value), removeItem: key => saved.delete(key)
    };
    const lupTheme = {
        get: () => saved.get('lup-theme') || 'light', mount() {},
        set(value) { storage.setItem('lup-theme', value); this.apply(value); },
        apply(value) { active = value; }
    };
    const window = { lupTheme, addEventListener: listen, innerWidth: 1920, innerHeight: 1080 };
    const document = { addEventListener: listen, querySelector: () => menu?.open ? menu : null };
    const mount = runInNewContext(moduleText.replace('export function mount', 'function mount') + '\nmount', {
        AbortController, localStorage: storage, matchMedia: () => ({ addEventListener: listen }),
        window, document,
        clearTimeout: () => { timeout = null; },
        setTimeout(fn, ms) { assert.equal(ms, 60000); timeout = fn; }
    });
    const mountAt = month => mount(month, { invokeMethodAsync(...args) { calls.push(args); } });
    return { window, document, mountAt, events, calls, saved, active: () => active, idle: () => timeout(),
        openMenu() { menu = { open: true, contains: () => true }; events.click({}); return menu; } };
}

test('only the visible display reports its viewport, including after a silent release', () => {
    const s = screen();
    const control = s.mountAt(12);
    assert.deepEqual([...control.displaySize()], [1920, 1080]);
    s.document.hidden = true;
    assert.equal(control.displaySize(), null);
    s.document.hidden = false;
    s.window.frameElement = { inert: true };
    assert.equal(control.displaySize(), null);
    s.window.frameElement.inert = false;
    assert.deepEqual([...control.displaySize()], [1920, 1080]);
    control.dispose();
    assert.equal(control.displaySize(), null);
});

test('existing LUP setting persists across a dashboard reload and changes in other tabs', () => {
    const s = screen('hacker');
    let control = s.mountAt(12);
    assert.deepEqual(s.calls.at(-1), ['ThemeChanged', 'hacker', 'hacker']);
    control.select('arcade');
    assert.equal(s.saved.get('lup-theme'), 'arcade');
    control.dispose();
    control = s.mountAt(12);
    assert.equal(s.active(), 'arcade');
    s.saved.set('lup-theme', 'dark');
    s.events.storage({ key: 'lup-theme' });
    assert.equal(s.active(), 'dark');
    control.dispose();
});

test('month selection uses LUP themes, survives a reload, and preserves the main preference', () => {
    const s = screen();
    const control = s.mountAt(12);
    assert.deepEqual(s.calls.at(-1), ['ThemeChanged', 'month', 'christmas']);
    control.select('dark');
    control.select('month');
    assert.equal(s.active(), 'christmas');
    control.dispose();
    assert.equal(s.active(), 'dark');
    const next = s.mountAt(1);
    assert.equal(s.active(), 'newyear');
    next.monthChanged(4);
    assert.equal(s.active(), 'easter');
    next.monthChanged(5);
    assert.equal(s.active(), 'dark');
    next.select('light');
    next.monthChanged(12);
    assert.equal(s.active(), 'light');
    next.dispose();
});

test('remote choices apply to this display without overwriting LUP, local overrides last until the next command', () => {
    const s = screen('light');
    let control = s.mountAt(12);
    control.remote('arcade', 1);
    assert.equal(s.active(), 'arcade');
    assert.equal(s.saved.get('lup-theme'), 'light');
    control.select('dark');
    control.dispose();
    control = s.mountAt(12);
    control.remote('arcade', 1);
    assert.equal(s.active(), 'dark');
    control.remote('month', 2);
    assert.equal(s.active(), 'christmas');
    control.remote('local', 3);
    assert.equal(s.active(), 'dark');
    control.dispose();
});

test('an unattended menu or schedule closes after one minute', () => {
    const s = screen();
    const control = s.mountAt(12);
    const menu = s.openMenu();
    s.idle();
    assert.equal(menu.open, false);
    const dialog = {
        addEventListener(event, fn) { this[event + 'Handler'] = fn; },
        showModal() { this.open = true; }, close() { this.open = false; this.closeHandler(); }
    };
    control.showPlan(dialog);
    assert.equal(dialog.open, true);
    s.idle();
    assert.equal(dialog.open, false);
    assert.deepEqual(s.calls.at(-1), ['PlanClosed']);
    control.dispose();
});
