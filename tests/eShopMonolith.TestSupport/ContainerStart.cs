using DotNet.Testcontainers.Containers;

namespace eShopMonolith.TestSupport;

public static class ContainerStart
{
    /// <summary>
    /// Starts a container; if it exits while starting, starts a <b>new</b> one, once. SQL Server sometimes crashes in its
    /// first seconds, and then every test waiting for it fails. Only the start is repeated, never a test: a second crash
    /// or any other error still fails the run.
    /// </summary>
    public static async Task<TContainer> StartWithOneRetryAsync<TContainer>(Func<TContainer> create)
        where TContainer : IContainer
    {
        var container = create();
        try
        {
            await container.StartAsync();
            return container;
        }
        catch (ContainerNotRunningException)
        {
            await container.DisposeAsync();
        }

        container = create();
        await container.StartAsync();
        return container;
    }
}
