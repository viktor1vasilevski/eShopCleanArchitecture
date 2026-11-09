using eShopMonolith.Infrastructure.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace eShopMonolith.Infrastructure.HealthChecks;

/// <summary>Healthy when the storage account answers and the app is allowed to read the image container.</summary>
internal sealed class BlobStorageHealthCheck(ProductImageContainer container) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            // A missing container is fine (it is created on first upload); an unreachable account or a missing role is not.
            await container.Client.ExistsAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "Blob storage is not reachable.", ex);
        }
    }
}
