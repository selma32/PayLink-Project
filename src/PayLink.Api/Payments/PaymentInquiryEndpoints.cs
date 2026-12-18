using PayLink.Api.Fees;
using PayLink.Api.Integrations;

namespace PayLink.Api.Payments;

// Defines the API endpoint used to inquire about a bill before payment.
public static class PaymentInquiryEndpoints
{
    public static void MapPaymentInquiryEndpoints(this WebApplication app)
    {
        // Groups all payment inquiry routes under /api/payments.
        var group = app.MapGroup("/api/payments")
            .WithTags("Payments");

        // Retrieves the bill amount and calculates the applicable fee.
        group.MapPost("/inquiry", async (
            PaymentInquiryRequest request,
            IServiceLookup services,
            IEnumerable<IBillerAdapter> adapters,
            FeeCalculator fees,
            CancellationToken ct) =>
        {
            // Find the requested service.
            var service = await services.FindAsync(request.ServiceId, ct);

            if (service is null)
                return Results.NotFound(new { error = "Service not found." });

            if (!service.IsActive)
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Service is currently unavailable.");

            // Select the adapter responsible for this biller.
            var adapter = adapters.FirstOrDefault(a =>
                string.Equals(
                    a.BillerCode,
                    service.BillerCode,
                    StringComparison.OrdinalIgnoreCase));

            if (adapter is null)
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Biller is currently unavailable.");

            // Ask the biller for the actual outstanding amount.
            var result = await adapter.InquireAsync(request.AccountNumber, ct);

            if (result.Outcome != BillerOutcome.Success || result.Amount is null)
                return Results.UnprocessableEntity(new
                {
                    error = result.Reason ?? "Bill inquiry could not be completed."
                });

            // Calculate the fee using the actual bill amount.
            var fee = fees.CalculateFee(
                service.FeeType,
                result.Amount.Value,
                service.BillerCode,
                DateTime.UtcNow);

            return Results.Ok(new PaymentInquiryResponse(
                service.ServiceId,
                service.BillerCode,
                request.AccountNumber,
                result.Amount.Value,
                fee,
                result.Amount.Value + fee,
                result.Currency));
        })
        .WithName("InquirePayment")
        .WithSummary("Inquire about a bill before making a payment.")
        .Produces<PaymentInquiryResponse>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status422UnprocessableEntity)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }
}

// Contains the information needed to inquire about a bill.
public record PaymentInquiryRequest(
    Guid ServiceId,
    string AccountNumber);

// Contains the bill amount, fee, and total amount returned to the customer.
public record PaymentInquiryResponse(
    Guid ServiceId,
    string BillerCode,
    string AccountNumber,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    string? Currency);