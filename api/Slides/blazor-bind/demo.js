// Klikstyrede øjebliksbilleder af den interaktive Razor-komponent.
// Felterne i de to øvelser er lokale HTML-kontroller. Ingen elevdata sendes.
(() => {
  'use strict';
  const stage = document.querySelector('#stage');
  const lantern = stage.querySelector('.lantern');
  const slides = [...stage.querySelectorAll('[data-slide]')];
  const chapters = ['Fra side til C#', 'Tekst og hændelser', 'Typer og felter',
    'Styr bindingen', 'Komponenter', 'Fejljagt og øvelser'];
  const sources = new Map(slides.map(s => [s.id,s.querySelector('pre code')?.textContent]));
  const track = stage.querySelector('.track');
  const tag = (name,attrs,text) => {
    const el = document.createElement(name);
    Object.assign(el,attrs);
    if (text !== undefined) el.textContent = text;
    return el;
  };
  for (const _ of chapters) track.append(tag('i'));
  const escape = value => String(value).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
  const quoted = v => typeof v === 'string' ? '"' + v + '"' : String(v);

  function rail(slide,index,step) {
    const chapter = +slide.dataset.chapter;
    stage.classList.toggle('dark',slide.classList.contains('night'));
    stage.querySelector('.chapter span').textContent = chapters[chapter];
    [...track.children].forEach((el,i) => el.className = chapter === i ? 'now' : i < chapter ? 'past' : '');
    stage.querySelector('.count b').textContent = (index+1).toString().padStart(2,'0') + ' / ' + slides.length;
    stage.querySelector('.count small').textContent = +slide.dataset.steps ? 'Trin ' + (step+1) + ' af ' + (+slide.dataset.steps+1) : '';
    for (const actor of stage.querySelectorAll('[data-actor]')) {
      actor.hidden = !index || actor.dataset.actor !== slide.dataset.pose;
    }
  }

  // Behold alle linjeskift fra Razor-udsnittet. Farv kun tekst, aldrig HTML fra eleven.
  function syntax(line) {
    const parts = line.split(/(\/\/.*|\$?"[^"]*"|@[a-zA-Z][\w:-]*|\b(?:private|public|int|bool|string|void|true|false|Task|EventCallback|Parameter|[0-9]+)\b)/g);
    return parts.map((word,i)=>{
      if (!(i%2)) return escape(word);
      const type = word.startsWith('//') ? 'comment' : word.includes('"') ? 'string'
        : word.startsWith('@') ? 'directive' : 'keyword';
      return '<span class="'+type+'">'+escape(word)+'</span>';
    }).join('');
  }
  function codeLines(container,code,lines='') {
    const selected = lines.split(' ').map(Number);
    const rows = code.split('\n');
    const maxLength = Math.max(...rows.map(s=>s.length));
    const maxWidth = container.closest('.editor') ? 810 : 620;
    const size = Math.min(34,Math.floor(maxWidth/(.615*maxLength)),Math.floor(345/(1.28*rows.length)));
    container.style.fontSize = size+'px';
    container.innerHTML = rows.map((line,i)=>'<span class="line'+(selected.includes(i+1)?' chosen':'')+'">'+
      (syntax(line)||' ')+'</span>').join('\n');
  }
  const register = (key,value) => '<code>'+key+' = <b data-state="'+key+'">'+escape(quoted(value))+'</b></code>';
  const badge = text => '<div class="event">'+escape(text)+'</div>';
  const field = (text,focus) => '<div class="field'+(focus?' typing':'')+'">'+escape(text)+'</div>';
  const slider = v => '<div class="slider" style="--v:'+v+'%;--ratio:'+v/100+'"><span class="fill"></span><i></i></div>';
  const tick = yes => '<span class="tick'+(yes?' checked':'')+'">'+(yes?'✓':'')+'</span>';
  const keycap = (text,active) => '<span class="keycap'+(active?' pressed':'')+'">'+text+'</span>';
  const pane = (title,body) => '<div class="pane"><h3>'+escape(title)+'</h3>'+body+'</div>';
  const label = (title,body) => '<div class="explanation"><strong>'+escape(title)+'</strong><p>'+escape(body)+'</p></div>';

  function illuminate(host,strength) {
    const box = host.querySelector('.light');
    box.append(lantern);
    box.style.setProperty('--power',strength/100);
    box.dataset.strength = strength;
  }
  function lamp(host,s) {
    const value = s.check ? (s.value?100:0) : s.off ? 0 : s.shown ?? s.value;
    const status = s.check ? (s.value?'Tændt':'Slukket') : value+' %';
    let controls = s.check ? '<div class="buttons">'+tick(s.value)+'<b>Tænd lys</b></div>'
      : s.puzzle ? '<div class="buttons">'+tick(!s.off)+keycap('Dæmp',s.event==='Dæmp')+'</div>'
      : slider(s.slider ?? s.value);
    if (s.button) controls += '<div class="buttons">'+keycap('Dæmp',s.pressed)+'</div>';
    host.innerHTML = badge(s.event)+'<div class="glow"><div class="light"></div><strong>'+status+'</strong></div>'+controls;
    illuminate(host,value);
  }

  function showEditor(slide,s,screen) {
    const type = slide.dataset.view;
    codeLines(slide.querySelector('pre code'),s.code ?? sources.get(slide.id),s.lines);
    const watch = slide.querySelector('.watch');
    const wire = slide.querySelector('.wire');
    wire.dataset.way = s.direction;
    wire.innerHTML = s.direction === 'both' ? '<i class="back"></i><i></i>'
      : s.direction ? '<i class="'+(s.direction==='in'?'back':'')+'"></i>' : '';
    let variable;
    switch (type) {
      case 'name':
      case 'number': {
        const numeric = type === 'number';
        variable = numeric ? 'lys' : 'navn';
        const output = numeric ? 'Lysstyrke '+s.value+' %' : s.receipt || 'Hej '+(s.shown ?? s.value);
        const box = s.mode==='greeting' ? '' : field(s.typed,s.focus);
        screen.innerHTML = badge(s.event)+box+'<div class="output'+(s.receipt?' receipt':'')+'">'+escape(output)+'</div>';
        break;
      }
      case 'select':
        variable='farve';
        screen.innerHTML = badge('Valgt mulighed')+'<div class="field choice">'+(s.value==='amber'?'Rav':'Mint')+'<span>⌄</span></div><div class="sample '+s.value+'"></div>';
        break;
      case 'lamp':
        variable = s.variable || (s.check?'taendt':'lys');
        lamp(screen,s);
        break;
      case 'explain':
        screen.innerHTML = label(s.big,s.body);
        break;
    }
    watch.hidden = !variable;
    if (variable) watch.innerHTML = '<span>C#</span>'+register(variable,s.value)+(s.puzzle?register('taendt',!s.off):'');
  }

  function diagram(screen,s) {
    screen.innerHTML = '<div class="route"></div><p class="reason">'+escape(s.detail)+'</p>';
    const path = screen.querySelector('.route');
    s.nodes.forEach((v,i)=>{
      const [tagName,value]=v.split('|');
      if(i) path.insertAdjacentHTML('beforeend','<div class="wire" aria-hidden="true">'+
        (s.direction==='both'?'<i class="back"></i><i></i>':'<i class="'+(s.direction==='in'?'back':'')+'"></i>')+'</div>');
      path.insertAdjacentHTML('beforeend','<div class="stop"><span>'+tagName+'</span><code>'+escape(value)+'</code></div>');
    });
  }

  function sideBySide(screen,s) {
    screen.innerHTML = pane(s.a,'<pre><code></code></pre>')+pane(s.b,'<pre><code></code></pre>');
    screen.querySelectorAll('pre code').forEach((el,i)=>codeLines(el,i?s.right:s.left));
  }
  function duel(screen,s,live) {
    screen.innerHTML = ['Ved Tab','Mens du skriver'].map((title,i)=>{
      const value = i?s.last:s.first;
      const source = i?'@bind="straks" @bind:event="oninput"':'@bind="senere"';
      const box = live ? '<input type="text" class="field" aria-label="'+title+'" maxlength="16" autocomplete="off">'
        : field(s.typed,s.focus);
      return pane(title,'<code class="snippet">'+source+'</code>'+box+
        '<div class="result">'+register(i?'straks':'senere',value)+'<div class="greeting">Hej '+value+'</div></div>');
    }).join('');
    if (!live) return;
    screen.querySelectorAll('input').forEach((input,i)=>{
      const card = input.closest('.pane');
      input.value = s.typed;
      input.addEventListener(i?'input':'change',()=>{
        card.querySelector('[data-state]').textContent = quoted(input.value);
        card.querySelector('.greeting').textContent='Hej '+input.value;
      });
    });
  }

  function lab(screen,s) {
    screen.innerHTML = '<div class="switches"><label class="bar">Lysstyrke <input aria-label="Lysstyrke" type="range" min="0" max="100"></label>'+
      '<div class="buttons"><label><input type="checkbox"> Tænd lys</label><button type="button">Dæmp til 20 %</button></div>'+
      '<div class="registers">'+register('lys',s.value)+register('taendt',!s.off)+'</div></div>'+
      '<div class="live"><div class="light"></div><output></output></div>';
    const [range,toggle] = screen.querySelectorAll('input');
    const show = ()=>{
      const power = toggle.checked ? range.valueAsNumber : 0;
      screen.querySelector('[data-state="lys"]').textContent = range.value;
      screen.querySelector('[data-state="taendt"]').textContent = String(toggle.checked);
      screen.querySelector('output').textContent = power+' %';
      illuminate(screen,power);
    };
    range.value = s.value;
    toggle.checked = !s.off;
    range.oninput = toggle.onchange = show;
    screen.querySelector('button').onclick = ()=>{ range.value=20; show(); };
    show();
  }

  function list(screen,s,recap) {
    const rows = recap ? [
      ['Vis én værdi','@navn','Fra C# til siden'],
      ['Skriv tilbage','@bind="navn"','Tilføj oninput ved behov'],
      ['Bind en komponent','@bind-Value="lys"','Value og ValueChanged']
    ] : [
      ['Tekstfelt','string navn = "Iben";','Iben'],
      ['Skyder','int lys = 30;',slider(30)],
      ['Afkrydsning','bool taendt = true;',tick(true)]
    ];
    screen.innerHTML = rows.map(([a,b,c],i)=>'<div class="fact'+(+s.lines===i+1?' current':'')+'"><strong>'+a+
      '</strong><code>'+escape(b)+'</code><div>'+c+'</div></div>').join('');
  }

  // Lad klikkeren virke, selv når fokus står i øvelsen. Piletaster i et input
  // beholder deres normale betydning, og Esc giver fokus tilbage til scenen.
  stage.addEventListener('keydown',e=>{
    if (!e.target.closest('input,button') || e.ctrlKey || e.altKey || e.metaKey) return;
    if (!['PageDown','PageUp','Escape'].includes(e.key)) return;
    e.preventDefault();
    e.stopPropagation();
    e.target.blur();
    if (e.key !== 'Escape' && !e.repeat)
      stage.dispatchEvent(new KeyboardEvent('keydown',{key:e.key,bubbles:true,cancelable:true}));
  });

  // Ingen timeout styrer undervisningen. Afspilleren kan færdiggøre hver bevægelse.
  function move(el,frames,duration=440,delay=0) {
    if (!el) return;
    el.animate(frames,{duration,delay,fill:'backwards',easing:'cubic-bezier(.22,.74,.24,1)'});
  }
  function illustrate(slide,screen,s,previous) {
    const incoming = s.direction==='in' || s.direction==='both';
    const turn = s.direction==='both' ? 350 : 0;
    const enter = (el,i=0)=> move(el,[{transform:'translateY(15px)',opacity:0},{transform:'none',opacity:1}],375,i*82);
    const pulse = (el,delay)=>move(el,[{opacity:.42,transform:'scale(.96)'},{opacity:1,transform:'scale(1.04)',offset:.6},{transform:'none'}],465,delay);
    const lines = [...slide.querySelectorAll('.wire i')];
    if (s.direction==='in') lines.reverse();
    lines.forEach((line,i)=>{
      const backwards = line.classList.contains('back');
      const start = backwards?'100%':'0%', end = backwards?'0%':'100%';
      const spark = tag('span',{className:'spark'});
      line.append(spark);
      const distance = (backwards?-1:1)*line.clientWidth;
      line.style.setProperty('--from',start);
      line.style.setProperty('--to',end);
      move(spark,[{transform:'translateX(0)',opacity:0},{opacity:1,offset:.12},
        {opacity:1,offset:.85},{transform:'translateX('+distance+'px)',opacity:0}],440,i*325);
    });
    screen.querySelectorAll('.stop').forEach((el,i,items)=>pulse(el,(s.direction==='in'?items.length-1-i:i)*325));
    slide.querySelectorAll('.line.chosen').forEach((el,i)=>move(el,[{opacity:.5},{opacity:1}],410,i*42));
    slide.querySelectorAll('.watch b').forEach(el=>pulse(el,incoming?200:0));
    const level=screen.querySelector('.slider i');
    if(level && previous.slider !== undefined) {
      const current = parseFloat(level.parentNode.style.getPropertyValue('--v'));
      move(level,[{transform:'translateX('+(previous.slider-current)*level.parentNode.clientWidth/100+'px)'},{transform:'none'}],540,turn);
      move(level.parentNode.querySelector('.fill'),[{transform:'scaleX('+previous.slider/100+')'},{transform:'scaleX('+current/100+')'}],540,turn);
    }
    const light=screen.querySelector('.light');
    if (light && previous.power !== undefined) {
      const power = Number(light.dataset.strength)/100;
      move(lantern,[{filter:'brightness('+(.26+.97*previous.power/100)+')'},{filter:'brightness('+(.26+.97*power)+')'}],620,turn);
    }
    if (!level) screen.querySelectorAll('.output,.pane,.explanation,.glow,.live,.current,.reason').forEach(enter);
    screen.querySelectorAll('.typing,.checked,.pressed,.sample').forEach(el=>pulse(el,5));
    enter(slide.querySelector('.cue:not([hidden])'));
  }

  window.renderStep = ({slide,index,step,animate})=>{
    rail(slide,index,step);
    if (!index) return;
    const s = window.ibenSteps[slide.id][step];
    const screen = slide.querySelector('.display');
    const oldSlider = screen.querySelector('.slider');
    const previous = {
      slider: step && oldSlider ? parseFloat(oldSlider.style.getPropertyValue('--v')) : undefined,
      power: step ? screen.querySelector('.light')?.dataset.strength : undefined
    };
    slide.querySelectorAll('.cue').forEach(p=>p.hidden = +p.dataset.at!==step);
    switch (slide.dataset.view) {
      case 'flow': diagram(screen,s); break;
      case 'compare': sideBySide(screen,s); break;
      case 'duel': case 'practice': duel(screen,s,slide.dataset.view==='practice'); break;
      case 'types': case 'recap': list(screen,s,slide.dataset.view==='recap'); break;
      case 'lab': lab(screen,s); break;
      default: showEditor(slide,s,screen);
    }
    if (animate) illustrate(slide,screen,s,previous);
  };
})();
