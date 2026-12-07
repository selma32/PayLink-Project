using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;

namespace PayLink.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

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
        });
    }
}