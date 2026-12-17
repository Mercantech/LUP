export function insertEmoji(input, name) {
    const start = input.selectionStart;
    const end = input.selectionEnd;
    const before = input.value.slice(0, start);
    const after = input.value.slice(end);
    const prefix = /[\p{L}\p{N}_]$/u.test(before) ? ' ' : '';
    const suffix = /^[\p{L}\p{N}_]/u.test(after) ? ' ' : '';
    const token = prefix + ':' + name + ':' + suffix;
    input.focus({ preventScroll: true });
    input.setSelectionRange(start, end);
    if (before.length + token.length + after.length > input.maxLength) return false;

    // Keep insertion in the input's undo history where the browser supports it.
    if (!document.execCommand?.('insertText', false, token)) {
        input.setRangeText(token, start, end, 'end');
        input.dispatchEvent(new Event('input', { bubbles: true }));
    }
    return true;
}
