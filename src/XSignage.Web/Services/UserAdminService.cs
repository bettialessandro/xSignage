using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XSignage.Web.Data;

namespace XSignage.Web.Services;

public record UserRow(string Id, string Email, string? Role, bool IsLockedOut);

/// <summary>
/// Gestione utenti riservata all'amministratore. Ogni operazione usa uno scope DI dedicato,
/// così UserManager e DbContext non restano aperti per tutta la durata del circuito Blazor.
/// </summary>
public class UserAdminService(IServiceScopeFactory scopes)
{
    public async Task<List<UserRow>> ListAsync()
    {
        using var scope = scopes.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var list = await users.Users.OrderBy(u => u.Email).ToListAsync();
        var rows = new List<UserRow>();
        foreach (var u in list)
        {
            var roles = await users.GetRolesAsync(u);
            var locked = u.LockoutEnd is { } end && end > DateTimeOffset.UtcNow;
            rows.Add(new UserRow(u.Id, u.Email ?? u.UserName ?? "", roles.FirstOrDefault(), locked));
        }
        return rows;
    }

    public async Task CreateAsync(string email, string password, string role)
    {
        EnsureRole(role);
        email = email.Trim();
        using var scope = scopes.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.FindByEmailAsync(email) is not null)
            throw new InvalidOperationException($"Esiste già un utente {email}.");

        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        Check(await users.CreateAsync(user, password));
        Check(await users.AddToRoleAsync(user, role));
    }

    public async Task SetRoleAsync(string userId, string role, string currentUserId)
    {
        EnsureRole(role);
        using var scope = scopes.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId) ?? throw new InvalidOperationException("Utente non trovato.");
        var current = await users.GetRolesAsync(user);
        if (current.Contains(Seeder.AdminRole) && role != Seeder.AdminRole)
        {
            if (userId == currentUserId) throw new InvalidOperationException("Non puoi togliere a te stesso il ruolo di amministratore.");
            await EnsureNotLastAdminAsync(users);
        }
        if (current.Count > 0) Check(await users.RemoveFromRolesAsync(user, current));
        Check(await users.AddToRoleAsync(user, role));
        // Invalida le sessioni aperte, così il nuovo ruolo vale subito alla prossima verifica.
        await users.UpdateSecurityStampAsync(user);
    }

    public async Task ResetPasswordAsync(string userId, string newPassword)
    {
        using var scope = scopes.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId) ?? throw new InvalidOperationException("Utente non trovato.");
        var token = await users.GeneratePasswordResetTokenAsync(user);
        Check(await users.ResetPasswordAsync(user, token, newPassword));
        await users.SetLockoutEndDateAsync(user, null);
    }

    public async Task SetLockedAsync(string userId, bool locked, string currentUserId)
    {
        if (locked && userId == currentUserId) throw new InvalidOperationException("Non puoi bloccare te stesso.");
        using var scope = scopes.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId) ?? throw new InvalidOperationException("Utente non trovato.");
        if (locked && await users.IsInRoleAsync(user, Seeder.AdminRole)) await EnsureNotLastAdminAsync(users);
        await users.SetLockoutEnabledAsync(user, true);
        Check(await users.SetLockoutEndDateAsync(user, locked ? DateTimeOffset.MaxValue : null));
        await users.UpdateSecurityStampAsync(user);
    }

    public async Task DeleteAsync(string userId, string currentUserId)
    {
        if (userId == currentUserId) throw new InvalidOperationException("Non puoi eliminare il tuo stesso utente.");
        using var scope = scopes.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId) ?? throw new InvalidOperationException("Utente non trovato.");
        if (await users.IsInRoleAsync(user, Seeder.AdminRole)) await EnsureNotLastAdminAsync(users);
        Check(await users.DeleteAsync(user));
    }

    private static async Task EnsureNotLastAdminAsync(UserManager<ApplicationUser> users)
    {
        var now = DateTimeOffset.UtcNow;
        var activeAdmins = (await users.GetUsersInRoleAsync(Seeder.AdminRole))
            .Count(u => u.LockoutEnd is null || u.LockoutEnd <= now);
        if (activeAdmins <= 1) throw new InvalidOperationException("Deve restare almeno un amministratore attivo.");
    }

    private static void EnsureRole(string role)
    {
        if (!Seeder.AllRoles.Contains(role)) throw new InvalidOperationException("Ruolo non valido.");
    }

    private static void Check(IdentityResult r)
    {
        if (!r.Succeeded) throw new InvalidOperationException(string.Join(" ", r.Errors.Select(e => Translate(e))));
    }

    private static string Translate(IdentityError e) => e.Code switch
    {
        "PasswordTooShort" => "La password è troppo corta (minimo 6 caratteri).",
        "PasswordRequiresDigit" => "La password deve contenere almeno un numero.",
        "PasswordRequiresUpper" => "La password deve contenere almeno una lettera maiuscola.",
        "PasswordRequiresLower" => "La password deve contenere almeno una lettera minuscola.",
        "PasswordRequiresNonAlphanumeric" => "La password deve contenere almeno un simbolo (es. ! ? @).",
        "DuplicateUserName" or "DuplicateEmail" => "Esiste già un utente con questa email.",
        "InvalidEmail" or "InvalidUserName" => "Email non valida.",
        _ => e.Description
    };
}
