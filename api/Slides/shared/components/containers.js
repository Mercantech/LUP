// Optional, offline Dockerfile and Compose highlighting for SlideSyntax.
(() => {
    'use strict';

    // Emit ordered, non-overlapping spans. Preserve the quotes and the literal
    // parts of e.g. "host:${PORT:-8080}" while styling the variable separately.
    function value(emit, start, word, kind) {
        let cursor = 0;
        if (word[0] !== "'") {
            for (const match of word.matchAll(/\$\$|\$\{[^}\r\n]+\}|\$[A-Za-z_]\w*/g)) {
                if (match[0] === '$$') continue;
                if (match.index > cursor) emit(start + cursor, start + match.index, kind);
                cursor = match.index + match[0].length;
                emit(start + match.index, start + cursor, 'variable');
            }
        }
        if (cursor < word.length) emit(start + cursor, start + word.length, kind);
    }

    const instructions = new Set(('ADD ARG CMD COPY ENTRYPOINT ENV EXPOSE FROM HEALTHCHECK LABEL ' +
        'MAINTAINER ONBUILD RUN SHELL STOPSIGNAL USER VOLUME WORKDIR').split(' '));

    function dockerfile(text, emit) {
        let continued = false, instruction = '';
        for (const {0: line, index} of text.matchAll(/[^\r\n]+/g)) {
            const indent = line.search(/\S/);
            if (indent < 0) continue;
            if (line[indent] === '#') {
                emit(index + indent, index + line.length, 'comment');
                continue;
            }
            if (!continued) instruction = '';
            const parts = /"(?:\\.|[^"\\])*"|'[^']*'|--?[\w-]+|[^\s[\],"'=\\]+|[=[\],\\]/g;
            for (const {0: word, index: pos} of line.matchAll(parts)) {
                const start = index + pos;
                const end = start + word.length;
                const upper = word.toUpperCase();
                if (instructions.has(upper) && ((!continued && pos === indent) || instruction === 'ONBUILD')) {
                    instruction = upper;
                    emit(start, end, 'keyword');
                } else if (instruction === 'FROM' && upper === 'AS') emit(start, end, 'keyword');
                else if (word.startsWith('-')) emit(start, end, 'flow');
                else if (/^[=[\],\\]$/.test(word)) emit(start, end, 'operator');
                else if (/^\d+$/.test(word)) emit(start, end, 'number');
                else if (line[pos + word.length] === '=' || (instruction === 'ARG' && !line.includes('='))) emit(start, end, 'property');
                else value(emit, start, word, instruction === 'FROM' ? 'type' : 'string');
            }
            continued = /\\\s*$/.test(line);
        }
    }

    function yaml(text, emit) {
        let blockIndent = null;
        for (const {0: line, index} of text.matchAll(/[^\r\n]+/g)) {
            const indent = line.search(/\S/);
            if (indent < 0) continue;
            if (blockIndent !== null && indent > blockIndent) {
                value(emit, index + indent, line.slice(indent), 'string');
                continue;
            }
            blockIndent = null;
            // Keep URL schemes, fragments, image tags and port pairs in one scalar.
            const parts = /#[^\n]*|"(?:\\.|[^"\\])*"|'(?:''|[^'])*'|[-:](?=\s|$)|[[\]{},]|(?:\$\{[^}]+\}|[^\s:[\]{},]|:(?!\s|$))+/g;
            for (const {0: word, index: pos} of line.matchAll(parts)) {
                const start = index + pos, end = start + word.length;
                if (word.startsWith('#')) emit(start, end, 'comment');
                else if (/^[-:[\]{},]$/.test(word)) emit(start, end, 'operator');
                else if (/^\s*:/.test(line.slice(pos + word.length))) emit(start, end, 'property');
                else if (/^[|>][+-]?\d?$/.test(word)) {
                    blockIndent = indent;
                    emit(start, end, 'flow');
                } else if (/^(true|false|null|~)$/i.test(word)) emit(start, end, 'keyword');
                else if (/^[+-]?\d+(?:\.\d+)?$/.test(word)) emit(start, end, 'number');
                else value(emit, start, word, 'string');
            }
        }
    }

    SlideSyntax.register('dockerfile', dockerfile);
    SlideSyntax.register('yaml', yaml);
})();
