using HarvestLink.Core.Data;
using HarvestLink.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace HarvestLink.Core.Services;

public record ChatMessageRow(int Id, string SenderName, string ReceiverName, string Message, DateTime CreatedAt, bool IsRead);

public interface IChatService
{
    Task<IReadOnlyList<ChatMessageRow>> GetConversationAsync(int userId, int otherUserId, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetChatPartnersAsync(int userId, CancellationToken ct = default);
    Task SendMessageAsync(int senderId, int receiverId, string message, CancellationToken ct = default);
    Task MarkAsReadAsync(int messageId, CancellationToken ct = default);
}

public class ChatService : IChatService
{
    private readonly IDbContextFactory<HarvestLinkDbContext> _factory;

    public ChatService(IDbContextFactory<HarvestLinkDbContext> factory) => _factory = factory;

    public async Task<IReadOnlyList<ChatMessageRow>> GetConversationAsync(int userId, int otherUserId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var messages = await db.ChatMessages
            .AsNoTracking()
            .Where(m => (m.SenderId == userId && m.ReceiverId == otherUserId) ||
                        (m.SenderId == otherUserId && m.ReceiverId == userId))
            .OrderBy(m => m.CreatedAt)
            .Include(m => m.Sender)
            .Include(m => m.Receiver)
            .ToListAsync(ct);

        return messages.Select(m => new ChatMessageRow(
            m.Id,
            m.Sender?.DisplayName ?? "Unknown",
            m.Receiver?.DisplayName ?? "Unknown",
            m.Message,
            m.CreatedAt,
            m.IsRead
        )).ToList();
    }

    public async Task<IReadOnlyList<User>> GetChatPartnersAsync(int userId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Get partners from chat messages
        var chatPartnerIds = await db.ChatMessages
            .AsNoTracking()
            .Where(m => m.SenderId == userId || m.ReceiverId == userId)
            .Select(m => m.SenderId == userId ? m.ReceiverId : m.SenderId)
            .Distinct()
            .ToListAsync(ct);

        
        var growerOrderPartners = await db.Orders
            .AsNoTracking()
            .Where(o => o.Listing!.GrowerId == userId && o.Status == OrderStatus.Agreed)
            .Select(o => o.BuyerId)
            .Distinct()
            .ToListAsync(ct);

        var buyerOrderPartners = await db.Orders
            .AsNoTracking()
            .Where(o => o.BuyerId == userId && o.Status == OrderStatus.Agreed)
            .Select(o => o.Listing!.GrowerId)
            .Distinct()
            .ToListAsync(ct);

        var allPartnerIds = chatPartnerIds
            .Union(growerOrderPartners)
            .Union(buyerOrderPartners)
            .ToList();

        if (allPartnerIds.Count == 0)
            return new List<User>();

        // Get the actual users
        var partners = await db.Users
            .AsNoTracking()
            .Where(u => allPartnerIds.Contains(u.Id))
            .OrderBy(u => u.Name)
            .ToListAsync(ct);

        return partners;
    }

    public async Task SendMessageAsync(int senderId, int receiverId, string message, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var chatMessage = new ChatMessage
        {
            SenderId = senderId,
            ReceiverId = receiverId,
            Message = message,
            CreatedAt = DateTime.UtcNow,
            IsRead = false
        };
        db.ChatMessages.Add(chatMessage);
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkAsReadAsync(int messageId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await db.ChatMessages
            .Where(m => m.Id == messageId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsRead, true), ct);
    }
}
