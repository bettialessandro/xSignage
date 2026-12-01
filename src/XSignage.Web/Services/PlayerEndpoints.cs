using Microsoft.EntityFrameworkCore;
using XSignage.Web.Data;

namespace XSignage.Web.Services;

public static class PlayerEndpoints
{
    public static void MapPlayerEndpoints(this IEndpointRouteBuilder app)
    {
        // Pagina del player: HTML statico + JS leggero, indipendente da Blazor/SignalR (più robusto sui monitor).
        // Alias breve /p/{code} comodo da digitare col telecomando.
        foreach (var route in new[] { "/player/{code}", "/p/{code}" })
            app.MapGet(route, (string code, HttpContext ctx) =>
                Results.Content(PlayerHtml.Page
                    .Replace("__CODE__", JsString(code))
                    .Replace("__BASE__", JsString(ctx.Request.PathBase.Value ?? "")), "text/html; charset=utf-8"))
                .DisableAntiforgery();

        // Manifest della scaletta; ogni richiesta aggiorna "ultimo contatto" (monitor online/offline).
        app.MapGet("/api/player/{code}", async (string code, HttpContext ctx, IDbContextFactory<ApplicationDbContext> factory) =>
        {
            var mediaBase = $"{ctx.Request.PathBase}/media/";
            await using var db = await factory.CreateDbContextAsync();
            var s = await db.Screens.FirstOrDefaultAsync(x => x.Code == code);
            if (s is null) return Results.NotFound();
            s.LastSeenUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();

            var now = DateTime.UtcNow;
            var rows = await db.PlaylistItems
                .Where(p => p.ScreenId == s.Id
                         && (p.ValidFromUtc == null || p.ValidFromUtc <= now)
                         && (p.ValidToUtc == null || p.ValidToUtc >= now))
                .OrderBy(p => p.Position).ThenBy(p => p.Id)
                .Select(p => new { p.MediaAsset!.Type, p.MediaAsset.FileName, p.MediaAsset.Url, p.DurationSeconds })
                .ToListAsync();

            var items = rows.Select(r => new
            {
                type = r.Type switch
                {
                    MediaType.Video => "video",
                    MediaType.YouTube => "youtube",
                    MediaType.PaginaWeb => "web",
                    _ => "image"
                },
                url = r.Type switch
                {
                    MediaType.YouTube => r.FileName,
                    MediaType.PaginaWeb => r.Url ?? "",
                    _ => r.Url ?? mediaBase + r.FileName // Url valorizzato = immagine o video su CDN esterno
                },
                duration = r.DurationSeconds
            });
            return Results.Json(new { version = s.Version, name = s.Name, rotation = s.Rotation, items });
        }).DisableAntiforgery();
    }

    /// <summary>Contenuto sicuro da inserire tra doppi apici in uno script (codifica JSON senza apici esterni).</summary>
    private static string JsString(string s) => System.Text.Json.JsonSerializer.Serialize(s)[1..^1];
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
 /* Lo "stage" contiene tutti i livelli e viene ruotato per i monitor girati solo fisicamente. */
 #stage{position:absolute;left:50%;top:50%;width:100vw;height:100vh;transform:translate(-50%,-50%);overflow:hidden;background:#000}
 #stage.r90{width:100vh;height:100vw;transform:translate(-50%,-50%) rotate(90deg)}
 #stage.r180{transform:translate(-50%,-50%) rotate(180deg)}
 #stage.r270{width:100vh;height:100vw;transform:translate(-50%,-50%) rotate(270deg)}
 .layer{position:absolute;inset:0;width:100%;height:100%;object-fit:contain;opacity:0;transition:opacity .6s}
 .layer.on{opacity:1}
 #ytwrap,#web{pointer-events:none}
 #ytwrap iframe{width:100%;height:100%;border:0}
 #web{border:0;background:#fff}
 #msg{position:absolute;inset:0;display:none;align-items:center;justify-content:center;color:#888;font:28px sans-serif;text-align:center}
</style></head><body>
<div id="stage">
 <img id="a" class="layer" referrerpolicy="no-referrer"><img id="b" class="layer" referrerpolicy="no-referrer"><video id="v" class="layer" muted playsinline></video>
 <div id="ytwrap" class="layer"><div id="yt"></div></div>
 <iframe id="web" class="layer" sandbox="allow-scripts allow-same-origin" allow="autoplay" referrerpolicy="no-referrer"></iframe>
 <div id="msg">Nessun contenuto programmato</div>
</div>
<script>
const CODE="__CODE__", BASE="__BASE__";
const $=id=>document.getElementById(id);
const stage=$('stage'), imgs=[$('a'),$('b')], vid=$('v'), ytw=$('ytwrap'), web=$('web'), msg=$('msg');
const layers=[...imgs,vid,ytw,web];
let items=[], sig='', idx=-1, timer=null, front=0, gen=0, cur=null;

function show(el){
  layers.forEach(e=>e!==el&&e.classList.remove('on')); el.classList.add('on');
  // Libera la pagina web quando non è più visibile (ferma audio/animazioni).
  if(el!==web) setTimeout(()=>{ if(!cur||cur.type!=='web') web.src='about:blank'; },700);
}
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
function playWeb(it,g){
  let shown=false;
  const reveal=()=>{ if(g!==gen||shown)return; shown=true; show(web); clearTimeout(timer); timer=setTimeout(next,it.duration*1000); };
  web.onload=()=>{ if(web.src!=='about:blank') reveal(); };
  web.src=it.url;
  timer=setTimeout(reveal,6000); // pagina lenta: mostrala comunque
}
function next(){
  clearTimeout(timer); const g=++gen;
  if(!items.length){cur=null;msg.style.display='flex';ytPause();vid.pause();layers.forEach(e=>e.classList.remove('on'));web.src='about:blank';return;}
  msg.style.display='none';
  idx=(idx+1)%items.length; const it=items[idx]; cur=it;
  if(it.type!=='youtube') ytPause();
  if(it.type!=='video') vid.pause();
  if(it.type==='youtube'){ ytPlay(it.url,g); }
  else if(it.type==='web'){ playWeb(it,g); }
  else if(it.type==='video'){
    vid.loop=items.length===1; vid.src=it.url;
    vid.onended=()=>g===gen&&next();
    vid.onerror=()=>g===gen&&(timer=setTimeout(next,3000));
    vid.oncanplay=()=>{if(g===gen){show(vid);} vid.oncanplay=null;};
    vid.play().catch(()=>{timer=setTimeout(next,3000)});
  } else {
    const el=imgs[front^=1]; el.onload=()=>{ if(g!==gen)return; show(el); timer=setTimeout(next,it.duration*1000); };
    el.onerror=()=>g===gen&&(timer=setTimeout(next,3000));
    el.src=it.url;
  }
}
async function poll(){
  try{
    const r=await fetch(BASE+'/api/player/'+encodeURIComponent(CODE),{cache:'no-store'});
    if(r.status===404){msg.textContent='Schermo non riconosciuto';msg.style.display='flex';return;}
    const m=await r.json();
    stage.className=m.rotation?('r'+m.rotation):'';
    const s=m.version+'|'+m.rotation+'|'+JSON.stringify(m.items);
    if(s!==sig){sig=s;items=m.items;idx=-1;next();}
  }catch(e){/* offline: continua con l'ultima scaletta nota */}
}
poll(); setInterval(poll,30000);
// riavvio completo ogni 6 ore per evitare derive di memoria
setTimeout(()=>location.reload(), 6*3600*1000);
document.addEventListener('click',()=>document.documentElement.requestFullscreen?.().catch(()=>{}));
</script></body></html>
""";
}
