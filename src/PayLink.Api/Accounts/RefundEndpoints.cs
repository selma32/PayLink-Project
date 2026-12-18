namespace PayLink.Api.Accounts;

public record RefundRequestBody(string? PaymentReference, string? Reason);

public static class RefundEndpoints
{
    public static void MapRefundEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api").WithTags("Refunds");

        // the customer asks for a refund of a Completed payment
        g.MapPost("/customers/{customerId:guid}/refund-requests",
            async (Guid customerId, RefundRequestBody body, HttpRequest http, IRefundService refunds) =>
        {
            if (!TryGetCaller(http, out var caller)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
            if (caller != customerId) return Results.StatusCode(StatusCodes.Status403Forbidden);
            try
            {
                var info = await refunds.RequestAsync(customerId, body.PaymentReference, body.Reason);
                return Results.Created($"/api/refund-requests/{info.RequestId}", Describe(info));
            }
            catch (RefundException ex) { return ToResult(ex); }
        });

        // the customer reads the answer (and the reason if it was rejected)
        g.MapGet("/customers/{customerId:guid}/refund-requests/latest",
            async (Guid customerId, string paymentReference, HttpRequest http, IRefundService refunds) =>
        {
            if (!TryGetCaller(http, out var caller)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
            if (caller != customerId) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var latest = await refunds.GetLatestAsync(customerId, paymentReference);
            return latest is null ? Results.NotFound(new { error = "No refund request yet." }) : Results.Ok(Describe(latest));
        });

        // support sees the pending requests
        g.MapGet("/refund-requests/pending", async (HttpRequest http, IRefundService refunds) =>
        {
            if (!TryGetCaller(http, out var support)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
            try { return Results.Ok((await refunds.ListPendingAsync(support)).Select(Describe)); }
            catch (RefundException ex) { return ToResult(ex); }
        });

        // support approves or rejects
        g.MapPost("/refund-requests/{requestId:guid}/approve",
            async (Guid requestId, ReviewBody body, HttpRequest http, IRefundService refunds) =>
        {
            if (!TryGetCaller(http, out var support)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
            try { await refunds.ApproveAsync(requestId, support, body.Reason ?? ""); return Results.Ok(new { requestId, status = "Approved" }); }
            catch (RefundException ex) { return ToResult(ex); }
        });

        g.MapPost("/refund-requests/{requestId:guid}/reject",
            async (Guid requestId, ReviewBody body, HttpRequest http, IRefundService refunds) =>
        {
            if (!TryGetCaller(http, out var support)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
            try { await refunds.RejectAsync(requestId, support, body.Reason ?? ""); return Results.Ok(new { requestId, status = "Rejected" }); }
            catch (RefundException ex) { return ToResult(ex); }
        });
    }

    // Simulated login, the same rule as the other endpoints: the caller says who they are in a header.
    private static bool TryGetCaller(HttpRequest http, out Guid caller)
        => Guid.TryParse(http.Headers["X-User-Id"].ToString(), out caller);

    private static IResult ToResult(RefundException ex) => ex.Kind switch
    {
        RefundError.NotFound => Results.NotFound(new { error = ex.Message }),
        RefundError.Forbidden => Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden),
        RefundError.NotCompleted or RefundError.Duplicate or RefundError.AlreadyReviewed
            => Results.Conflict(new { error = ex.Message }),
        _ => Results.BadRequest(new { error = ex.Message })
    };

    private static object Describe(RefundRequestInfo i) => new
    {
        requestId = i.RequestId,
        paymentReference = i.PaymentReference,
        amount = i.Amount.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
        status = i.Status.ToString(),
        customerReason = i.CustomerReason,
        reviewReason = i.ReviewReason,
        requestedAt = i.RequestedAt,
        reviewedAt = i.ReviewedAt
    };
}