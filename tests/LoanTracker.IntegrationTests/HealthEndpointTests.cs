namespace LoanTracker.IntegrationTests;

using System.Net;
using System.Net.Http.Json;
using LoanTracker.Api.Contracts;
using LoanTracker.IntegrationTests.Infrastructure;

public class HealthEndpointTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Health_WithDatabase_ReturnsOk()
    {
        using var response = await Client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthDto>(Json);
        Assert.Equal(new HealthDto("ok", "ok"), body);
    }
}
