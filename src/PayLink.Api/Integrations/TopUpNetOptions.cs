namespace PayLink.Api.Integrations;

public class TopUpNetOptions
{
    // The URL TopUpNet calls back when the top-up is finished.
    public string CallbackUrl { get; set; } = "";
}