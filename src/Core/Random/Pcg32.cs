// removed later in M1-02 but for now still going to use wrapping arithmetic
#pragma warning disable DUN011
using System;

namespace Crossing.Core;

/// <summary>
/// Immutable state of one PCG32 stream.
/// <see cref="Inc"/> selects the stream and is always odd.
/// </summary>
public readonly record struct RngState(ulong State, ulong Inc);

/// <summary>
/// PCG32 (XSH-RR 64/32) as pure functions: every draw returns the value and the next state.
/// This is the only random source the rules core may use.
/// </summary>
public static class Pcg32
{
    private const ulong Multiplier = 6364136223846793005UL;

    public static RngState Seed(ulong seed, ulong stream)
    {
        unchecked
        {
            var s = new RngState(0, (stream << 1) | 1);
            s = Step(s);
            s = s with { State = s.State + seed };
            return Step(s);
        }
    }

    public static (uint Value, RngState Next) NextUInt(RngState s)
    {
        // only an odd increment gives a full-period generator
        // an even one (a zeroed or corrupt state) can sit on a fixed point, which would hang NextInt's rejection loop
        if ((s.Inc & 1) == 0)
        {
            throw new ArgumentException($"Invalid random state: Icn must be odd, got {s.Inc}.", nameof(s));
        }

        unchecked
        {
            // the output is computed from state before stepping
            var old = s.State;
            var x = (uint)(((old >> 18) ^ old) >> 27);
            var rot = (int)(old >> 59);
            var value = (x >> rot) | (x << ((-rot) & 31));
            return (value, Step(s));
        }
    }

    /// <summary>
    /// Uniform integer in <c>0..exclusiveMax-1</c>, without modulo bias.
    /// </summary>
    public static (int Value, RngState Next) NextInt(RngState s, int exclusiveMax)
    {
        if (exclusiveMax <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(exclusiveMax), exclusiveMax, "Random bound must be positive.");
        }

        unchecked
        {
            var b = (uint)exclusiveMax;
            var threshold = (0u - b) % b;
            while (true)
            {
                var (r, next) = NextUInt(s);
                s = next;
                if (r >= threshold)
                {
                    return ((int)(r % b), s);
                }
            }
        }
    }

    /// <summary>
    /// Die roll in <c>1..sides</c>.
    /// </summary>
    /// <param name="s">Current RNG State.</param>
    /// <param name="sides">Number of sides on the die.</param>
    /// <returns>A random value between <c>1</c> and <c>Sides</c>, and updated RNG State.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if numbers are negative.</exception>
    public static (int Value, RngState Next) Roll(RngState s, int sides)
    {
        if (sides <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sides), sides, "Die must have a positive number of sides.");
        }

        var (v, next) = NextInt(s, sides);
        return (v + 1, next);
    }

    private static RngState Step(RngState s) => unchecked(s with { State = s.State * Multiplier + s.Inc });
}

/// <summary>
/// The three independent random streams of a run.
/// </summary>
/// <param name="Generation">Dungeon generation rolls</param>
/// <param name="Combat">Combat rolls</param>
/// <param name="Loot">Loot generation rolls</param>
public sealed record RngStreams(RngState Generation, RngState Combat, RngState Loot)
{
    public static RngStreams FromSeed(ulong runSeed) =>
        new(Pcg32.Seed(runSeed, 1), Pcg32.Seed(runSeed, 2), Pcg32.Seed(runSeed, 3));
}