namespace XSignage.Web.Services;

/// <summary>Cartella su disco dove vengono salvati i file caricati (configurabile con "MediaStorage:Path").</summary>
public class MediaStorage
{
    public string Root { get; }

    /// <summary>Messaggio d'errore se la cartella non è utilizzabile (es. permessi mancanti); null se è tutto a posto.</summary>
    public string? Problem { get; }

    public bool IsAvailable => Problem is null;

    public MediaStorage(IConfiguration cfg, IWebHostEnvironment env, ILogger<MediaStorage> log)
    {
        var path = cfg["MediaStorage:Path"];
        Root = Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? Path.Combine(env.ContentRootPath, "Storage", "media") : path);
        try
        {
            Directory.CreateDirectory(Root);
            // Verifica reale della scrittura: creare la cartella non basta a garantire di poterci scrivere file.
            var probe = Path.Combine(Root, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Non blocca l'avvio del sito: l'amministrazione resta accessibile e mostra il problema.
            Problem = $"La cartella dei media '{Root}' non è scrivibile: dai il permesso di Modifica all'utente dell'Application Pool. ({ex.Message})";
            log.LogError(ex, "Cartella media non scrivibile: {Root}", Root);
        }
    }

    public string PathOf(string fileName) => Path.Combine(Root, Path.GetFileName(fileName));

    public void EnsureAvailable()
    {
        if (Problem is not null) throw new InvalidOperationException(Problem);
    }

    public void Delete(string fileName)
    {
        var p = PathOf(fileName);
        if (File.Exists(p)) File.Delete(p);
    }
}
