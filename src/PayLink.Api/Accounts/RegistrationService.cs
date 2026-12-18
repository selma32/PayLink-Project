using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayLink.Api.Data;

namespace PayLink.Api.Accounts;

public record RegisterRequest(string? Name, string? Phone, string? Password);
public record RegisterResult(Guid CustomerId, Guid WalletId, string VerificationLevel);

public interface IRegistrationService
{
    Task<RegisterResult> RegisterAsync(RegisterRequest request);
}

// Task 4 (FR-1, US-1): a customer registers, starts as BASIC and gets an empty EGP wallet.
public class RegistrationService(AppDbContext db, AuditWriter audit) : IRegistrationService
{
    private static readonly Regex PhonePattern = new(@"^01[0125][0-9]{8}$", RegexOptions.Compiled);

    public async Task<RegisterResult> RegisterAsync(RegisterRequest r)
    {
        var errors = Validate(r);
        if (errors.Count > 0) throw new AccountValidationException(errors);

        var phone = r.Phone!.Trim();
        if (await db.Users.AnyAsync(u => u.Phone == phone))
            throw new AccountConflictException("Phone number already registered.");

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = r.Name!.Trim(),
            Phone = phone,
            PasswordHash = PasswordHasher.Hash(r.Password!),
            Role = UserRole.Customer,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active
        };
        var wallet = new Wallet
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            WalletType = WalletType.Customer,
            Currency = "EGP"
        };

        // user, wallet and audit row are saved together or not at all
        db.Users.Add(user);
        db.Wallets.Add(wallet);
        audit.Add(user.Id, "REGISTER_CUSTOMER", "User", user.Id.ToString(),
            "New customer registered with BASIC verification level", newValue: "Basic");

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // two people registered the same phone at the same moment: the unique index stopped the second one
            throw new AccountConflictException("Phone number already registered.");
        }

        return new RegisterResult(user.Id, wallet.Id, user.VerificationLevel.ToString());
    }

    private static Dictionary<string, string> Validate(RegisterRequest r)
    {
        var errors = new Dictionary<string, string>();

        if (string.IsNullOrWhiteSpace(r.Name))
            errors["name"] = "Name is required.";
        else if (r.Name.Trim().Length > 100)
            errors["name"] = "Name must be at most 100 characters.";

        if (string.IsNullOrWhiteSpace(r.Phone) || !PhonePattern.IsMatch(r.Phone.Trim()))
            errors["phone"] = "Phone must be an Egyptian mobile number such as 01012345678.";

        if (string.IsNullOrEmpty(r.Password) || r.Password.Length < 8
            || !r.Password.Any(char.IsLetter) || !r.Password.Any(char.IsDigit))
            errors["password"] = "Password must be at least 8 characters and contain a letter and a digit.";

        return errors;
    }
}