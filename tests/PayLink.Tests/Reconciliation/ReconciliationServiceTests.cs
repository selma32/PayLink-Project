
using PayLink.Api.Payments;
using PayLink.Api.Reconciliation;

namespace PayLink.Tests.Reconciliation;

public class ReconciliationServiceTests
{
    [Fact]
    public void Compare_WhenEntryHasNoMatchingPayment_ReturnsUnknownEntry()
    {
        // Arrange
        var fileId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var entries = new List<SettlementEntry>
        {
            new()
            {
                Id = entryId,
                SettlementFileId = fileId,
                PaymentReference = "P-123",
                Amount = 100m,
                PaidAt = DateTime.UtcNow
            }
        };

        var payments = new List<Payment>();

        var service = new ReconciliationService();

        // Act
        var differences = service.Compare(fileId, payments, entries);

        // Assert
        var difference = Assert.Single(differences);

        Assert.Equal(DifferenceType.UnknownEntry, difference.DifferenceType);
        Assert.Null(difference.PaymentId);
        Assert.Equal(entryId, difference.SettlementEntryId);
        Assert.Equal(fileId, difference.SettlementFileId);
    }

    [Fact]
    public void Compare_WhenCompletedPaymentHasNoMatchingEntry_ReturnsCompletedNotInFile()
    {
        // Arrange
        var fileId = Guid.NewGuid();

        var payment = new Payment
        {
            Reference = "P-123",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            BillAmount = 100m,
            IdempotencyKey = "key-123",
            RequestHash = "hash-123",
            Status = PaymentState.Completed
        };

        var payments = new List<Payment> { payment };
        var entries = new List<SettlementEntry>();

        var service = new ReconciliationService();

        // Act
        var differences = service.Compare(fileId, payments, entries);

        // Assert
        var difference = Assert.Single(differences);

        Assert.Equal(DifferenceType.CompletedNotInFile, difference.DifferenceType);
        Assert.Equal(payment.Id, difference.PaymentId);
        Assert.Null(difference.SettlementEntryId);
        Assert.Equal(fileId, difference.SettlementFileId);
    }



    [Fact]
    public void Compare_WhenPaymentAndEntryAmountsAreDifferent_ReturnsAmountMismatch()
    {
        // Arrange
        var fileId = Guid.NewGuid();

        var payment = new Payment
        {
            Reference = "P-123",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            BillAmount = 100m,
            FeeAmount = 5m,
            TotalAmount = 105m,
            IdempotencyKey = "key-123",
            RequestHash = "hash-123",
            Status = PaymentState.Completed
        };

        var entry = new SettlementEntry
        {
            Id = Guid.NewGuid(),
            SettlementFileId = fileId,
            PaymentReference = "P-123",
            Amount = 120m,
            PaidAt = DateTime.UtcNow
        };

        var payments = new List<Payment> { payment };
        var entries = new List<SettlementEntry> { entry };

        var service = new ReconciliationService();

        // Act
        var differences = service.Compare(fileId, payments, entries);

        // Assert
        var difference = Assert.Single(differences);

        Assert.Equal(DifferenceType.AmountMismatch, difference.DifferenceType);
        Assert.Equal(payment.Id, difference.PaymentId);
        Assert.Equal(entry.Id, difference.SettlementEntryId);
        Assert.Equal(fileId, difference.SettlementFileId);
    }

    [Fact]
    public void Compare_WhenFailedPaymentExistsInSettlementFile_ReturnsFailedButSettled()
    {
        // Arrange
        var fileId = Guid.NewGuid();

        var payment = new Payment
        {
            Reference = "P-456",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            BillAmount = 100m,
            FeeAmount = 5m,
            TotalAmount = 105m,
            IdempotencyKey = "key-456",
            RequestHash = "hash-456",
            Status = PaymentState.Failed
        };

        var entry = new SettlementEntry
        {
            Id = Guid.NewGuid(),
            SettlementFileId = fileId,
            PaymentReference = "P-456",
            Amount = 100m,
            PaidAt = DateTime.UtcNow
        };

        var service = new ReconciliationService();

        // Act
        var differences = service.Compare(
            fileId,
            new List<Payment> { payment },
            new List<SettlementEntry> { entry });

        /// Assert
        var difference = Assert.Single(differences);

        Assert.Equal(DifferenceType.FailedButSettled, difference.DifferenceType);
        Assert.Equal(payment.Id, difference.PaymentId);
        Assert.Equal(entry.Id, difference.SettlementEntryId);
        Assert.Equal(fileId, difference.SettlementFileId);

        // Verify that reconciliation does not change the failed payment status.
        Assert.Equal(PaymentState.Failed, payment.Status);
    }

        [Fact]
    public void Compare_WhenUnknownPaymentExistsInSettlementFile_FlagsItAndKeepsItUnknown()
    {
        var fileId = Guid.NewGuid();

        var payment = new Payment
        {
            Reference = "P-789",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            BillAmount = 100m,
            IdempotencyKey = "key-789",
            RequestHash = "hash-789",
            Status = PaymentState.Unknown
        };

        var entry = new SettlementEntry
        {
            Id = Guid.NewGuid(),
            SettlementFileId = fileId,
            PaymentReference = "P-789",
            Amount = 100m,
            PaidAt = DateTime.UtcNow
        };

        var differences = new ReconciliationService().Compare(
            fileId,
            new List<Payment> { payment },
            new List<SettlementEntry> { entry });

        var difference = Assert.Single(differences);
        Assert.Equal(DifferenceType.UnknownSettled, difference.DifferenceType);
        Assert.Equal(payment.Id, difference.PaymentId);
        Assert.Equal(entry.Id, difference.SettlementEntryId);
        Assert.Equal(PaymentState.Unknown, payment.Status);   // reconciliation never changes a payment
    }

    [Fact]
    public void Compare_WhenUnknownPaymentIsMissingFromSettlementFile_FlagsItAndKeepsItUnknown()
    {
        var fileId = Guid.NewGuid();

        var payment = new Payment
        {
            Reference = "P-999",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            BillAmount = 100m,
            IdempotencyKey = "key-999",
            RequestHash = "hash-999",
            Status = PaymentState.Unknown
        };

        var differences = new ReconciliationService().Compare(
            fileId,
            new List<Payment> { payment },
            new List<SettlementEntry>());

        var difference = Assert.Single(differences);
        Assert.Equal(DifferenceType.UnknownNotInFile, difference.DifferenceType);
        Assert.Equal(payment.Id, difference.PaymentId);
        Assert.Null(difference.SettlementEntryId);
        Assert.Equal(PaymentState.Unknown, payment.Status);
    }

    [Theory]
    [InlineData(PaymentState.Failed)]
    [InlineData(PaymentState.Refunded)]   // a refused payment ends as Refunded, not Failed
    [InlineData(PaymentState.Rejected)]
    public void Compare_WhenPaymentThatDidNotCompleteIsInSettlementFile_ReturnsFailedButSettled(
        PaymentState status)
    {
        var fileId = Guid.NewGuid();

        var payment = new Payment
        {
            Reference = "P-456",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            BillAmount = 100m,
            IdempotencyKey = "key-456",
            RequestHash = "hash-456",
            Status = status
        };

        var entry = new SettlementEntry
        {
            Id = Guid.NewGuid(),
            SettlementFileId = fileId,
            PaymentReference = "P-456",
            Amount = 100m,
            PaidAt = DateTime.UtcNow
        };

        var differences = new ReconciliationService().Compare(
            fileId,
            new List<Payment> { payment },
            new List<SettlementEntry> { entry });

        var difference = Assert.Single(differences);
        Assert.Equal(DifferenceType.FailedButSettled, difference.DifferenceType);
        Assert.Equal(status, payment.Status);
    }
   




}
