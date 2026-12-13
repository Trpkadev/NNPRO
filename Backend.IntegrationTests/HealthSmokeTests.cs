using System.Net;
using Backend.IntegrationTests.Infrastructure;

namespace Backend.IntegrationTests;

[Collection(IntegrationTestCollection.Name)]
public class HealthSmokeTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task Health_endpoint_is_ok_with_real_maria_and_redis()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}