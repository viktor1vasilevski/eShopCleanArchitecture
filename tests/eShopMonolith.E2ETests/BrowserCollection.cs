using System.Diagnostics.CodeAnalysis;

namespace eShopMonolith.E2ETests;

/// <summary>One app and one browser for every browser test; xUnit runs the tests of a collection one after another.</summary>
[CollectionDefinition(Name)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit's convention: a collection definition is named ...Collection.")]
public sealed class BrowserCollection : ICollectionFixture<ShopInBrowser>
{
    public const string Name = "Browser";
}
