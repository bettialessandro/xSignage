using Microsoft.EntityFrameworkCore;
using XSignage.Web.Data;

namespace XSignage.Web.Services;

public record MediaUsage(int ScreenId, string StoreName, string ScreenName, string Code);

public class SignageService(IDbContextFactory<ApplicationDbContext> factory, MediaStorage storage, IHttpClientFactory http)
{
    // ---------- Negozi ----------
    public async Task<List<Store>> GetStoresAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Stores.Include(s => s.Screens).ThenInclude(x => x.Items).OrderBy(s => s.Name).ToListAsync();
    }

    public async Task SaveStoreAsync(Store s)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (s.Id == 0) db.Stores.Add(new Store { Name = s.Name, Address = s.Address, City = s.City });
        else db.Stores.Update(new Store { Id = s.Id, Name = s.Name, Address = s.Address, City = s.City });
        await db.SaveChangesAsync();
    }

    public async Task DeleteStoreAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Stores.Where(s => s.Id == id).ExecuteDeleteAsync(); // cascade su schermi e scalette
    }

    // ---------- Schermi ----------
    public async Task<Screen?> GetScreenAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Screens.Include(s => s.Store)
            .Include(s => s.Items.OrderBy(i => i.Position)).ThenInclude(i => i.MediaAsset)
            .FirstOrDefaultAsync(s => s.Id == id);
    }

    public async Task SaveScreenAsync(Screen s)
    {
        await using var db = await factory.CreateDbContextAsync();
        s.Code = (s.Code ?? "").Trim();
        if (await db.Screens.AnyAsync(x => x.Code == s.Code && x.Id != s.Id))
            throw new InvalidOperationException($"Il codice '{s.Code}' è già usato da un altro monitor.");
        if (s.Rotation is not (0 or 90 or 180 or 270)) throw new InvalidOperationException("Rotazione non valida.");
        if (s.Id == 0)
        {
            db.Screens.Add(new Screen
            {
                StoreId = s.StoreId, Code = s.Code, Name = s.Name, Rotation = s.Rotation, Orientation = s.Orientation, DiagonalInches = s.DiagonalInches,
                ResolutionWidth = s.ResolutionWidth, ResolutionHeight = s.ResolutionHeight
            });
        }
        else
        {
            var e = await db.Screens.FindAsync(s.Id) ?? throw new InvalidOperationException("Schermo non trovato");
            e.Code = s.Code; e.Name = s.Name; e.Rotation = s.Rotation; e.Orientation = s.Orientation; e.DiagonalInches = s.DiagonalInches;
            e.ResolutionWidth = s.ResolutionWidth; e.ResolutionHeight = s.ResolutionHeight; e.Version++;
        }
        await db.SaveChangesAsync();
    }

    public async Task DeleteScreenAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Screens.Where(s => s.Id == id).ExecuteDeleteAsync();
    }

    // ---------- Libreria media ----------
    public async Task<List<MediaAsset>> GetMediaAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.MediaAssets.OrderByDescending(m => m.UploadedUtc).ToListAsync();
    }

    /// <summary>Per ogni media, i monitor nella cui scaletta compare (una voce per monitor).</summary>
    public async Task<Dictionary<int, List<MediaUsage>>> GetMediaUsageAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.PlaylistItems
            .Select(p => new { p.MediaAssetId, p.ScreenId, Store = p.Screen!.Store!.Name, p.Screen.Name, p.Screen.Code })
            .Distinct()
            .ToListAsync();
        return rows
            .GroupBy(r => r.MediaAssetId)
            .ToDictionary(g => g.Key, g => g
                .Select(r => new MediaUsage(r.ScreenId, r.Store, r.Name, r.Code))
                .OrderBy(u => u.StoreName).ThenBy(u => u.ScreenName)
                .ToList());
    }

    public async Task<MediaAsset> AddMediaAsync(string title, string originalName, string contentType, Stream content, long maxBytes)
    {
        var ext = Path.GetExtension(originalName).ToLowerInvariant();
        var type = ext switch
        {
            ".jpg" or ".jpeg" or ".png" or ".webp" or ".avif" or ".gif" => MediaType.Immagine,
            ".mp4" or ".webm" => MediaType.Video,
            _ => throw new InvalidOperationException("Formato non supportato (usa JPG, PNG, WEBP, GIF, MP4, WEBM).")
        };
        storage.EnsureAvailable();
        var fileName = Guid.NewGuid().ToString("N") + ext;
        await using (var fs = File.Create(storage.PathOf(fileName)))
            await content.CopyToAsync(fs);

        var asset = new MediaAsset
        {
            Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(originalName) : title,
            Type = type, FileName = fileName, ContentType = contentType, SizeBytes = new FileInfo(storage.PathOf(fileName)).Length
        };
        await using var db = await factory.CreateDbContextAsync();
        db.MediaAssets.Add(asset);
        await db.SaveChangesAsync();
        return asset;
    }

    public async Task<MediaAsset> AddYouTubeAsync(string title, string url)
    {
        var id = ParseYouTubeId(url) ?? throw new InvalidOperationException("Link YouTube non valido.");
        var asset = new MediaAsset
        {
            Title = string.IsNullOrWhiteSpace(title) ? $"YouTube {id}" : title.Trim(),
            Type = MediaType.YouTube, FileName = id, ContentType = "youtube"
        };
        await using var db = await factory.CreateDbContextAsync();
        db.MediaAssets.Add(asset);
        await db.SaveChangesAsync();
        return asset;
    }

    /// <summary>
    /// Aggiunge una pagina web. Restituisce un avviso (non bloccante) se il sito sembra vietare
    /// di essere mostrato dentro un'altra pagina (X-Frame-Options / CSP frame-ancestors).
    /// </summary>
    public async Task<string?> AddWebPageAsync(string title, string url)
    {
        url = url.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp))
            throw new InvalidOperationException("Indirizzo non valido: deve iniziare con https:// (o http://).");

        var asset = new MediaAsset
        {
            Title = string.IsNullOrWhiteSpace(title) ? u.Host : title.Trim(),
            Type = MediaType.PaginaWeb, FileName = u.Host.Length > 100 ? u.Host[..100] : u.Host,
            ContentType = "text/html", Url = u.ToString()
        };
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.MediaAssets.Add(asset);
            await db.SaveChangesAsync();
        }

        var warnings = new List<string>();
        if (u.Scheme == Uri.UriSchemeHttp)
            warnings.Add("Il link è http: se il sito xSignage è pubblicato in https, il browser del monitor lo bloccherà. Usa https:// se possibile.");
        var framing = await CheckFramingAsync(u);
        if (framing is not null) warnings.Add(framing);
        return warnings.Count == 0 ? null : string.Join(" ", warnings);
    }

    private async Task<string?> CheckFramingAsync(Uri u)
    {
        try
        {
            using var client = http.CreateClient("framecheck");
            using var resp = await client.GetAsync(u, HttpCompletionOption.ResponseHeadersRead);
            if (resp.Headers.TryGetValues("X-Frame-Options", out var xfo))
            {
                var v = string.Join(",", xfo).ToUpperInvariant();
                if (v.Contains("DENY") || v.Contains("SAMEORIGIN"))
                    return $"Attenzione: il sito {u.Host} vieta di essere mostrato dentro altre pagine (X-Frame-Options: {v}). Sul monitor apparirà vuoto o con un errore.";
            }
            if (resp.Headers.TryGetValues("Content-Security-Policy", out var csp))
            {
                var fa = string.Join(";", csp).Split(';').Select(p => p.Trim())
                    .FirstOrDefault(p => p.StartsWith("frame-ancestors", StringComparison.OrdinalIgnoreCase));
                if (fa is not null && !fa.Contains('*'))
                    return $"Attenzione: il sito {u.Host} limita dove può essere mostrato ({fa}). Sul monitor potrebbe apparire vuoto.";
            }
            if (!resp.IsSuccessStatusCode)
                return $"Attenzione: il sito ha risposto con errore {(int)resp.StatusCode}.";
            return null;
        }
        catch (Exception)
        {
            return $"Non è stato possibile raggiungere {u.Host} per verificarlo: controlla l'indirizzo.";
        }
    }

    /// <summary>Estrae l'ID da link watch, youtu.be, shorts, embed o live; accetta anche l'ID nudo.</summary>
    public static string? ParseYouTubeId(string? input)
    {
        input = input?.Trim();
        if (string.IsNullOrEmpty(input)) return null;
        var idRx = new System.Text.RegularExpressions.Regex("^[A-Za-z0-9_-]{11}$");
        if (idRx.IsMatch(input)) return input;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var u)) return null;
        var host = u.Host.ToLowerInvariant();
        string? id = null;
        if (host == "youtu.be") id = u.AbsolutePath.Trim('/').Split('/')[0];
        else if (host.EndsWith("youtube.com") || host.EndsWith("youtube-nocookie.com"))
        {
            id = System.Web.HttpUtility.ParseQueryString(u.Query)["v"];
            if (id is null)
            {
                var seg = u.AbsolutePath.Trim('/').Split('/');
                if (seg.Length >= 2 && (seg[0] is "shorts" or "embed" or "live" or "v")) id = seg[1];
            }
        }
        return id is not null && idRx.IsMatch(id) ? id : null;
    }

    /// <summary>Elimina il media se non è usato da nessuna scaletta. Restituisce false se in uso.</summary>
    public async Task<bool> DeleteMediaAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await db.PlaylistItems.AnyAsync(p => p.MediaAssetId == id)) return false;
        var m = await db.MediaAssets.FindAsync(id);
        if (m is null) return true;
        db.MediaAssets.Remove(m);
        await db.SaveChangesAsync();
        if (m.Type is MediaType.Immagine or MediaType.Video) storage.Delete(m.FileName);
        return true;
    }

    // ---------- Scaletta ----------
    public async Task AddItemAsync(int screenId, int mediaId, int duration)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pos = (await db.PlaylistItems.Where(p => p.ScreenId == screenId).MaxAsync(p => (int?)p.Position) ?? 0) + 1;
        db.PlaylistItems.Add(new PlaylistItem { ScreenId = screenId, MediaAssetId = mediaId, Position = pos, DurationSeconds = duration });
        await BumpAsync(db, screenId);
    }

    public async Task UpdateItemAsync(PlaylistItem item)
    {
        await using var db = await factory.CreateDbContextAsync();
        var e = await db.PlaylistItems.FindAsync(item.Id);
        if (e is null) return;
        e.DurationSeconds = Math.Clamp(item.DurationSeconds, 1, 3600);
        e.ValidFromUtc = item.ValidFromUtc; e.ValidToUtc = item.ValidToUtc;
        await BumpAsync(db, e.ScreenId);
    }

    public async Task RemoveItemAsync(int itemId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var e = await db.PlaylistItems.FindAsync(itemId);
        if (e is null) return;
        db.PlaylistItems.Remove(e);
        await BumpAsync(db, e.ScreenId);
    }

    /// <summary>Sposta di una posizione (direction = -1 su, +1 giù).</summary>
    public async Task MoveItemAsync(int itemId, int direction)
    {
        await using var db = await factory.CreateDbContextAsync();
        var e = await db.PlaylistItems.FindAsync(itemId);
        if (e is null) return;
        var list = await db.PlaylistItems.Where(p => p.ScreenId == e.ScreenId).OrderBy(p => p.Position).ThenBy(p => p.Id).ToListAsync();
        var i = list.FindIndex(p => p.Id == itemId);
        var j = i + direction;
        if (j < 0 || j >= list.Count) return;
        (list[i], list[j]) = (list[j], list[i]);
        for (var k = 0; k < list.Count; k++) list[k].Position = k + 1;
        await BumpAsync(db, e.ScreenId);
    }

    private static async Task BumpAsync(ApplicationDbContext db, int screenId)
    {
        var s = await db.Screens.FindAsync(screenId);
        if (s is not null) s.Version++;
        await db.SaveChangesAsync();
    }
}
