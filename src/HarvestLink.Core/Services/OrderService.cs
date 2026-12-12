using HarvestLink.Core.Data;
using HarvestLink.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Core.Services;

public record PlaceOrderRequest(int ListingId, int BuyerId, double RequestedKg, double ProposedPricePerKg,
    DateTime DeliveryDate, string PaymentTerms, string? QualityNotes);

public interface IOrderService
{
    Task<OperationResult> PlaceOrderAsync(PlaceOrderRequest request, CancellationToken ct = default);
    Task<OperationResult> CounterOfferAsync(int orderId, int growerId, double kg, double pricePerKg, CancellationToken ct = default);
    Task<OperationResult> AcceptAsync(int orderId, int actorId, CancellationToken ct = default);
    Task<OperationResult> DeclineAsync(int orderId, int actorId, CancellationToken ct = default);
    Task<OperationResult> CancelAsync(int orderId, int buyerId, CancellationToken ct = default);
    Task<OperationResult> MarkDeliveredAsync(int orderId, int growerId, CancellationToken ct = default);
    Task<IReadOnlyList<OrderRow>> GetForUserAsync(int userId, CancellationToken ct = default);
}

/// <summary>
/// WORKFLOW 2 - Order negotiation and agreed terms. Uses the listings created in Workflow 1.
/// ADVANCED CAPABILITY (Option A) - AcceptAsync commits the order state, the listing's reserved
/// quantity and the notification as ONE all-or-nothing transaction.
/// </summary>
public class OrderService : IOrderService
{
    private readonly IDbContextFactory<HarvestLinkDbContext> _factory;
    private readonly IClock _clock;
    private readonly IWriteFault _fault;

    public OrderService(IDbContextFactory<HarvestLinkDbContext> factory, IClock clock, IWriteFault fault)
    {
        _factory = factory;
        _clock = clock;
        _fault = fault;
    }

    public async Task<OperationResult> PlaceOrderAsync(PlaceOrderRequest r, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Id == r.BuyerId, ct);
        if (buyer is null || buyer.Role != UserRole.Buyer)
            return OperationResult.Fail("Only a registered restaurant buyer can place an order.");

        var listing = await db.Listings.Include(l => l.Grower).FirstOrDefaultAsync(l => l.Id == r.ListingId, ct);
        if (listing is null)
            return OperationResult.Fail("The selected listing is no longer available.");
        if (listing.Status != ListingStatus.Available || listing.AvailableKg <= 0)
            return OperationResult.Fail("This listing is closed or sold out.");
        if (!Rules.IsPositive(r.RequestedKg) || r.RequestedKg > listing.AvailableKg)
            return OperationResult.Fail($"Enter a quantity between 0 and {listing.AvailableKg:0.##} kg.");
        if (!Rules.IsPositive(r.ProposedPricePerKg))
            return OperationResult.Fail("Enter your proposed price per kg (must be more than 0).");
        if (!Rules.PaymentTerms.Contains(r.PaymentTerms))
            return OperationResult.Fail("Choose the payment terms.");
        if (r.DeliveryDate.Date < listing.HarvestDate.Date)
            return OperationResult.Fail($"Delivery cannot be before the harvest date ({listing.HarvestDate:MMM d, yyyy}).");
        if (r.DeliveryDate.Date < _clock.Today)
            return OperationResult.Fail("The delivery date cannot be in the past.");

        var now = _clock.Now;
        var kg = Rules.Round(r.RequestedKg);
        var order = new Order
        {
            ListingId = listing.Id,
            BuyerId = buyer.Id,
            RequestedKg = kg,
            ProposedPricePerKg = r.ProposedPricePerKg,
            AgreedKg = kg,
            AgreedPricePerKg = r.ProposedPricePerKg,
            DeliveryDate = r.DeliveryDate.Date,
            PaymentTerms = r.PaymentTerms,
            QualityNotes = (r.QualityNotes ?? "").Trim(),
            Status = OrderStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Orders.Add(order);
        db.Notifications.Add(Note(listing.GrowerId,
            $"New order request from {buyer.DisplayName}: {kg:0.##} kg at P{r.ProposedPricePerKg:0.00}/kg.", now));
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok($"Order #{order.Id} sent to {listing.Grower?.Name}.", order.Id);
    }

    public async Task<OperationResult> CounterOfferAsync(int orderId, int growerId, double kg, double pricePerKg, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var order = await Load(db, orderId, ct);
        if (order is null) return OperationResult.Fail("The selected order is no longer available.");
        if (order.Listing!.GrowerId != growerId || order.Status != OrderStatus.Pending)
            return OperationResult.Fail("Only the grower can counter, and only while the order is pending.");
        if (!Rules.IsPositive(kg) || kg > order.Listing.AvailableKg)
            return OperationResult.Fail($"Enter a quantity between 0 and {order.Listing.AvailableKg:0.##} kg.");
        if (!Rules.IsPositive(pricePerKg))
            return OperationResult.Fail("Enter a valid price per kg.");

        var now = _clock.Now;
        order.AgreedKg = Rules.Round(kg);
        order.AgreedPricePerKg = pricePerKg;
        order.Status = OrderStatus.Countered;
        order.UpdatedAt = now;
        db.Notifications.Add(Note(order.BuyerId,
            $"{order.Listing.Grower!.DisplayName} sent a counter-offer: {order.AgreedKg:0.##} kg at P{pricePerKg:0.00}/kg.", now));
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok("Counter-offer sent to the buyer.", order.Id);
    }

    /// <summary>Option A: order state + listing quantity + notification commit together or not at all.</summary>
    public async Task<OperationResult> AcceptAsync(int orderId, int actorId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var order = await Load(db, orderId, ct);
            if (order is null) return OperationResult.Fail("The selected order is no longer available.");

            var listing = order.Listing!;
            bool growerAccepts = actorId == listing.GrowerId && order.Status == OrderStatus.Pending;
            bool buyerAccepts = actorId == order.BuyerId && order.Status == OrderStatus.Countered;
            if (!growerAccepts && !buyerAccepts)
                return OperationResult.Fail("This order cannot be accepted by you in its current status.");
            if (listing.Status != ListingStatus.Available)
                return OperationResult.Fail("The listing is no longer open, so the order cannot be agreed.");
            if (order.AgreedKg > listing.AvailableKg)
                return OperationResult.Fail($"Only {listing.AvailableKg:0.##} kg are still available, which is less than the {order.AgreedKg:0.##} kg ordered.");

            var now = _clock.Now;
            listing.AvailableKg = Rules.Round(listing.AvailableKg - order.AgreedKg);
            if (listing.AvailableKg <= 0) listing.Status = ListingStatus.SoldOut;
            order.Status = OrderStatus.Agreed;
            order.UpdatedAt = now;

            var actor = growerAccepts ? listing.Grower!.DisplayName : order.Buyer!.DisplayName;
            var other = growerAccepts ? order.BuyerId : listing.GrowerId;
            db.Notifications.Add(Note(other,
                $"{actor} accepted order #{order.Id}: {order.AgreedKg:0.##} kg at P{order.AgreedPricePerKg:0.00}/kg, delivery {order.DeliveryDate:MMM d, yyyy}.", now));

            await db.SaveChangesAsync(ct);
            _fault.BeforeCommit();                 // tests simulate a failure here
            await tx.CommitAsync(ct);
            return OperationResult.Ok($"Order #{order.Id} agreed. {order.AgreedKg:0.##} kg reserved from listing #{listing.Id}.", order.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            try { await tx.RollbackAsync(CancellationToken.None); } catch { /* connection may already be gone */ }
            return OperationResult.Fail("The order could not be completed and no changes were saved. Please try again. (" + ex.Message + ")");
        }
    }

    public async Task<OperationResult> DeclineAsync(int orderId, int actorId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var order = await Load(db, orderId, ct);
        if (order is null) return OperationResult.Fail("The selected order is no longer available.");
        bool growerDeclines = actorId == order.Listing!.GrowerId && order.Status == OrderStatus.Pending;
        bool buyerDeclines = actorId == order.BuyerId && order.Status == OrderStatus.Countered;
        if (!growerDeclines && !buyerDeclines)
            return OperationResult.Fail("This order cannot be declined by you in its current status.");

        var now = _clock.Now;
        order.Status = OrderStatus.Declined;
        order.UpdatedAt = now;
        var actor = growerDeclines ? order.Listing.Grower!.DisplayName : order.Buyer!.DisplayName;
        db.Notifications.Add(Note(growerDeclines ? order.BuyerId : order.Listing.GrowerId, $"{actor} declined order #{order.Id}.", now));
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok($"Order #{order.Id} declined.", order.Id);
    }

    public async Task<OperationResult> CancelAsync(int orderId, int buyerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var order = await Load(db, orderId, ct);
        if (order is null) return OperationResult.Fail("The selected order is no longer available.");
        if (order.BuyerId != buyerId || order.Status != OrderStatus.Pending)
            return OperationResult.Fail("Only the buyer can cancel, and only while the order is pending.");

        var now = _clock.Now;
        order.Status = OrderStatus.Cancelled;
        order.UpdatedAt = now;
        db.Notifications.Add(Note(order.Listing!.GrowerId, $"{order.Buyer!.DisplayName} cancelled order #{order.Id}.", now));
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok($"Order #{order.Id} cancelled.", order.Id);
    }

    public async Task<OperationResult> MarkDeliveredAsync(int orderId, int growerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var order = await Load(db, orderId, ct);
        if (order is null) return OperationResult.Fail("The selected order is no longer available.");
        if (order.Listing!.GrowerId != growerId || order.Status != OrderStatus.Agreed)
            return OperationResult.Fail("Only the grower can mark an agreed order as delivered.");

        var now = _clock.Now;
        order.Status = OrderStatus.Delivered;
        order.UpdatedAt = now;
        db.Notifications.Add(Note(order.BuyerId, $"{order.Listing.Grower!.DisplayName} marked order #{order.Id} as delivered.", now));
        await db.SaveChangesAsync(ct);
        return OperationResult.Ok($"Order #{order.Id} marked delivered.", order.Id);
    }

    public async Task<IReadOnlyList<OrderRow>> GetForUserAsync(int userId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var items = await db.Orders.AsNoTracking()
            .Include(o => o.Buyer).Include(o => o.Listing).ThenInclude(l => l!.Grower)
            .Where(o => o.BuyerId == userId || o.Listing!.GrowerId == userId)
            .OrderByDescending(o => o.UpdatedAt).ToListAsync(ct);
        return items.Select(o => new OrderRow
        {
            Id = o.Id,
            ListingId = o.ListingId,
            GrowerId = o.Listing!.GrowerId,
            BuyerId = o.BuyerId,
            GrowerName = o.Listing.Grower!.DisplayName,
            BuyerName = o.Buyer!.DisplayName,
            Grade = o.Listing.Grade,
            RequestedKg = o.RequestedKg,
            ProposedPricePerKg = o.ProposedPricePerKg,
            AgreedKg = o.AgreedKg,
            AgreedPricePerKg = o.AgreedPricePerKg,
            DeliveryDate = o.DeliveryDate,
            PaymentTerms = o.PaymentTerms,
            QualityNotes = o.QualityNotes,
            Status = o.Status,
            CreatedAt = o.CreatedAt
        }).ToList();
    }

    private static Task<Order?> Load(HarvestLinkDbContext db, int id, CancellationToken ct) =>
        db.Orders.Include(o => o.Buyer).Include(o => o.Listing).ThenInclude(l => l!.Grower)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

    private static AppNotification Note(int userId, string message, DateTime now) =>
        new() { UserId = userId, Message = message, CreatedAt = now };
}
