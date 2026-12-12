using HarvestLink.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Core.Data;

public class HarvestLinkDbContext : DbContext
{
    public HarvestLinkDbContext(DbContextOptions<HarvestLinkDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<HarvestListing> Listings => Set<HarvestListing>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.Property(x => x.Name).IsRequired().HasMaxLength(120);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.VerificationStatus).HasConversion<string>().HasMaxLength(20)
                .HasDefaultValue(AccountVerificationStatus.Pending);
            e.Ignore(x => x.DisplayName);
            e.Ignore(x => x.VerificationLabel);
            // Seeded REFERENCE data only (participant accounts). No operational records are seeded.
            e.HasData(
                new User { Id = 1, Name = "Maria Santos", Role = UserRole.Grower, BusinessName = "Santos Tomato Farm", Location = "Impasug-ong, Bukidnon", IsVerified = true, VerificationStatus = AccountVerificationStatus.Verified },
                new User { Id = 2, Name = "Pedro Dela Cruz", Role = UserRole.Grower, BusinessName = "", Location = "Manolo Fortich, Bukidnon", IsVerified = true, VerificationStatus = AccountVerificationStatus.Verified },
                new User { Id = 3, Name = "Lourdes Tan", Role = UserRole.Buyer, BusinessName = "Kape Bukidnon Cafe", Location = "Malaybalay City", IsVerified = true, VerificationStatus = AccountVerificationStatus.Verified },
                new User { Id = 4, Name = "Ramon Aquino", Role = UserRole.Buyer, BusinessName = "Aquino's Grill", Location = "Malaybalay City", IsVerified = true, VerificationStatus = AccountVerificationStatus.Verified });
        });

        b.Entity<HarvestListing>(e =>
        {
            e.Property(x => x.Grade).IsRequired().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Grower).WithMany().HasForeignKey(x => x.GrowerId).OnDelete(DeleteBehavior.Restrict);
            // Database-level integrity: stock can never be negative or exceed what was posted.
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Listing_Quantity", "QuantityKg > 0 AND AvailableKg >= 0 AND AvailableKg <= QuantityKg");
                t.HasCheckConstraint("CK_Listing_Price", "AskingPricePerKg > 0");
            });
            e.HasIndex(x => new { x.Status, x.HarvestDate });
        });

        b.Entity<Order>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PaymentTerms).IsRequired().HasMaxLength(60);
            e.Property(x => x.QualityNotes).HasMaxLength(500);
            e.HasOne(x => x.Listing).WithMany().HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Buyer).WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Order_Terms", "RequestedKg > 0 AND AgreedKg > 0 AND AgreedPricePerKg > 0"));
        });

        b.Entity<AppNotification>(e =>
        {
            e.Property(x => x.Message).IsRequired().HasMaxLength(400);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ChatMessage>(e =>
        {
            e.Property(x => x.Message).IsRequired().HasMaxLength(1000);
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Receiver).WithMany().HasForeignKey(x => x.ReceiverId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.SenderId, x.ReceiverId, x.CreatedAt });
        });
    }
}
