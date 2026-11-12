using System.Diagnostics.CodeAnalysis;

namespace eShopMonolith.IntegrationTests.Infrastructure;

[CollectionDefinition(Name)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit's convention: a collection definition is named ...Collection.")]
public sealed class WebAppCollection : ICollectionFixture<EShopWebApplicationFactory>
{
    public const string Name = "WebApp";
}
