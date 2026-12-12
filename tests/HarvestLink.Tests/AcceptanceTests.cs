using HarvestLink.Core.Data;
using HarvestLink.Core.Models;
using HarvestLink.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Tests;

// Maps to the acceptance scenarios AS-1 .. AS-8 (see docs/Verification_Record.md).
public class AcceptanceTests
{
    // AS-1  Workflow 1 success + persistence
    [Fact]
    public async Task AS1_Grower_posts_valid_listing_and_it_is_persisted()
    {
        using var t = new TestDb();
        var result = await t.Listings().CreateAsync(
            new CreateListingRequest(TestDb.GrowerMaria, 150, "Grade A", t.Clock.Today.AddDays(5), 42.5));

        Assert.True(result.Success);
        await using var fresh = t.Factory.CreateDbContext();            // fresh read
        var saved = await fresh.Listings.SingleAsync();
        Assert.Equal(150, saved.QuantityKg);
        Assert.Equal(150, saved.AvailableKg);
        Assert.Equal(ListingStatus.Available, saved.Status);
        Assert.Equal(TestDb.GrowerMaria, saved.GrowerId);
    }

    // AS-2  Workflow 1 rule rejection: nothing saved
    [Theory]
    [InlineData(0, 40, 5)]      // zero quantity
    [InlineData(-5, 40, 5)]     // negative quantity
    [InlineData(100, 0, 5)]     // zero price
    [InlineData(100, 40, -1)]   // harvest date in the past
    public async Task AS2_Invalid_listing_is_rejected_and_nothing_is_saved(double kg, double price, int daysFromToday)
    {
        using var t = new TestDb();
        var result = await t.Listings().CreateAsync(
            new CreateListingRequest(TestDb.GrowerMaria, kg, "Grade A", t.Clock.Today.AddDays(daysFromToday), price));

        Assert.False(result.Success);
        await using var fresh = t.Factory.CreateDbContext();
        Assert.Equal(0, await fresh.Listings.CountAsync());
    }

    [Fact]
    public async Task AS2b_Buyer_cannot_post_a_listing()
    {
        using var t = new TestDb();
        var result = await t.Listings().CreateAsync(
            new CreateListingRequest(TestDb.BuyerLourdes, 50, "Grade A", t.Clock.Today.AddDays(3), 40));
        Assert.False(result.Success);
    }

    // AS-3  Workflow 2 success using Workflow 1 data (interaction) + grower notified
    [Fact]
    public async Task AS3_Buyer_order_references_listing_and_notifies_grower()
    {
        using var t = new TestDb();
        var listingId = await t.SeedListingAsync(100);

        var result = await t.Orders().PlaceOrderAsync(t.Order(listingId, 30, 38));

        Assert.True(result.Success, result.Message);
        await using var fresh = t.Factory.CreateDbContext();
        var order = await fresh.Orders.SingleAsync();
        Assert.Equal(listingId, order.ListingId);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(30, order.AgreedKg);
        var note = await fresh.Notifications.SingleAsync();
        Assert.Equal(TestDb.GrowerMaria, note.UserId);
        // listing stock is NOT reduced until the order is agreed
        Assert.Equal(100, (await fresh.Listings.SingleAsync()).AvailableKg);
    }

    // AS-4  Workflow 2 rule rejection: more than available
    [Fact]
    public async Task AS4_Order_for_more_than_available_is_rejected_and_nothing_is_saved()
    {
        using var t = new TestDb();
        var listingId = await t.SeedListingAsync(50);

        var result = await t.Orders().PlaceOrderAsync(t.Order(listingId, 80));

        Assert.False(result.Success);
        await using var fresh = t.Factory.CreateDbContext();
        Assert.Equal(0, await fresh.Orders.CountAsync());
        Assert.Equal(0, await fresh.Notifications.CountAsync());
    }

    // AS-5  Advanced capability (Option A) success: counter-offer then agreement, quantity reserved atomically
    [Fact]
    public async Task AS5_Counter_offer_then_acceptance_reserves_quantity_and_records_terms()
    {
        using var t = new TestDb();
        var listingId = await t.SeedListingAsync(100, 45);
        var orders = t.Orders();
        var placed = await orders.PlaceOrderAsync(t.Order(listingId, 60, 35));

        var counter = await orders.CounterOfferAsync(placed.Id!.Value, TestDb.GrowerMaria, 50, 42);
        Assert.True(counter.Success, counter.Message);
        var accept = await orders.AcceptAsync(placed.Id.Value, TestDb.BuyerLourdes);
        Assert.True(accept.Success, accept.Message);

        await using var fresh = t.Factory.CreateDbContext();
        var order = await fresh.Orders.SingleAsync();
        var listing = await fresh.Listings.SingleAsync();
        Assert.Equal(OrderStatus.Agreed, order.Status);
        Assert.Equal(50, order.AgreedKg);
        Assert.Equal(42, order.AgreedPricePerKg);
        Assert.Equal(60, order.RequestedKg);              // original request preserved
        Assert.Equal(50, listing.AvailableKg);            // 100 - 50 reserved
        Assert.Equal(ListingStatus.Available, listing.Status);
        Assert.Equal(3, await fresh.Notifications.CountAsync()); // new order, counter, accepted
    }

    // AS-6  Advanced capability safe failure: write fails before commit -> nothing changes
    [Fact]
    public async Task AS6_Failed_write_during_acceptance_rolls_everything_back()
    {
        using var t = new TestDb();
        var listingId = await t.SeedListingAsync(100);
        var orders = t.Orders();
        var placed = await orders.PlaceOrderAsync(t.Order(listingId, 40));
        t.Fault.Fail = true;

        var result = await orders.AcceptAsync(placed.Id!.Value, TestDb.GrowerMaria);

        Assert.False(result.Success);
        Assert.Contains("no changes were saved", result.Message);
        await using var fresh = t.Factory.CreateDbContext();
        Assert.Equal(OrderStatus.Pending, (await fresh.Orders.SingleAsync()).Status);
        Assert.Equal(100, (await fresh.Listings.SingleAsync()).AvailableKg);
        Assert.Equal(1, await fresh.Notifications.CountAsync());   // only the original "new order" note

        // and the same operation succeeds once the fault is gone (no half-state left behind)
        t.Fault.Fail = false;
        Assert.True((await orders.AcceptAsync(placed.Id.Value, TestDb.GrowerMaria)).Success);
    }

    // AS-7  Important unsuccessful operation: competing orders, stock no longer enough
    [Fact]
    public async Task AS7_Second_acceptance_is_rejected_when_stock_is_already_reserved()
    {
        using var t = new TestDb();
        var listingId = await t.SeedListingAsync(100);
        var orders = t.Orders();
        var first = await orders.PlaceOrderAsync(t.Order(listingId, 70, buyer: TestDb.BuyerLourdes));
        var second = await orders.PlaceOrderAsync(t.Order(listingId, 60, buyer: TestDb.BuyerRamon));

        Assert.True((await orders.AcceptAsync(first.Id!.Value, TestDb.GrowerMaria)).Success);
        var result = await orders.AcceptAsync(second.Id!.Value, TestDb.GrowerMaria);

        Assert.False(result.Success);
        await using var fresh = t.Factory.CreateDbContext();
        Assert.Equal(30, (await fresh.Listings.SingleAsync()).AvailableKg);
        Assert.Equal(OrderStatus.Pending, (await fresh.Orders.SingleAsync(o => o.Id == second.Id)).Status);
    }

    // AS-8  Persistence and integrity: data survives "restart" (new context on same file) and DB constraints hold
    [Fact]
    public async Task AS8_Data_survives_restart_and_database_blocks_negative_stock()
    {
        var path = Path.Combine(Path.GetTempPath(), $"harvestlink-test-{Guid.NewGuid():N}.db");
        try
        {
            DbContextOptions<HarvestLinkDbContext> Opts() =>
                new DbContextOptionsBuilder<HarvestLinkDbContext>().UseSqlite($"Data Source={path}").Options;

            // first "run" of the application
            var run1 = new TestFactory(Opts());
            await new DatabaseInitializer(run1).InitializeAsync();
            var clock = new FixedClock();
            var created = await new ListingService(run1, clock)
                .CreateAsync(new CreateListingRequest(TestDb.GrowerMaria, 80, "Grade B", clock.Today.AddDays(4), 36));
            Assert.True(created.Success);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            // second "run" (restart): initializer must not erase data
            var run2 = new TestFactory(Opts());
            await new DatabaseInitializer(run2).InitializeAsync();
            await using var db = run2.CreateDbContext();
            var listing = await db.Listings.SingleAsync();
            Assert.Equal(80, listing.QuantityKg);

            // the database itself rejects impossible stock
            listing.AvailableKg = -1;
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Only_another_verified_user_can_verify_or_unverify_a_registered_account()
    {
        using var t = new TestDb();
        int newUserId;
        int otherUnverifiedId;
        await using (var db = t.Factory.CreateDbContext())
        {
            var u1 = new User
            {
                Name = "newgrower@example.com",
                PasswordHash = PasswordHasher.HashPassword("secret123"),
                Role = UserRole.Grower,
                Location = "Malaybalay",
                IsVerified = false
            };
            var u2 = new User
            {
                Name = "otherbuyer@example.com",
                PasswordHash = PasswordHasher.HashPassword("secret123"),
                Role = UserRole.Buyer,
                Location = "Bukidnon",
                IsVerified = false
            };
            db.Users.AddRange(u1, u2);
            await db.SaveChangesAsync();
            newUserId = u1.Id;
            otherUnverifiedId = u2.Id;
        }

        var users = new UserService(t.Factory);

        // Initially Pending
        var initial = await users.GetByIdAsync(newUserId);
        Assert.NotNull(initial);
        Assert.False(initial!.IsVerified);
        Assert.Equal(AccountVerificationStatus.Pending, initial.VerificationStatus);

        // Cannot self-verify
        var selfAttempt = await users.VerifyUserAsync(newUserId, newUserId, true);
        Assert.False(selfAttempt.Success);

        // Regular grower/buyer cannot verify another user
        var growerAttempt = await users.VerifyUserAsync(newUserId, TestDb.GrowerMaria, true);
        Assert.False(growerAttempt.Success);

        // Unverified user cannot verify another user
        var unverifiedAttempt = await users.VerifyUserAsync(newUserId, otherUnverifiedId, true);
        Assert.False(unverifiedAttempt.Success);

        // Dedicated Verifier account CAN verify the registered user
        var verifyOk = await users.VerifyUserAsync(newUserId, TestDb.Verifier, true);
        Assert.True(verifyOk.Success, verifyOk.Message);

        var verified = await users.GetByIdAsync(newUserId);
        Assert.True(verified!.IsVerified);
        Assert.Equal(AccountVerificationStatus.Verified, verified.VerificationStatus);

        // Verifier account can also revoke/mark unverified
        var unverifyOk = await users.VerifyUserAsync(newUserId, TestDb.Verifier, false);
        Assert.True(unverifyOk.Success, unverifyOk.Message);
        var unverified = await users.GetByIdAsync(newUserId);
        Assert.False(unverified!.IsVerified);
        Assert.Equal(AccountVerificationStatus.Unverified, unverified.VerificationStatus);

        await using var fresh = t.Factory.CreateDbContext();
        Assert.Equal(2, await fresh.Notifications.CountAsync(n => n.UserId == newUserId));
    }
}
