namespace CSharpV.Cawd.Translation;

using System;
using System.Diagnostics;

/// <summary>
/// Represents an external assembly whose types the translation declares from the contract catalog, without translating their code.
/// </summary>
[DebuggerDisplay("{Name,nq} {Version}")]
public class TrustedAssembly
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static TrustedAssembly Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the name of the assembly, as referenced by the compilation. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the version of the assembly referenced by the compilation. The default is 0.0.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Version Version { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = new();

    /// <summary>
    /// Gets the version of the contracts of the assembly in the contract catalog, used for its declarations. The default is 0.0.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Version ContractVersion { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = new();
    #endregion
}
