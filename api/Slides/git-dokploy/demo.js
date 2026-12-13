(() => {
    'use strict';
    const states = new Map();
    const template = `
        <div class="hook-demo">
            <div class="label">Simulation　 /　Ved tre aktive lån skal testen få nej</div>
            <article data-syntax-theme="dark">
                <h3>Filen på din computer</h3>
                <code data-syntax="csharp"></code>
                <p>Lokalt pre-push　<strong></strong></p>
            </article>
            <article data-syntax-theme="dark">
                <h3>Det commit, du deler</h3>
                <code data-syntax="csharp"></code>
                <p>CI på GitHub　<strong></strong></p>
            </article>
            <nav aria-label="Afprøv dit hook">
                <button type="button" data-hook="edit">Ret filen</button>
                <button type="button" data-hook="commit">Gem i nyt commit</button>
                <button type="button" data-hook="test">Prøv et push</button>
                <button type="button" data-hook="reset">Nulstil</button>
            </nav>
            <p class="hint" aria-live="polite"></p>
        </div>`;

    function preset(step) {
        return { file: step > 0, commit: step === 3, tested: step !== 1 && step !== 0 };
    }

    function draw(host, state) {
        const { file, commit, tested } = state;
        const [local, remote] = host.querySelectorAll('article strong');
        host.querySelectorAll('code').forEach((node, i) => {
            node.textContent = 'return activeLoans ' + ((i ? commit : file) ? '<' : '<=') + ' 3;';
            window.SlideSyntax.highlight(node);
        });
        host.querySelector('[data-hook="edit"]').textContent = file ? 'Indsæt fejlen igen' : 'Ret filen';
        local.textContent = !tested ? 'Afventer' : file ? '4 af 4 består' : '1 fejl · stoppet';
        remote.textContent = !tested || !file ? 'Afventer' : commit ? '4 af 4 består' : '1 fejl · afvist';
        let message;
        if (!tested) {
            if (file !== commit) message = 'Filen og dit commit er forskellige. Dit hook læser filen. Hvilken udgave får GitHub, hvis du pusher nu?';
            else if (file) message = 'Rettelsen ligger nu i dit commit. Prøv at pushe til din åbne pull request, og sammenlign de to testresultater.';
            else message = 'Prøv at pushe til din åbne pull request. Ret så kun filen, og prøv igen, før du gemmer rettelsen i et nyt commit.';
        } else if (!file) message = 'Dit hook stopper pushet. Testen fik ja ved tre lån. Ret tegnet i filen, og prøv igen uden at lave et nyt commit.';
        else if (!commit) message = 'Dit hook godkendte filen på computeren. GitHub modtog stadig fejlen i dit commit, så CI afviser fletningen. Gem rettelsen i et nyt commit, og push igen.';
        else message = 'Begge udgaver afviser det fjerde lån. Hvad kunne der ske, hvis holdet kun stolede på det lokale hook?';
        host.querySelector('.hint').textContent = message;
    }

    window.renderWorkshop = context => {
        const { slide, step } = context;
        const host = slide.querySelector('[data-workshop]');
        if (host.dataset.workshop === 'pipeline') return window.pipelineLab(context);
        if (host.dataset.workshop === 'receiver') return window.receiverLab(context);
        if (!states.has(step)) states.set(step, preset(step));
        if (!host.firstElementChild) {
            host.innerHTML = template;
            host.addEventListener('click', event => {
                const action = event.target.closest('[data-hook]')?.dataset.hook;
                if (!action) return;
                const current = Number(slide.dataset.step);
                const state = states.get(current);
                if (action === 'reset') states.set(current, preset(0));
                if (action === 'edit') state.file = !state.file;
                if (action === 'commit') state.commit = state.file;
                state.tested = action === 'test';
                draw(host, states.get(current));
            });
        }
        draw(host, states.get(step));
    };
})();
