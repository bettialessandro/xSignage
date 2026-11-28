namespace XSinage.Web.Services;

/// <summary>Cartella su disco dove vengono salvati i file caricati (configurabile con "MediaStorage:Path").</summary>
public class MediaStorage
{
    public string Root { get; }

    public MediaStorage(IConfiguration cfg, IWebHostEnvironment env)
    {
        var path = cfg["MediaStorage:Path"];
        Root = Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? Path.Combine(env.ContentRootPath, "Storage", "media") : path);
        Directory.CreateDirectory(Root);
    }

    public string PathOf(string fileName) => Path.Combine(Root, Path.GetFileName(fileName));

    public void Delete(string fileName)
    {
        var p = PathOf(fileName);
        if (File.Exists(p)) File.Delete(p);
    }
}
