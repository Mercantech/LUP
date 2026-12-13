(() => {
    'use strict';
    const versionWorkshop = window.renderWorkshop;
    const revisions = [
        ['A', 'v1.4.2', 'Tillader et fjerde lån', 'Ja · forkert svar', 'Ingen ny rute'],
        ['B', 'v1.4.3', 'Den testede rettelse', 'Nej · korrekt svar', 'Ingen ny rute'],
        ['C', 'main', 'Også et nyt opslag', 'Nej · korrekt svar', 'Ny rute til lånegrænsen']
    ];
    const template = `
        <div class="packet-choices">
            <h3>Vælg en kilde til arkivet</h3>
            ${revisions.map(([id, ref, action], index) => `
                <button type="button" data-revision="${index}">
                    <b>${id}</b><strong>${ref}</strong><span>${action}</span>
                </button>`).join('')}
        </div>
        <div class="packet-preview" data-syntax-theme="dark">
            <h3>LoanDesk-1.4.3.zip</h3>
            <p>Indhold fra<strong data-packet="source"></strong></p>
            <p>Må Ida låne en fjerde ting?<strong data-packet="limit"></strong></p>
            <p>Ændringer ud over rettelsen<strong data-packet="other"></strong></p>
        </div>
        <div class="packet-buttons">
            <button type="button" data-build="pack">Pak ZIP</button>
            <button type="button" data-build="test">Tjek kladden</button>
            <button type="button" data-build="reset">Nulstil</button>
        </div>
        <p class="packet-feedback" aria-live="polite"></p>`;

    const states = new Map();
    function preset(step) {
        const [selected, packed, checked] = [
            [null, null, false], [2, 2, false], [2, 2, true], [1, 2, true], [1, 1, true]
        ][step];
        return { selected, packed, checked };
    }

    function draw(host, state) {
        const {selected, packed, checked} = state;
        const field = key => host.querySelector('[data-packet="' + key + '"]');
        const row = revisions[packed];
        for (const button of host.querySelectorAll('[data-revision]')) {
            button.setAttribute('aria-pressed', Number(button.dataset.revision) === selected);
        }
        host.querySelector('[data-build="pack"]').disabled = selected === null;
        host.querySelector('[data-build="test"]').disabled = !row;
        field('source').textContent = row ? 'Commit ' + row[0] + ' · ' + row[1] : 'Afventer arkiv';
        field('limit').textContent = checked ? row[3] : 'Ikke testet';
        field('other').textContent = checked ? row[4] : 'Ikke undersøgt';
        let message = 'Kunden forventer kun rettelsen i v1.4.3. Vælg et commit til den simulerede kladde, og pak arkivet.';
        if (selected !== packed) {
            message = row
                ? 'Du har valgt en ny kilde, men filen er stadig fra ' + row[0] + '. Pak en ny ZIP, før du kontrollerer kladden.'
                : 'Du har valgt commit ' + revisions[selected][0] + '. Pak det i en ZIP. Hvad forventer du at finde i filen?';
        } else if (row) {
            message = checked ? [
                'Stop. A tillader stadig et fjerde lån. Filnavnet siger 1.4.3, men filen indeholder den gamle fejl. Hvilket commit skal du pakke?',
                'Klar. B svarer nej ved tre aktive lån og matcher tagget v1.4.3. Din makker kan hente den samme rettelse. Hvad mangler der, før skolen kan bruge den?',
                'Stop. C består testen af lånegrænsen, men har også det nye opslag. Det hører til en minor. Pak kun det commit, der matcher v1.4.3.'
            ][packed] : 'Arkivet indeholder commit ' + row[0] + '. Sammenlign indholdet med det, kunden er blevet lovet. Hvad afslører en test af lånegrænsen alene?';
        }
        host.querySelector('.packet-feedback').textContent = message;
    }

    window.renderWorkshop = context => {
        const {slide, step} = context;
        const host = slide.querySelector('[data-workshop="package"]');
        if (!host) return versionWorkshop(context);
        if (!states.has(step)) states.set(step, preset(step));
        if (!host.firstElementChild) {
            host.innerHTML = template;
            host.addEventListener('click', event => {
                const button = event.target.closest('button');
                if (!button || button.disabled) return;
                const current = Number(slide.dataset.step);
                const state = states.get(current);
                const {revision, build} = button.dataset;
                if (revision !== undefined) state.selected = Number(revision);
                if (build === 'pack') {
                    state.packed = state.selected;
                    state.checked = false;
                }
                if (build === 'test') state.checked = true;
                if (build === 'reset') states.set(current, preset(0));
                draw(host, states.get(current));
            });
        }
        draw(host, states.get(step));
    };
})();
