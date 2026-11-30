const rows = new WeakMap();

function lettersIn(text) {
    return text.normalize('NFC').toUpperCase().replace(/[^A-ZÆØÅ]/g, '');
}

function createEditor(form, draft) {
    const cells = [...form.querySelectorAll('[data-cell]')];
    const guess = form.querySelector('[data-guess]');
    const letters = cells.map((cell, i) => lettersIn(draft[i] || cell.value).slice(0, 1));
    let cursor = 0;

    function move(to, focus) {
        const cell = cells[Math.min(to, cells.length - 1)];
        if (focus) {
            cell.focus({ preventScroll: true });
            cell.select();
        }
        cursor = to;
        cells.forEach((input, i) => input.toggleAttribute('data-current', i === cursor));
    }

    function publish() {
        cells.forEach((cell, i) => { cell.value = letters[i]; });
        guess.value = letters.map(letter => letter || ' ').join('');
        guess.dispatchEvent(new Event('input', { bubbles: true }));
    }

    function write(text, focus, paste = false) {
        const value = lettersIn(text);
        const start = paste && value.length >= cells.length ? 0 : cursor;
        if (value && start < cells.length) {
            const count = Math.min(value.length, cells.length - start);
            for (let n = 0; n < count; n++) letters[start + n] = value[n];
            publish();
            move(start + count, focus);
        } else {
            cells.forEach((cell, i) => { cell.value = letters[i]; });
        }
    }

    function erase(backward, focus) {
        let index = Math.min(cursor, cells.length - 1);
        if (backward && !letters[index]) index = Math.max(0, index - 1);
        letters[index] = '';
        publish();
        move(index, focus);
    }

    function selectCell(event) {
        const i = cells.indexOf(event.target);
        if (i >= 0) {
            move(i, false);
            cells[i].select();
        }
    }

    form.addEventListener('focusin', selectCell);
    form.addEventListener('click', selectCell);
    form.addEventListener('keydown', event => {
        if (!cells.includes(event.target) || event.target.readOnly || event.isComposing ||
            event.altKey || event.ctrlKey || event.metaKey) return;
        const index = cells.indexOf(event.target);
        switch (event.key) {
            case 'Backspace': erase(true, true); break;
            case 'Delete': erase(false, true); break;
            case 'ArrowLeft': move(Math.max(0, cursor - 1), true); break;
            case 'ArrowRight': move(Math.min(cells.length - 1, index + 1), true); break;
            case 'Home': move(0, true); break;
            case 'End': move(cells.length - 1, true); break;
            default: return;
        }
        event.preventDefault();
    });
    form.addEventListener('paste', event => {
        if (!cells.includes(event.target) || event.target.readOnly || !event.clipboardData) return;
        event.preventDefault();
        write(event.clipboardData.getData('text/plain'), true, true);
    });
    form.addEventListener('beforeinput', event => {
        if (!cells.includes(event.target) || event.target.readOnly || event.isComposing || !event.cancelable) return;
        if (event.inputType === 'deleteContentBackward' || event.inputType === 'deleteContentForward') {
            event.preventDefault();
            erase(event.inputType === 'deleteContentBackward', true);
        } else if (event.inputType === 'insertText' && event.data != null) {
            event.preventDefault();
            write(event.data, true);
        }
    });
    // Mobile composition, dictation and browser autofill may only deliver a final input event.
    form.addEventListener('input', event => {
        if (!cells.includes(event.target) || event.target.readOnly || event.isComposing) return;
        if (event.target.value) write(event.target.value, true, event.target.value.length > 1);
        else erase(false, true);
    });
    form.addEventListener('compositionend', event => {
        if (cells.includes(event.target) && !event.target.readOnly && event.data)
            write(event.data, true);
    });

    cells.forEach((cell, i) => { cell.value = letters[i]; });
    const firstEmpty = letters.indexOf('');
    move(firstEmpty < 0 ? cells.length : firstEmpty, false);
    return {
        resume() { move(cursor === cells.length ? 0 : cursor, matchMedia('(pointer: fine)').matches); },
        press(key) {
            if (cells[0].readOnly) return;
            const focus = matchMedia('(pointer: fine)').matches;
            if (key === 'Backspace') erase(true, focus);
            else write(key, focus);
        }
    };
}

export function connect(form, focus, draft = '') {
    let editor = rows.get(form);
    if (!editor) {
        editor = createEditor(form, draft);
        rows.set(form, editor);
    }
    if (focus) editor.resume();
}

export function pressKey(form, key) {
    rows.get(form)?.press(key);
}
