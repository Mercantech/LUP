import {createEditorialStage} from "../../../src/studio/engine-c.ts";

// One logical coordinate system keeps both ends of a connection attached on resize.
export function mount(canvas,ctx={}) {
  const stage=createEditorialStage(canvas,{width:660,height:316,theme:ctx.theme,initialCamera:"overview"});
  const reduce=matchMedia("(prefers-reduced-motion: reduce)");
  // Engine C's arc endpoints face down/up. Transpose the link layer for two facing tables.
  stage.svg.querySelector(".ec-arc-links").setAttribute("transform","matrix(0 1 1 0 0 0)");
  stage.svg.setAttribute("aria-hidden","true");
  let previous="",lastTheme=ctx.theme;
  const accents = ["orange","cobalt","teal","orange"];
  const cy = id => 65 + (id-1)*76;
  const oy = id => 37 + (id-10)*72;
  function sync(sim) {
    const active=new Set();
    function row(key,x,y,value,sub,accent,kept) {
      active.add(key);
      stage.stageNode(key,{x,y:y-29,w:208,h:58,value,sublabel:String(sub),accent,
        state:kept?"active":"idle"});
    }
    for (const c of sim.customers) {
      row("c"+c.id,10,cy(c.id),c.name,c.id,accents[c.id],sim.rows.some(r=>r.id===c.id));
    }
    for (const o of sim.orders) {
      row("o"+o.id,442,oy(o.id),String(o.id),o.customer_id ?? "NULL",accents[o.customer_id??0],sim.rows.some(r=>r.order===o.id));
      if(o.customer_id===null) continue;
      const link="link"+o.id;
      active.add(link);
      stage.arcLink(link,{from:[cy(o.customer_id),219],to:[oy(o.id),441],curveDip:112,
        active:true,pulse:!reduce.matches,pulseSpeed:o.id===11 ? 0.18 : 0.36,accent:accents[o.customer_id]});
    }
    stage.removeMissing(active);
    for(const node of stage.svg.querySelectorAll(".ec-stage-node")) {
      const id=node.dataset.id;
      const included=sim.rows.some(r=>id==="c"+r.id||id==="o"+r.order);
      node.classList.toggle("excluded",!included);
      node.classList.toggle("outer",included && (id==="o13" && !sim.owner || id==="c3" && sim.owner!==3));
      node.classList.toggle("order",id[0]==="o");
    }
    canvas.dispatchEvent(new CustomEvent("join-data",{detail:sim}));
  }
  const resize=()=>stage.resize();
  new ResizeObserver(resize).observe(canvas);
  return {
    engineKind:"C",getRegisteredIds:()=>stage.getRegisteredIds(),getCameraPresets:()=>stage.getCameraPresets(),
    setFocus:(ids,colors)=>stage.setFocus(ids,colors),setReveal:ids=>stage.setReveal(ids),
    setCamera:(preset,zoom)=>stage.setCamera(preset,zoom),resetCamera:()=>stage.resetCamera(),
    setTheme(theme){lastTheme=theme;stage.setTheme(theme)},resize,getCalloutPos:id=>stage.projectAnchor(id),
    update(dt,sim){
      if(!sim?.rows)return;
      const key=[sim.kind,sim.owner,reduce.matches,lastTheme].join("/");
      if(key!==previous){sync(sim);previous=key}
      stage.render(Math.min(.1,Math.max(0,dt||.016)));
    }
  };
}
globalThis.STUDIO_SCENE={mount};
