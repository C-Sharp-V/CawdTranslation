namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Immutable;

/// <summary>
/// Represents the result of a translation.
/// </summary>
public class TranslationResult
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static TranslationResult Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the status of the translation. The default is <see cref="TranslationStatus.Success"/>.
    /// </summary>
    public TranslationStatus Status { get; init; }

    /// <summary>
    /// Gets the files to give to the Dafny compiler, together with the CAWD framework. Undefined if <see cref="Status"/> is not <see cref="TranslationStatus.Success"/>. The default is empty.
    /// </summary>
    public ImmutableArray<DafnyFile> DafnyFiles { get; init => field = value.IsDefault ? [] : value; } = [];

    /// <summary>
    /// Gets the table that gives the C# origin of each hashed Dafny identifier, whose key is the hash with its prefix. Undefined if <see cref="Status"/> is not <see cref="TranslationStatus.Success"/>. The default is empty.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ImmutableDictionary<string, CSharpIdentifier> IdentifiersHashTable { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = ImmutableDictionary.Create<string, CSharpIdentifier>();

    /// <summary>
    /// Gets the unsupported features encountered if <see cref="Status"/> is <see cref="TranslationStatus.Unsupported"/>, in the order they were found, each reported once. The default is empty.
    /// </summary>
    public ImmutableArray<Unsupported> UnsupportedFeatures { get; init => field = value.IsDefault ? [] : value; } = [];

    /// <summary>
    /// Gets the first element of <see cref="UnsupportedFeatures"/>, or <see cref="Unsupported.Empty"/> if it is empty.
    /// </summary>
    public Unsupported UnsupportedFeature
        => UnsupportedFeatures.IsEmpty ? Unsupported.Empty : UnsupportedFeatures[0];

    /// <summary>
    /// Gets the external assemblies whose types the translation declares from the contract catalog, without translating their code, sorted by name. Undefined if <see cref="Status"/> is not <see cref="TranslationStatus.Success"/>. The default is empty.
    /// </summary>
    public ImmutableArray<TrustedAssembly> TrustedAssemblies { get; init => field = value.IsDefault ? [] : value; } = [];

    /// <summary>
    /// Gets the types and members with an <c>&lt;unverified&gt;</c> tag in the listed and translated types, which are excluded from the verification, sorted by
    /// name. The default is empty.
    /// </summary>
    public ImmutableArray<UnverifiedSymbol> UnverifiedSymbols { get; init => field = value.IsDefault ? [] : value; } = [];
    #endregion
}
