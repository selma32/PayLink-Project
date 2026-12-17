using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Tests;

public class AuditWriterTests
{
    // This builds the writer without touching a real database (nothing is saved).
    private static AuditWriter NewWriter()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=unused").Options;
        return new AuditWriter(new AppDbContext(options));
    }

    [Fact]
    public void An_audit_record_without_a_reason_is_refused()
    {
        Assert.Throws<ArgumentException>(() =>
            NewWriter().Add(null, "TOP_UP", "Topup", "1", "   "));
    }

    [Fact]
    public void An_audit_record_keeps_who_what_and_why()
    {
        var actor = Guid.NewGuid();

        var log = NewWriter().Add(actor, "BLOCK_ACCOUNT", "User", "42", "suspicious activity");

        Assert.Equal(actor, log.ActorId);
        Assert.Equal("BLOCK_ACCOUNT", log.Action);
        Assert.Equal("suspicious activity", log.Reason);
    }
}