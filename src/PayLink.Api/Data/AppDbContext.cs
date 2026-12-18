using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Fees;
using PayLink.Api.Payments;
using PayLink.Api.Integrations;
using PayLink.Api.Notifications;
using PayLink.Api.Reconciliation;

namespace PayLink.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Topup> Topups => Set<Topup>();
    public DbSet<Biller> Billers => Set<Biller>();
    public DbSet<BillerService> BillerServices => Set<BillerService>();
    public DbSet<ServiceInputField> ServiceInputFields => Set<ServiceInputField>();
    public DbSet<FeeRule> FeeRules => Set<FeeRule>();
    public DbSet<FeeTier> FeeTiers => Set<FeeTier>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentInput> PaymentInputs => Set<PaymentInput>();
    public DbSet<PaymentStatusHistory> PaymentStatusHistories => Set<PaymentStatusHistory>();
    public DbSet<Commission> Commissions => Set<Commission>();
    public DbSet<RefundRequest> RefundRequests => Set<RefundRequest>();
    public DbSet<VerificationRequest> VerificationRequests => Set<VerificationRequest>();
    public DbSet<BillerInteraction> BillerInteractions => Set<BillerInteraction>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SettlementFile> SettlementFiles => Set<SettlementFile>();
    public DbSet<SettlementEntry> SettlementEntries => Set<SettlementEntry>();
    public DbSet<ReconciliationDifference> ReconciliationDifferences => Set<ReconciliationDifference>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // ----- users -----
        b.Entity<User>(e =>
        {
            e.HasIndex(u => u.Phone).IsUnique();                       // no two users with the same phone
            e.Property(u => u.Phone).HasMaxLength(20);
            e.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(u => u.VerificationLevel).HasConversion<string>().HasMaxLength(20);
            e.Property(u => u.Status).HasConversion<string>().HasMaxLength(20);
        });

        // ----- wallets -----
        b.Entity<Wallet>(e =>
        {


            e.Property(w => w.WalletType).HasConversion<string>().HasMaxLength(30);
            e.Property(w => w.Currency).HasMaxLength(3);
            e.HasOne<User>().WithMany().HasForeignKey(w => w.UserId)   // a wallet belongs to a user
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Biller>().WithMany().HasForeignKey(w => w.BillerId)
                .OnDelete(DeleteBehavior.Restrict);



            // one wallet of each type per user
            e.HasIndex(w => new { w.UserId, w.WalletType })
                .IsUnique()
                .HasFilter("\"UserId\" IS NOT NULL");


            // one payable wallet per biller
            e.HasIndex(w => w.BillerId)
                 .IsUnique()
                 .HasFilter("\"BillerId\" IS NOT NULL");


            // only one system wallet of each type (FeeIncome, ExternalFunding)
            e.HasIndex(w => w.WalletType)
                .IsUnique()
                .HasFilter("\"UserId\" IS NULL AND \"BillerId\" IS NULL");


            // who may own what
            e.ToTable(t => t.HasCheckConstraint("CK_Wallets_Owner",
            "(\"WalletType\" IN ('Customer','Agent') AND \"UserId\" IS NOT NULL AND \"BillerId\" IS NULL) " +
            "OR (\"WalletType\" = 'BillerPayable' AND \"BillerId\" IS NOT NULL AND \"UserId\" IS NULL) " +
            "OR (\"WalletType\" IN ('FeeIncome','ExternalFunding') AND \"UserId\" IS NULL AND \"BillerId\" IS NULL)"));


        });

        // ----- ledger_entries -----
        b.Entity<LedgerEntry>(e =>
        {
            e.Property(l => l.Amount).HasPrecision(12, 2);             // decimal(12,2), exact money
            e.Property(l => l.EntryType).HasConversion<string>().HasMaxLength(20);
            e.Property(l => l.Bucket).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(l => l.WalletId);                               // balances read all entries of a wallet
            e.HasIndex(l => l.TransactionId);
            e.HasOne<Wallet>().WithMany().HasForeignKey(l => l.WalletId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(l => l.CreatedBy)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LedgerEntry>().WithMany().HasForeignKey(l => l.ReversesEntryId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Topup>().WithMany().HasForeignKey(l => l.TopupId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Payment>().WithMany().HasForeignKey(l => l.PaymentId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<RefundRequest>().WithMany().HasForeignKey(l => l.RefundRequestId)
                .OnDelete(DeleteBehavior.Restrict);

        });

        // ----- topups -----
        b.Entity<Topup>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.SourceType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.IdempotencyKey).HasMaxLength(100);
            e.Property(x => x.RequestHash).HasMaxLength(100);
            e.Property(x => x.DeclineReason).HasMaxLength(200);
            e.HasIndex(x => new { x.WalletId, x.IdempotencyKey }).IsUnique();   // no duplicate top-up
            e.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AgentId)
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Topups_Amount", "\"Amount\" > 0");
                t.HasCheckConstraint("CK_Topups_Agent",
                    "(\"SourceType\" = 'AgentCash' AND \"AgentId\" IS NOT NULL) OR " +
                    "(\"SourceType\" = 'SimulatedCard' AND \"AgentId\" IS NULL)");
            });
        });


        // ----- billers -----
        b.Entity<Biller>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();                 // no two billers with the same code
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.BaseUrl).HasMaxLength(300);
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.IntegrationType).HasConversion<string>().HasMaxLength(20);
        });

        // ----- biller_services -----
        b.Entity<BillerService>(e =>
       {
           e.Property(x => x.Name).HasMaxLength(100);
           e.Property(x => x.MinAmount).HasPrecision(12, 2);
           e.Property(x => x.MaxAmount).HasPrecision(12, 2);
           e.HasOne<Biller>().WithMany().HasForeignKey(x => x.BillerId)
                .OnDelete(DeleteBehavior.Restrict);
           e.ToTable(t => t.HasCheckConstraint("CK_BillerServices_MinMax", "\"MinAmount\" <= \"MaxAmount\""));
       });

        // ----- service_input_fields -----
        b.Entity<ServiceInputField>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.FieldType).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ServiceId, x.Name }).IsUnique();   // a service cannot list the same field twice
            e.HasOne<BillerService>().WithMany().HasForeignKey(x => x.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ----- fee_rules -----
        b.Entity<FeeRule>(e =>
        {
            e.HasIndex(x => x.BillerId).IsUnique();               // one rule set per biller
            e.Property(x => x.FeeType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.FixedAmount).HasPrecision(12, 2);
            e.Property(x => x.MinFee).HasPrecision(12, 2);
            e.Property(x => x.Percentage).HasPrecision(6, 4);     // 0.0150
            e.Property(x => x.CommissionRate).HasPrecision(6, 4); // 0.4000
            e.HasOne<Biller>().WithMany().HasForeignKey(x => x.BillerId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UpdatedBy)
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_FeeRules_Promo",
                    "(\"PromoStartDate\" IS NULL AND \"PromoEndDate\" IS NULL) OR " +
                    "(\"PromoStartDate\" IS NOT NULL AND \"PromoEndDate\" IS NOT NULL AND \"PromoStartDate\" <= \"PromoEndDate\")");
                t.HasCheckConstraint("CK_FeeRules_Commission",
                    "\"CommissionRate\" >= 0 AND \"CommissionRate\" <= 1");
            });
        });

        // ----- fee_tiers -----
        b.Entity<FeeTier>(e =>
        {
            e.HasIndex(x => x.FeeRuleId);
            e.Property(x => x.UpToAmount).HasPrecision(12, 2);
            e.Property(x => x.FeeAmount).HasPrecision(12, 2);
            e.HasOne<FeeRule>().WithMany().HasForeignKey(x => x.FeeRuleId)
                .OnDelete(DeleteBehavior.Cascade);                // deleting a rule removes its tiers
        });

        // ----- system_settings -----
        b.Entity<SystemSetting>(e =>
        {
            e.HasKey(x => x.SettingKey);                          // the key is the primary key
            e.Property(x => x.SettingKey).HasMaxLength(60);
            e.Property(x => x.SettingValue).HasMaxLength(200);
            e.Property(x => x.ValueType).HasConversion<string>().HasMaxLength(20);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UpdatedBy)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ----- payments -----
        b.Entity<Payment>(e =>
        {
            e.HasIndex(x => x.Reference).IsUnique();
            e.HasIndex(x => new { x.CustomerId, x.IdempotencyKey }).IsUnique();   // hard case 1: no duplicate payment
            e.HasIndex(x => new { x.CustomerId, x.CreatedAt });                   // velocity rule and daily limit
            e.HasIndex(x => new { x.Status, x.NextRequeryAt });                   // the re-query job
            e.Property(x => x.Reference).HasMaxLength(50);
            e.Property(x => x.IdempotencyKey).HasMaxLength(100);
            e.Property(x => x.RequestHash).HasMaxLength(64);                      // SHA-256 as hex = 64 characters
            e.Property(x => x.FailureReason).HasMaxLength(300);
            e.Property(x => x.BillerPaymentRef).HasMaxLength(100);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);   // saved as "FundsHeld"
            e.Property(x => x.BillAmount).HasPrecision(12, 2);
            e.Property(x => x.FeeAmount).HasPrecision(12, 2);
            e.Property(x => x.TotalAmount).HasPrecision(12, 2);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BillerService>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Payments_Total", "\"TotalAmount\" = \"BillAmount\" + \"FeeAmount\"");
                t.HasCheckConstraint("CK_Payments_Requery", "\"RequeryCount\" BETWEEN 0 AND 3");
            });
        });

        // ----- payment_inputs -----
        b.Entity<PaymentInput>(e =>
        {
            e.HasKey(x => new { x.PaymentId, x.FieldName });                      // composite key
            e.Property(x => x.FieldName).HasMaxLength(50);
            e.Property(x => x.Value).HasMaxLength(200);
            e.Property(x => x.FieldType).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        });

        // ----- payment_status_history -----
        b.Entity<PaymentStatusHistory>(e =>
        {
            e.HasIndex(x => x.PaymentId);
            e.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Event).HasMaxLength(50);
            e.Property(x => x.Detail).HasMaxLength(300);
            e.HasOne<Payment>().WithMany(p => p.History).HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        });

        // ----- commissions -----
        b.Entity<Commission>(e =>
        {
            e.HasIndex(x => x.PaymentId).IsUnique();                              // one commission per payment
            e.Property(x => x.Rate).HasPrecision(6, 4);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LedgerEntry>().WithMany().HasForeignKey(x => x.LedgerEntryId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Commissions_Amount", "\"Amount\" >= 0"));
        });

        // ----- refund_requests -----
        b.Entity<RefundRequest>(e =>
        {
            // only one open or approved refund per payment (US-27, scenario 6)
            e.HasIndex(x => x.PaymentId).IsUnique()
                .HasFilter("\"Status\" IN ('Pending','Approved')");
            e.HasIndex(x => x.CustomerId);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CustomerReason).HasMaxLength(300);
            e.Property(x => x.ReviewReason).HasMaxLength(300);
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ReviewedBy).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_RefundRequests_Review",
                "(\"Status\" = 'Pending' AND \"ReviewedBy\" IS NULL AND \"ReviewedAt\" IS NULL) OR " +
                "(\"Status\" <> 'Pending' AND \"ReviewedBy\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL)"));
        });

        // ----- verification_requests -----
        b.Entity<VerificationRequest>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ReviewedBy).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_VerificationRequests_Review",
                "(\"Status\" = 'Pending' AND \"ReviewedBy\" IS NULL AND \"ReviewedAt\" IS NULL) OR " +
                "(\"Status\" <> 'Pending' AND \"ReviewedBy\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL)"));
        });

        // ----- biller_interactions -----
        b.Entity<BillerInteraction>(e =>
        {
            e.HasIndex(x => new { x.BillerId, x.CreatedAt });
            e.HasIndex(x => x.PaymentReference);
            e.HasIndex(x => x.PaymentId);
            e.Property(x => x.PaymentReference).HasMaxLength(50);
            e.Property(x => x.InteractionType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Biller>().WithMany().HasForeignKey(x => x.BillerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        });

        // ----- notifications -----
        b.Entity<Notification>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.Status, x.CreatedAt });       // the retry job looks for Pending ones
            e.Property(x => x.TemplateCode).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.LastError).HasMaxLength(300);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Notifications_Attempts", "\"AttemptCount\" BETWEEN 0 AND 4"));
        });

        // ----- settlement_files -----
        b.Entity<SettlementFile>(e =>
        {
            e.HasIndex(x => new { x.BillerId, x.SettlementDate }).IsUnique();   // one file per biller per day
            e.Property(x => x.FileName).HasMaxLength(200);
            e.HasOne<Biller>().WithMany().HasForeignKey(x => x.BillerId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_SettlementFiles_Counts",
                "\"MatchedCount\" >= 0 AND \"DifferenceCount\" >= 0"));
        });

        // ----- settlement_entries -----
        b.Entity<SettlementEntry>(e =>
        {
            e.HasIndex(x => new { x.SettlementFileId, x.PaymentReference }).IsUnique();
            e.HasIndex(x => x.PaymentReference);                                // matching to payments.reference
            e.Property(x => x.PaymentReference).HasMaxLength(50);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.HasOne<SettlementFile>().WithMany().HasForeignKey(x => x.SettlementFileId).OnDelete(DeleteBehavior.Restrict);
        });

        // ----- reconciliation_differences -----
        b.Entity<ReconciliationDifference>(e =>
        {
            e.HasIndex(x => new { x.SettlementFileId, x.PaymentId }).IsUnique()
                .HasFilter("\"PaymentId\" IS NOT NULL");                        // a payment is flagged once per file
            e.HasIndex(x => new { x.SettlementFileId, x.SettlementEntryId }).IsUnique()
                .HasFilter("\"SettlementEntryId\" IS NOT NULL");                // an entry is flagged once per file
            e.Property(x => x.DifferenceType).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.ReviewStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasOne<SettlementFile>().WithMany().HasForeignKey(x => x.SettlementFileId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SettlementEntry>().WithMany().HasForeignKey(x => x.SettlementEntryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ReviewedBy).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_ReconciliationDifferences_Reference",
                    "\"PaymentId\" IS NOT NULL OR \"SettlementEntryId\" IS NOT NULL");
                t.HasCheckConstraint("CK_ReconciliationDifferences_Review",
                    "(\"ReviewStatus\" = 'Open' AND \"ReviewedBy\" IS NULL) OR (\"ReviewStatus\" = 'Reviewed' AND \"ReviewedBy\" IS NOT NULL)");
            });
        });

        // ----- audit_logs -----
        b.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.PaymentReference);
            e.HasIndex(x => x.ActorId);
            e.Property(x => x.Action).HasMaxLength(50);
            e.Property(x => x.EntityType).HasMaxLength(50);
            e.Property(x => x.EntityId).HasMaxLength(100);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.Property(x => x.PaymentReference).HasMaxLength(50);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_AuditLogs_Reason", "length(trim(\"Reason\")) > 0"));
        });

    }
}