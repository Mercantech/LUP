(() => {
  const studio=window.__studio;
  const $=id=>document.getElementById(id);
  const owners=[...document.querySelectorAll("[data-owner]")];
  const slider=document.querySelector("[data-control=owner]");
  const labels=["Ingen","Anna","Bo","Clara"];
  let withData=false, messageTimeout;
  const rules={
    inner:["Kun par med match","En kunde og en ordre danner et par, når kundens id er lig med ordrens customer_id."],
    left:["Alle kunder kommer med","LEFT OUTER JOIN bevarer kunderne til venstre. En kunde uden ordrer får NULL i feltet ordre."],
    right:["Alle ordrer kommer med","RIGHT OUTER JOIN bevarer ordrerne til højre. En ordre uden en kendt kunde får NULL i feltet kunde."],
    full:["Begge sider kommer med","FULL OUTER JOIN viser hvert match og tilføjer hver række uden match fra begge tabeller. Den manglende side får NULL."]
  };

  function explain(s) {
    if(s.owner===3)return "Clara har nu ordre 13. Alle rækker har et match, så de fire JOIN-typer giver samme resultat.";
    if(s.owner!==0)return labels[s.owner]+" har nu også ordre 13. "+
      (["left","full"].includes(s.kind)?"Clara står stadig uden ordre i resultatet.":"Clara er den eneste kunde uden ordre og kommer ikke med.");
    return {
      inner:"Anna står to gange, fordi hun har ordre 10 og 12. Clara og ordre 13 har ingen match.",
      left:"Clara får sin egen række. Ordre 13 har ingen kunde og falder derfor ud.",
      right:"Ordre 13 får sin egen række. Clara har ingen ordre og falder derfor ud.",
      full:"Clara og ordre 13 har ingen fælles nøgle. Derfor får de hver sin række oven i de tre par."
    }[s.kind];
  }
  function showSql() {
    const s=studio.state().sim;
    const sql=withData?s.runnable:s.sql;
    const words=sql.split(/\b(SELECT|AS|FROM|JOIN|INNER|LEFT|FULL|RIGHT|OUTER|ON|ORDER BY|NULLS LAST|WITH|VALUES|NULL)\b/g);
    $("query").replaceChildren(...words.map((word,i)=>{
      if(i%2===0)return document.createTextNode(word);
      const b=document.createElement("b");
      b.textContent=word;
      return b;
    }));
    $("with-data").setAttribute("aria-pressed",String(withData));
    $("with-data").textContent=withData?"Skjul data":"Vis data";
    clearTimeout(messageTimeout);
    $("copy").querySelector("span").textContent="Kopiér SQL";
  }

  function paint(s) {
    $("count").textContent=s.total+" rækker";
    $("meaning").textContent=rules[s.kind][0];
    $("rule").textContent=rules[s.kind][1];
    $("example").textContent=explain(s);
    $("studio-canvas").setAttribute("aria-label","Kunder og id. Anna 1, Bo 2, Clara 3. Ordrer og kunde-id. "+
      s.orders.map(o=>o.id+" har kunde-id "+(o.customer_id??"NULL")).join(". "));
    owners.forEach((b,i)=>b.setAttribute("aria-pressed",String(i===s.owner)));
    slider.setAttribute("aria-valuetext",labels[s.owner]);
    const rows=s.rows.map(r=>{
      const tr=document.createElement("tr");
      tr.dataset.source=r.id??"none";
      for(const field of [r.customer,r.order]){
        const cell=tr.insertCell();
        cell.textContent=field??"NULL";
        if(field===null)cell.className="missing";
      }
      tr.addEventListener("pointerenter",()=>highlight(r));
      tr.addEventListener("pointerleave",()=>highlight(null));
      return tr;
    });
    highlight(null);
    $("rows").replaceChildren(...rows);
    showSql();
  }
  function highlight(row) {
    for(const node of document.querySelectorAll(".ec-stage-node, .ec-arc-link")){
      const show=!row||["c"+row.id,"o"+row.order,"link"+row.order].includes(node.dataset.id);
      node.classList.toggle("quiet",!show);
    }
  }

  function guide() {
    const {step,stepTitle}=studio.state();
    $("step-title").textContent=stepTitle;
    $("sd-prev").disabled=step===0;
    $("sd-next").disabled=step===studio.steps.length-1;
    $("try").textContent=step===5 && studio.state().mode==="studio"?"Start forfra ↺":"Prøv en opgave →";
  }
  new MutationObserver(guide).observe($("sd-steps"),{attributes:true,subtree:true,attributeFilter:["aria-current"]});
  $("studio-canvas").addEventListener("join-data",e=>paint(e.detail));
  owners.forEach((b,i)=>b.addEventListener("click",()=>{
    studio.pause();
    slider.value=String(i);
    slider.dispatchEvent(new Event("input",{bubbles:true}));
  }));
  document.querySelectorAll(".sd-variant-btn").forEach((btn,i)=>btn.addEventListener("click",()=>{
    studio.pause();
    const {mode,step,params}=studio.state();
    if(mode==="studio" && step!==5){
      studio.seekStep(i+1);
      studio.setSim({owner:params.owner});
    }
  }));
  // A keyboard shortcut should never advance a hidden walkthrough.
  window.addEventListener("keydown",event=>{
    if(event.target.closest("dialog,input,textarea,select,summary")) return;
    if(event.key==="ArrowLeft" || event.key==="ArrowRight") studio.setMode("studio");
  },true);
  document.querySelectorAll("summary").forEach(el=>el.addEventListener("keydown",event=>event.stopPropagation()));
  
  $("try").addEventListener("click",()=>{
    const reset=studio.currentStep===5 && studio.state().mode==="studio";
    studio.setMode(reset?"interactive":"studio");
    studio.seekStep(reset?0:5);
    window.scrollTo({top:0});
    document.querySelector(reset?'[data-mode="interactive"]':'[data-mode="studio"]').focus({preventScroll:true});
  });
  $("with-data").addEventListener("click",()=>{withData=!withData;showSql()});
  $("copy").addEventListener("click",async()=>{
    const status=$("copy").querySelector("span");
    try {
      await navigator.clipboard.writeText($("query").textContent);
      status.textContent="Kopieret ✓";
    } catch {
      const selection=getSelection();
      selection.selectAllChildren($("query"));
      status.textContent="Markeret – kopiér manuelt";
    }
    clearTimeout(messageTimeout);
    messageTimeout=setTimeout(()=>status.textContent="Kopiér SQL",2400);
  });
  const kinds={sourced:"Kilde",observed:"Startdata",derived:"Beregning"};
  $("sd-evidence-btn").addEventListener("click",()=>{
    const panel=$("sd-evidence-body");
    for(const node of panel.querySelectorAll("small")){
      node.textContent=node.textContent.replace(/sourced|observed|derived/g,x=>kinds[x])
        .replace("title","titel").replace("narration","forklaring").replace("prompt","opgave").replace("success","løsning");
    }
  });
  new MutationObserver(guide).observe(document.body,{attributes:true,attributeFilter:["data-mode"]});
  guide();
  paint(studio.state().sim);
})();
