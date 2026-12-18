using PayLink.Api.Billers;
using PayLink.Api.Integrations;
using Xunit;

namespace PayLink.Tests.Integrations;

public class BillerAdapterFactoryTests
{
    private class FakeAdapter : IBillerAdapter
    {
        public string BillerCode { get; }

        public FakeAdapter(string code)
        {
            BillerCode = code;
        }

        public Task<BillerResult> InquireAsync(string accountNumber, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<BillerResult> PayAsync(string paymentReference, string accountNumber,
            decimal amount, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default) =>
            throw new NotImplementedException();
    }
    [Fact]
    public void GetAdapter_ReturnsMatchingAdapter()
    {
        var adaptor1 = new FakeAdapter("E001");
        var adaptor2 = new FakeAdapter("W001");

        var factory = new BillerAdapterFactory(new[] { adaptor1, adaptor2 });

        var biller = new Biller { Code = "E001" };

        var result = factory.GetAdapter(biller);

        Assert.Equal(adaptor1, result);
    }

    [Fact]
    public void GetAdapter_ThrowsNotSupportedException_WhenNoMatchingAdapter()
    {

        var factory = new BillerAdapterFactory(new[] { new FakeAdapter("E001") });

        var biller = new Biller { Code = "W002" };

        Assert.Throws<NotSupportedException>(() => factory.GetAdapter(biller));
    }

    [Fact]
    public void GetAdapter_ReturnsAquaCoAdapter_ForAquaCoBiller()
    {
        var aqua = new AquaCoAdapter(new AquaCoClient(new HttpClient { BaseAddress = new Uri("http://localhost") }));
        var factory = new BillerAdapterFactory(new IBillerAdapter[] { aqua });

        Assert.Same(aqua, factory.GetAdapter(new Biller { Code = "AQUACO" }));
    }
}