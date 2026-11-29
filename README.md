# xSignage

Digital signage per boutique: un'area amministrativa web per gestire negozi, monitor (verticali/orizzontali) e scalette di immagini, video e YouTube; ogni monitor apre una pagina player.

**Stack:** Blazor (.NET 10, Interactive Server) · EF Core · SQL Server · Bootstrap (tema LCARS)

## Avvio

```powershell
cd src/XSignage.Web
$env:ConnectionStrings__DefaultConnection = "Server=...;Database=XSinage;User Id=...;Password=...;TrustServerCertificate=True"
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run
```

Al primo avvio il database viene migrato e viene creato l'utente amministratore definito in `Seed:AdminEmail` / `Seed:AdminPassword` (cambiare la password predefinita).

## Configurazione

| Chiave | Descrizione |
|---|---|
| `ConnectionStrings:DefaultConnection` | Database SQL Server (non salvare credenziali nel repository: usare variabili d'ambiente o user-secrets) |
| `MediaStorage:Path` | Cartella dei file caricati (default `Storage/media`) |
| `Seed:AdminEmail`, `Seed:AdminPassword` | Utente amministratore iniziale |

## Player

Ogni monitor ha un codice breve (es. `101_1`). Sul monitor aprire `https://<dominio>/p/<codice>` a schermo intero (es. Chrome `--kiosk --autoplay-policy=no-user-gesture-required`). Il player controlla le modifiche ogni 30 secondi e continua con l'ultima scaletta se la rete cade.
