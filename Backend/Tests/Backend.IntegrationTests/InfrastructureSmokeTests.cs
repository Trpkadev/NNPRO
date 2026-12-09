using System.Net;
using Backend.IntegrationTests.Infrastructure;

namespace Backend.IntegrationTests;

[Collection(IntegrationTestCollection.Name)]
public sealed class InfrastructureSmokeTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task WebApplicationFactory_HealthEndpoint_ReturnsHealthyWithMariaDbAndRedis()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string body = await response.Content.ReadAsStringAsync();
        body.ShouldBe("Healthy");
    }
}
