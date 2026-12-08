namespace PayLink.Api.Billers;

public class ServiceInputField
{
    public Guid Id { get; set; }
    public Guid ServiceId { get; set; }            // the BillerService this field belongs to
    public string Name { get; set; } = "";         // meter_number, phone_number, ...
    public InputFieldType FieldType { get; set; }
    public bool IsRequired { get; set; } = true;
    public int DisplayOrder { get; set; }
}