const emptyResult = () => ({ show() {}, saving() {}, complete() {}, failed() {}, hide() {}, reset() {}, dispose() {} });

function durationLabel(milliseconds) {
    const tenths = Math.floor(Math.max(0, Number(milliseconds) || 0) / 100);
    return Math.floor(tenths / 600) + ':' + String(Math.floor(tenths / 10) % 60).padStart(2, '0') + ',' + tenths % 10;
}

/** Presentation only. Scores and publishing stay in each game's verified run controller. */
export function mountArcadeResult(section, { game, bridge = null, onRestart, onRetry, onHighscores } = {}) {
    const panel = section?.querySelector?.('[data-arcade-result]');
    if (!panel) return emptyResult();
    const elements = Object.fromEntries([
        'title', 'score', 'time', 'level', 'rank', 'message', 'status', 'local-note',
        'again', 'retry', 'highscores', 'profile-form', 'profile-name', 'profile-submit', 'profile-status', 'login'
    ].map(name => [name, panel.querySelector('[data-result-' + name + ']')]));
    const events = new AbortController();
    let disposed = false, generation = 0, submitting = false;
    let summary = null, feedback = null, signature = null, recordAnnounced = false;
    const text = (node, value) => { if (node && node.textContent !== value) node.textContent = value; };
    const authenticated = () => panel.dataset.resultAuthenticated === 'true';
    const preview = () => panel.dataset.resultPreview === 'true';
    const visible = () => !disposed && !panel.hidden && !section.hidden && section.isConnected !== false
        && !document.hidden && section.closest?.('dialog')?.open !== false;
    const hide = node => { if (node) node.hidden = true; };
    const show = node => { if (node) node.hidden = false; };
    const cue = kind => {
        if (typeof CustomEvent === 'function')
            section.dispatchEvent(new CustomEvent('arcade:cue', { bubbles: true, detail: { kind } }));
    };

    function accessHint() {
        if (elements.login) elements.login.hidden = authenticated() || preview();
    }

    function clearStatus() {
        hide(elements['profile-form']);
        hide(elements.retry);
        text(elements['profile-status'], '');
        text(elements.rank, '—');
        accessHint();
    }

    function renderSummary() {
        if (!summary) return;
        text(elements.score, String(summary.score));
        text(elements.time, durationLabel(summary.durationMs));
        text(elements.level, game === 'snake' ? summary.won ? 'Fuldført' : 'Ikke fuldført' : String(Number.isSafeInteger(summary.level) && summary.level >= 0 ? summary.level : 1));
        text(elements.title, summary.won ? 'Logoet er fuldført!' : 'Godt spillet!');
        text(elements.status, 'Runden er slut');
        text(elements['local-note'], summary.localBest ? 'Ny lokalrekord på denne enhed!' : 'Din lokale rekord bliver på denne enhed.');
    }

    function complete(next) {
        if (disposed || !summary) return;
        feedback = next;
        clearStatus();
        renderSummary();
        if (next?.saved === true) {
            if (Number.isSafeInteger(next.score) && next.score >= 0
                && Number.isSafeInteger(next.durationMs) && next.durationMs >= 0) {
                summary = { ...summary, score: next.score, durationMs: next.durationMs,
                    level: Number.isSafeInteger(next.level) && next.level > 0 ? next.level : summary.level };
                renderSummary();
            }
            hide(elements.login);
            text(elements.message, next.message || 'Dit resultat er gemt på fælles highscore.');
            text(elements.status, next.newBest === true ? 'Personlig rekord' : 'Gemt på highscore');
            text(elements.title, next.newBest === true ? 'Ny rekord!' : summary.won ? 'Logoet er fuldført!' : 'Godt spillet!');
            text(elements.rank, Number.isSafeInteger(next.rank) && next.rank > 0 ? '#' + next.rank : '—');
            if (next.newBest === true && !recordAnnounced) {
                recordAnnounced = true;
                cue('record');
            }
        } else if (next?.localOnly === true) {
            text(elements.status, 'Lokal runde');
            text(elements.message, preview()
                ? 'Afslut elevvisningen for at gemme kommende runder på din egen highscore.'
                : next.message || (authenticated()
                    ? 'Denne runde er gemt lokalt. Start en ny runde for at komme på highscore.'
                    : 'Denne runde er gemt lokalt. Log ind for at gemme kommende runder på fælles highscore.'));
        } else if (next?.needsProfileName === true && authenticated() && !preview()) {
            text(elements.status, 'Vælg dit spillernavn');
            text(elements.message, next.message || 'Vælg et profilnavn, så gemmer vi resultatet på highscore.');
            show(elements['profile-form']);
            if (visible()) elements['profile-name']?.focus({ preventScroll: true });
        } else {
            text(elements.status, 'Resultatet venter');
            text(elements.message, next?.message || 'Resultatet kunne ikke gemmes. Prøv igen, når forbindelsen er klar.');
            if (authenticated() && !preview()) show(elements.retry);
        }
    }

    function hidePanel() {
        panel.hidden = true;
        section.removeAttribute('data-game-complete');
    }

    function reset() {
        if (disposed) return;
        generation++;
        submitting = false;
        summary = null;
        feedback = null;
        signature = null;
        recordAnnounced = false;
        if (elements['profile-submit']) elements['profile-submit'].disabled = false;
        if (elements['profile-name']) elements['profile-name'].value = '';
        clearStatus();
        hidePanel();
    }

    const listen = (element, type, handler) => element?.addEventListener(type, handler, { signal: events.signal });
    listen(elements.again, 'click', () => { if (visible()) { reset(); onRestart?.(); } });
    listen(elements.retry, 'click', () => { if (visible() && !submitting) onRetry?.(); });
    listen(elements.highscores, 'click', () => {
        if (!visible()) return;
        if (onHighscores) onHighscores();
        else if (typeof CustomEvent === 'function')
            section.dispatchEvent(new CustomEvent('arcade:highscores', { bubbles: true, detail: { game } }));
    });
    listen(elements['profile-form'], 'submit', async event => {
        event.preventDefault();
        if (!visible() || submitting || !authenticated() || preview() || !bridge?.invokeMethodAsync) return;
        const name = elements['profile-name']?.value?.trim() || '';
        if (!name) {
            text(elements['profile-status'], 'Skriv det profilnavn, du vil bruge på highscore.');
            elements['profile-name']?.focus({ preventScroll: true });
            return;
        }
        const revision = generation;
        submitting = true;
        if (elements['profile-submit']) elements['profile-submit'].disabled = true;
        text(elements['profile-status'], 'Gemmer profilnavnet…');
        try {
            const result = await bridge.invokeMethodAsync('SaveArcadeProfileName', game, name);
            if (disposed || revision !== generation) return;
            if (result?.saved !== true) {
                text(elements['profile-status'], result?.message || 'Profilnavnet kunne ikke gemmes. Prøv igen.');
                return;
            }
            hide(elements['profile-form']);
            text(elements['profile-status'], '');
            await onRetry?.();
        } catch {
            if (!disposed && revision === generation)
                text(elements['profile-status'], 'Forbindelsen blev afbrudt. Prøv at gemme navnet igen.');
        } finally {
            if (!disposed && revision === generation) {
                submitting = false;
                if (elements['profile-submit']) elements['profile-submit'].disabled = false;
            }
        }
    });

    return {
        show(next) {
            if (disposed) return;
            const key = [next.score, next.durationMs, next.level, next.won, next.localBest].join(':');
            const changed = signature !== key;
            if (changed) {
                generation++;
                feedback = null;
                recordAnnounced = false;
            }
            signature = key;
            summary = next;
            const wasHidden = panel.hidden;
            panel.hidden = false;
            section.setAttribute('data-game-complete', 'true');
            renderSummary();
            if (feedback) complete(feedback);
            else {
                clearStatus();
                text(elements.message, authenticated() && !preview()
                    ? 'Dit resultat er klar.' : 'Denne runde er gemt lokalt.');
            }
            if (wasHidden && visible()) {
                const focusTarget = elements['profile-form'] && !elements['profile-form'].hidden
                    ? elements['profile-name'] : panel;
                focusTarget?.focus({ preventScroll: true });
                panel.scrollIntoView?.({ block: 'nearest' });
            }
            if (changed) cue('end');
        },
        saving() {
            if (disposed || !summary) return;
            feedback = null;
            clearStatus();
            renderSummary();
            text(elements.status, 'Gemmer highscore');
            text(elements.message, 'Gemmer dit resultat på fælles highscore…');
        },
        complete,
        failed(message) { complete({ saved: false, message }); },
        hide: hidePanel,
        reset,
        dispose() {
            if (disposed) return;
            reset();
            disposed = true;
            events.abort();
        }
    };
}
