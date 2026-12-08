namespace PayLink.Api.Billers;

public class BillerService
{
    public Guid Id { get; set; }
    public Guid BillerId { get; set; }
    public string Name { get; set; } = "";
    public decimal MinAmount { get; set; }
    public decimal MaxAmount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}