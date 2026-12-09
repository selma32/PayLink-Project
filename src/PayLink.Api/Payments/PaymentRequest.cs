using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PayLink.Api.Payments;

public record PaymentRequest(
    Guid CustomerId,
    Guid ServiceId,
    string IdempotencyKey,
    decimal BillAmount,
    string BillReference)
{
    // Same key with a different hash means different data (the key is already per customer).
    public string Hash()
    {
        var data = string.Join("|",
            ServiceId,
            BillAmount.ToString("F2", CultureInfo.InvariantCulture),
            BillReference);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
    }
}