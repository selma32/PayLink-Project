using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PayLink.Api.Accounts;
using PayLink.Api.Fees;
using PayLink.Api.Fraud;
using PayLink.Api.Integrations;
using PayLink.Api.Payments;
using Xunit;

namespace PayLink.Tests.Payments;

// Tests the payment orchestration flow and re-query scheduler.
public class PaymentOrchestratorTests
{
    // Provides service information to the payment orchestrator.
    private sealed class FakeCatalog(ServiceInfo service) : IServiceLookup
    {
        public Task<ServiceInfo?> FindAsync(
            Guid serviceId,
            CancellationToken ct = default)
            => Task.FromResult<ServiceInfo?>(service);
    }
    // Provides multiple services for resilience tests.
    private sealed class MultiFakeCatalog(
        IEnumerable<ServiceInfo> services) : IServiceLookup
    {
        private readonly Dictionary<Guid, ServiceInfo> _services =
            services.ToDictionary(s => s.ServiceId);

        public Task<ServiceInfo?> FindAsync(
            Guid serviceId,
            CancellationToken ct = default)
        {
            _services.TryGetValue(serviceId, out var service);

            return Task.FromResult(service);
        }
    }
    // Provides fraud-related customer information for tests.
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

    // Simulates a fraud rule that either accepts or rejects a payment.
    private sealed class TestFraudHandler(bool reject) : FraudHandler
    {
        protected override FraudResult Check(FraudContext context)
        {
            return reject
                ? FraudResult.Reject("Test fraud rejection")
                : FraudResult.Pass();
        }
    }

    // Simulates a biller adapter during re-query tests.
    private sealed class FakeRequeryAdapter : IBillerAdapter
    {
        public string BillerCode => "ELECTROCO";

        public int RequeryCalls { get; private set; }

        public Task<BillerResult> InquireAsync(
            string accountNumber,
            CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<BillerResult> PayAsync(
            string paymentReference,
            string accountNumber,
            decimal amount,
            CancellationToken ct = default)
            => throw new NotImplementedException();

        // Returns a successful result whenever the scheduler re-queries.
        public Task<BillerResult> RequeryAsync(
            string paymentReference,
            CancellationToken ct = default)
        {
            RequeryCalls++;

            return Task.FromResult(
                new BillerResult(BillerOutcome.Success));
        }
    }

    // Simulates wallet operations and tracks their calls.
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

        // Simulates holding money before calling the biller.
        public Task<HoldResult> HoldAsync(
            Guid walletId,
            Guid paymentId,
            decimal amount)
        {
            HoldCalls++;
            LastHoldAmount = amount;

            return Task.FromResult(HoldResult);
        }

        // Simulates charging the held amount after biller confirmation.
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

        // Simulates releasing the hold after a refused payment.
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

    // Simulates the biller payment operation.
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

    // Simulates multiple independent billers, including one unavailable biller.
    private sealed class MultiFakeBiller : IBillerPayer
    {
        public List<string> CalledBillers { get; } = new();

        public async Task<BillerResult> PayAsync(
            string billerCode,
            string paymentReference,
            decimal amount,
            string billReference,
            CancellationToken cancellationToken = default)
        {
            CalledBillers.Add(billerCode);

            // Simulates one biller being unavailable.
            if (billerCode == "TOPUPNET")
                throw new HttpRequestException("TopUpNet is unavailable");

            return new BillerResult(BillerOutcome.Success);
        }
    }

    // Tracks payment notifications sent by the orchestrator.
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

    // Creates the shared dependencies used by payment tests.
    private sealed class Harness
    {
        public InMemoryPaymentRepository Repository { get; } = new();

        public FakeWallet Wallet { get; set; } = new();

        public FakeBiller Biller { get; } = new();

        public FakeNotifier Notifier { get; } = new();

        public FakeFraudContextProvider Fraud { get; } = new();

        public Guid CustomerId { get; } = Guid.NewGuid();

        public Guid ServiceId { get; } = Guid.NewGuid();

        // Keeps service information available to both the orchestrator and scheduler.
        public ServiceInfo Service { get; }

        public PaymentOrchestrator Orchestrator { get; }

        public Harness()
        {
            // Creates the service information shared by the tests.
            Service = new ServiceInfo(
                ServiceId,
                Guid.NewGuid(),
                "ELECTROCO",
                "Electricity",
                true);

            Orchestrator = new PaymentOrchestrator(
                new PaymentService(Repository),
                Repository,
                new FakeCatalog(Service),
                new FeeCalculator(),
                Fraud,
                new TestFraudHandler(false),
                Wallet,
                Biller,
                Notifier,
                TimeProvider.System);
        }

        // Creates a standard payment request for the tests.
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

        // Uses a rejecting fraud rule for this test.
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

        // The scheduler is responsible for setting the next re-query time.
        Assert.Null(payment.NextRequeryAt);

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

    // Task 5: Tests refused payment handling and hold release.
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
            new[]
            {
                PaymentState.FundsHeld,
                PaymentState.SentToBiller,
                PaymentState.Failed,
                PaymentState.Refunded
            },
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

        // The orchestrator marks the payment Unknown.
        // The scheduler schedules the first re-query after one minute.
        Assert.Null(payment.NextRequeryAt);

        Assert.Equal(1, harness.Notifier.Processing);
    }

    // Task 6: Tests that the scheduler re-queries an Unknown payment.
    [Fact]
    public async Task Scheduler_RequeriesUnknownPayment_AndCompletesItOnSuccess()
    {
        // Arrange
        var h = new Harness();

        var payment = new Payment
        {
            Reference = "PAY-001",
            CustomerId = h.CustomerId,
            ServiceId = h.ServiceId,
            IdempotencyKey = "requery-key",
            RequestHash = "test-hash",
            BillAmount = 100m,
            FeeAmount = 2.50m,
            TotalAmount = 102.50m,
            Status = PaymentState.Unknown,
            RequeryCount = 1,
            NextRequeryAt = DateTime.UtcNow.AddMinutes(-1),
            BillerPaymentRef = "BILLER-REF"
        };

        h.Repository.Add(payment);

        var adapter = new FakeRequeryAdapter();

        // Registers the dependencies required by the scheduler.
        var services = new ServiceCollection();

        services.AddLogging();

        services.AddScoped<IPaymentRepository>(_ => h.Repository);

        services.AddScoped<IServiceLookup>(
            _ => new FakeCatalog(h.Service));

        services.AddScoped<PaymentOrchestrator>(
            _ => h.Orchestrator);

        services.AddSingleton<IBillerAdapter>(adapter);

        using var provider = services.BuildServiceProvider();

        var scheduler = new PaymentRequeryScheduler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<PaymentRequeryScheduler>>());

        // Act
        await scheduler.StartAsync(CancellationToken.None);

        try
        {
            // Wait until the scheduler processes the payment.
            var timeout = DateTime.UtcNow.AddSeconds(5);

            while (payment.Status == PaymentState.Unknown &&
                   DateTime.UtcNow < timeout)
            {
                await Task.Delay(50);
            }
        }
        finally
        {
            // Stops the background scheduler after the test.
            using var stopTimeout =
                new CancellationTokenSource(TimeSpan.FromSeconds(3));

            await scheduler.StopAsync(stopTimeout.Token);
        }

        // Assert
        Assert.Equal(1, adapter.RequeryCalls);
        Assert.Equal(PaymentState.Completed, payment.Status);

        Assert.Equal(1, h.Wallet.ChargeCalls);
        Assert.Equal(0, h.Wallet.ReleaseCalls);

        Assert.Equal(1, h.Notifier.Completed);

        Assert.Null(payment.NextRequeryAt);
    }

    // Task 7: Verifies that one unavailable biller does not affect others.
    [Fact]
    public async Task One_biller_down_does_not_prevent_other_payments()
    {
        // Arrange
        var repository = new InMemoryPaymentRepository();
        var wallet = new FakeWallet();
        var fraud = new FakeFraudContextProvider();
        var notifier = new FakeNotifier();
        var biller = new MultiFakeBiller();

        var customerId = Guid.NewGuid();

        var services = new[]
        {
        new ServiceInfo(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ELECTROCO",
            "Electricity",
            true),

        new ServiceInfo(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "TOPUPNET",
            "Electricity",
            true),

        new ServiceInfo(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "NETCO",
            "Electricity",
            true)
    };

        var orchestrator = new PaymentOrchestrator(
            new PaymentService(repository),
            repository,
            new MultiFakeCatalog(services),
            new FeeCalculator(),
            fraud,
            new TestFraudHandler(false),
            wallet,
            biller,
            notifier,
            TimeProvider.System);

        // Creates one payment request for each biller.
        var requests = services.Select((service, index) =>
            new PaymentRequest(
                customerId,
                service.ServiceId,
                $"RESILIENCE-{index}",
                100m,
                $"BILL-{index}"));

        // Act
        var payments = await Task.WhenAll(
            requests.Select(request => orchestrator.PayAsync(request)));

        // Assert
        Assert.Equal(PaymentState.Completed, payments[0].Status);
        Assert.Equal(PaymentState.Unknown, payments[1].Status);
        Assert.Equal(PaymentState.Completed, payments[2].Status);

        // All three billers were called.
        Assert.Equal(3, biller.CalledBillers.Count);

        // Successful payments are charged.
        Assert.Equal(2, wallet.ChargeCalls);

        // The unavailable biller's hold is preserved.
        Assert.Equal(0, wallet.ReleaseCalls);

        // Two completed payments and one processing payment.
        Assert.Equal(2, notifier.Completed);
        Assert.Equal(1, notifier.Processing);
    }
    //Verifies daily payment counts and financial totals.
    [Fact]
    public async Task Daily_totals_include_correct_status_counts_and_completed_amounts()
    {
        // Arrange
        var repository = new InMemoryPaymentRepository();

        var startUtc = new DateTime(
            2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);

        var endUtc = startUtc.AddDays(1);

        // Creates payments with different statuses on the same day.
        repository.Add(new Payment
        {
            Reference = "DAILY-001",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            IdempotencyKey = "daily-1",
            RequestHash = "hash-1",
            BillAmount = 100m,
            FeeAmount = 2.50m,
            TotalAmount = 102.50m,
            Status = PaymentState.Completed,
            CreatedAt = startUtc.AddHours(2)
        });

        repository.Add(new Payment
        {
            Reference = "DAILY-002",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            IdempotencyKey = "daily-2",
            RequestHash = "hash-2",
            BillAmount = 200m,
            FeeAmount = 2.50m,
            TotalAmount = 202.50m,
            Status = PaymentState.Completed,
            CreatedAt = startUtc.AddHours(4)
        });

        repository.Add(new Payment
        {
            Reference = "DAILY-003",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            IdempotencyKey = "daily-3",
            RequestHash = "hash-3",
            BillAmount = 300m,
            FeeAmount = 2.50m,
            TotalAmount = 302.50m,
            Status = PaymentState.Refunded,
            CreatedAt = startUtc.AddHours(6)
        });

        repository.Add(new Payment
        {
            Reference = "DAILY-004",
            CustomerId = Guid.NewGuid(),
            ServiceId = Guid.NewGuid(),
            IdempotencyKey = "daily-4",
            RequestHash = "hash-4",
            BillAmount = 400m,
            FeeAmount = 2.50m,
            TotalAmount = 402.50m,
            Status = PaymentState.Unknown,
            CreatedAt = startUtc.AddHours(8)
        });

        // Act
        var totals = await repository.GetDailyTotalsAsync(
            startUtc,
            endUtc);

        // Assert
        Assert.Equal(4, totals.TotalPayments);
        Assert.Equal(2, totals.SuccessfulPayments);
        Assert.Equal(1, totals.FailedPayments);
        Assert.Equal(1, totals.PendingPayments);

        // Financial totals include completed payments only.
        Assert.Equal(300m, totals.TotalBillAmount);
        Assert.Equal(5m, totals.TotalFees);
        Assert.Equal(305m, totals.TotalAmount);
    }

    //Verifies that an empty day returns zero totals.
    [Fact]
    public async Task Daily_totals_return_zero_when_no_payments_exist()
    {
        // Arrange
        var repository = new InMemoryPaymentRepository();

        var startUtc = new DateTime(
            2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);

        // Act
        var totals = await repository.GetDailyTotalsAsync(
            startUtc,
            startUtc.AddDays(1));

        // Assert
        Assert.Equal(0, totals.TotalPayments);
        Assert.Equal(0, totals.SuccessfulPayments);
        Assert.Equal(0, totals.FailedPayments);
        Assert.Equal(0, totals.PendingPayments);
        Assert.Equal(0m, totals.TotalBillAmount);
        Assert.Equal(0m, totals.TotalFees);
        Assert.Equal(0m, totals.TotalAmount);
    }
}