namespace CSharpV.Cawd.Translation;

using System;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents an unsupported feature encountered during a translation, which aborts it. The exception never leaves the translation library: the translation catches it and reports the feature in its result.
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
    /// Creates the exception for an unsupported feature.
    /// </summary>
    /// <param name="code">The code of the feature.</param>
    /// <param name="detail">The detail of what is not supported.</param>
    /// <param name="location">The location of the feature in the C# code.</param>
    /// <returns>The exception.</returns>
    public static UnsupportedException Create(UnsupportedCode code, string detail, Location location)
        => new(Unsupported.Create(code, detail, location));
}
