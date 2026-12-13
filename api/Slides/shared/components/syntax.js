// Lokale syntaksfarver til LUP Slides. En scanner afleverer intervaller i kildeteksten,
// så en markering, et kliktrin eller en visuel linje kan dele et udtryk i flere dele.
(() => {
    'use strict';
    const scanners = new Map();
    const words = list => new Set(list.trim().split(/\s+/));
    const register = (language, scanner) => scanners.set(language, scanner);

    function scan(text, pattern, classify, emit) {
        for (const {0: word, index} of text.matchAll(pattern)) {
            const end = index + word.length;
            const kind = classify(word, text.slice(0, index), text.slice(end));
            if (kind) emit(index, end, kind);
        }
    }

    const csKeywords = words(
        'abstract as async base bool byte char class const decimal default delegate double dynamic enum event explicit ' +
        'extern false float get implicit init int interface internal is long namespace new not null object operator out ' +
        'override params partial private protected public readonly record ref required scoped sealed set short static string ' +
        'struct this true typeof uint ulong ushort using var virtual void where with');
    const flow = words('await break case catch continue do else finally for foreach if in lock return switch throw try when while yield');
    const methods = words('Add AddDbContext Where OrderBy OrderByDescending Select FindAsync SingleAsync Include');

    function csharp(text, emit) {
        scan(text, /\/\/[^\n]*|\/\*[\s\S]*?\*\/|\$?@"(?:""|[^"])*"|\$?"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\b\d+(?:\.\d+)?[uUlLfFdDmM]*\b|@?[\p{L}_][\p{L}\d_]*|=>|\?\?/gu,
            (word, before, after) => {
                if (word.startsWith('/')) return 'comment';
                if (/^[$@"']*["']/.test(word)) return 'string';
                if (/^\d/.test(word)) return 'number';
                if (csKeywords.has(word)) return 'keyword';
                if (flow.has(word) || word === '=>' || word === '??') return 'flow';
                if (/(?:\b(?:class|struct|record|new)\s+|(?:^|\n)\s*:\s*)$/.test(before) && /^\p{Lu}/u.test(word)) return 'type';
                if (/^\s*(?:<[\w.,? ]+>)?\(/.test(after) || methods.has(word)) return 'method';
                if (before.endsWith('.') || /^\s*(?:=(?!=|>)|\{\s*get\b|:)/.test(after) && /^\p{Lu}/u.test(word)) return 'property';
                if (/^\p{Lu}/u.test(word)) return 'type';
            }, emit);
    }

    const sqlKeywords = words(
        'SELECT FROM WHERE AND OR NOT ORDER BY GROUP HAVING ASC DESC DISTINCT AS COLLATE LIMIT OFFSET FETCH FIRST LAST ROW ROWS ' +
        'WITH TIES NULLS LEFT RIGHT INNER OUTER CROSS FULL JOIN ON USING IS NULL EXISTS IN LIKE ILIKE BETWEEN CREATE ALTER DROP ' +
        'TABLE REFERENCES CHECK PRIMARY FOREIGN KEY UNIQUE TRUE FALSE DEFAULT CONSTRAINT INDEX INSERT INTO VALUES UPDATE SET ' +
        'DELETE UNION ALL RETURNING CASE WHEN THEN ELSE END BEGIN COMMIT ROLLBACK OVER PARTITION CASCADE');
    const sqlTypes = words('INT INTEGER BIGINT SMALLINT SERIAL NUMERIC DECIMAL VARCHAR CHAR TEXT DATE TIMESTAMP BOOLEAN BOOL UUID');
    const sqlFunctions = words('COUNT SUM AVG MIN MAX COALESCE CHAR_LENGTH LOWER UPPER ROUND');
    function sql(text, emit) {
        scan(text, /--[^\n]*|\/\*[\s\S]*?\*\/|'(?:''|[^'])*'|"(?:""|[^"])*"|[@:]\w+|\$\d+|\d+(?:\.\d+)?|[\p{L}_][\p{L}\d_]*|<>|!=|>=|<=|[=<>*+\-/%]/gu,
            (word, before, after) => {
                if (word.startsWith('--') || word.startsWith('/*')) return 'comment';
                if (word.startsWith("'")) return 'string';
                if (word.startsWith('"')) return 'property';
                if (/^[@:$]/.test(word)) return 'variable';
                if (/^\d/.test(word)) return 'number';
                if (/^[=<>*+\-/%!]/.test(word)) return 'operator';
                const upper = word.toUpperCase();
                if (/\.\s*$/.test(before)) return 'property';
                if (/\bAS\s+$/i.test(before)) return 'name';
                if (sqlKeywords.has(upper)) return 'keyword';
                if (sqlTypes.has(upper)) return 'type';
                if (sqlFunctions.has(upper) || /^\s*\(/.test(after) && !/\b(?:TABLE|INTO|REFERENCES)\s+$/i.test(before)) return 'method';
                if (/^\s*\./.test(after) || /\b(?:FROM|JOIN|TABLE|INTO|UPDATE|REFERENCES)\s+$/i.test(before)) return 'name';
                return 'property';
            }, emit);
    }

    function json(text, emit) {
        scan(text, /"(?:\\.|[^"\\])*"|-?\d+(?:\.\d+)?(?:e[+-]?\d+)?|[\p{L}_][\p{L}\d_]*/giu,
            (word, before, after) => {
                if (word.startsWith('"')) return /^\s*:/.test(after) ? 'property' : 'string';
                if (/^[-\d]/.test(word)) return 'number';
                return /^(true|false|null)$/.test(word) ? 'keyword' : 'property';
            }, emit);
    }

    function http(text, emit) {
        const body = text.search(/^[ \t]*[{\[](?!\{)/m);
        const headers = body < 0 ? text : text.slice(0, body);
        scan(headers, /HTTP\/\d(?:\.\d)?|^[\w-]+(?=:)|(?<=:)[ \t]*[^\r\n]+|\b[1-5]\d\d\b|\{\{[^}]+\}\}|\/\S*|[\w.-]+/gm,
            (word, before) => {
                if (before.endsWith(':')) return 'string';
                if (word.startsWith('HTTP/')) return 'type';
                if (word.startsWith('{{')) return 'variable';
                if (/^[ \t/]/.test(word)) return 'string';
                if (/^\d/.test(word)) return 'number';
                if (/^[A-Z]+$/.test(word)) return 'keyword';
                return 'property';
            }, emit);
        if (body >= 0) json(text.slice(body), (start, end, kind) => emit(body + start, body + end, kind));
    }

    const pythonKeywords = words('from import as def class if else elif for while in return with lambda try except raise and or not is True False None');
    function python(text, emit) {
        scan(text, /#[^\n]*|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\d+(?:\.\d+)?|[\p{L}_][\p{L}\d_]*|==|!=|[=+\-*\/<>]/gu,
            (word, before, after) => {
                if (word.startsWith('#')) return 'comment';
                if (/^["']/.test(word)) return 'string';
                if (/^\d/.test(word)) return 'number';
                if (pythonKeywords.has(word)) return 'keyword';
                if (/^[=+\-*\/<>!]/.test(word)) return 'operator';
                if (/^[A-Z]\w+/.test(word)) return 'type';
                if (/^\s*\(/.test(after) || /^(fit|predict|compile)$/.test(word)) return 'method';
                if (before.endsWith('.') || /^\s*=/.test(after)) return 'property';
            }, emit);
    }

    function shell(text, emit) {
        scan(text, /#[^\n]*|"(?:\\.|[^"\\])*"|'[^']*'|--?[\w-]+|\$[\w]+|[\w./:-]+/g,
            (word, before) => {
                if (word.startsWith('#')) return 'comment';
                if (/^["']/.test(word)) return 'string';
                if (word.startsWith('-')) return 'flow';
                if (word.startsWith('$')) return 'variable';
                if (/(?:^|\n)[ \t]*$/.test(before)) return 'keyword';
                if (/^(ef|compose|up|build|add|database|migrations|script|dbcontext|scaffold|update)$/.test(word)) return 'method';
            }, emit);
    }

    for (const scanner of [csharp, sql, python, shell, http, json]) register(scanner.name, scanner);
    register('text', () => {});

    // Undgå innerHTML. Scan på tværs af fx <mark> og <b>, men udskift kun de enkelte
    // tekstnoder. Dermed bevares kliktrin, eventlyttere og elementer med lokal tilstand.
    function paint(root) {
        const scanner = scanners.get(root.dataset.syntax);
        if (!scanner || root.dataset.syntax === 'text') return;
        const nodes = [];
        const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
        let text = '';
        while (walker.nextNode()) {
            const node = walker.currentNode;
            if (node.parentElement.closest('[data-syntax]') !== root) continue;
            if (/[\p{L}\d_]$/u.test(text) && /^[\p{L}\d_]/u.test(node.data)) text += ' ';
            nodes.push({ node, offset: text.length });
            text += node.data;
        }
        const tokens = [];
        scanner(text, (start, end, kind) => tokens.push({ start, end, kind }));
        let i = 0;
        for (const { node, offset } of nodes) {
            if (node.parentElement.closest('lup-token')) continue;
            const source = node.data;
            while (i < tokens.length && tokens[i].end <= offset) i++;
            if (i === tokens.length || tokens[i].start >= offset + source.length) continue;
            const fragment = document.createDocumentFragment();
            let cursor = 0;
            for (let j = i; j < tokens.length && tokens[j].start < offset + source.length; j++) {
                const { start, end, kind } = tokens[j];
                const from = Math.max(cursor, start - offset);
                const to = Math.min(end - offset, source.length);
                if (to <= from) continue;
                if (from > cursor) fragment.append(source.slice(cursor, from));
                const token = document.createElement('lup-token');
                token.dataset.token = kind;
                token.textContent = source.slice(from, to);
                fragment.append(token);
                cursor = to;
            }
            if (cursor < source.length) fragment.append(source.slice(cursor));
            node.replaceWith(fragment);
        }
    }

    function highlight(root) {
        if (root.matches('[data-syntax]')) paint(root);
        for (const block of root.querySelectorAll('[data-syntax]')) paint(block);
    }

    window.SlideSyntax = { register, csharp, highlight, supports: language => scanners.has(language) };
})();
