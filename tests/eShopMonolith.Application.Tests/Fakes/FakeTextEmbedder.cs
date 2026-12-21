using eShopMonolith.Application.Interfaces;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Records what it was asked; each text gets a vector of its own (its length, as one number).</summary>
internal sealed class FakeTextEmbedder : ITextEmbedder
{
    public bool IsEnabled { get; set; } = true;

    /// <summary>Thrown by the next calls, as an unreachable model would.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Before answering; with a cancelled token the call ends as a timeout.</summary>
    public TimeSpan Delay { get; set; }

    /// <summary>One vector fewer than asked for, as a broken model might.</summary>
    public bool DropOne { get; set; }

    public List<IReadOnlyList<string>> Calls { get; } = [];

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        Calls.Add(texts);
        if (Delay > TimeSpan.Zero)
            await Task.Delay(Delay, cancellationToken);
        if (Failure is not null)
            throw Failure;

        var vectors = texts.Select(t => new float[] { t.Length }).ToList();
        return DropOne ? vectors.Skip(1).ToList() : vectors;
    }
}
