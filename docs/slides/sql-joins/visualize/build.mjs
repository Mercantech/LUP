import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { createRequire } from "node:module";
import { studioPage } from "../../../src/studio/director.mjs";
import { steps } from "./story.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here,"../../..");
const read = name => readFileSync(join(here,name),"utf8").replaceAll("\r\n","\n");
const { buildSync } = createRequire(join(root,"package.json"))("esbuild");
const engineBundle = buildSync({entryPoints:[join(here,"scene.mjs")],bundle:true,write:false,
  format:"iife",platform:"browser",target:"es2022",minify:true}).outputFiles[0].text;
const variants = ["inner","left","right","full"].map(name=>({name,label:name.toUpperCase(),defaults:{owner:0}}));
const original = studioPage({
  engine:"C",mode:"interactive",title:"SQL JOINs i minicaféen",about:"LUP · PostgreSQL",hint:"",
  sceneId:"sql-joins",themeDefault:"light",variants,
  controls:[{id:"owner",label:"Kunde på ordre 13",min:0,max:3,step:1,unit:""}],
  telemetry:[{id:"pairs",label:"Par med match",formatSrc:"s => String(s.pairs)"},
             {id:"missing",label:"Uden match i resultatet",formatSrc:"s => String(s.missing)"}],
  steps,evidence:JSON.parse(read("evidence.json")),voice:null,modelSrc:read("model.mjs"),engineBundle
});

// Keep the Director, contracts and generated controls. Arrange the visible chrome in
// document flow so the data and the SQL can be read together on a narrow phone.
const icon = name => {
  const part=(x,fill)=>'<circle cx="'+x+'" cy="16" r="13" fill="'+fill+'" />';
  return '<svg viewBox="0 0 52 32" aria-hidden="true" stroke="currentColor" stroke-width="1.6">'+
    '<clipPath id="mask-'+name+'">'+part(17,"white")+'</clipPath>'+
    (name==="inner"?'<g clip-path="url(#mask-inner)">'+part(34,"currentColor")+'</g>':"")+
    part(17,["left","full"].includes(name)?"currentColor":"none")+
    part(34,["right","full"].includes(name)?"currentColor":"none")+"</svg>";
};
const logo="data:image/svg+xml;base64,"+readFileSync(join(root,"../../web/wwwroot/images/branding/pixel-lup.svg")).toString("base64");
let selector=original.match(/<div class="sd-variants"[^>]*>(.*?)<\/div>/s)[1];
for(const {name,label} of variants)selector=selector.replace(">"+label+"</button>",">"+icon(name)+"<span>"+label+"</span></button>");
const layout=read("layout.html").replace("__LOGO__",logo).replace("__VARIANTS__",selector)
  .replace("__STEPS__",original.match(/<nav class="sd-steps"[^>]*>(.*?)<\/nav>/s)[1]);
const license=["../../../LICENSE","../../../src/render/fonts/Manrope-OFL.txt","../../../src/render/fonts/IBMPlexMono-OFL.txt"].map(read).join("\n");
const header=original.slice(0,original.indexOf(":root,")).replace('lang="en"','lang="da"')
  .replace("<title>",'<link rel="icon" href="'+logo+'"><title>');
const body=original.match(/<body [^>]+>/)[0];
let runtime=original.slice(original.indexOf("<script>"),original.lastIndexOf("</script>"));
const translations={
  "Evidence · uncertainty":"Kilder · tjek dato","Evidence":"Kilder","Switch to light theme":"Skift til lyst tema",
  "Switch to dark theme":"Skift til mørkt tema","Pause narration":"Sæt på pause","Play narration":"Afspil gennemgangen",
  "Play":"Afspil","Use the presets or Tune sliders below — verified live.":"Prøv at vælge en anden kunde og se, om der stadig er en række uden match.",
  "challenge goal":"opgavens mål","Step ":"Trin "," · Values at opening":" · Værdier ved åbning","Applies to ":"Dækker ",
  " · current ":" · nu "," · target ":" · mål ","Reference cases (":"Kontroleksempler (","Model limits":"Om modellen",
  " · should pass":" · skal godkendes"," · should fail":" · skal afvises","Source due for recheck since ":"Kilden skal genbesøges fra "
};
for(const [en,da] of Object.entries(translations))runtime=runtime.replaceAll(JSON.stringify(en),JSON.stringify(da));
runtime=runtime.replace('"Prøv at vælge en anden kunde og se, om der stadig er en række uden match."',
  '(state.variant === "full" ? "Se efter en kunde, som endnu ikke har en ordre." : "Vælg FULL, så begge sider er med i resultatet.")');
// Allow reading time for the silent Danish walkthrough.
runtime=runtime.replaceAll("clip?.duration) || 5.5","clip?.duration) || 13");
const html=header+read("lesson.css")+"</style>\n</head>\n"+body+"\n"+layout+"\n"+runtime+"\n"+read("lesson.js")+
  "\n</script>\n<!--\n"+license+"\n-->\n</body>\n</html>\n";
mkdirSync(join(root,"dist"),{recursive:true});
writeFileSync(join(root,"dist/sql-joins.html"),html.replaceAll("\r\n","\n"));
