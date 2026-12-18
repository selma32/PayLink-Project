using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class RefundServiceTests : IAsyncLifetime
{
    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")
        ?? "Host=localhost;Port=5432;Database=paylink_test;Username=paylink;Password=paylink_dev";

    private static AppDbContext NewContext()
        => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        var dbName = new Npgsql.NpgsqlConnectionStringBuilder(ConnectionString).Database;
        if (dbName is null || !dbName.EndsWith("_test"))
            throw new InvalidOperationException($"Refusing to delete database '{dbName}': the name must end with _test.");

        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ---------- requesting ----------

    [Fact]
    public async Task A_customer_can_request_a_refund_and_the_payment_stays_completed()
    {
        var s = await ArrangeAsync();

        var info = await RequestAsync(s.CustomerId, s.Reference, "paid by mistake");

        Assert.Equal(ReviewStatus.Pending, info.Status);
        Assert.Equal(352.50m, info.Amount);
        await using var db = NewContext();
        Assert.Equal(PaymentState.Completed, (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == s.PaymentId)).Status);
        Assert.Single(await new RefundService(db, new AuditWriter(db)).ListPendingAsync(s.SupportId));   // support can see it
    }

    [Fact]
    public async Task A_payment_that_is_not_completed_cannot_be_refunded_and_no_request_is_created()
    {
        var s = await ArrangeAsync(PaymentState.Failed);

        var ex = await Assert.ThrowsAsync<RefundException>(() => RequestAsync(s.CustomerId, s.Reference));

        Assert.Equal(RefundError.NotCompleted, ex.Kind);
        await using var db = NewContext();
        Assert.False(await db.RefundRequests.AnyAsync());
    }

    [Fact]
    public async Task A_customer_cannot_request_a_refund_for_another_customers_payment()
    {
        var s = await ArrangeAsync();
        var other = await NewUserAsync(UserRole.Customer);

        var ex = await Assert.ThrowsAsync<RefundException>(() => RequestAsync(other, s.Reference));

        Assert.Equal(RefundError.Forbidden, ex.Kind);
        await using var db = NewContext();
        Assert.False(await db.RefundRequests.AnyAsync());
    }

    [Fact]
    public async Task A_second_request_for_the_same_payment_is_refused_while_pending_and_after_approval()
    {
        var s = await ArrangeAsync();
        var first = await RequestAsync(s.CustomerId, s.Reference);

        var whilePending = await Assert.ThrowsAsync<RefundException>(() => RequestAsync(s.CustomerId, s.Reference));
        await ReviewAsync(r => r.ApproveAsync(first.RequestId, s.SupportId, "confirmed"));
        var afterApproval = await Assert.ThrowsAsync<RefundException>(() => RequestAsync(s.CustomerId, s.Reference));

        Assert.Equal(RefundError.Duplicate, whilePending.Kind);
        Assert.Equal(RefundError.Duplicate, afterApproval.Kind);   // a payment can never be refunded twice
    }

    // ---------- approving ----------

    [Fact]
    public async Task Approving_gives_the_full_amount_back_through_ledger_entries_that_add_up_to_zero()
    {
        var s = await ArrangeAsync();
        var before = await BalanceAsync(s.WalletId);
        Assert.Equal(147.50m, before.Available);                  // 500 - 352.50
        var request = await RequestAsync(s.CustomerId, s.Reference);

        await ReviewAsync(r => r.ApproveAsync(request.RequestId, s.SupportId, "customer paid the wrong meter"));

        var after = await BalanceAsync(s.WalletId);
        Assert.Equal(500.00m, after.Available);                   // bill 350 + fee 2.50 are back
        Assert.Equal(0m, after.Held);

        await using var db = NewContext();
        var refundEntries = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.EntryType == LedgerEntryType.Refund).ToListAsync();
        Assert.Equal(3, refundEntries.Count);                     // customer, biller, fee income
        Assert.Equal(0m, refundEntries.Sum(e => e.Amount));
        Assert.Single(refundEntries.Select(e => e.TransactionId).Distinct());
        Assert.All(refundEntries, e => Assert.Equal(request.RequestId, e.RefundRequestId));

        // the biller and fee wallets are back to zero too
        Assert.Equal(0m, await db.LedgerEntries.Where(e => e.WalletId != s.WalletId).SumAsync(e => e.Amount));

        // the payment is still Completed, the request is Approved
        Assert.Equal(PaymentState.Completed, (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == s.PaymentId)).Status);
        Assert.Equal(ReviewStatus.Approved, (await db.RefundRequests.AsNoTracking().SingleAsync(r => r.Id == request.RequestId)).Status);
    }

    [Fact]
    public async Task Approving_is_audited_with_who_when_and_why()
    {
        var s = await ArrangeAsync();
        var request = await RequestAsync(s.CustomerId, s.Reference);

        await ReviewAsync(r => r.ApproveAsync(request.RequestId, s.SupportId, "customer paid the wrong meter"));

        await using var db = NewContext();
        var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == request.RequestId.ToString());
        Assert.Equal(s.SupportId, audit.ActorId);                           // who
        Assert.Equal("customer paid the wrong meter", audit.Reason);        // why
        Assert.Equal("APPROVE_REFUND", audit.Action);
        Assert.Equal(s.Reference, audit.PaymentReference);
    }

    [Fact]
    public async Task Two_approvals_at_the_same_moment_refund_only_once()
    {
        var s = await ArrangeAsync();
        var request = await RequestAsync(s.CustomerId, s.Reference);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<RefundError?> TryApproveAsync()
        {
            await using var db = NewContext();
            var service = new RefundService(db, new AuditWriter(db));
            await gate.Task;
            try { await service.ApproveAsync(request.RequestId, s.SupportId, "ok"); return null; }
            catch (RefundException ex) { return ex.Kind; }
        }
        var a = TryApproveAsync();
        var b = TryApproveAsync();
        gate.SetResult();
        var results = await Task.WhenAll(a, b);

        Assert.Equal(1, results.Count(r => r is null));
        Assert.Equal(1, results.Count(r => r == RefundError.AlreadyReviewed));
        Assert.Equal(500.00m, (await BalanceAsync(s.WalletId)).Available);   // credited once, not twice
    }

    // ---------- rejecting ----------

    [Fact]
    public async Task Rejecting_keeps_the_balance_and_the_customer_can_read_the_reason()
    {
        var s = await ArrangeAsync();
        var request = await RequestAsync(s.CustomerId, s.Reference);

        await ReviewAsync(r => r.RejectAsync(request.RequestId, s.SupportId, "the bill was already used"));

        Assert.Equal(147.50m, (await BalanceAsync(s.WalletId)).Available);   // unchanged
        await using var db = NewContext();
        Assert.False(await db.LedgerEntries.AnyAsync(e => e.EntryType == LedgerEntryType.Refund));
        var latest = await new RefundService(db, new AuditWriter(db)).GetLatestAsync(s.CustomerId, s.Reference);
        Assert.Equal(ReviewStatus.Rejected, latest!.Status);
        Assert.Equal("the bill was already used", latest.ReviewReason);
        Assert.Equal("REJECT_REFUND", (await db.AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == request.RequestId.ToString())).Action);
    }

    // ---------- rules for reviewing ----------

    [Fact]
    public async Task Only_support_can_review()
    {
        var s = await ArrangeAsync();
        var request = await RequestAsync(s.CustomerId, s.Reference);

        var ex = await Assert.ThrowsAsync<RefundException>(
            () => ReviewAsync(r => r.ApproveAsync(request.RequestId, s.CustomerId, "I want my money")));

        Assert.Equal(RefundError.Forbidden, ex.Kind);
        Assert.Equal(147.50m, (await BalanceAsync(s.WalletId)).Available);
    }

    [Fact]
    public async Task A_review_needs_a_reason()
    {
        var s = await ArrangeAsync();
        var request = await RequestAsync(s.CustomerId, s.Reference);

        var ex = await Assert.ThrowsAsync<RefundException>(
            () => ReviewAsync(r => r.RejectAsync(request.RequestId, s.SupportId, "  ")));

        Assert.Equal(RefundError.Invalid, ex.Kind);
        await using var db = NewContext();
        Assert.Equal(ReviewStatus.Pending, (await db.RefundRequests.AsNoTracking().SingleAsync(r => r.Id == request.RequestId)).Status);
    }

    [Fact]
    public async Task A_request_can_only_be_reviewed_once()
    {
        var s = await ArrangeAsync();
        var request = await RequestAsync(s.CustomerId, s.Reference);
        await ReviewAsync(r => r.RejectAsync(request.RequestId, s.SupportId, "no"));

        var ex = await Assert.ThrowsAsync<RefundException>(
            () => ReviewAsync(r => r.ApproveAsync(request.RequestId, s.SupportId, "changed my mind")));

        Assert.Equal(RefundError.AlreadyReviewed, ex.Kind);
        Assert.Equal(147.50m, (await BalanceAsync(s.WalletId)).Available);
    }

    // ---------- helpers ----------

    private record Scenario(Guid CustomerId, Guid SupportId, Guid WalletId, Guid PaymentId, string Reference);

    private static async Task<RefundRequestInfo> RequestAsync(Guid customerId, string reference, string? reason = "paid by mistake")
    {
        await using var db = NewContext();
        return await new RefundService(db, new AuditWriter(db)).RequestAsync(customerId, reference, reason);
    }

    private static async Task ReviewAsync(Func<RefundService, Task> action)
    {
        await using var db = NewContext();
        await action(new RefundService(db, new AuditWriter(db)));
    }

    private static async Task<(decimal Available, decimal Held)> BalanceAsync(Guid walletId)
    {
        await using var db = NewContext();
        var entries = await db.LedgerEntries.AsNoTracking().Where(e => e.WalletId == walletId).ToListAsync();
        var balance = new WalletBalanceCalculator().Calculate(walletId, entries);
        return (balance.Available, balance.Held);
    }

    // A customer with 500 EGP who paid a 350 EGP bill with a 2.50 EGP fee (352.50 in total) through the real wallet code.
    private static async Task<Scenario> ArrangeAsync(PaymentState state = PaymentState.Completed)
    {
        var customerId = await NewUserAsync(UserRole.Customer);
        var supportId = await NewUserAsync(UserRole.Support);

        var biller = new Biller
        {
            Id = Guid.NewGuid(),
            Code = "T" + Guid.NewGuid().ToString("N")[..12],
            Name = "Test biller",
            Category = BillerCategory.Electricity,
            IntegrationType = IntegrationType.RestJson
        };
        var service = new BillerService
        {
            Id = Guid.NewGuid(),
            BillerId = biller.Id,
            Name = "Bill",
            MinAmount = 5m,
            MaxAmount = 10000m
        };
        var wallet = new Wallet
        {
            Id = Guid.NewGuid(),
            UserId = customerId,
            WalletType = WalletType.Customer,
            Currency = "EGP"
        };
        var payment = new Payment
        {
            Reference = "P-" + Guid.NewGuid().ToString("N")[..12],
            CustomerId = customerId,
            ServiceId = service.Id,
            BillAmount = 350m,
            FeeAmount = 2.50m,
            TotalAmount = 352.50m,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            RequestHash = new string('a', 64),
            Status = state
        };

        await using (var db = NewContext())
        {
            db.AddRange(biller, service, wallet, payment);
            db.LedgerEntries.Add(new LedgerEntry
            {
                TransactionId = Guid.NewGuid(),
                WalletId = wallet.Id,
                EntryType = LedgerEntryType.TopUp,
                Bucket = BalanceBucket.Available,
                Amount = 500m
            });
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var wallets = new WalletService(db, new AuditWriter(db));
            await wallets.HoldAsync(wallet.Id, payment.Id, 352.50m);
            await wallets.ChargeAsync(payment.Id, wallet.Id, biller.Id, 350m, 2.50m);
        }

        return new Scenario(customerId, supportId, wallet.Id, payment.Id, payment.Reference);
    }

    private static async Task<Guid> NewUserAsync(UserRole role)
    {
        await using var db = NewContext();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Test",
            Phone = "01" + Random.Shared.NextInt64(100000000, 999999999),
            PasswordHash = "x",
            Role = role,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }
}