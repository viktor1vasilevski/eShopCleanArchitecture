using DotNet.Testcontainers.Containers;
using Testcontainers.Azurite;

namespace eShopMonolith.IntegrationTests;

/// <summary>The retry around the test containers. Azurite, because it starts much faster than SQL Server.</summary>
public sealed class ContainerStartTests
{
    private const string Image = "mcr.microsoft.com/azure-storage/azurite:latest";

    private static AzuriteContainer Working() => new AzuriteBuilder(Image).WithCommand("--skipApiVersionCheck").Build();

    /// <summary>Runs for a moment and exits, like a SQL Server that crashes while starting.</summary>
    private static AzuriteContainer Crashing() => new AzuriteBuilder(Image).WithEntrypoint("/bin/sh", "-c", "sleep 2; exit 1").Build();

    [Fact]
    public async Task A_container_that_exits_while_starting_is_replaced_by_a_new_one()
    {
        var created = 0;

        await using var container = await ContainerStart.StartWithOneRetryAsync(() => ++created == 1 ? Crashing() : Working());

        Assert.Equal(2, created);
        Assert.Equal(TestcontainersStates.Running, container.State);
    }

    [Fact]
    public async Task A_second_crash_is_not_hidden()
    {
        var created = 0;

        await Assert.ThrowsAsync<ContainerNotRunningException>(() => ContainerStart.StartWithOneRetryAsync(() =>
        {
            created++;
            return Crashing();
        }));

        Assert.Equal(2, created);
    }
}
