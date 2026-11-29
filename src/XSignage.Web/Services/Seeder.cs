using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XSignage.Web.Data;

namespace XSignage.Web.Services;

public static class Seeder
{
    /// <summary>Gestisce tutto, compresi gli utenti.</summary>
    public const string AdminRole = "Admin";
    /// <summary>Gestisce negozi, monitor, media e scalette, ma non gli utenti.</summary>
    public const string EditorRole = "Editor";
    /// <summary>Ruoli che possono usare l'area di gestione contenuti.</summary>
    public const string StaffRoles = AdminRole + "," + EditorRole;
    public static readonly string[] AllRoles = [AdminRole, EditorRole];

    public static async Task RunAsync(IServiceProvider services, IConfiguration cfg)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in AllRoles)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var email = cfg["Seed:AdminEmail"] ?? "admin@xsinage.local";
        var password = cfg["Seed:AdminPassword"] ?? "Admin!12345";
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            var r = await users.CreateAsync(user, password);
            if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Description)));
        }
        if (!await users.IsInRoleAsync(user, AdminRole)) await users.AddToRoleAsync(user, AdminRole);
    }
}
