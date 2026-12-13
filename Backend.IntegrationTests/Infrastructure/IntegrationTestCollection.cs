namespace Backend.IntegrationTests.Infrastructure;

[CollectionDefinition(Name)]
public class IntegrationTestCollection : ICollectionFixture<IntegrationTestFixture> {
    public const string Name = "IntegrationTests";
}
