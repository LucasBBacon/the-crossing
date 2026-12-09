using System.Collections.Immutable;
using Crossing.Core;
using CoreGridMap = Crossing.Core.GridMap;

namespace Game;

/// <summary>
/// The fixed M0 demo level: a 12 by 8 walled room with two shrines and one hero.
/// </summary>
public static class DemoLevel
{
    public const ulong Seed = 12345;

    public static readonly UnitId Hero = new(1);

    public static readonly GridPos HeroStart = new(1, 1);

    public static readonly string[] Rows =
    [
        "############",
        "#.....#....#",
        "#.*...#....#",
        "#.....#..*.#",
        "#..##......#",
        "#......###.#",
        "#......#.#.#",
        "############",
    ];

    /// <summary>
    /// The starting state of a the demo run. Always the same.
    /// </summary>
    public static GameState CreateState() => GameState.Create(CoreGridMap.Parse(Rows),
        [
            new Unit(Hero,
                HeroStart,
                Faction.Party,
                ImmutableArray<int>.Empty)
        ],
        Seed);
}