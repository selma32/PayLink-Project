using PayLink.Api.Accounts;
using PayLink.Api.Fees;
using PayLink.Api.Fraud;
using PayLink.Api.Integrations;
using PayLink.Api.Payments;
using Xunit;

namespace PayLink.Tests.Payments;

public class PaymentOrchestratorTests
{
    private sealed class FakeCatalog(ServiceInfo service) : IServiceLookup
    {
        public Task<ServiceInfo?> FindAsync(
            Guid serviceId,
            CancellationToken ct = default)
            => Task.FromResult<ServiceInfo?>(service);
    }

    private sealed class FakeFraudContextProvider : IFraudContextProvider
    {
        public bool IsBlocked { get; set; }

        public Task<FraudContext> GetAsync(
            Guid customerId,
            decimal billAmount,
            CancellationToken ct = default)
        {
            return Task.FromResult(
                new FraudContext(
                    customerId,
                    billAmount,
                    IsBlocked));
        }
    }

    private sealed class TestFraudHandler(bool reject) : FraudHandler
    {
        protected override FraudResult Check(FraudContext context)
        {
            return reject
                ? FraudResult.Reject("Test fraud rejection")
                : FraudResult.Pass();
        }
    }

    private sealed class FakeWallet : IWalletService
    {
        public HoldResult HoldResult { get; set; } = HoldResult.Held;

        public int HoldCalls;
        public int ChargeCalls;
        public int ReleaseCalls;
        public decimal LastReleaseAmount;

        public decimal LastHoldAmount;

        public Task<Guid> GetCustomerWalletIdAsync(Guid customerId)
            => Task.FromResult(Guid.NewGuid());

        public Task<HoldResult> HoldAsync(
            Guid walletId,
            Guid paymentId,
            decimal amount)
        {
            HoldCalls++;
            LastHoldAmount = amount;

            return Task.FromResult(HoldResult);
        }

        public Task ChargeAsync(
            Guid paymentId,
            Guid walletId,
            Guid billerId,
            decimal billAmount,
            decimal feeAmount)
        {
            ChargeCalls++;
            return Task.CompletedTask;
        }

        public Task ReleaseAsync(
            Guid paymentId,
            Guid walletId,
            decimal amount)
        {
            ReleaseCalls++;
            LastReleaseAmount = amount;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBiller : IBillerPayer
    {
        public BillerResult Result { get; set; } =
            new(BillerOutcome.Success);

        public bool ThrowException { get; set; }

        public int Calls { get; set; }
        public bool Throw { get; set; }
        public TimeSpan Delay { get; set; } = TimeSpan.Zero;
        public async Task<BillerResult> PayAsync(
            string billerCode,
            string paymentReference,
            decimal amount,
            string billReference,
            CancellationToken cancellationToken = default)
        {
            Calls++;

            if (ThrowException)
                throw new HttpRequestException("Biller unavailable");

            if (Delay > TimeSpan.Zero)
                await Task.Delay(Delay, cancellationToken);


            return Result;
        }
    }

    private sealed class FakeNotifier : IPaymentNotifier
    {
        public int Completed;
        public int Processing;

        public List<string> FailedReasons { get; } = new();

        public void PaymentCompleted(Payment payment)
            => Completed++;

        public void PaymentFailed(Payment payment, string reason)
            => FailedReasons.Add(reason);

        public void PaymentProcessing(Payment payment)
            => Processing++;
    }

    private sealed class Harness
    {
        public InMemoryPaymentRepository Repository { get; } = new();

        public FakeWallet Wallet { get; set; } = new();

        public FakeBiller Biller { get; } = new();

        public FakeNotifier Notifier { get; } = new();

        public FakeFraudContextProvider Fraud { get; } = new();

        public Guid CustomerId { get; } = Guid.NewGuid();

        public Guid ServiceId { get; } = Guid.NewGuid();

        public PaymentOrchestrator Orchestrator { get; }

        public Harness()
        {
            var service = new ServiceInfo(
                ServiceId,
                Guid.NewGuid(),
                "ELECTROCO",
                "Electricity",
                true);

            Orchestrator = new PaymentOrchestrator(
                new PaymentService(Repository),
                Repository,
                new FakeCatalog(service),
                new FeeCalculator(),
                Fraud,
                new TestFraudHandler(false),
                Wallet,
                Biller,
                Notifier,
                TimeProvider.System);
        }

        public PaymentRequest Request(string key = "K1")
        {
            return new PaymentRequest(
                CustomerId,
                ServiceId,
                key,
                350m,
                "METER-001");
        }
    }

    [Fact]
    public async Task Confirmed_payment_is_held_charged_and_completed()
    {
        var h = new Harness();

        var payment = await h.Orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.Completed, payment.Status);
        Assert.Equal(352.50m, h.Wallet.LastHoldAmount);
        Assert.Equal(1, h.Wallet.HoldCalls);
        Assert.Equal(1, h.Wallet.ChargeCalls);
        Assert.Equal(0, h.Wallet.ReleaseCalls);
        Assert.Equal(1, h.Notifier.Completed);
        Assert.Equal(1, h.Biller.Calls);
    }
        [Fact]
    public async Task Promotional_biller_pays_no_fee_during_the_promotion()
    {
        var h = new Harness();

        var service = new ServiceInfo(
            h.ServiceId,
            Guid.NewGuid(),
            "ELECTROCO",
            "Electricity",
            true);

        var today = DateTime.UtcNow.Date;
        var promotionCalculator = new FeeCalculator(new FeeSettings
        {
            PromotionalBiller = "ELECTROCO",
            PromotionStartDate = today.AddDays(-2),
            PromotionEndDate = today.AddDays(2)
        });

        var orchestrator = new PaymentOrchestrator(
            new PaymentService(h.Repository),
            h.Repository,
            new FakeCatalog(service),
            promotionCalculator,
            h.Fraud,
            new TestFraudHandler(false),
            h.Wallet,
            h.Biller,
            h.Notifier,
            TimeProvider.System);

        var payment = await orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.Completed, payment.Status);
        Assert.Equal(0m, payment.FeeAmount);
        Assert.Equal(350m, h.Wallet.LastHoldAmount);
    }

    [Fact]
    public async Task Fraud_rejection_does_not_hold_money()
    {
        var h = new Harness();

        h.Fraud.IsBlocked = true;

        // Use a rejecting fraud rule.
        var service = new ServiceInfo(
            h.ServiceId,
            Guid.NewGuid(),
            "ELECTROCO",
            "Electricity",
            true);

        var orchestrator = new PaymentOrchestrator(
            new PaymentService(h.Repository),
            h.Repository,
            new FakeCatalog(service),
            new FeeCalculator(),
            h.Fraud,
            new TestFraudHandler(true),
            h.Wallet,
            h.Biller,
            h.Notifier,
            TimeProvider.System);

        var payment = await orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.Rejected, payment.Status);
        Assert.Equal(0, h.Wallet.HoldCalls);
        Assert.Equal(0, h.Biller.Calls);
        Assert.Single(h.Notifier.FailedReasons);
    }

    [Fact]
    public async Task Insufficient_funds_rejects_payment()
    {
        var h = new Harness();

        h.Wallet.HoldResult = HoldResult.InsufficientFunds;

        var payment = await h.Orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.Rejected, payment.Status);
        Assert.Equal(1, h.Wallet.HoldCalls);
        Assert.Equal(0, h.Biller.Calls);
    }

    [Fact]
    public async Task Timeout_makes_payment_unknown_and_keeps_hold()
    {
        var h = new Harness();

        h.Biller.Result = new BillerResult(BillerOutcome.Timeout);

        var payment = await h.Orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.Unknown, payment.Status);
        Assert.Equal(0, h.Wallet.ChargeCalls);
        Assert.Equal(0, h.Wallet.ReleaseCalls);
        Assert.NotNull(payment.NextRequeryAt);
        Assert.Equal(1, h.Notifier.Processing);
    }

    [Fact]
    public async Task Biller_exception_is_treated_as_unknown()
    {
        var h = new Harness();

        h.Biller.ThrowException = true;

        var payment = await h.Orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.Unknown, payment.Status);
        Assert.Equal(0, h.Wallet.ChargeCalls);
        Assert.Equal(0, h.Wallet.ReleaseCalls);
        Assert.Equal(1, h.Notifier.Processing);
    }

    [Fact]
    public async Task Repeated_request_does_not_call_biller_twice()
    {
        var h = new Harness();

        var first = await h.Orchestrator.PayAsync(h.Request());

        var second = await h.Orchestrator.PayAsync(h.Request());

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, h.Biller.Calls);
        Assert.Equal(1, h.Wallet.HoldCalls);
    }

    [Fact]
    public async Task Pending_payment_remains_sent_to_biller_without_charging_or_releasing()
    {
        var h = new Harness();

        h.Biller.Result = new BillerResult(BillerOutcome.Pending);

        var payment = await h.Orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.SentToBiller, payment.Status);
        Assert.Equal(1, h.Wallet.HoldCalls);
        Assert.Equal(0, h.Wallet.ChargeCalls);
        Assert.Equal(0, h.Wallet.ReleaseCalls);
        Assert.Equal(1, h.Notifier.Processing);
        Assert.Equal(1, h.Biller.Calls);
    }

    //Task 5 tests
    [Fact]
    public async Task Refused_payment_releases_hold_and_becomes_refunded()
    {
        var h = new Harness();

        h.Biller.Result = new BillerResult(
            BillerOutcome.Refused,
            Reason: "Invalid bill reference");

        var payment = await h.Orchestrator.PayAsync(h.Request());

        Assert.Equal(PaymentState.Refunded, payment.Status);
        Assert.Equal("Invalid bill reference", payment.FailureReason);
        Assert.Equal(1, h.Wallet.HoldCalls);
        Assert.Equal(1, h.Wallet.ReleaseCalls);
        Assert.Equal(payment.TotalAmount, h.Wallet.LastReleaseAmount);
        Assert.Equal(0, h.Wallet.ChargeCalls);
        Assert.Single(h.Notifier.FailedReasons);

        Assert.Equal("Invalid bill reference", h.Notifier.FailedReasons[0]);

        Assert.Equal(
            new[] {
            PaymentState.FundsHeld,
            PaymentState.SentToBiller,
            PaymentState.Failed,
            PaymentState.Refunded },
            payment.History.Select(x => x.ToStatus));
    }

    [Fact]
    public async Task PayAsync_WhenBillerTimesOut_ShouldKeepHoldAndSetUnknown()
    {
        var harness = new Harness();

        harness.Biller.Delay = TimeSpan.FromSeconds(11);

        var request = new PaymentRequest(
            harness.CustomerId,
            harness.ServiceId,
            "timeout-key",
            100m,
            "bill-123");

        var payment = await harness.Orchestrator.PayAsync(request);

        Assert.Equal(PaymentState.Unknown, payment.Status);
        Assert.Equal(0, harness.Wallet.ReleaseCalls);
        Assert.Equal(0, harness.Wallet.ChargeCalls);

        Assert.NotNull(payment.NextRequeryAt);

        Assert.Equal(
            DateTime.UtcNow.AddMinutes(1).Minute,
            payment.NextRequeryAt.Value.Minute);

        Assert.Equal(1, harness.Notifier.Processing);
    }


}