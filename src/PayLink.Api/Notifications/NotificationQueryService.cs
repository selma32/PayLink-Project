using PayLink.Api.Data;
using Microsoft.EntityFrameworkCore;
namespace PayLink.Api.Notifications;

public record NotificationSummary(
    Guid Id,
    Guid UserId,
    Guid? PaymentId,
    NotificationChannel Channel,
    NotificationStatus Status,
    int AttemptCount,
    string? LastError,
    DateTime CreatedAt);

public class NotificationQueryService(AppDbContext db)
{
    public async Task<List<NotificationSummary>> ListAsync(NotificationStatus? status, int take = 50)
    {
        take = Math.Clamp(take, 1, 200);

        var query = db.Notifications.AsNoTracking();
        if (status is not null)
            query = query.Where(n => n.Status == status);

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(take)
            .Select(n => new NotificationSummary(
                n.Id, n.UserId, n.PaymentId, n.Channel, n.Status, n.AttemptCount, n.LastError, n.CreatedAt))
            .ToListAsync();
    }
}