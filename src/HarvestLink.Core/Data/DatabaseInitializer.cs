using HarvestLink.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Core.Data;

/// <summary>
/// Creates or upgrades the database at startup. Never deletes or resets operational data.
/// </summary>
public class DatabaseInitializer
{
    private readonly IDbContextFactory<HarvestLinkDbContext> _factory;
    public DatabaseInitializer(IDbContextFactory<HarvestLinkDbContext> factory) => _factory = factory;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        if (db.Database.GetMigrations().Any())
            await db.Database.MigrateAsync(ct);   // normal path: EF Core migrations
        else
            await db.Database.EnsureCreatedAsync(ct); // fallback until "InitialCreate" migration is generated

        if (!await db.Users.AnyAsync(u => u.Role == UserRole.Verifier, ct))
        {
            db.Users.Add(new User
            {
                Name = "Verifier",
                Role = UserRole.Verifier,
                BusinessName = "Account Verification",
                Location = "Malaybalay City",
                IsVerified = true,
                VerificationStatus = AccountVerificationStatus.Verified
            });
            await db.SaveChangesAsync(ct);
        }
    }
}
