namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>BlobStorage</c>. Set exactly one way to reach the storage account:
/// <list type="bullet">
/// <item><see cref="ServiceUri"/> in Azure – the app signs in with its managed identity, no keys.</item>
/// <item><see cref="ConnectionString"/> locally – <c>UseDevelopmentStorage=true</c> for Azurite (a well-known emulator value, not a secret).</item>
/// </list>
/// </summary>
public sealed class BlobStorageOptions
{
    public const string SectionName = "BlobStorage";

    public Uri? ServiceUri { get; set; }
    public string? ConnectionString { get; set; }
    public string ContainerName { get; set; } = "product-images";
}
