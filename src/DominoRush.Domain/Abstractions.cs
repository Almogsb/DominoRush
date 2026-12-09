namespace DominoRush.Domain;

/// <summary>Single source of time. Domain code receives instants; only Application reads the clock.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>Deterministic stream of random values bound to one random context.</summary>
public interface IRandomStream
{
    ulong NextUInt64();

    /// <summary>Uniform integer in [0, exclusiveMax) without modulo bias.</summary>
    long NextInt64(long exclusiveMax);

    /// <summary>Uniform integer in [minInclusive, maxInclusive].</summary>
    long NextInt64Inclusive(long minInclusive, long maxInclusive);

    /// <summary>Fills <paramref name="buffer"/> with stream bytes.</summary>
    void NextBytes(Span<byte> buffer);
}

/// <summary>
/// Creates streams from a purpose and a stored random context id. The same key, purpose and
/// context always yield the same stream, which is what makes replays reproducible.
/// </summary>
public interface IRandomStreamFactory
{
    IRandomStream Create(string purpose, string randomContextId);
}

/// <summary>Opaque unique identifiers (player, sequence, run).</summary>
public interface IIdGenerator
{
    string NewId(string prefix);
}
