using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XSinage.Web.Data;

namespace XSinage.Web.Services;

public static class Seeder
{
    public const string AdminRole = "Admin";

    public static async Task RunAsync(IServiceProvider services, IConfiguration cfg)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync(AdminRole)) await roles.CreateAsync(new IdentityRole(AdminRole));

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
