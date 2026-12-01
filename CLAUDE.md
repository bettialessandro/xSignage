# xSignage — memoria di progetto

Documento di contesto per le sessioni di Claude. Contiene requisiti, decisioni prese e insidie già incontrate. **Lingua di lavoro con l'utente: italiano.**

## Obiettivo

Digital signage per le boutique dell'utente. In ogni negozio ci sono monitor da 75" o 85", per lo più **verticali 1080×1920**, alcuni **orizzontali 1920×1080** (risoluzione minima). Ogni monitor apre una pagina web (il player) che mostra in sequenza i contenuti programmati. Un'area amministrativa web permette al grafico o al media manager di pubblicare i contenuti per ciascun monitor.

Scenario di riferimento indicato dall'utente:
- **Allassio**, civico 101: 1 monitor verticale 85"
- **Sanremo**: 2 monitor verticali 85" + 1 orizzontale
- **Santa Margherita**: 1 monitor verticale 75"
- (4° negozio previsto, non ancora specificato)

Contenuti per monitor: **più immagini in sequenza, un video, o video YouTube**, anche mescolati.

## Stack (vincoli dell'utente)

- **Blazor .NET 10**, modalità Interactive Server (`src/XSignage.Web`, creato dal template `blazor --auth Individual`)
- **SQL Server** con EF Core 10 (`Microsoft.EntityFrameworkCore.SqlServer`)
- ASP.NET Core Identity con ruoli
- Bootstrap 5.3 (in `wwwroot/lib`) + Bootstrap Icons 1.11.3 (CDN jsDelivr) + font Google "Antonio"
- Repository: https://github.com/bettialessandro/xSignage (branch `main`). Identità git locale: `bettialessandro`.
- **Nome corretto: xSignage** (prima era scritto per errore "XSinage"). Nel codice: progetto e namespace `XSignage.Web`, testo visibile `xSignage`. Restano col vecchio nome, perché sono risorse già esistenti: utente seed `admin@xsinage.local` (cambiarlo creerebbe un secondo admin), cartella e applicazione IIS `xSinage`.

## Struttura

```
src/XSignage.Web/
  Data/Models.cs               Store, Screen, MediaAsset, PlaylistItem, enum Orientation/MediaType
  Data/ApplicationDbContext.cs DbSet + relazioni (cascade negozio→schermi→scaletta; Restrict media→scaletta)
  Data/Migrations/             migrazione "Initial"
  Services/SignageService.cs   tutte le operazioni CRUD (usa IDbContextFactory)
  Services/PlayerEndpoints.cs  /p/{code}, /player/{code} (HTML+JS) e /api/player/{code} (JSON)
  Services/MediaStorage.cs     cartella file caricati (MediaStorage:Path, default Storage/media)
  Services/Seeder.cs           Migrate() all'avvio + ruolo Admin + utente admin iniziale
  Components/Pages/            Home (dashboard), Stores, ScreenEditor, Media
  Components/MediaThumb.razor  miniatura per immagine/video/YouTube
  Components/Layout/           MainLayout + NavMenu in stile LCARS
  wwwroot/lcars.css            tema grafico
```

## Modello dati

- **Store**: Name, Address, City → N Screen
- **Screen**: StoreId, Name, **Code** (breve, scelto dall'admin, univoco, regex `^[A-Za-z0-9_\-]+$`, es. `101_1`), Orientation (Verticale/Orizzontale), DiagonalInches, ResolutionWidth/Height, LastSeenUtc, **Version** (incrementata a ogni modifica della scaletta)
- **MediaAsset**: Title, Type (Immagine=0, Video=1, YouTube=2), FileName (GUID+estensione su disco; **per YouTube contiene l'ID video di 11 caratteri**), ContentType, SizeBytes
- **PlaylistItem**: ScreenId, MediaAssetId, Position, DurationSeconds (solo immagini, default 10), ValidFromUtc/ValidToUtc opzionali

## Funzionalità implementate

- **Dashboard**: contatori Negozi/Monitor/Online, card per negozio con stato monitor (online se ha contattato il server negli ultimi 2 minuti), aggiornamento ogni 15 s.
- **Negozi e monitor**: CRUD. Cambiando orientamento si scambiano larghezza e altezza. Il codice duplicato genera un errore visibile.
- **Libreria media**: upload multiplo JPG/PNG/WEBP/AVIF/GIF (max 500 MB) e MP4/WEBM (**max 4 GB** = 4 000 000 000 byte); aggiunta di video YouTube da link (watch, youtu.be, shorts, embed, live o ID). Un media in uso in una scaletta non si può eliminare.
  - **Upload via HTTP, non InputFile/SignalR**: `wwwroot/upload.js` (XHR con avanzamento, un file alla volta, notifica il componente con `[JSInvokable]`) → `POST api/media/upload?name=…` (`Services/UploadEndpoints.cs`), corpo = file nudo, header obbligatorio `X-XSignage-Upload` (anti-CSRF), ruoli Staff. Il limite del corpo si alza per singola richiesta con `IHttpMaxRequestBodySizeFeature`; il file parziale viene cancellato se l'upload si interrompe.
  - **`web.config` nel progetto** con `requestLimits maxAllowedContentLength="4294967295"` (massimo IIS; senza, IIS rifiuta oltre ~28,6 MB con 404.13). Il publish lo unisce con la sezione `aspNetCore`.
- **Immagini e video da link (CDN esterno)**: `MediaType.Immagine`/`Video` con `Url` valorizzato (FileName = host, SizeBytes = 0). Il player e la miniatura usano `Url` al posto di `media/{FileName}` (immagini con `referrerpolicy="no-referrer"` contro il blocco hotlink; **non** metterlo sull'intera pagina del player, YouTube richiede il Referer); l'eliminazione non tocca il disco. `AddMediaLinkAsync` ricava il tipo dall'estensione o, se manca, dal Content-Type (richiesta GET con `Range: bytes=0-0`, per non scaricare i video); se non capisce il tipo dà errore, altrimenti avvisi non bloccanti (non raggiungibile, tipo incoerente, video non MP4/WEBM).
- **Programmazione monitor** (`/screens/{id}`): scaletta con riordino ↑↓, durata, finestra dal/al (ora locale del server), aggiunta con un clic dalla libreria, URL del monitor con pulsanti "Apri player" e "Copia".
- **Player** (`/p/{code}`, alias `/player/{code}`): HTML+JS **senza Blazor/SignalR** (scelta deliberata, per robustezza su monitor sempre accesi). Interroga `/api/player/{code}` ogni 30 s e riparte se cambiano versione o elementi; se la rete cade continua con l'ultima scaletta; ricarica completa ogni 6 h; `object-fit: contain` su sfondo nero; dissolvenza tra immagini; video muti; un solo elemento → loop. YouTube tramite IFrame API: muto, controls=0, `pointer-events:none`, riparte da solo se va in pausa, salta il video se dà errore (3 s) o se l'API non si carica (10 s).
- **Pagina web come media** (`MediaType.PaginaWeb = 3`, URL in `MediaAsset.Url`, host in `FileName`): il player la mostra in un `<iframe sandbox="allow-scripts allow-same-origin">` per `DurationSeconds` (default 30), poi torna alla scaletta; se la pagina non carica entro 6 s la mostra comunque; quando esce la svuota (`about:blank`). Non si naviga fuori dal player, altrimenti non si potrebbe tornare indietro. Quando la si aggiunge, `SignageService.AddWebPageAsync` controlla `X-Frame-Options` e CSP `frame-ancestors` (HttpClient "framecheck", timeout 8 s) e mostra un avviso non bloccante; avvisa anche per i link http. Esempio verificato e incorporabile: `https://www.net13server.net/spinnakersrl/doc/countdown/index.html` (countdown campagna sconti).
- **Rotazione** (`Screen.Rotation`: 0/90/180/270): il player ruota lo `#stage` via CSS, per i monitor girati solo fisicamente con l'uscita video ancora orizzontale. Si imposta nella maschera del monitor.
- **Libreria media**: per ogni media mostra i monitor in cui è programmato (pulsanti che aprono la scaletta), con i filtri Tutti / In programmazione / Non usati; un media in uso mostra "In uso" al posto di Elimina.
- **Utenti e ruoli** (`Services/UserAdminService.cs`, pagina `/users`, solo Admin):
  - `Admin` gestisce tutto, compresi gli utenti; `Editor` gestisce negozi, monitor, media e scalette, ma non gli utenti. Costanti in `Seeder`: `AdminRole`, `EditorRole`, `StaffRoles` (da usare nelle pagine di contenuto), `AllRoles`.
  - L'admin crea gli utenti (email + password + ruolo), cambia il ruolo, reimposta la password, blocca/sblocca, elimina (con conferma).
  - Protezioni: non si può eliminare, bloccare o declassare se stessi; deve restare almeno un Admin attivo. Dopo un cambio di ruolo o un blocco viene aggiornato il security stamp (le sessioni aperte si adeguano alla rivalidazione, ogni 30 minuti circa).
  - **Niente registrazione libera**: eliminate `Register.razor` e `ResendEmailConfirmation.razor`; dal login tolti i link registrazione, password dimenticata e reinvio conferma (non c'è un servizio email).
  - Utente autenticato senza permesso → messaggio "Accesso negato" (in `Routes.razor`) invece del redirect al login.
  - **Esci in alto a destra**: nella barra superiore (`MainLayout`) nome utente, ruolo e pulsante "Esci" (POST a `Account/Logout`); su mobile la barra resta visibile. Nel menu laterale: "Utenti" (solo Admin) e "Profilo".
- `RequireConfirmedAccount = false`.

## Preferenze dell'utente sull'interfaccia

- Tema **LCARS (Star Trek TNG)**: sfondo nero, angolo arancio arrotondato, barra superiore a segmenti, colori arancio `#ff9900`, oro `#ffcc66`, pesca `#ffcc99`, lilla `#cc99cc`, viola `#9999ff`, azzurro `#99ccff`, rosa `#cc6666`, verde `#99cc66`; testi maiuscoli, font condensato.
- **Sempre pulsanti, mai link testuali**: navigazione con `<button @onclick="() => Nav.NavigateTo(...)">` o `NavLink` con classe `lc-btn`; azioni con `btn` a pillola e icona Bootstrap Icons.
- Mappatura classi: `btn-primary` arancio, `btn-success` azzurro, `btn-danger` rosa, `btn-secondary` lilla, `btn-link` pesca, `badge bg-dark` viola (usato per i codici monitor).
- Il codice monitor deve restare **breve e digitabile col telecomando**.

## Ambiente e database

- Macchina di sviluppo Windows 11, .NET SDK 10.0.102, SQL Server LocalDB disponibile (`(localdb)\MSSQLLocalDB`, valore di default in `appsettings.json`).
- **Database in uso: SQL Server 2016 remoto `www.net13server6.net`, database `Xsignage`** (rinominato da `XSinage`), utente `sa`. **La password NON è nel repository**: va chiesta all'utente e passata con la variabile d'ambiente `ConnectionStrings__DefaultConnection` (aggiungere `TrustServerCertificate=True;MultipleActiveResultSets=true`).
- Quel server ospita **altri database di produzione** (pranzinet, xinvoicecode, XMAG_MCP, xmagdemo): non toccarli. Mai eseguire `DELETE` o `UPDATE` senza `WHERE` sul database remoto. I dati di test vanno creati e rimossi con filtri precisi.
- Utenti: `admin@xsinage.local` (password di seed `Admin!12345`, da cambiare) e `a.betti@net13.it` (Admin, assegnato a mano).

### Avvio locale

```powershell
cd C:\Progetti\xSignage\src\XSignage.Web
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:ConnectionStrings__DefaultConnection='Server=www.net13server6.net;Database=Xsignage;User Id=sa;Password=<chiedere>;TrustServerCertificate=True;MultipleActiveResultSets=true'
dotnet run --no-launch-profile --urls http://localhost:5080
```

Per riavviare: fermare i processi `dotnet`/`XSignage.Web` con `5080` nella riga di comando, poi `dotnet build` e `dotnet run --no-build ...`.

## Pubblicazione in sottocartella

L'app funziona sia alla radice di un dominio sia in una sottocartella (es. `www.net13server6.net/xsinage/`), senza cambiare codice:
- `<base href>` in `App.razor` è calcolato da `Request.PathBase`.
- Il player riceve il prefisso (`BASE`) e lo usa per `api/player`; il manifest restituisce i media come `{PathBase}/media/...`.
- Le miniature usano `media/...` relativo (si risolve tramite `<base href>`).
- **IIS**: pubblicare come *Applicazione* (non directory virtuale): il PathBase arriva da solo.
- **Altri host o test locale**: impostare `PathBase` (es. `/xsignage`) in configurazione o con la variabile d'ambiente `PathBase`. `Program.cs` chiama `UsePathBase` e poi `UseRouting()` esplicito: serve, altrimenti il routing implicito valuta l'indirizzo con il prefisso ancora presente.
- Verificato sotto `/xsinage` (vecchio nome) (base, CSS/JS 200, redirect al login, player, manifest, file media) e alla radice.

## Pubblicazione su IIS (test online funzionante)

- URL di test: `https://www.net13server6.net/xsinage/` → cartella `C:\inetpub\wwwroot\xSinage\`, applicazione IIS `/xSinage` (il PathBase arriva da IIS).
- Publish: `dotnet publish src\XSignage.Web\XSignage.Web.csproj -c Release -o publish` (cartella `publish/` esclusa da git). La stringa di connessione sta in `publish\appsettings.Production.json`, che esiste **solo** lì: non va mai committata né sovrascritta sul server.
- **Permessi**: l'utente dell'Application Pool deve avere il permesso di Modifica su `Storage` (contiene `media` e `keys`): `icacls "<sito>\Storage" /grant "IIS AppPool\<pool>:(OI)(CI)M" /T`. Senza permesso, l'app ora parte lo stesso e la pagina Libreria media mostra l'errore (`MediaStorage.Problem`).
- Chiavi DataProtection salvate in `Storage\keys` (configurabile con `DataProtection:KeysPath`), così i login sopravvivono ai riavvii del pool.
- Quando si ripubblica, non cancellare `Storage` sul server (contiene i media e le chiavi). In alternativa spostare i media con `MediaStorage:Path`.

## Insidie già incontrate

- **Avviare in `Development`** con `dotnet run`: in Production il bundle CSS isolato (`XSignage.Web.styles.css`) dà errore 500 e la grafica sparisce. Il problema non si presenta con `dotnet publish`.
- **Codifica dei file**: non usare `Get-Content`/`Set-Content` di Windows PowerShell 5.1 per modificare file `.razor`/`.cs`, perché rovinano i caratteri UTF-8 (×, è, …, —). Usare gli strumenti Edit/Write.
- Python non è installato; gli heredoc bash lunghi con apici possono fallire: preferire Write.
- `dotnet-ef` globale è alla versione 9.0.8 (funziona, ma segnala che è più vecchio del runtime).
- `gh` non è installato. Il push via HTTPS funziona con le credenziali già salvate in Git Credential Manager.
- SQL Server 2016: `STRING_AGG` non è disponibile.
- Il nuovo ruolo diventa attivo solo dopo logout e nuovo login.
- Commit: messaggio da file (`git commit -F <file>`); l'here-string passato su stdin non ha funzionato.

## Da fare / proposte aperte

1. **Pubblicazione online** con dominio e HTTPS (IIS con Hosting Bundle .NET 10, oppure cloud): senza, i monitor dei negozi non raggiungono il player. Host non ancora scelto.
2. **Utente SQL dedicato** al posto di `sa`, con permessi solo su `Xsignage`; consigliato cambiare la password di `sa` (è stata condivisa in chat).
3. Cambiare la password admin di seed. (`ExternalLogin.razor` può ancora creare utenti, ma non ci sono provider esterni configurati.)
4. **Scalette condivise** assegnabili a più monitor (es. tutti i verticali).
5. ~~Ruolo "grafico"~~ → fatto come ruolo `Editor` (può comunque gestire negozi e monitor).
6. Opzionale: ritaglio del video YouTube per nascondere titolo e logo; anteprima del player nella pagina del monitor.
7. Nessun test automatico presente.
