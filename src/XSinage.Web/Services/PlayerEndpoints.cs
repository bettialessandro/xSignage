using Microsoft.EntityFrameworkCore;
using XSinage.Web.Data;

namespace XSinage.Web.Services;

public static class PlayerEndpoints
{
    public static void MapPlayerEndpoints(this IEndpointRouteBuilder app)
    {
        // Pagina del player: HTML statico + JS leggero, indipendente da Blazor/SignalR (più robusto sui monitor).
        // Alias breve /p/{code} comodo da digitare col telecomando.
        foreach (var route in new[] { "/player/{code}", "/p/{code}" })
            app.MapGet(route, (string code) =>
                Results.Content(PlayerHtml.Page.Replace("__CODE__", System.Net.WebUtility.HtmlEncode(code)), "text/html; charset=utf-8"))
                .DisableAntiforgery();

        // Manifest della scaletta; ogni richiesta aggiorna "ultimo contatto" (monitor online/offline).
        app.MapGet("/api/player/{code}", async (string code, IDbContextFactory<ApplicationDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var s = await db.Screens.FirstOrDefaultAsync(x => x.Code == code);
            if (s is null) return Results.NotFound();
            s.LastSeenUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();

            var now = DateTime.UtcNow;
            var items = await db.PlaylistItems
                .Where(p => p.ScreenId == s.Id
                         && (p.ValidFromUtc == null || p.ValidFromUtc <= now)
                         && (p.ValidToUtc == null || p.ValidToUtc >= now))
                .OrderBy(p => p.Position).ThenBy(p => p.Id)
                .Select(p => new
                {
                    type = p.MediaAsset!.Type == MediaType.Video ? "video" : p.MediaAsset.Type == MediaType.YouTube ? "youtube" : "image",
                    url = p.MediaAsset.Type == MediaType.YouTube ? p.MediaAsset.FileName : "/media/" + p.MediaAsset.FileName,
                    duration = p.DurationSeconds
                })
                .ToListAsync();
            return Results.Json(new { version = s.Version, name = s.Name, items }, statusCode: 200);
        }).DisableAntiforgery();
    }
}

internal static class PlayerHtml
{
    public const string Page = """
<!doctype html>
<html lang="it"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Player</title>
<style>
 html,body{margin:0;height:100%;background:#000;overflow:hidden;cursor:none}
 .layer{position:absolute;inset:0;width:100%;height:100%;object-fit:contain;opacity:0;transition:opacity .6s}
 .layer.on{opacity:1}
 #ytwrap{pointer-events:none}
 #ytwrap iframe{width:100%;height:100%;border:0}
 #msg{position:absolute;inset:0;display:none;align-items:center;justify-content:center;color:#888;font:28px sans-serif;text-align:center}
</style></head><body>
<img id="a" class="layer"><img id="b" class="layer"><video id="v" class="layer" muted playsinline></video>
<div id="ytwrap" class="layer"><div id="yt"></div></div>
<div id="msg">Nessun contenuto programmato</div>
<script>
const CODE="__CODE__";
const imgs=[document.getElementById('a'),document.getElementById('b')], vid=document.getElementById('v'), ytw=document.getElementById('ytwrap'), msg=document.getElementById('msg');
let items=[], sig='', idx=-1, timer=null, front=0, gen=0;

function show(el){[...imgs,vid,ytw].forEach(e=>e!==el&&e.classList.remove('on'));el.classList.add('on');}
let ytp=null, ytGen=0, ytApi=false, ytPend=null;
function ytPause(){try{ytp&&ytp.pauseVideo&&ytp.pauseVideo();}catch(e){}}
function ytPlay(id,g){
  ytGen=g; clearTimeout(timer);
  if(!(window.YT&&YT.Player)){
    ytPend={id,g};
    if(!ytApi){ytApi=true; const s=document.createElement('script'); s.src='https://www.youtube.com/iframe_api'; document.head.appendChild(s);
      window.onYouTubeIframeAPIReady=()=>{ if(ytPend&&ytPend.g===gen) ytPlay(ytPend.id,ytPend.g); };}
    timer=setTimeout(()=>g===gen&&next(),10000); // API non raggiungibile: salta
    return;
  }
  if(!ytp){
    ytp=new YT.Player('yt',{width:'100%',height:'100%',videoId:id,
      playerVars:{autoplay:1,mute:1,controls:0,rel:0,modestbranding:1,playsinline:1,disablekb:1,iv_load_policy:3},
      events:{onReady:e=>{e.target.mute();e.target.playVideo();show(ytw);},
        onStateChange:e=>{ if(ytGen!==gen)return; if(e.data===0){ items.length===1?ytp.playVideo():next(); }
          else if(e.data===2||e.data===5||e.data===-1){ setTimeout(()=>{ if(ytGen===gen) try{ytp.mute();ytp.playVideo();}catch(x){} },600); } },
        onError:()=>{ if(ytGen===gen){ timer=setTimeout(next,3000); } }}});
  } else { ytp.loadVideoById(id); ytp.mute(); show(ytw); }
}
function next(){
  clearTimeout(timer); const g=++gen;
  if(!items.length){msg.style.display='flex';ytPause();[...imgs,vid,ytw].forEach(e=>e.classList.remove('on'));timer=setTimeout(poll,5000);return;}
  msg.style.display='none';
  idx=(idx+1)%items.length; const it=items[idx];
  if(it.type==='youtube'){ vid.pause(); ytPlay(it.url,g); }
  else if(it.type==='video'){
    ytPause();
    vid.loop=items.length===1; vid.src=it.url;
    vid.onended=()=>g===gen&&next();
    vid.onerror=()=>g===gen&&(timer=setTimeout(next,3000));
    vid.oncanplay=()=>{if(g===gen){show(vid);} vid.oncanplay=null;};
    vid.play().catch(()=>{timer=setTimeout(next,3000)});
  } else {
    vid.pause(); ytPause();
    const el=imgs[front^=1]; el.onload=()=>{ if(g!==gen)return; show(el); if(items.length>1||true) timer=setTimeout(next,it.duration*1000); };
    el.onerror=()=>g===gen&&(timer=setTimeout(next,3000));
    el.src=it.url;
  }
}
async function poll(){
  try{
    const r=await fetch('/api/player/'+CODE,{cache:'no-store'});
    if(r.status===404){msg.textContent='Schermo non riconosciuto';msg.style.display='flex';return;}
    const m=await r.json(); const s=m.version+'|'+JSON.stringify(m.items);
    if(s!==sig){sig=s;items=m.items;idx=-1;next();}
  }catch(e){/* offline: continua con l'ultima scaletta nota */}
}
poll(); setInterval(poll,30000);
// riavvio completo ogni notte per evitare derive di memoria
setTimeout(()=>location.reload(), 6*3600*1000);
document.addEventListener('click',()=>document.documentElement.requestFullscreen?.().catch(()=>{}));
</script></body></html>
""";
}
