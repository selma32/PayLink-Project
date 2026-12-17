using System.Net;
using PayLink.Api.Integrations;
using Xunit;

namespace PayLink.Tests.Integrations;

public class ElectroCoClientTests
{
    private class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task GetBill_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        //Arrange
        var http = new HttpClient(new SlowHandler()) { 
            BaseAddress = new Uri("http://localhost"),
            Timeout = TimeSpan.FromMilliseconds(100)
        };
        
        var client = new ElectroCoClient(http);

        //Act
        var result = await client.GetBillerAsync("12345");

        //Assert
        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }
}
