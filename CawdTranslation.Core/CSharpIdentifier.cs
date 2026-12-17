namespace CSharpV.Cawd.Translation;

using System;
using System.Diagnostics;

/// <summary>
/// Represents the C# origin of a Dafny identifier.
/// </summary>
[DebuggerDisplay("{FullIdentifier,nq}")]
public class CSharpIdentifier
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static CSharpIdentifier Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the C# identifier: for a method, the bare name, not the signature. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Source { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the identifier with all its prefixes, from which the hash is computed. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string FullIdentifier { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;
    #endregion
}
