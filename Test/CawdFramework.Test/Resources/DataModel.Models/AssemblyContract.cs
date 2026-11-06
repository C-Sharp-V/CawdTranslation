namespace CSharpV.Models;

using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;

/// <summary>
/// Represents the contract of an assembly.
/// </summary>
/// <param name="Hash">The hash of the documentation file from which this object was created.</param>
/// <param name="Name">The assembly name.</param>
/// <param name="Version">The assembly version.</param>
/// <param name="Namespaces">The list of namespaces in the assembly.</param>
/// <invariant condition="!Namespaces.IsDefault">The list of namespaces is never the default value.</invariant>
[DebuggerDisplay("{Name,nq} {Version,nq}")]
public record AssemblyContract(string Hash, string Name, string Version, ImmutableArray<NamespaceContract> Namespaces)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static AssemblyContract Empty { get; } = new(string.Empty, string.Empty, string.Empty, []);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the hash of the documentation file from which this object was created.
    /// </summary>
    public string Hash { get; init; } = Hash ?? string.Empty;

    /// <summary>
    /// Gets the assembly name.
    /// </summary>
    public string Name { get; init; } = Name ?? string.Empty;

    /// <summary>
    /// Gets the assembly version.
    /// </summary>
    public string Version { get; init; } = Version ?? string.Empty;

    /// <summary>
    /// Gets the list of namespaces in the assembly.
    /// </summary>
    public ImmutableArray<NamespaceContract> Namespaces { get; init => field = value.IsDefault ? [] : value; } = Namespaces.IsDefault ? [] : Namespaces;
    #endregion

    #region Equality
    /// <inheritdoc/>
    public virtual bool Equals(AssemblyContract? other)
        => other is not null &&
           EqualityContract == other.EqualityContract &&
           Hash == other.Hash &&
           Name == other.Name &&
           Version == other.Version &&
           Namespaces.SequenceEqual(other.Namespaces);

    /// <inheritdoc/>
    public override int GetHashCode()
        => HashCode.Combine(EqualityContract, Hash, Name, Version, SequenceHash.Combine(Namespaces));
    #endregion
}
