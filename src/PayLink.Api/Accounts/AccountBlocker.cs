using System.Globalization;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Accounts;

public class AccountBlocker : IAccountBlocker
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public AccountBlocker(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public void Block(Guid customerId, TimeSpan duration, string reason)
    {
        if (duration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration), "The block must last longer than zero.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required.", nameof(reason));

        var until = DateTime.UtcNow + duration;

        using var tx = _db.Database.BeginTransaction();

        var exists = _db.Users.Any(u => u.Id == customerId
            && (u.Role == UserRole.Customer || u.Role == UserRole.Agent));
        if (!exists)
            throw new InvalidOperationException($"No customer or agent account {customerId}.");

        // only ever extend a block, never shorten one that is already longer
        var rows = _db.Users
            .Where(u => u.Id == customerId && (u.BlockedUntil == null || u.BlockedUntil < until))
            .ExecuteUpdate(s => s.SetProperty(u => u.BlockedUntil, (DateTime?)until));
        if (rows == 0) return;   // already blocked for longer: nothing changes, nothing to audit

        // actor is empty: this is a system rule, not a person (FR-25: who, when, why)
        _audit.Add(null, "VELOCITY_BLOCK", "User", customerId.ToString(), reason,
            newValue: until.ToString("O", CultureInfo.InvariantCulture));

        _db.SaveChanges();   // the audit row
        tx.Commit();         // block and audit row are saved together
    }
}