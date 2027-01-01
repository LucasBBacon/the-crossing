using System;
using System.Collections.Immutable;
using System.Linq;
using Crossing.Core.Content;
using static Crossing.Core.Content.ContentJson;

namespace Crossing.Core.Effects;

/// <summary>
/// What the fold queries and the engine read the effect rules from:
/// the effect definitions of the content, and the code registries (derived numbers, roll targets, rule events and hooks;
/// M1-07). Building one checks every reference the content makes into the registries, so a misspelt id fails at
/// startup with the file and field named (MAIN 6.5), never in play.  
/// </summary>
public sealed class RulesContext
{
    // every array is ordinal by id, for binary search (DS4)
    private readonly ImmutableArray<EffectDefinition> _definitions;
    private readonly ImmutableArray<DerivedNumber> _numbers;
    private readonly ImmutableArray<string> _rollTargets;
    private readonly ImmutableArray<string> _events;

    private RulesContext(ImmutableArray<EffectDefinition> definitions,
        ImmutableArray<DerivedNumber> numbers,
        ImmutableArray<string> rollTargets,
        ImmutableArray<string> events)
    {
        _definitions = definitions;
        _numbers = numbers;
        _rollTargets = rollTargets;
        _events = events;
    }

    /// <summary>
    /// No effect definitions, and the core registries. The engine runs with it when no rules are given.
    /// </summary>
    public static RulesContext Empty { get; } = new(
        ImmutableArray<EffectDefinition>.Empty,
        SortedNumbers(DerivedNumbers.Core),
        SortedIds(RollTargets.Core, "rollTargets"),
        SortedIds(RuleEvents.Core, "events"));

    /// <summary>
    /// Builds the context for <paramref name="content"/>'s effect definitions.
    /// Each registry defaults to its core table <see cref="DerivedNumbers.Core"/>, <see cref="RollTargets.Core"/>,
    /// <see cref="RuleEvents.Core"/>; tests pass their own.
    /// Throws <see cref="ContentLoadException"/> naming the definition's file and the path when an <c>add</c>,
    /// <c>halve</c> or <c>zero</c> target names no derived number, a <c>halve</c> or <c>zero</c> targets a number whose
    /// rule is not <see cref="NumberRule.Speed"/>, a <c>rollMode</c> target names no roll target, a trigger's <c>on</c>
    /// names no event, or an action names a hook (no hooks are registered yet: Task 3 brings the hook registry and
    /// replaces <paramref name="hooks"/>).
    /// <c>flag</c> targets are not checked: there is no flag-target registry.
    /// Throws <see cref="ArgumentException"/> if a registry repeats an id.
    /// </summary>
    public static RulesContext Create(ContentSet content,
        ImmutableArray<DerivedNumber>? numbers = null,
        ImmutableArray<string>? rollTargets = null,
        ImmutableArray<string>? events = null,
        object? hooks = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        var context = new RulesContext(
            content.All<EffectDefinition>(),
            SortedNumbers(numbers ?? DerivedNumbers.Core),
            SortedIds(rollTargets ?? RollTargets.Core, nameof(rollTargets)),
            SortedIds(events ?? RuleEvents.Core, nameof(events)));
        context.Validate(content, hooks);
        return context;
    }

    /// <summary>
    /// The effect definition <paramref name="id"/>.
    /// Throws <see cref="ArgumentException"/> if there is none.
    /// </summary>
    public EffectDefinition Definition(string id) =>
        Find(_definitions, id, d => d.Id) ?? throw new ArgumentException($"No effect definition \"{id}\".", nameof(id));

    /// <summary>
    /// The derived number <paramref name="id"/>.
    /// Throws <see cref="ArgumentException"/> if there is none.
    /// </summary>
    public DerivedNumber Number(string id) =>
        Find(_numbers, id, n => n.Id) ?? throw new ArgumentException($"No derived number \"{id}\".", nameof(id));

    /// <summary>
    /// True if <paramref name="id"/> is a registered roll target.
    /// </summary>
    public bool IsRollTarget(string id) => Contains(_rollTargets, id);

    private void Validate(ContentSet content, object? hooks)
    {
        // task 2 has no hook registry, every hook id is unknown until task 3
        _ = hooks;
        foreach (var file in content.KindFiles)
        {
            var records = content.RecordsIn(file);
            for (var i = 0; i < records.Length; i++)
            {
                if (records[i] is EffectDefinition definition)
                {
                    ValidateDefinition(definition, Item("$.effects", i));
                }
            }
        }
    }

    private void ValidateDefinition(EffectDefinition definition, string at)
    {
        for (var j = 0; j < definition.Modifiers.Length; j++)
        {
            var m = definition.Modifiers[j];
            var field = Item(Member(at, "modifiers"), j);
            switch (m.Op)
            {
                case ModifierOp.Add or ModifierOp.Halve or ModifierOp.Zero:
                    var number = Find(_numbers, m.Target, n => n.Id) ?? throw new ContentLoadException(definition.File,
                        Member(field, "target"), $"\"{m.Target}\" names no derived number");
                    if (m.Op != ModifierOp.Add && number.Rule != NumberRule.Speed)
                    {
                        var op = m.Op == ModifierOp.Halve ? "halve" : "zero";
                        throw new ContentLoadException(definition.File, Member(field, op),
                            $"{op} apples only to a speed-rule number; \"{m.Target}\" is not one.");
                    }

                    break;
                case ModifierOp.RollMode:
                    if (!IsRollTarget(m.Target))
                        throw new ContentLoadException(definition.File, Member(field, "target"),
                            $"\"{m.Target}\" names no roll target.");
                    break;
            }
        }

        for (var t = 0; t < definition.Triggers.Length; t++)
        {
            var trigger = definition.Triggers[t];
            var field = Item(Member(at, "triggers"), t);
            if (!Contains(_events, trigger.On))
                throw new ContentLoadException(definition.File, Member(field, "on"),
                    $"\"{trigger.On}\" names no rule event.");

            for (var a = 0; a < trigger.Do.Length; a++)
            {
                if (trigger.Do[a].Hook is { } hook)
                    throw new ContentLoadException(definition.File, Member(Item(Member(field, "do"), a), "hook"),
                        $"\"{hook}\" names no hook.");
            }
        }
    }

    private static ImmutableArray<DerivedNumber> SortedNumbers(ImmutableArray<DerivedNumber> numbers)
    {
        var sorted = numbers
            .Select(n => n ?? throw new ArgumentException("A derived number is null.", nameof(numbers)))
            .OrderBy(n => n.Id, StringComparer.Ordinal)
            .ToImmutableArray();
        for (var i = 1; i < sorted.Length; i++)
        {
            if (string.Equals(sorted[i - 1].Id, sorted[i].Id, StringComparison.Ordinal))
                throw new ArgumentException($"Derived number \"{sorted[i].Id}\" is registered twice.", nameof(numbers));
        }

        return sorted;
    }

    private static ImmutableArray<string> SortedIds(ImmutableArray<string> ids, string name)
    {
        var sorted = ids
            .Select(id => id ?? throw new ArgumentException("An id is null.", name))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToImmutableArray();
        for (var i = 1; i < sorted.Length; i++)
        {
            if (string.Equals(sorted[i - 1], sorted[i], StringComparison.Ordinal))
                throw new ArgumentException($"\"{sorted[i]}\" is registered twice.", name);
        }

        return sorted;
    }

    private static bool Contains(ImmutableArray<string> sorted, string id) =>
        ImmutableArray.BinarySearch(sorted, id, StringComparer.Ordinal) >= 0;

    private static T? Find<T>(ImmutableArray<T> sorted, string id, Func<T, string> idOf) where T : class
    {
        ArgumentNullException.ThrowIfNull(id);
        var lo = 0;
        var hi = sorted.Length - 1;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            var c = string.CompareOrdinal(idOf(sorted[mid]), id);
            if (c == 0)
            {
                return sorted[mid];
            }

            if (c < 0)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return null;
    }
}