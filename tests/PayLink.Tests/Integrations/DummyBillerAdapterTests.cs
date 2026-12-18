using Microsoft.Extensions.DependencyInjection;
using PayLink.Api.Billers;
using PayLink.Api.Integrations;
using Xunit;

namespace PayLink.Tests.Integrations;

public class DummyBillerAdapterTests
{
    [Fact]
    public async Task Pay_ReturnsSuccess_WithBillerReference()
    {
        var result = await new DummyBillerAdapter().PayAsync("PAY-1", "12345", 50m);

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(50m, result.Amount);
        Assert.Equal("DUMMY-PAY-1", result.BillerPaymentRef);
    }

    [Fact]
    public async Task Inquire_ReturnsNotFound_ForEmptyAccount()
    {
        var result = await new DummyBillerAdapter().InquireAsync(" ");

        Assert.Equal(BillerOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public void Factory_FindsDummyAdapter_ByBillerCode()
    {
        var dummy = new DummyBillerAdapter();
        var factory = new BillerAdapterFactory(new IBillerAdapter[] { dummy });

        Assert.Same(dummy, factory.GetAdapter(new Biller { Code = "DUMMYBILL" }));
    }

    [Fact]
    public void AddBillerAdapters_RegistersDummyAdapter_AndEachAdapterOnce()
    {
        var services = new ServiceCollection();
        services.AddBillerAdapters();
        services.AddBillerAdapters(); // calling twice must not duplicate

        var implementations = services
            .Where(d => d.ServiceType == typeof(IBillerAdapter))
            .Select(d => d.ImplementationType)
            .ToList();

        Assert.Contains(typeof(DummyBillerAdapter), implementations);
        Assert.Equal(implementations.Count, implementations.Distinct().Count());
    }
}