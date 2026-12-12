namespace HarvestLink.Core.Models;

public enum UserRole { Grower, Buyer, Verifier }
public enum AccountVerificationStatus { Pending, Verified, Unverified }
public enum ListingStatus { Available, SoldOut, Closed }
public enum OrderStatus { Pending, Countered, Agreed, Delivered, Declined, Cancelled }

public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public string BusinessName { get; set; } = "";
    public string Location { get; set; } = "";
    public bool IsVerified { get; set; }
    public AccountVerificationStatus VerificationStatus { get; set; } = AccountVerificationStatus.Pending;

    public string DisplayName =>
        string.IsNullOrWhiteSpace(BusinessName) ? Name : $"{Name} ({BusinessName})";

    public string VerificationLabel => VerificationStatus switch
    {
        AccountVerificationStatus.Verified => "✓ Verified",
        AccountVerificationStatus.Unverified => "✗ Unverified",
        _ => "⏳ Pending"
    };

    public override string ToString() => $"{DisplayName} - {Role}";
}

public class HarvestListing
{
    public int Id { get; set; }
    public int GrowerId { get; set; }
    public User? Grower { get; set; }
    /// <summary>Quantity originally posted.</summary>
    public double QuantityKg { get; set; }
    /// <summary>Quantity not yet committed to an agreed order.</summary>
    public double AvailableKg { get; set; }
    public string Grade { get; set; } = "";
    public DateTime HarvestDate { get; set; }
    public double AskingPricePerKg { get; set; }
    public ListingStatus Status { get; set; } = ListingStatus.Available;
    public DateTime CreatedAt { get; set; }
}

public class Order
{
    public int Id { get; set; }
    public int ListingId { get; set; }
    public HarvestListing? Listing { get; set; }
    public int BuyerId { get; set; }
    public User? Buyer { get; set; }

    public double RequestedKg { get; set; }
    public double ProposedPricePerKg { get; set; }

    // Current / agreed terms (start equal to the request, change on counter-offer)
    public double AgreedKg { get; set; }
    public double AgreedPricePerKg { get; set; }
    public DateTime DeliveryDate { get; set; }
    public string PaymentTerms { get; set; } = "";
    public string QualityNotes { get; set; } = "";

    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class AppNotification
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool IsRead { get; set; }
}

public class ChatMessage
{
    public int Id { get; set; }
    public int SenderId { get; set; }
    public User? Sender { get; set; }
    public int ReceiverId { get; set; }
    public User? Receiver { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool IsRead { get; set; }
}
