using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;

namespace XSignage.Web.Services;

/// <summary>
/// Caricamento dei file della libreria media via HTTP in streaming (fino a 4 GB per i video).
/// Non passa da SignalR/InputFile: per file così grandi sarebbe lento e una disconnessione del circuito farebbe perdere tutto.
/// Il browser invia il file "nudo" come corpo della richiesta; il nome arriva nella query string.
/// </summary>
public static class UploadEndpoints
{
    /// <summary>Header obbligatorio: obbliga i browser di altri siti a una preflight CORS (che fallisce), quindi niente CSRF.</summary>
    public const string MarkerHeader = "X-XSignage-Upload";

    public static void MapUploadEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/media/upload", async (HttpContext ctx, SignageService svc, MediaStorage storage, ILoggerFactory lf) =>
        {
            if (!ctx.Request.Headers.ContainsKey(MarkerHeader))
                return Results.BadRequest(new { error = "Richiesta non valida." });

            var name = Path.GetFileName(ctx.Request.Query["name"].ToString());
            if (string.IsNullOrWhiteSpace(name)) return Results.BadRequest(new { error = "Nome del file mancante." });
            var type = SignageService.TypeFromFileName(name);
            if (type is null) return Results.BadRequest(new { error = $"{name}: formato non supportato (usa JPG, PNG, WEBP, AVIF, GIF, MP4, WEBM)." });
            if (!storage.IsAvailable) return Results.Problem(storage.Problem, statusCode: 500);

            var max = SignageService.MaxBytesFor(type.Value);
            if (ctx.Request.ContentLength is { } len && len > max)
                return Results.Json(new { error = $"{name}: file troppo grande, il massimo è {SignageService.FormatSize(max)}." }, statusCode: 413);

            // Alza il limite del corpo della richiesta solo per questa chiamata (Kestrel e IIS in-process: default 30 MB).
            var sizeFeature = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (sizeFeature is { IsReadOnly: false }) sizeFeature.MaxRequestBodySize = max + 1;

            try
            {
                var asset = await svc.AddMediaAsync("", name, ctx.Request.ContentType ?? "", ctx.Request.Body, ctx.RequestAborted);
                return Results.Json(new { id = asset.Id, title = asset.Title });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = $"{name}: {ex.Message}" });
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return Results.Json(new { error = $"{name}: file troppo grande, il massimo è {SignageService.FormatSize(max)}." }, statusCode: 413);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or BadHttpRequestException)
            {
                lf.CreateLogger("Upload").LogWarning(ex, "Upload interrotto: {Name}", name);
                return Results.Json(new { error = $"{name}: caricamento interrotto." }, statusCode: 400);
            }
        })
        .RequireAuthorization(new AuthorizeAttribute { Roles = Seeder.StaffRoles })
        .DisableAntiforgery();
    }
}
