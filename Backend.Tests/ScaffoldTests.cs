using Backend.Configuration;

namespace Backend.Tests;

public class ScaffoldTests
{
    [Fact]
    public void Can_reference_Backend_project()
    {
        var config = new Config();

        Assert.Equal((ushort)5, config.NetworkDelayToleranceSeconds);
    }
}
