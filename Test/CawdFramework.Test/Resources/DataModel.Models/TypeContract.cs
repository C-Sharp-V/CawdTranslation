namespace CSharpV.Models;

using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;

/// <summary>
/// Represents the contract of a declaring type.
/// </summary>
/// <param name="Signature">The declaring type signature, including its namespace and name.</param>
/// <param name="Invariants">The list of invariants in the declaring type.</param>
/// <param name="Methods">The list of methods in the declaring type, including constructors, static constructors, finalizers and operators.</param>
/// <param name="Properties">The list of properties and indexers in the declaring type.</param>
/// <invariant condition="!Invariants.IsDefault">The list of invariants is never the default value.</invariant>
/// <invariant condition="!Methods.IsDefault">The list of methods is never the default value.</invariant>
/// <invariant condition="!Properties.IsDefault">The list of properties and indexers is never the default value.</invariant>
[DebuggerDisplay("{Signature,nq}")]
public record TypeContract(string Signature,
                           ImmutableArray<Invariant> Invariants,
                           ImmutableArray<MethodContract> Methods,
                           ImmutableArray<PropertyContract> Properties)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static TypeContract Empty { get; } = new(string.Empty, [], [], []);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the declaring type signature, including its namespace and name.
    /// </summary>
    public string Signature { get; init; } = Signature ?? string.Empty;

    /// <summary>
    /// Gets the list of invariants in the declaring type.
    /// </summary>
    public ImmutableArray<Invariant> Invariants { get; init => field = value.IsDefault ? [] : value; } = Invariants.IsDefault ? [] : Invariants;

    /// <summary>
    /// Gets the list of methods in the declaring type, including constructors, static constructors, finalizers and operators.
    /// </summary>
    public ImmutableArray<MethodContract> Methods { get; init => field = value.IsDefault ? [] : value; } = Methods.IsDefault ? [] : Methods;

    /// <summary>
    /// Gets the list of properties and indexers in the declaring type.
    /// </summary>
    public ImmutableArray<PropertyContract> Properties { get; init => field = value.IsDefault ? [] : value; } = Properties.IsDefault ? [] : Properties;
    #endregion

    #region Equality
    /// <inheritdoc/>
    public virtual bool Equals(TypeContract? other)
        => other is not null &&
           EqualityContract == other.EqualityContract &&
           Signature == other.Signature &&
           Invariants.SequenceEqual(other.Invariants) &&
           Methods.SequenceEqual(other.Methods) &&
           Properties.SequenceEqual(other.Properties);

    /// <inheritdoc/>
    public override int GetHashCode()
        => HashCode.Combine(EqualityContract, Signature, SequenceHash.Combine(Invariants), SequenceHash.Combine(Methods), SequenceHash.Combine(Properties));
    #endregion
}
