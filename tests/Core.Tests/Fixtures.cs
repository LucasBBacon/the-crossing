using Xunit;

namespace Crossing.Core.Tests;

internal static class Fixtures
{
    public static readonly UnitId Hero = new(1);

    public static Unit U(int id, int x, int y) => new(new UnitId(id), new GridPos(x, y), Faction.Party, []);

    /// <summary>
    /// A one-row map with a shrine east of the hero: <c>.*.</c>, hero at (0, 0), seed 7.
    /// </summary>
    public static GameState ShrineState() =>
        GameState.Create(GridMap.Parse(".*."), [U(1, 0, 0)], 7);

    public static void AssertRejected(GameState s, Command c, CommandError e)
    {
        var r = Engine.Apply(s, c);
        Assert.Equal(e, r.Error);
        Assert.Empty(r.Events);
        Assert.Same(s, r.State);
    }
}