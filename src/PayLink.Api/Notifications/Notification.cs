namespace PayLink.Api.Notifications;

public enum NotificationTemplate { PaymentCompleted, PaymentFailed, PaymentProcessing }
public enum NotificationChannel { Sms, Email, Push }
public enum NotificationStatus { Pending, Delivered, Undelivered }

public class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? PaymentId { get; set; }
    public NotificationTemplate TemplateCode { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Content { get; set; } = "";
    public NotificationStatus Status { get; set; } = NotificationStatus.Pending;
    public int AttemptCount { get; set; }           // 1 first send + at most 3 retries
    public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredAt { get; set; }
}