// HTML og Razor deler markup. C#-blokke og udtryk bruger samme farver som ren C#.
(() => {
    'use strict';

    // Find den afsluttende parentes eller klamme, også ved indlejrede metodekald.
    function endOfBlock(text, start) {
        const open = text[start];
        const close = open === '(' ? ')' : '}';
        const parts = /\/\/[^\n]*|\/\*[\s\S]*?\*\/|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|[(){}]/g;
        parts.lastIndex = start;
        let depth = 0, match;
        while ((match = parts.exec(text))) {
            if (match[0] === open) depth++;
            if (match[0] === close && --depth === 0) return parts.lastIndex;
        }
        return text.length;
    }

    function markup(text, emit, razor) {
        const parts = /<!--[\s\S]*?-->|@\*[\s\S]*?\*@|<\/?[a-zA-Z][\w.:-]*|@(?:[\w:-]+|(?=[({]))|[\w:-]+(?=\s*=)|"[^"]*"|'[^']*'/g;
        let match;
        while ((match = parts.exec(text))) {
            const word = match[0];
            const start = match.index, end = parts.lastIndex;
            if (word.startsWith('<!--') || (razor && word.startsWith('@*'))) {
                emit(start, end, 'comment');
            } else if (word.startsWith('<')) {
                const name = start + (word.startsWith('</') ? 2 : 1);
                emit(name, end, razor && /[A-Z]/.test(text[name]) ? 'type' : 'keyword');
            } else if (word.startsWith('@')) {
                if (!razor) continue;
                const block = word === '@code' || word === '@functions' || word === '@';
                const directive = block || /^(?:@bind|@on|@page|@rendermode|@inject|@using|@ref|@key)/.test(word);
                emit(start, end, directive ? 'flow' : 'variable');
                if (!block) continue;
                const first = end + text.slice(end).search(/\S/);
                if (text[first] !== '{' && text[first] !== '(') continue;
                parts.lastIndex = endOfBlock(text, first);
                SlideSyntax.csharp(text.slice(first, parts.lastIndex), (a, b, kind) => emit(first + a, first + b, kind));
            } else if (word[0] === '"' || word[0] === "'") {
                emit(start, end, 'string');
            } else {
                emit(start, end, 'property');
            }
        }
    }

    SlideSyntax.register('html', (text, emit) => markup(text, emit, false));
    SlideSyntax.register('razor', (text, emit) => markup(text, emit, true));
})();
