using System;
using System.Linq;
using Crossing.Core.Canonical;

namespace Crossing.Core;

/// <summary>
/// The replay core-state hash (SV 4.5):
/// the <see cref="Digest"/> of a <see cref="GameState"/>'s canonical bytes.
/// Units are set keyed by id, so their stored order does not matter;
/// boons and decision options are lists, because their order is data.
/// Stream keys are derived from the seed and are not written;
/// a state whose keys disagree with its seed is refused.
/// </summary>
public static class StateDigest
{
    /// <summary>
    /// The digest of <paramref name="s"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// A unit id is negative or the streams do not belong to <see cref="GameState.RunSeed"/>.
    /// </exception>
    public static Digest Of(GameState s) => Digest.Of(Bytes(s));

    /// <summary>
    /// The canonical bytes of <see cref="Of"/> hashes.
    /// </summary>
    public static byte[] Bytes(GameState s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var expected = RunStreams.FromSeed(s.RunSeed);

        if (s.Rng.Combat.Key != expected.Combat.Key || s.Rng.Shrine.Key != expected.Shrine.Key)
            throw new ArgumentException("The state's streams were not derived from its run seed.", nameof(s));

        foreach (var unit in s.Units.Where(unit => unit.Id.Value < 0))
        {
            throw new ArgumentException($"Unit id {unit.Id.Value} is negative.", nameof(s));
        }

        return CanonicalWriter.Serialize(new StateRecord(s));
    }

    private sealed class StateRecord(GameState s) : ICanonical
    {
        public void WriteCanonical(CanonicalWriter w)
        {
            w.BeginRecord(7);
            w.UInt64(0, s.RunSeed);
            w.List(1, s.Map.ToRows(), (e, row) => e.String(0, row));
            w.SetByKey(2, s.Units, u => (ulong)u.Id.Value, (e, u) => e.Record(0, new UnitRecord(u)));
            w.Record(3, new StreamsRecord(s.Rng));
            w.OptionalRecord(4, s.Pending is null ? null : new PendingRecord(s.Pending));
            w.Int64(5, s.Tick);
            w.Int32(6, s.NextDecisionId);
            w.EndRecord();
        }
    }

    private sealed class UnitRecord(Unit u) : ICanonical
    {
        public void WriteCanonical(CanonicalWriter w)
        {
            w.BeginRecord(5);
            w.Int32(0, u.Id.Value);
            w.Int32(1, u.Pos.X);
            w.Int32(2, u.Pos.Y);
            w.Enum(3, u.Faction);
            w.List(4, u.Boons, (e, boon) => e.Int32(0, boon));
            w.EndRecord();
        }
    }

    private sealed class StreamsRecord(RunStreams rng) : ICanonical
    {
        public void WriteCanonical(CanonicalWriter w)
        {
            w.BeginRecord(2);
            w.UInt64(0, rng.Combat.Counter);
            w.UInt64(1, rng.Shrine.Counter);
            w.EndRecord();
        }
    }

    private sealed class PendingRecord(PendingDecision p) : ICanonical
    {
        public void WriteCanonical(CanonicalWriter w)
        {
            w.BeginRecord(6);
            w.Int32(0, p.Id.Value);
            w.Int32(1, p.Unit.Value);
            w.Enum(2, p.Kind);
            w.List(3, p.Options, (e, option) => e.Int32(0, option));
            w.Int32(4, p.Source.X);
            w.Int32(5, p.Source.Y);
            w.EndRecord();
        }
    }
}