namespace CSharpV.Cawd.Translation.Core;

using System;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents an unsupported feature encountered during a translation, which abandons the unit of code that contains it. The exception never leaves the translation library: the translation catches it, reports the feature in its result, and resumes with the next unit.
/// </summary>
/// <param name="feature">The unsupported feature.</param>
#pragma warning disable CA1032 // Implement standard exception constructors: the exception always carries an unsupported feature, which the standard constructors don't give.
#pragma warning disable CA1064 // Exceptions should be public: the exception is caught by the translation library, and never reaches its clients.
internal sealed class UnsupportedException(Unsupported feature) : Exception(feature.Message)
#pragma warning restore CA1064
#pragma warning restore CA1032
{
    /// <summary>
    /// Gets the unsupported feature.
    /// </summary>
    public Unsupported Feature { get; } = feature;

    /// <summary>
    /// Gets the symbol that causes the feature, reported at its first location only, or <see langword="null"/> if the feature is caused by the code that contains it.
    /// </summary>
    public ISymbol? Cause { get; init; }

    /// <summary>
    /// Gets a value indicating whether the features that abandon the unit are already reported, so that the exception only abandons the unit that contains them.
    /// </summary>
    public bool IsReported { get; init; }

    /// <summary>
    /// Creates the exception for an unsupported feature.
    /// </summary>
    /// <param name="code">The code of the feature.</param>
    /// <param name="detail">The detail of what is not supported.</param>
    /// <param name="location">The location of the feature in the C# code.</param>
    /// <returns>The exception.</returns>
    public static UnsupportedException Create(UnsupportedCode code, string detail, Location location)
        => new(Unsupported.Create(code, detail, location));

    /// <summary>
    /// Creates the exception for an unsupported feature caused by a symbol, such as a type that is not supported or a member with no source.
    /// </summary>
    /// <param name="code">The code of the feature.</param>
    /// <param name="detail">The detail of what is not supported.</param>
    /// <param name="location">The location of the feature in the C# code.</param>
    /// <param name="cause">The symbol that causes the feature, or <see langword="null"/> if it is unknown.</param>
    /// <returns>The exception.</returns>
    public static UnsupportedException Create(UnsupportedCode code, string detail, Location location, ISymbol? cause)
        => new(Unsupported.Create(code, detail, location)) { Cause = cause };

    /// <summary>
    /// Creates the exception that abandons an expression after the unsupported features of its sub-expressions are reported.
    /// </summary>
    /// <returns>The exception.</returns>
    public static UnsupportedException CreateAbandoned()
        => new(Unsupported.Empty) { IsReported = true };
}
