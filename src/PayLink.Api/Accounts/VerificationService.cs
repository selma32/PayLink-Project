using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Accounts;

public enum VerificationError { NotFound, Forbidden, AlreadyVerified, AlreadyReviewed, Invalid }

public class VerificationException : Exception
{
    public VerificationError Kind { get; }
    public VerificationException(VerificationError kind, string message) : base(message) => Kind = kind;
}

public record VerificationRequestInfo(Guid RequestId, ReviewStatus Status, string? Reason,
    DateTime RequestedAt, DateTime? ReviewedAt);

public record ReviewBody(string? Reason);

public interface IVerificationService
{
    Task<VerificationRequestInfo> RequestAsync(Guid customerId);
    Task<VerificationRequestInfo?> GetLatestAsync(Guid customerId);
    Task ApproveAsync(Guid requestId, Guid adminId, string reason);
    Task RejectAsync(Guid requestId, Guid adminId, string reason);
}

public class VerificationService : IVerificationService
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public VerificationService(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<VerificationRequestInfo> RequestAsync(Guid customerId)
    {
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == customerId)
            .Select(u => new { u.Role, u.Status, u.VerificationLevel })
            .FirstOrDefaultAsync()
            ?? throw new VerificationException(VerificationError.NotFound, "Customer not found.");

        if (user.Role != UserRole.Customer)
            throw new VerificationException(VerificationError.Invalid, "Only customers can ask to be verified.");
        if (user.Status != AccountStatus.Active)
            throw new VerificationException(VerificationError.Forbidden, "This account is blocked.");
        if (user.VerificationLevel == VerificationLevel.Verified)   // scenario 2: nothing is created
            throw new VerificationException(VerificationError.AlreadyVerified, "This account is already verified.");

        // asking twice does not create a second request
        var pending = await _db.VerificationRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.UserId == customerId && r.Status == ReviewStatus.Pending);
        if (pending is not null) return ToInfo(pending);

        var request = new VerificationRequest { Id = Guid.NewGuid(), UserId = customerId };
        _db.VerificationRequests.Add(request);
        await _db.SaveChangesAsync();
        return ToInfo(request);
    }

    public async Task<VerificationRequestInfo?> GetLatestAsync(Guid customerId)
    {
        var latest = await _db.VerificationRequests.AsNoTracking()
            .Where(r => r.UserId == customerId)
            .OrderByDescending(r => r.RequestedAt)
            .FirstOrDefaultAsync();
        return latest is null ? null : ToInfo(latest);
    }

    public Task ApproveAsync(Guid requestId, Guid adminId, string reason)
        => ReviewAsync(requestId, adminId, reason, approve: true);

    public Task RejectAsync(Guid requestId, Guid adminId, string reason)
        => ReviewAsync(requestId, adminId, reason, approve: false);

    private async Task ReviewAsync(Guid requestId, Guid adminId, string reason, bool approve)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new VerificationException(VerificationError.Invalid, "A reason is required.");
        if (reason.Length > 300)
            throw new VerificationException(VerificationError.Invalid, "The reason is too long (300 characters at most).");

        var isAdmin = await _db.Users.AnyAsync(u =>
            u.Id == adminId && u.Role == UserRole.Admin && u.Status == AccountStatus.Active);
        if (!isAdmin)
            throw new VerificationException(VerificationError.Forbidden, "Only an active admin can review requests.");

        var userId = await _db.VerificationRequests.AsNoTracking()
            .Where(r => r.Id == requestId)
            .Select(r => (Guid?)r.UserId)
            .FirstOrDefaultAsync()
            ?? throw new VerificationException(VerificationError.NotFound, "Request not found.");

        await using var tx = await _db.Database.BeginTransactionAsync();

        // "WHERE Status = Pending": if two admins act at once, only one changes a row, the other gets 0 rows
        var newStatus = approve ? ReviewStatus.Approved : ReviewStatus.Rejected;
        var now = DateTime.UtcNow;
        var rows = await _db.VerificationRequests
            .Where(r => r.Id == requestId && r.Status == ReviewStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, newStatus)
                .SetProperty(r => r.ReviewedBy, (Guid?)adminId)
                .SetProperty(r => r.ReviewedAt, (DateTime?)now)
                .SetProperty(r => r.Reason, (string?)reason));
        if (rows != 1)
            throw new VerificationException(VerificationError.AlreadyReviewed, "This request was already reviewed.");

        if (approve)
            await _db.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.VerificationLevel, VerificationLevel.Verified));

        _audit.Add(adminId, approve ? "APPROVE_VERIFICATION" : "REJECT_VERIFICATION",
            "VerificationRequest", requestId.ToString(), reason,
            oldValue: "Basic", newValue: approve ? "Verified" : "Basic");

        await _db.SaveChangesAsync();   // the audit row
        await tx.CommitAsync();         // request, level and audit row are saved together
    }

    private static VerificationRequestInfo ToInfo(VerificationRequest r)
        => new(r.Id, r.Status, r.Reason, r.RequestedAt, r.ReviewedAt);
}