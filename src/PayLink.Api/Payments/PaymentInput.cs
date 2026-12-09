using PayLink.Api.Billers;

namespace PayLink.Api.Payments;

public class PaymentInput
{
    public Guid PaymentId { get; set; }
    public string FieldName { get; set; } = "";          // meter_number, phone_number, ...
    public InputFieldType FieldType { get; set; }        // snapshot, survives later edits of the service fields
    public string Value { get; set; } = "";
}