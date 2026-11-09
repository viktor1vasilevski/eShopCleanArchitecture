using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.Infrastructure.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Seed;

/// <summary>
/// Seeds the roles and the first admin user. Idempotent: safe to run on every startup.
/// The admin's e-mail and password come only from configuration – there is no default password.
/// </summary>
public sealed partial class IdentitySeeder(
    RoleManager<IdentityRole> roleManager,
    UserManager<AppUser> userManager,
    IOptions<AdminSeedOptions> adminOptions,
    TimeProvider timeProvider,
    ILogger<IdentitySeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync(cancellationToken);
        await SeedAdminAsync(cancellationToken);
    }

    private async Task SeedRolesAsync(CancellationToken cancellationToken)
    {
        foreach (var role in Roles.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await roleManager.RoleExistsAsync(role))
                continue;

            var result = await roleManager.CreateAsync(new IdentityRole(role));
            if (!result.Succeeded)
                throw new InvalidOperationException($"Could not create role '{role}': {Describe(result)}");

            LogRoleCreated(role);
        }
    }

    private async Task SeedAdminAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var existingAdmins = await userManager.GetUsersInRoleAsync(Roles.Admin);
        if (existingAdmins.Count > 0)
        {
            LogAdminExists();
            return;
        }

        var email = adminOptions.Value.Email?.Trim();
        var password = adminOptions.Value.Password;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            LogAdminConfigMissing(AdminSeedOptions.SectionName);
            return;
        }

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            // Never promote or modify an existing account automatically.
            LogEmailTaken();
            return;
        }

        var admin = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            RegisteredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
        };
        var created = await userManager.CreateAsync(admin, password);
        if (!created.Succeeded)
        {
            // E.g. the configured password does not meet the password policy.
            LogAdminCreateFailed(Describe(created));
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var addedToRole = await userManager.AddToRoleAsync(admin, Roles.Admin);
        if (!addedToRole.Succeeded)
            throw new InvalidOperationException($"Could not add the admin user to the role: {Describe(addedToRole)}");

        LogAdminCreated();
    }

    private static string Describe(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));

    // The admin's e-mail is personal data, so it is not written to the logs.
    [LoggerMessage(Level = LogLevel.Information, Message = "Created role {Role}.")]
    private partial void LogRoleCreated(string role);

    [LoggerMessage(Level = LogLevel.Information, Message = "An admin user already exists; skipping admin seeding.")]
    private partial void LogAdminExists();

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Admin seeding skipped: {Section}:Email and/or {Section}:Password is not configured (see README).")]
    private partial void LogAdminConfigMissing(string section);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Admin seeding skipped: a non-admin user with the configured e-mail already exists and was not modified.")]
    private partial void LogEmailTaken();

    [LoggerMessage(Level = LogLevel.Error, Message = "Admin seeding failed: {Errors}")]
    private partial void LogAdminCreateFailed(string errors);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded the admin user.")]
    private partial void LogAdminCreated();
}
