namespace CSharpV.Cawd.Translation;

using System;
using System.Diagnostics;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Associates a Dafny token with its counterpart in the C# source.
/// </summary>
[DebuggerDisplay("{DafnySpan} {CSharpFilePath,nq} {CSharpSpan}")]
public class TokenMapping
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static TokenMapping Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the span of the token in the content of the Dafny file. The default is an empty span at the start.
    /// </summary>
    public TextSpan DafnySpan { get; init; }

    /// <summary>
    /// Gets the path of the C# file that contains the counterpart, as given by <see cref="Microsoft.CodeAnalysis.SyntaxTree.FilePath"/>. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string CSharpFilePath { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the span of the counterpart in the C# file, whose length is zero if the counterpart is approximate. The default is an empty span at the start.
    /// </summary>
    public TextSpan CSharpSpan { get; init; }
    #endregion
}
