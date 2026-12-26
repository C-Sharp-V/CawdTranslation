namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// Finds and replaces the names in the text of Dafny clauses, such as those of the framework manifest.
/// </summary>
internal static class ClauseText
{
    // A name in the text of a Dafny clause: an identifier not preceded by a character of an identifier, a question mark, or a dot that is not part of the
    // .. operator of a slice, since a name after a single dot is a member.
    private static readonly Regex ClauseNameRegex = new(@"(?<![A-Za-z0-9_'?])(?<!(?<!\.)\.)[A-Za-z_][A-Za-z0-9_']*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Replaces names in the text of a Dafny clause, in a single pass. A name is an identifier that is not preceded by a letter, a digit, <c>_</c>, <c>'</c>,
    /// <c>?</c>, or a <c>.</c> that is not part of the <c>..</c> operator of a slice.
    /// </summary>
    /// <param name="clause">The text of the clause.</param>
    /// <param name="nameTable">The replacement of each name to replace.</param>
    /// <returns>The clause, with each name of the table replaced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="clause"/> or <paramref name="nameTable"/> is <see langword="null"/>.</exception>
    public static string ReplaceNames(string clause, IReadOnlyDictionary<string, string> nameTable)
    {
        ArgumentNullException.ThrowIfNull(clause);
        ArgumentNullException.ThrowIfNull(nameTable);

        return ClauseNameRegex.Replace(clause, p => nameTable.TryGetValue(p.Value, out string? Replacement) ? Replacement : p.Value);
    }

    /// <summary>
    /// Gets the names in the text of clauses.
    /// </summary>
    /// <param name="clauses">The clauses.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="clauses"/> is <see langword="null"/>.</exception>
    public static HashSet<string> GetNames(IEnumerable<string> clauses)
    {
        ArgumentNullException.ThrowIfNull(clauses);

        return new(clauses.SelectMany(p => ClauseNameRegex.Matches(p).Cast<Match>()).Select(p => p.Value), StringComparer.Ordinal);
    }
}
