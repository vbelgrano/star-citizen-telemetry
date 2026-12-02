namespace SCTelemetry.Relay
{
    /// <summary>
    /// Página del overlay para OBS (Fuente → Navegador, fondo transparente). Se actualiza sola leyendo /api/overlay.
    /// Parámetros de la URL: <c>items</c> (lista separada por comas), <c>scale</c> y <c>units</c> no hace falta: las
    /// unidades salen de los Ajustes de la app. Elementos: ship, speed, alt, fuel, qfuel, boost, g, shields, hull,
    /// lights, quantum, loc (la ubicación no está en la lista por defecto: puede revelar dónde estás).
    /// </summary>
    internal static class OverlayPage
    {
        // Sin comillas dobles: es una cadena literal de C#.
        public const string Html = @"<!doctype html>
<html><head><meta charset='utf-8'><title>SC Telemetry overlay</title>
<style>
html,body{margin:0;background:transparent;font-family:'Segoe UI',system-ui,sans-serif;color:#e8eef5}
#root{display:flex;flex-wrap:wrap;gap:8px;padding:8px;align-items:stretch;transform-origin:top left;transition:opacity .3s}
.card{background:rgba(10,16,24,.72);border:1px solid rgba(120,150,180,.35);border-radius:6px;padding:6px 10px;min-width:84px}
.k{font-size:10px;letter-spacing:.08em;color:#8fa3b8;text-transform:uppercase}
.v{font-size:22px;font-weight:600;font-variant-numeric:tabular-nums;white-space:nowrap}
.u{font-size:11px;color:#8fa3b8;margin-left:3px;font-weight:400}
.bar{height:4px;background:rgba(255,255,255,.12);border-radius:2px;margin-top:4px;overflow:hidden}
.bar>i{display:block;height:100%;background:#48d28c}
.warn .bar>i{background:#f0b232}.crit .bar>i{background:#ff5a5a}
.warn .v{color:#f0b232}.crit .v{color:#ff5a5a}
.lights{display:flex;gap:4px;flex-wrap:wrap;max-width:260px;margin-top:2px}
.l{font-size:9px;font-weight:700;padding:2px 5px;border-radius:3px;border:1px solid rgba(120,150,180,.3);color:#5b6b7c}
.l.ok{color:#48d28c;border-color:rgba(72,210,140,.5)}
.l.on{color:#7ab8ff;border-color:rgba(122,184,255,.5)}
.l.warn{background:#f0b232;color:#140e00;border-color:#f0b232}
.l.crit{background:#ff5a5a;color:#fff;border-color:#ff5a5a;animation:b 1s steps(2) infinite}
@keyframes b{50%{opacity:.45}}
</style></head><body><div id='root'></div>
<script>
var P=new URLSearchParams(location.search);
var items=(P.get('items')||'ship,speed,alt,fuel,g,shields,lights,quantum').split(',');
var root=document.getElementById('root');
root.style.transform='scale('+(parseFloat(P.get('scale'))||1)+')';
function esc(s){return String(s).replace(/[&<>]/g,function(c){return c=='&'?'&amp;':c=='<'?'&lt;':'&gt;';});}
function n(x,d){return Number(x).toLocaleString(undefined,{maximumFractionDigits:d||0});}
function card(k,v,u,pct,cls){
  return '<div class=\'card '+(cls||'')+'\'><div class=\'k\'>'+k+'</div><div class=\'v\'>'+v+(u?'<span class=\'u\'>'+u+'</span>':'')+'</div>'+
    (pct==null?'':'<div class=\'bar\'><i style=\'width:'+pct+'%\'></i></div>')+'</div>';
}
function lvl(p,warn,crit){return p<=crit?'crit':p<=warn?'warn':'';}
var R={
  ship:function(d){return d.ship?card('Ship',esc(d.ship)):'';},
  speed:function(d){return d.speed==null?'':card('Speed',n(d.speed),d.speedUnit);},
  alt:function(d){
    if(d.altitude==null&&d.radarAltitude==null)return '';
    var v=d.radarAltitude!=null&&d.radarAltitude<2000?d.radarAltitude:d.altitude;
    return card(d.radarAltitude!=null&&d.radarAltitude<2000?'Radar alt':'Altitude',n(v),d.altUnit);},
  fuel:function(d){return d.fuel==null?'':card('Hydrogen',d.fuel,'%',d.fuel,lvl(d.fuel,25,10));},
  qfuel:function(d){return d.quantumFuel==null?'':card('Quantum',d.quantumFuel,'%',d.quantumFuel,lvl(d.quantumFuel,25,10));},
  boost:function(d){return d.boost==null?'':card('Boost',d.boost,'%',d.boost,lvl(d.boost,25,10));},
  g:function(d){return d.g==null?'':card('G-force',n(d.g,1),'g',null,d.g>=8?'crit':d.g>=5?'warn':'');},
  shields:function(d){return d.shields==null?'':card('Shields',d.shields,'%',d.shields,lvl(d.shields,50,20));},
  hull:function(d){return d.hull==null?'':card('Hull',d.hull,'%',d.hull,lvl(d.hull,50,25));},
  lights:function(d){
    if(!d.lights)return '';var h='';
    for(var k in d.lights)h+='<span class=\'l '+d.lights[k]+'\'>'+k+'</span>';
    return '<div class=\'card\'><div class=\'k\'>Warning lights</div><div class=\'lights\'>'+h+'</div></div>';},
  quantum:function(d){
    var q=d.quantum;if(!q)return '';
    var s=q.state=='traveling'?'Quantum travel':q.state=='aligning'?'Aligning':q.state=='cooldown'?'Cooldown':'Quantum';
    var v=q.eta!=null?Math.floor(q.eta/60)+':'+('0'+Math.floor(q.eta%60)).slice(-2):'';
    return card(s,v||'&middot;','',null,'')+'';},
  loc:function(d){return d.location?card('Location',esc(d.location)):'';}
};
function render(d){
  root.style.opacity=d.connected?1:0.25;
  var h='';
  if(d.connected)for(var i=0;i<items.length;i++){var f=R[items[i].trim()];if(f)h+=f(d);}
  root.innerHTML=h;
}
function tick(){
  fetch('/api/overlay',{cache:'no-store'}).then(function(r){return r.json();}).then(render)
    .catch(function(){root.style.opacity=0.25;});
}
tick();setInterval(tick,250);
</script></body></html>";
    }
}
