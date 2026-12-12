using HarvestLink.Core.Data;
using HarvestLink.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Core.Services;

public interface IUserService
{
    Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct = default);
    Task<User?> GetByIdAsync(int userId, CancellationToken ct = default);
    Task<OperationResult> VerifyUserAsync(int targetUserId, int verifierUserId, bool approve, CancellationToken ct = default);
}

public class UserService : IUserService
{
    private readonly IDbContextFactory<HarvestLinkDbContext> _factory;
    public UserService(IDbContextFactory<HarvestLinkDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Users.AsNoTracking().OrderBy(u => u.Role).ThenBy(u => u.Name).ToListAsync(ct);
    }

    public async Task<User?> GetByIdAsync(int userId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
    }

    public async Task<OperationResult> VerifyUserAsync(int targetUserId, int verifierUserId, bool approve, CancellationToken ct = default)
    {
        if (targetUserId == verifierUserId)
            return OperationResult.Fail("You cannot verify your own account. Another verified member must verify you.");

        await using var db = await _factory.CreateDbContextAsync(ct);
        var verifier = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == verifierUserId, ct);
        if (verifier == null)
            return OperationResult.Fail("Verifier account not found.");
        if (verifier.Role != UserRole.Verifier || !verifier.IsVerified)
            return OperationResult.Fail("Only the Verifier account can verify or unverify other accounts.");

        var target = await db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct);
        if (target == null)
            return OperationResult.Fail("Target account not found.");

        target.IsVerified = approve;
        target.VerificationStatus = approve
            ? AccountVerificationStatus.Verified
            : AccountVerificationStatus.Unverified;
        var actionText = approve ? "verified" : "marked as unverified";
        db.Notifications.Add(new AppNotification
        {
            UserId = target.Id,
            Message = $"Your {target.Role} account was {actionText} by {verifier.DisplayName}.",
            CreatedAt = DateTime.UtcNow,
            IsRead = false
        });
        await db.SaveChangesAsync(ct);

        return OperationResult.Ok($"{target.DisplayName} ({target.Role}) has been {actionText}.", target.Id);
    }
}

public interface INotificationService
{
    Task<IReadOnlyList<NotificationRow>> GetForUserAsync(int userId, CancellationToken ct = default);
    Task MarkAllReadAsync(int userId, CancellationToken ct = default);
}

public class NotificationService : INotificationService
{
    private readonly IDbContextFactory<HarvestLinkDbContext> _factory;
    public NotificationService(IDbContextFactory<HarvestLinkDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<NotificationRow>> GetForUserAsync(int userId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var items = await db.Notifications.AsNoTracking().Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).ToListAsync(ct);
        return items.Select(n => new NotificationRow(n.Id, n.Message, n.CreatedAt, n.IsRead)).ToList();
    }

    public async Task MarkAllReadAsync(int userId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.Notifications.Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true), ct);
    }
}
