using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using XSignage.Web.Components;
using XSignage.Web.Components.Account;
using XSignage.Web.Data;
using XSignage.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
// Factory per i componenti Blazor (contesti di breve durata) + contesto scoped per Identity.
builder.Services.AddDbContextFactory<ApplicationDbContext>(o => o.UseSqlServer(connectionString), ServiceLifetime.Scoped);
builder.Services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContext());
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();
builder.Services.AddScoped<SignageService>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddHttpClient("framecheck", c =>
{
    c.Timeout = TimeSpan.FromSeconds(8);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; xSignage-LinkCheck/1.0)");
});
builder.Services.AddSingleton<MediaStorage>();

// Chiavi di cifratura (cookie di login, antiforgery) salvate su disco: senza, su IIS senza profilo utente
// restano in memoria e a ogni riavvio del pool tutti vengono disconnessi.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
keysPath = Path.GetFullPath(string.IsNullOrWhiteSpace(keysPath)
    ? Path.Combine(builder.Environment.ContentRootPath, "Storage", "keys") : keysPath);
try
{
    Directory.CreateDirectory(keysPath);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
        .SetApplicationName("xSignage");
}
catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
{
    // Cartella non scrivibile: si prosegue con le chiavi predefinite (il sito funziona, ma i login non sopravvivono ai riavvii).
    Console.Error.WriteLine($"ATTENZIONE: impossibile usare '{keysPath}' per le chiavi di DataProtection: {ex.Message}");
}

var app = builder.Build();

// Pubblicazione in sottocartella (es. /xsignage). Su IIS, come "applicazione", il percorso base arriva
// automaticamente; per altri host (nginx, Kestrel diretto, test locale) impostare "PathBase" in configurazione.
var pathBase = app.Configuration["PathBase"];
if (!string.IsNullOrWhiteSpace(pathBase))
    app.UsePathBase("/" + pathBase.Trim('/'));
// Routing esplicito dopo UsePathBase, così le rotte vengono valutate senza il prefisso.
app.UseRouting();

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

// Migrazioni automatiche + utente amministratore iniziale.
await Seeder.RunAsync(app.Services, app.Configuration);

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();

// File multimediali serviti con supporto Range (necessario per i video).
var storage = app.Services.GetRequiredService<MediaStorage>();
if (Directory.Exists(storage.Root))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(storage.Root),
        RequestPath = "/media",
        OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable"
    });
}

app.MapPlayerEndpoints();
app.MapUploadEndpoints();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapAdditionalIdentityEndpoints();

app.Run();
