namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Runs calls of .NET with constant arguments, for the contract helper <c>IsSafeCall</c>: whether they throw depends only on their arguments, not on the culture, the computer or the version of .NET.
/// </summary>
internal static class SafeCalls
{
    private static readonly Dictionary<string, Action<object?[]>> CallTable = new(StringComparer.Ordinal)
    {
        ["M:System.Text.RegularExpressions.Regex.#ctor(System.String)"] = args => _ = new Regex(GetText(args[0])),
        ["M:System.Text.RegularExpressions.Regex.#ctor(System.String,System.Text.RegularExpressions.RegexOptions)"] = args => _ = new Regex(GetText(args[0]), GetOptions(args[1])),
        ["M:System.Text.CompositeFormat.Parse(System.String)"] = args => _ = CompositeFormat.Parse(GetText(args[0])),
        ["M:System.Guid.#ctor(System.String)"] = args => _ = new Guid(GetText(args[0])),
        ["M:System.Guid.Parse(System.String)"] = args => _ = Guid.Parse(GetText(args[0])),
        ["M:System.Version.#ctor(System.String)"] = args => _ = new Version(GetText(args[0])),
        ["M:System.Version.Parse(System.String)"] = args => _ = Version.Parse(GetText(args[0])),
    };

    /// <summary>
    /// Runs a call, if its method is one of those that can be run.
    /// </summary>
    /// <param name="methodId">The documentation comment ID of the method or of the constructor.</param>
    /// <param name="arguments">The arguments, in the order of the parameters.</param>
    /// <param name="isSafe">Whether the call returned without throwing an exception, if it was run.</param>
    /// <returns><see langword="true"/> if the call was run; otherwise, <see langword="false"/>.</returns>
    public static bool TryRun(string methodId, IEnumerable<object?> arguments, out bool isSafe)
    {
        isSafe = false;

        if (!CallTable.TryGetValue(methodId, out Action<object?[]>? Call))
            return false;

        try
        {
            Call([.. arguments]);
            isSafe = true;
        }
        catch (Exception args) when (args is ArgumentException or FormatException or OverflowException or NotSupportedException)
        {
            // The exception is the answer.
        }

        return true;
    }

    private static string GetText(object? value)
        => value as string ?? throw new ArgumentNullException(nameof(value));

    // A pattern is valid or not whether or not it is compiled.
    private static RegexOptions GetOptions(object? value)
        => (RegexOptions)(int)(value ?? 0) & ~RegexOptions.Compiled;
}
