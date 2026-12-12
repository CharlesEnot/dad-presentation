using HarvestLink.Core.Models;

namespace HarvestLink.Core.Services;

public class ListingRow
{
    public int Id { get; init; }
    public int GrowerId { get; init; }
    public string GrowerName { get; init; } = "";
    public string Location { get; init; } = "";
    public string Grade { get; init; } = "";
    public double QuantityKg { get; init; }
    public double AvailableKg { get; init; }
    public DateTime HarvestDate { get; init; }
    public double AskingPricePerKg { get; init; }
    public ListingStatus Status { get; init; }

    public string Summary =>
        $"#{Id}  {Grade}  |  {AvailableKg:0.##} of {QuantityKg:0.##} kg left  |  P{AskingPricePerKg:0.00}/kg  |  harvest {HarvestDate:MMM d, yyyy}  |  {GrowerName}, {Location}  [{Status}]";
}

public class OrderRow
{
    public int Id { get; init; }
    public int ListingId { get; init; }
    public int GrowerId { get; init; }
    public int BuyerId { get; init; }
    public string GrowerName { get; init; } = "";
    public string BuyerName { get; init; } = "";
    public string Grade { get; init; } = "";
    public double RequestedKg { get; init; }
    public double ProposedPricePerKg { get; init; }
    public double AgreedKg { get; init; }
    public double AgreedPricePerKg { get; init; }
    public DateTime DeliveryDate { get; init; }
    public string PaymentTerms { get; init; } = "";
    public string QualityNotes { get; init; } = "";
    public OrderStatus Status { get; init; }
    public DateTime CreatedAt { get; init; }

    public double Total => AgreedKg * AgreedPricePerKg;

    public string Summary =>
        $"Order #{Id}  [{Status}]  {AgreedKg:0.##} kg {Grade} at P{AgreedPricePerKg:0.00}/kg  |  {BuyerName} <- {GrowerName}  |  deliver {DeliveryDate:MMM d, yyyy}";

    public string Details =>
        $"Order #{Id} for listing #{ListingId}\n" +
        $"Status: {Status}\n" +
        $"Grower: {GrowerName}\nBuyer: {BuyerName}\nGrade: {Grade}\n\n" +
        $"Original request: {RequestedKg:0.##} kg at P{ProposedPricePerKg:0.00}/kg\n" +
        (Status is OrderStatus.Agreed or OrderStatus.Delivered ? "AGREED TERMS\n" : "CURRENT TERMS (not final)\n") +
        $"  Quantity: {AgreedKg:0.##} kg\n  Price: P{AgreedPricePerKg:0.00}/kg\n  Total: P{Total:0.00}\n" +
        $"  Delivery date: {DeliveryDate:MMM d, yyyy}\n  Payment terms: {PaymentTerms}\n" +
        $"  Quality notes: {(string.IsNullOrWhiteSpace(QualityNotes) ? "-" : QualityNotes)}";
}

public record NotificationRow(int Id, string Message, DateTime CreatedAt, bool IsRead)
{
    public string Summary => $"{CreatedAt:MMM d, h:mm tt}  -  {Message}";
}
