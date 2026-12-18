namespace CSharpV.Cawd.Translation;

using System;
using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents a type or a member excluded from the verification with the <c>&lt;unverified&gt;</c> tag.
/// </summary>
[DebuggerDisplay("{Name,nq}")]
public class UnverifiedSymbol
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static UnverifiedSymbol Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the name of the type or the member, as given by <see cref="ISymbol.ToDisplayString(SymbolDisplayFormat?)"/>. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the content of the tag, with its leading and trailing white space removed, and each sequence of white space characters replaced by a single space.
    /// The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Description { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the location of the name of the type or the member in the C# code. The default is <see cref="Location.None"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Location Location { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = Location.None;
    #endregion
}
