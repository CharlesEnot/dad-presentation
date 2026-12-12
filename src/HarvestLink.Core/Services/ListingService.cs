using HarvestLink.Core.Data;
using HarvestLink.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Core.Services;

public record CreateListingRequest(int GrowerId, double QuantityKg, string Grade, DateTime HarvestDate, double AskingPricePerKg);

public record ListingFilter(double? MinKg = null, string? Grade = null, DateTime? HarvestFrom = null, DateTime? HarvestTo = null);

public interface IListingService
{
    Task<OperationResult> CreateAsync(CreateListingRequest request, CancellationToken ct = default);
    Task<OperationResult> CloseAsync(int listingId, int growerId, CancellationToken ct = default);
    Task<IReadOnlyList<ListingRow>> GetByGrowerAsync(int growerId, CancellationToken ct = default);
    Task<IReadOnlyList<ListingRow>> BrowseAsync(ListingFilter filter, CancellationToken ct = default);
}

/// <summary>WORKFLOW 1 - Grower posts and manages a harvest listing.</summary>
public class ListingService : IListingService
{
    private readonly IDbContextFactory<HarvestLinkDbContext> _factory;
    private readonly IClock _clock;

    public ListingService(IDbContextFactory<HarvestLinkDbContext> factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    public async Task<OperationResult> CreateAsync(CreateListingRequest r, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        var grower = await db.Users.FirstOrDefaultAsync(u => u.Id == r.GrowerId, ct);
        if (grower is null || grower.Role != UserRole.Grower)
            return OperationResult.Fail("Only a registered grower can post a harvest listing.");
        if (!Rules.IsPositive(r.QuantityKg))
            return OperationResult.Fail("Enter the quantity in kg (must be more than 0).");
        if (!Rules.IsPositive(r.AskingPricePerKg))
            return OperationResult.Fail("Enter the asking price per kg (must be more than 0).");
        if (!Rules.Grades.Contains(r.Grade))
            return OperationResult.Fail("Choose a quality grade.");
        if (r.HarvestDate.Date < _clock.Today)
            return OperationResult.Fail("The expected harvest date cannot be in the past.");

        var qty = Rules.Round(r.QuantityKg);
        var listing = new HarvestListing
        {
            GrowerId = grower.Id,
            QuantityKg = qty,
            AvailableKg = qty,
            Grade = r.Grade,
            HarvestDate = r.HarvestDate.Date,
            AskingPricePerKg = r.AskingPricePerKg,
            Status = ListingStatus.Available,
            CreatedAt = _clock.Now
        };
        db.Listings.Add(listing);
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok($"Listing #{listing.Id} saved: {qty:0.##} kg {r.Grade}.", listing.Id);
    }

    public async Task<OperationResult> CloseAsync(int listingId, int growerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var listing = await db.Listings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null) return OperationResult.Fail("The selected listing is no longer available.");
        if (listing.GrowerId != growerId) return OperationResult.Fail("You can only close your own listings.");
        if (listing.Status == ListingStatus.Closed) return OperationResult.Fail("This listing is already closed.");
        listing.Status = ListingStatus.Closed;
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok($"Listing #{listing.Id} closed. Existing agreed orders are not affected.", listing.Id);
    }

    public async Task<IReadOnlyList<ListingRow>> GetByGrowerAsync(int growerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var items = await db.Listings.AsNoTracking().Include(l => l.Grower)
            .Where(l => l.GrowerId == growerId)
            .OrderByDescending(l => l.CreatedAt).ToListAsync(ct);
        return items.Select(ToRow).ToList();
    }

    public async Task<IReadOnlyList<ListingRow>> BrowseAsync(ListingFilter f, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var q = db.Listings.AsNoTracking().Include(l => l.Grower)
            .Where(l => l.Status == ListingStatus.Available && l.AvailableKg > 0);
        if (f.MinKg is > 0) q = q.Where(l => l.AvailableKg >= f.MinKg.Value);
        if (!string.IsNullOrWhiteSpace(f.Grade)) q = q.Where(l => l.Grade == f.Grade);
        if (f.HarvestFrom is not null) q = q.Where(l => l.HarvestDate >= f.HarvestFrom.Value.Date);
        if (f.HarvestTo is not null) q = q.Where(l => l.HarvestDate <= f.HarvestTo.Value.Date);
        var items = await q.OrderBy(l => l.HarvestDate).ToListAsync(ct);
        return items.Select(ToRow).ToList();
    }

    private static ListingRow ToRow(HarvestListing l) => new()
    {
        Id = l.Id,
        GrowerId = l.GrowerId,
        GrowerName = l.Grower?.DisplayName ?? "",
        Location = l.Grower?.Location ?? "",
        Grade = l.Grade,
        QuantityKg = l.QuantityKg,
        AvailableKg = l.AvailableKg,
        HarvestDate = l.HarvestDate,
        AskingPricePerKg = l.AskingPricePerKg,
        Status = l.Status
    };
}
