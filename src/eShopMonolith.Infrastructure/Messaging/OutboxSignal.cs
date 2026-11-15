using System.Threading.Channels;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// "There is a new outbox message" – from the code that saved it to the background work, in memory (Phase 18).
/// The message is written by this very process, so the process knows the moment; asking the database every few seconds
/// would keep a serverless database awake for nothing.
/// <para>
/// One slot: several signals before the background work wakes up are one signal – it claims everything due anyway.
/// </para>
/// </summary>
internal sealed class OutboxSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    public void Notify() => _channel.Writer.TryWrite(true);

    /// <summary>
    /// Waits until a signal comes (<c>true</c>) or <paramref name="timeout"/> has passed (<c>false</c>), and consumes the
    /// signal. Throws <see cref="OperationCanceledException"/> only when <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    public async Task<bool> WaitAsync(TimeSpan timeout, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (_channel.Reader.TryRead(out _))
            return true;

        using var timeoutSource = new CancellationTokenSource(timeout > TimeSpan.Zero ? timeout : TimeSpan.Zero, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            await _channel.Reader.WaitToReadAsync(linked.Token);
            return _channel.Reader.TryRead(out _);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
