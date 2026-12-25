(() => {
    'use strict';
    const lab = document.querySelector('#flow .lab');
    const order = [0, 1, 3, 3, 2, 4, 5, 6];
    lab.innerHTML = `
        <div class="policy"><b>Din beslutning</b>
            <button aria-pressed="true">Hurtig advarsel</button><button aria-pressed="false">Kvalitetssikret historik</button>
            <button class="primary" data-slide-step="1">Send næste</button><button data-slide-step="0">Nulstil</button>
        </div>
        <div class="arrivals"></div>
        <div class="journey"><span>Drift · TC-07</span><span>RabbitMQ</span><span>C#-service</span><span>Rapport</span></div>
        <div class="lanes">
            <div class="instant"><small>Nu · ved modtagelse</small><strong></strong><p></p></div>
            <div class="history"><small>Historik · efter kontrol</small><strong></strong><p></p></div>
        </div>
        <div class="decision" role="status"></div>
        <div class="limit"></div>`;
    const get = selector => lab.querySelector(selector);
    const policies = [...lab.querySelectorAll('[aria-pressed]')];
    let fast = true;
    function draw(step, animate) {
        const readings = [...window.coldReadings,
            {event_id:'m-107', sensor_id:'TC-07', measured_at:'2027-03-17T08:06:00Z', temp_c:81}];
        const events = order.map(index => readings[index]);
        const sent = events.slice(0, step);
        const row = sent.at(-1);
        const duplicate = row && sent.slice(0, -1).some(r => r.event_id === row.event_id);
        const late = row && sent.some(r => r.measured_at > row.measured_at);
        const outside = r => r.temp_c > 30 || r.temp_c < -30;
        const distinct = [...new Map(sent.map(r => [r.event_id, r])).values()];
        const clean = distinct.filter(r => !outside(r)).sort((a,b) => a.measured_at.localeCompare(b.measured_at));
        const hot = clean.filter(r => r.temp_c > 8);
        const alarm = hot.find((r,i) => i && hot[i-1].sensor_id === r.sensor_id &&
            Date.parse(r.measured_at) - Date.parse(hot[i-1].measured_at) === 60000);
        const time = r => r.measured_at.slice(11,16).replace(':','.');
        const degrees = r => r.temp_c.toLocaleString('da-DK') + ' °C';
        policies.forEach((button,i) => button.setAttribute('aria-pressed', String(fast === !i)));
        const button = get('.primary');
        button.disabled = step >= events.length;
        button.textContent = button.disabled ? 'Alle sendt' : 'Send næste';
        button.dataset.slideStep = Math.min(step + 1, events.length);
        get('.arrivals').innerHTML = events.map((r,i) =>
            '<div class="' + (i === step-1 ? 'recent' : i < step ? 'sent' : '') + '">' +
            r.event_id + '<b>' + (i < step ? degrees(r) : '· · ·') + '</b>' +
            (i < step ? time(r) : i === 7 ? 'Test' : 'Nr. ' + (i+1)) + '</div>').join('');
        const review = row && outside(row);
        const action = !row ? 'Afvent første måling' : duplicate ? 'Ingen ny advarsel' :
            review ? 'Tjek sensoren nu' : row.temp_c > 8 ? 'Tjek døren nu' : 'Ingen ny advarsel';
        const conclusion = alarm ? 'Alarm kl. ' + time(alarm) + ' UTC' : 'Ingen bekræftet alarm';
        const cause = !row ? 'Hver ny høj måling giver et foreløbigt tjek. Det er ikke en bekræftet alarm.' :
            duplicate ? 'Samme id igen. Fjern kopien, før den tæller.' :
            review ? '81 °C ligger uden for casens kontrolinterval. Undersøg rådata, før værdien bruges.' :
            late ? 'Den sene m-103 udfylder hullet før m-104. Advarslen kommer efter måletiden.' :
            row.temp_c > 8 ? 'Én overskridelse. Et tidligt tjek kan vise sig at være unødvendigt.' :
            'Den nye temperatur er under grænsen. En tidligere alarm bevares i historikken.';
        get('.instant strong').textContent = action;
        get('.instant p').textContent = cause;
        get('.history strong').textContent = conclusion;
        get('.history p').textContent = clean.length + ' unikke målinger · ' + hot.length + ' over 8,0 °C. ' +
            (review ? 'm-107 afventer kontrol.' : alarm ? 'To nabominutter på TC-07 opfylder reglen.' : 'Der mangler to høje nabominutter.');
        get('.instant').classList.toggle('chosen', fast);
        get('.history').classList.toggle('chosen', !fast);
        get('.decision').textContent = !row ?
            'Gæt før afsendelse. Hvilken levering udløser et tjek, og hvilken bekræfter en alarm?' :
            fast ? 'Du valgte hurtig besked · ' + action + '. ' + (duplicate ? 'Gentag ikke opkaldet.' : 'Rapporten opdateres separat.') :
            'Du valgte historik · ' + (review ? 'Tilbagehold m-107. Den tidligere alarm gælder stadig.' :
                alarm ? 'Dokumentér alarmen på T-42 fra kl. ' + time(alarm) + ' UTC.' : 'Afvent bekræftelse. Chaufføren får ingen besked endnu.');
        get('.limit').textContent = 'Måletid i UTC · Fiktivt kontrolinterval −30 til 30 °C · Sidste besked er en ekstra fejltest uden for turens seks målinger.';
        const stops = [...lab.querySelectorAll('.journey span')];
        stops.forEach(stop => stop.classList.remove('arrival'));
        get('.token')?.remove();
        if (row) {
            const target = stops[duplicate || review ? 2 : 3];
            const token = document.createElement('b');
            token.className = 'token';
            token.textContent = row.event_id + (duplicate ? ' · kopi' : review ? ' · kontrol' : late ? ' · forsinket' : '');
            target.append(token);
            target.classList.add('arrival');
            if (animate && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
                token.animate([{transform:'translateX(' + (stops[0].offsetLeft - target.offsetLeft) + 'px)'}, {transform:'none'}],
                    {duration:980, easing:'ease-in-out'});
            }
        }
    }
    policies.forEach((button,i) => button.onclick = () => {
        fast = i === 0;
        draw(+lab.closest('section').dataset.step, false);
    });
    get('[data-slide-step="0"]').onclick = () => { fast = true; };
    window.drawFlow = ({step,animate}) => draw(step, animate);
    document.addEventListener('click', event => {
        if (event.target.closest('#flow .primary')) draw(+lab.closest('section').dataset.step, true);
    });
})();
