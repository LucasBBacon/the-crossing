using System;
using System.Linq;

namespace Crossing.Core.Content;

/// <summary>
/// A stable content record id:
/// non-empty ASCII <c>[a-z0-9_.:-]</c> (SV 4.1 K-rule 3).
/// Stream and domain labels may also use capitals; that rule belongs to <c>LabelId</c>, not content ids.
/// </summary>
/// <param name="Value"></param>
public readonly record struct ContentId(string Value)
{
    /// <summary>
    /// True if <paramref name="s"/> is non-empty and every character is in <c>[a-z0-9_.:-]</c>.
    /// </summary>
    public static bool IsValid(string s) => !string.IsNullOrEmpty(s) && s.All(IsIdChar);

    /// <summary>
    /// Parses an id, or throws <see cref="ArgumentException"/> naming the first bad character.
    /// </summary>
    public static ContentId Parse(string s)
    {
        if (string.IsNullOrEmpty(s))
            throw new ArgumentException("A content id must not be empty.", nameof(s));

        for (var i = 0; i < s.Length; i++)
            if (!IsIdChar(s[i]))
                throw new ArgumentException(
                    $"Invalid character '{s[i]}' (U+{(int)s[i]:X4}) at index {i} in content id \"{s}\"; ids use [a-z0-9_.:-].",
                    nameof(s));

        return new ContentId(s);
    }

    /// <inheritdoc />
    public override string ToString() => Value;

    private static bool IsIdChar(char c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.' or ':' or '-';
}