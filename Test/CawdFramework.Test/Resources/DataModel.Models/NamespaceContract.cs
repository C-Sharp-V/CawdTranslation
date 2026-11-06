namespace CSharpV.Models;

using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;

/// <summary>
/// Represents the contract of a namespace.
/// </summary>
/// <param name="Namespace">The namespace qualified name.</param>
/// <param name="Types">The list of declaring types in the namespace.</param>
/// <invariant condition="!Types.IsDefault">The list of declaring types is never the default value.</invariant>
[DebuggerDisplay("{Namespace,nq}")]
public record NamespaceContract(string Namespace, ImmutableArray<TypeContract> Types)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static NamespaceContract Empty { get; } = new(string.Empty, []);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the namespace qualified name.
    /// </summary>
    public string Namespace { get; init; } = Namespace ?? string.Empty;

    /// <summary>
    /// Gets the list of declaring types in the namespace.
    /// </summary>
    public ImmutableArray<TypeContract> Types { get; init => field = value.IsDefault ? [] : value; } = Types.IsDefault ? [] : Types;
    #endregion

    #region Equality
    /// <inheritdoc/>
    public virtual bool Equals(NamespaceContract? other)
        => other is not null &&
           EqualityContract == other.EqualityContract &&
           Namespace == other.Namespace &&
           Types.SequenceEqual(other.Types);

    /// <inheritdoc/>
    public override int GetHashCode()
        => HashCode.Combine(EqualityContract, Namespace, SequenceHash.Combine(Types));
    #endregion
}
