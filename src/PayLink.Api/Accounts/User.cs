namespace PayLink.Api.Accounts;

public class User
{
    public Guid Id { get; set; }                  // primary key: EF treats a property called Id as the key
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";       // unique identifier (Q1)
    public string PasswordHash { get; set; } = ""; // never store the real password
    public UserRole Role { get; set; }
    public VerificationLevel VerificationLevel { get; set; }
    public AccountStatus Status { get; set; }
    public DateTime? BlockedUntil { get; set; }   // the ? means "can be empty" (the velocity rule sets it)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}