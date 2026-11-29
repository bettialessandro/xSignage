using System.ComponentModel.DataAnnotations;

namespace XSignage.Web.Data;

public enum Orientation { Verticale = 0, Orizzontale = 1 }
public enum MediaType { Immagine = 0, Video = 1, YouTube = 2, PaginaWeb = 3 }

/// <summary>Boutique / punto vendita.</summary>
public class Store
{
    public int Id { get; set; }
    [Required, MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(200)] public string? Address { get; set; }
    [MaxLength(100)] public string? City { get; set; }
    public List<Screen> Screens { get; set; } = [];
}

/// <summary>Monitor fisico. Il player lo identifica tramite <see cref="Code"/> nell'URL.</summary>
public class Screen
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public Store? Store { get; set; }
    [Required, MaxLength(100)] public string Name { get; set; } = "";
    /// <summary>Codice breve scelto dall'amministratore (es. 101_1), usato nell'URL del player.</summary>
    [Required(ErrorMessage = "Il codice è obbligatorio")]
    [MaxLength(40)]
    [RegularExpression(@"^[A-Za-z0-9_\-]+$", ErrorMessage = "Il codice può contenere solo lettere, numeri, _ e -")]
    public string Code { get; set; } = "";
    public Orientation Orientation { get; set; } = Orientation.Verticale;
    public int DiagonalInches { get; set; } = 85;
    public int ResolutionWidth { get; set; } = 1080;
    public int ResolutionHeight { get; set; } = 1920;
    /// <summary>Rotazione in gradi (0, 90, 180, 270) applicata dal player, per monitor girati solo fisicamente.</summary>
    public int Rotation { get; set; }
    public DateTime? LastSeenUtc { get; set; }
    /// <summary>Incrementato a ogni modifica della programmazione: i player si ricaricano quando cambia.</summary>
    public int Version { get; set; } = 1;
    public List<PlaylistItem> Items { get; set; } = [];

    public bool IsOnline => LastSeenUtc is { } t && DateTime.UtcNow - t < TimeSpan.FromMinutes(2);
}

/// <summary>Immagine o video caricato nella libreria multimediale.</summary>
public class MediaAsset
{
    public int Id { get; set; }
    [Required, MaxLength(150)] public string Title { get; set; } = "";
    public MediaType Type { get; set; }
    /// <summary>Nome file su disco (GUID + estensione); per i media YouTube contiene l'ID del video.</summary>
    [Required, MaxLength(100)] public string FileName { get; set; } = "";
    [MaxLength(100)] public string ContentType { get; set; } = "";
    /// <summary>Indirizzo della pagina per i media di tipo PaginaWeb.</summary>
    [MaxLength(2000)] public string? Url { get; set; }
    public long SizeBytes { get; set; }
    public DateTime UploadedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Elemento della scaletta di uno schermo: ordine, durata (solo immagini) e finestra di validità opzionale.</summary>
public class PlaylistItem
{
    public int Id { get; set; }
    public int ScreenId { get; set; }
    public Screen? Screen { get; set; }
    public int MediaAssetId { get; set; }
    public MediaAsset? MediaAsset { get; set; }
    public int Position { get; set; }
    /// <summary>Secondi di visualizzazione per le immagini; per i video si usa la durata del filmato.</summary>
    public int DurationSeconds { get; set; } = 10;
    public DateTime? ValidFromUtc { get; set; }
    public DateTime? ValidToUtc { get; set; }
}
