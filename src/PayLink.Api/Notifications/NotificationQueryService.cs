using PayLink.Api.Data;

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
    public Task<List<NotificationSummary>> ListAsync(NotificationStatus? status, int take = 50)
        => throw new NotImplementedException();
}