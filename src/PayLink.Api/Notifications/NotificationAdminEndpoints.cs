namespace PayLink.Api.Notifications;

public static class NotificationAdminEndpoints
{
    public static void MapNotificationAdmin(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin/notifications").WithTags("Admin - Notifications");
        // TODO: .RequireAuthorization(role SUPPORT or ADMIN) once Person A's auth is merged

        // Support asks for ?status=Undelivered to see the messages that never reached the customer.
        g.MapGet("/", async (NotificationStatus? status, int? take, NotificationQueryService notifications) =>
            Results.Ok(await notifications.ListAsync(status, take ?? 50)));
    }
}