namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Immutable;
using System.Diagnostics;

/// <summary>
/// Represents a file to give to the Dafny compiler.
/// </summary>
[DebuggerDisplay("{Name,nq}")]
public class DafnyFile
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static DafnyFile Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the file name, not a path: the hash of the translated type, with its prefix, followed by the <c>.dfy</c> extension. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the content of the file. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Content { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the mapping of the Dafny tokens of <see cref="Content"/> to their counterparts in the C# source, sorted by position in <see cref="Content"/>. The default is empty, as for the file of an external type.
    /// </summary>
    public ImmutableArray<TokenMapping> TokenMap { get; init => field = value.IsDefault ? [] : value; } = [];
    #endregion
}
