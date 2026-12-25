(() => {
  'use strict';
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const show = (host, selector, text) => { host.querySelector(selector).textContent = text; };
  function feedback(host, text, failed = false) {
    show(host, '.result', text);
    host.querySelector('.result').classList.toggle('failed', failed);
  }
  function move(node, frames, duration = 550, delay = 0) {
    node.animate(frames, { duration, delay, fill: 'backwards', easing: 'ease-in-out' });
  }
  const build = {
    initial: { edit: 'code', arch: 'amd64', phase: 0 },
    path: ['build', 'replace'],
    act(s, key, value) {
      if (key === 'edit' || key === 'arch') {
        s[key] = value;
        s.phase = 0;
      } else s.phase = key === 'build' ? 1 : 2;
    },
    draw(host, s, animate) {
      const code = s.edit === 'code';
      const first = code ? 3 : 1;
      const built = s.phase > 0;
      const deployed = s.phase === 2;
      show(host, '.change', code ? 'Program.cs · nyt logformat' : 'Ingest.csproj · Npgsql 10.0.3 → 10.0.4');
      show(host, '.image-id', 'ingest:v' + (built ? 2 : 1) + ' · linux/' + s.arch);
      show(host, '.container-id', (deployed ? 'B · v2' : 'A · v1') + ' · linux/' + s.arch);
      host.querySelector('[data-act="replace"]').disabled = !built || deployed;
      host.querySelector('[data-act="build"]').disabled = built;
      host.querySelectorAll('.build-list > div').forEach((row, i) => {
        // The runtime base is independent of the changed SDK stage.
        const rebuild = i >= first && i !== 5;
        row.dataset.status = !built ? '' : rebuild ? 'new' : 'cache';
        show(row, 'b', !built ? (i === first ? 'Ændret' : '·') : rebuild ? 'Byg igen' : 'Cache');
        if (animate && s.phase === 1) {
          move(row, [{transform:'translateX(-22px)', background:'#315466'}, {transform:'none'}], 320, i * 95);
        }
      });
      if (animate && deployed) move(host.querySelector('.container-id'), [
        {transform:'translateY(-105px) scale(.93)', color:'#087266'}, {transform:'none'}]);
      feedback(host, [
        'Vælg en ændring og gæt, hvor cachen brydes. Hver variant starter med sin egen varme v1-cache og uændrede basisimages.',
        (code ? 'Restore kan genbruges. Program.cs ændrer det publicerede program.' :
          'Projektfilen ændres. Restore, kompilering og de publicerede filer skal derfor fornyes.') +
          ' Det nye image ligger klar. A kører stadig v1.',
        'B starter fra v2 med et nyt skrivbart lag. En genstart af A ville fortsat bruge v1. Vælg et andet forsøg ovenfor.'
      ][s.phase]);
    }
  };

  // Each route starts at a process and ends at the actual listener or failure point.
  const routes = {
    app: {
      local: ['M682 193 C825 309 504 326 569 193', 'Connection refused: localhost:5432',
        'Forbindelsen bliver i ingest. Her er ingen PostgreSQL-proces på loopback-port 5432.'],
      service: ['M682 193 V255 H1220 V193', 'Connected: db:5432',
        'Compose-nettets DNS finder db. TCP rammer PostgreSQL direkte på containerport 5432.', true],
      port: ['M682 193 C535 309 842 326 810 193', 'Connection refused: 127.0.0.1:15432',
        '127.0.0.1 er ingest selv. Værtens publicerede port findes ikke i denne containers netværksrum.']
    },
    host: {
      local: ['M206 142 C249 212 64 222 94 142', 'Connection refused: localhost:5432',
        'Ingen lokal server lytter på værtens 5432 i dette forsøg. Den publicerede port er 15432.'],
      service: ['M206 142 Q310 210 414 159', 'Could not resolve host: db',
        'Værtens normale DNS kender ikke Compose-navnet db. Fejlen opstår før en TCP-forbindelse.'],
      port: ['M206 142 V284 H1220 V193', 'Connected: 127.0.0.1:15432 → db:5432',
        'Værtens loopback-port 15432 sender trafikken videre til db på 5432. I den praktiske øvelse er ingen port publiceret.', true]
    }
  };
  const network = {
    initial: { origin: 'app', target: 'local', sent: false },
    path: ['connect', 'service', 'forward'],
    act(s, key, value) {
      if (key === 'origin' || key === 'target') {
        s[key] = value;
        s.sent = false;
        return;
      }
      if (key === 'service') Object.assign(s, { origin:'app', target:'service' });
      if (key === 'forward') Object.assign(s, { origin:'host', target:'port' });
      s.sent = true;
    },
    draw(host, s, animate) {
      const [d, output, detail, success] = routes[s.origin][s.target];
      const path = host.querySelector('.route-path');
      path.setAttribute('d', d);
      path.style.visibility = s.sent ? 'visible' : 'hidden';
      const map = host.querySelector('.netmap');
      map.dataset.origin = s.origin;
      map.dataset.signal = !s.sent ? 'waiting' : success ? 'ok' : 'bad';
      const length = path.getTotalLength();
      const position = fraction => {
        const {x, y} = path.getPointAtLength(fraction * length);
        return 'translate(' + x + 'px,' + y + 'px)';
      };
      const packet = host.querySelector('.packet');
      packet.style.transform = position(s.sent ? 1 : 0);
      if (s.sent && animate) {
        move(packet, Array.from({length:61}, (_, i) => ({transform:position(i/60)})), 770);
        move(path, [{strokeDasharray:'0 ' + length}, {strokeDasharray:length + ' 0'}], 770);
      }
      show(host, '.net-response code', s.sent ? output : '');
      feedback(host, s.sent ? detail :
        'Kun i denne simulation er 127.0.0.1:15432 på værten koblet til db:5432. Vælg afsender og adresse. Hvor stopper pakken?', s.sent && !success);
    }
  };

  const storage = {
    initial: { value:'5,2', layer:null, volume:null, db:1, running:true,
      version:'v2', active:'v1', health:'healthy', action:'', message:'To parallelle forsøg. Skriv en ny testmåling i begge, og forudsig hvad der sker ved stop og udskiftning.' },
    path: ['write', 'stop', 'start', 'replace', 'update', 'check', 'rollback'],
    act(s, key, value) {
      s.action = key;
      s.failed = false;
      const error = message => { s.failed = true; s.message = message; };
      switch (key) {
        case 'write': {
          if (!s.running) return error('db er stoppet. Genstart den, før du skriver.');
          if (s.active === 'v2') return error('v2 bruger localhost. Rul tilbage til v1 for at skrive til db igen.');
          if (!/^-?\d{1,2}([.,]\d)?$/.test(s.value.trim()))
            return error('Skriv en temperatur fra −99,9 til 99,9 med højst én decimal, fx 5,2.');
          s.layer = s.volume = Number(s.value.trim().replace(',', '.'));
          s.message = 'm-107 er gemt i begge forsøg. En ny skrivning retter samme testmåling. De seks oprindelige events er urørte.';
          break;
        }
        case 'stop':
          s.running = false;
          s.health = 'unchecked';
          s.message = 'Processen er stoppet. Begge lagre findes stadig, men databasen kan ikke besvare forespørgsler.';
          break;
        case 'start':
          s.running = true;
          s.health = 'unchecked';
          s.message = 'Samme container-id og samme skrivbare lag. Sammenlign med at erstatte db.';
          break;
        case 'replace':
          s.db++;
          s.running = true;
          s.layer = null;
          s.health = 'unchecked';
          s.message = 'Det gamle skrivbare lag er væk. Den nye db monterer stadig readings.' +
            (s.volume === null ? ' Du har endnu ikke gemt en måling.' : ' Kun volumet har bevaret m-107.');
          break;
        case 'version':
          s.version = value;
          s.message = 'Du har valgt ' + value + '. Den nuværende proces kører videre, indtil du udruller.';
          break;
        case 'update':
          s.active = s.version;
          s.health = 'starting';
          s.message = 'Ny ingest-container med ' + s.active + '. Databasen er uændret. Forudsig svaret fra /health, og kør proben.';
          break;
        case 'check':
          s.health = s.running && s.active === 'v1' ? 'healthy' : 'unhealthy';
          if (!s.running) return error('Tre fejlede prober. Databasen er stoppet. Start db, og kør proben igen.');
          if (s.active === 'v2') return error('Tre fejlede prober. I v2 peger DB_HOST på localhost i ingest. Rul appen tilbage uden at ændre db.');
          s.message = 'Proben får kontakt til db. Læs også målingen for at efterprøve data.';
          break;
        case 'rollback':
          s.active = s.version = 'v1';
          s.health = s.running ? 'healthy' : 'unhealthy';
          if (!s.running) return error('v1 er tilbage, men db er stoppet. Genstart db og tjek helbredet.');
          s.message = 'v1 er gendannet og testet mod db:5432. Ingen data er ændret.' +
            (s.volume === null ? '' : ' m-107 ligger fortsat på readings.');
      }
    },
    draw(host, s, animate) {
      const field = host.querySelector('input');
      if (field.value !== s.value) field.value = s.value;
      const record = value => value === null ? 'Ingen m-107' :
        'm-107 · ' + value.toFixed(1).replace('.', ',') + ' °C';
      for (const label of host.querySelectorAll('.db-status'))
        label.textContent = 'db-' + s.db + (s.running ? ' · kører' : ' · stoppet');
      show(host, '.ephemeral', record(s.layer));
      show(host, '.persistent', record(s.volume));
      show(host, '.app-status', 'ingest · ' + s.active);
      show(host, '.health', {healthy:'200 · healthy', unhealthy:'503 × 3 · unhealthy',
        starting:'starting', unchecked:'—'}[s.health]);
      host.querySelector('.stores').classList.toggle('stopped', !s.running);
      host.querySelector('.health').classList.toggle('error', s.health === 'unhealthy');
      host.querySelector('[data-act="stop"]').disabled = !s.running;
      host.querySelector('[data-act="start"]').disabled = s.running;
      host.querySelector('[data-act="rollback"]').disabled = s.active === 'v1';
      feedback(host, s.message, s.failed);
      if (!animate) return;
      if (s.action === 'write' && !s.failed)
        host.querySelectorAll('.record').forEach((node, i) => move(node,
          [{transform:'translate(' + (140-i*460) + 'px,-153px) scale(.6)'}, {transform:'none'}]));
      if (s.action === 'replace') {
        host.querySelectorAll('.db-status,.ephemeral').forEach(node => move(node,
          [{transform:'translateX(-50px)',opacity:0},{transform:'none',opacity:1}]));
        move(host.querySelector('.persistent'), [{transform:'scale(1)'},{transform:'scale(1.09)'},{transform:'scale(1)'}]);
      }
      if (['update','rollback','check'].includes(s.action)) move(host.querySelector('.health'),
        [{transform:'translateY(-38px)'},{transform:'none'}]);
    }
  };

  // Each clicker stop is a snapshot. Editing an earlier one branches the experiment.
  const labs = { build, net:network, lager:storage };
  window.renderColdChainLab = (host, step, animate) => {
    const lab = labs[host.id];
    if (!lab) return;
    if (!lab.history) {
      const states = lab.history = [{...lab.initial}];
      const current = () => Number(host.dataset.step);
      const reset = document.createElement('button');
      reset.hidden = true;
      reset.dataset.slideStep = '0';
      host.append(reset);
      host.addEventListener('input', event => {
        states[current()].value = event.target.value;
        states.length = current() + 1;
      });
      host.addEventListener('click', event => {
        const button = event.target.closest('button');
        if (!button || button.disabled || button === reset) return;
        for (const animation of host.getAnimations({subtree:true})) animation.finish();
        const key = Object.keys(button.dataset)[0];
        const value = button.dataset[key];
        if (key === 'reset') {
          states.splice(0, states.length, {...lab.initial});
          reset.click();
          return;
        }
        const index = current();
        states.length = index + 1;
        lab.act(states[index], key === 'act' ? value : key, value);
        window.renderColdChainLab(host, index, !reduced.matches);
      });
    }
    const states = lab.history;
    while (states.length <= step) {
      const next = {...states.at(-1)};
      lab.act(next, lab.path[states.length-1]);
      states.push(next);
    }
    for (const button of host.querySelectorAll('.toolbar button, .actions button')) {
      const key = Object.keys(button.dataset)[0];
      if (key in lab.initial) button.setAttribute('aria-pressed', states[step][key] === button.dataset[key]);
    }
    lab.draw(host, states[step], animate);
    window.SlideSyntax.highlight(host);
  };
})();
