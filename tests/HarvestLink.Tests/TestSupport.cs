global using Xunit;
using HarvestLink.Core.Data;
using HarvestLink.Core.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Tests;

public class FixedClock : IClock
{
    public DateTime Today { get; } = new(2026, 12, 11);
    public DateTime Now => Today.AddHours(9);
}

public class ThrowingFault : IWriteFault
{
    public void BeforeCommit() => throw new InvalidOperationException("Simulated write failure");
}

public class SwitchableFault : IWriteFault
{
    public bool Fail { get; set; }
    public void BeforeCommit() { if (Fail) throw new InvalidOperationException("Simulated write failure"); }
}

public class TestFactory : IDbContextFactory<HarvestLinkDbContext>
{
    private readonly DbContextOptions<HarvestLinkDbContext> _options;
    public TestFactory(DbContextOptions<HarvestLinkDbContext> options) => _options = options;
    public HarvestLinkDbContext CreateDbContext() => new(_options);
}

/// <summary>Disposable, isolated SQLite database per test (real constraints and real transactions).</summary>
public sealed class TestDb : IDisposable
{
    public const int GrowerMaria = 1, GrowerPedro = 2, BuyerLourdes = 3, BuyerRamon = 4, Verifier = 5;

    private readonly SqliteConnection _connection;
    public TestFactory Factory { get; }
    public FixedClock Clock { get; } = new();
    public SwitchableFault Fault { get; } = new();

    public TestDb()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<HarvestLinkDbContext>().UseSqlite(_connection).Options;
        Factory = new TestFactory(options);
        using var db = Factory.CreateDbContext();
        db.Database.EnsureCreated();
        if (!db.Users.Any(u => u.Role == HarvestLink.Core.Models.UserRole.Verifier))
        {
            db.Users.Add(new HarvestLink.Core.Models.User
            {
                Name = "Verifier",
                Role = HarvestLink.Core.Models.UserRole.Verifier,
                BusinessName = "Account Verification",
                Location = "Malaybalay City",
                IsVerified = true,
                VerificationStatus = HarvestLink.Core.Models.AccountVerificationStatus.Verified
            });
            db.SaveChanges();
        }
    }

    public ListingService Listings() => new(Factory, Clock);
    public OrderService Orders() => new(Factory, Clock, Fault);

    public async Task<int> SeedListingAsync(double kg = 100, double price = 40, int grower = GrowerMaria)
    {
        var r = await Listings().CreateAsync(new CreateListingRequest(grower, kg, "Grade A", Clock.Today.AddDays(5), price));
        Assert.True(r.Success, r.Message);
        return r.Id!.Value;
    }

    public PlaceOrderRequest Order(int listingId, double kg, double price = 40, int buyer = BuyerLourdes) =>
        new(listingId, buyer, kg, price, Clock.Today.AddDays(6), "Cash on delivery", "Firm, red");

    public void Dispose() => _connection.Dispose();
}
