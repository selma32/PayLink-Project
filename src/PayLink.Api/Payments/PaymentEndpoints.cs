using PayLink.Api.Integrations;

namespace PayLink.Api.Payments;

// Defines the API endpoint used to create and process payments.
public static class PaymentEndpoints
{
    public static void MapPaymentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/payments")
            .WithTags("Payments");

        // Processes a payment using the existing payment orchestrator.
        group.MapPost("/", async (
            PaymentRequest request,
            HttpRequest http,
            PaymentOrchestrator orchestrator,
            IPaymentRepository repository,
            CancellationToken ct) =>
        {
            // Read the idempotency key from the request header.
            var idempotencyKey = http.Headers["Idempotency-Key"].ToString();

            if (string.IsNullOrWhiteSpace(idempotencyKey))
                return Results.BadRequest(new
                {
                    error = "Idempotency-Key header is required."
                });

            // Check whether this request has already been processed.
            var existing = repository.FindByKey(
                request.CustomerId,
                idempotencyKey);

            // Use the header as the authoritative idempotency key.
            request = request with { IdempotencyKey = idempotencyKey };

            try
            {
                var payment = await orchestrator.PayAsync(request);

                // Return the original payment for repeated requests.
                if (existing is not null)
                    return Results.Ok(payment);

                // Return Accepted for payments still being processed.
                if (payment.Status is PaymentState.Unknown
                    or PaymentState.SentToBiller)
                    return Results.Accepted(value: payment);

                // Return Unprocessable Entity for rejected payments.
                if (payment.Status is PaymentState.Rejected
                    or PaymentState.Failed
                    or PaymentState.Refunded)
                    return Results.UnprocessableEntity(payment);

                return Results.Created(
                    $"/api/payments/{payment.Reference}",
                    payment);
            }
            catch (IdempotencyConflictException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
            catch (ServiceUnavailableException)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Service is currently unavailable.");
            }
        })
        .WithName("CreatePayment")
        .WithSummary("Create and process a bill payment.")
        .Produces<Payment>(StatusCodes.Status201Created)
        .Produces<Payment>(StatusCodes.Status200OK)
        .Produces<Payment>(StatusCodes.Status202Accepted)
        .Produces<Payment>(StatusCodes.Status422UnprocessableEntity)
        .Produces(StatusCodes.Status409Conflict)
        .Produces(StatusCodes.Status503ServiceUnavailable);

        // Retrieves a payment and its status history for its owner.
        group.MapGet("/{reference}", async (
            string reference,
            Guid customerId,
            IPaymentRepository repository,
            CancellationToken ct) =>
        {
            // Search only within the requesting customer's payments.
            var payment = await repository.FindByReferenceAsync(
                reference,
                customerId,
                ct);

            // Return 404 when the payment does not exist or belongs to another customer.
            if (payment is null)
                return Results.NotFound(new
                {
                    error = "Payment not found."
                });

            return Results.Ok(payment);
        })
        .WithName("GetPaymentByReference")
        .WithSummary("Get a payment and its status history.")
        .Produces<Payment>()
        .Produces(StatusCodes.Status404NotFound);

    }
}