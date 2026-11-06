namespace CSharpV.Models;

using System;
using System.Collections.Immutable;
using System.Linq;

/// <summary>
/// Represents the contract of a method, or of one accessor of a property.
/// </summary>
/// <param name="Preconditions">The list of the method or accessor preconditions.</param>
/// <param name="Postconditions">The list of the method or accessor postconditions.</param>
/// <param name="Exceptions">The list of exceptions the method or accessor can throw, other than through its preconditions. It can contain exceptions that are also listed in <paramref name="Preconditions"/>.</param>
/// <param name="NoThrow"><see langword="true"/> if the method or accessor is known not to throw exceptions other than those associated with preconditions; otherwise, <see langword="false"/>.</param>
/// <invariant condition="!Preconditions.IsDefault">The list of preconditions is never the default value.</invariant>
/// <invariant condition="!Postconditions.IsDefault">The list of postconditions is never the default value.</invariant>
/// <invariant condition="!Exceptions.IsDefault">The list of exceptions is never the default value.</invariant>
public record MemberContract(ImmutableArray<Precondition> Preconditions,
                             ImmutableArray<Postcondition> Postconditions,
                             ImmutableArray<FullTypeName> Exceptions,
                             bool NoThrow)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static MemberContract Empty { get; } = new([], [], [], NoThrow: false);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the list of the method or accessor preconditions.
    /// </summary>
    public ImmutableArray<Precondition> Preconditions { get; init => field = value.IsDefault ? [] : value; } = Preconditions.IsDefault ? [] : Preconditions;

    /// <summary>
    /// Gets the list of the method or accessor postconditions.
    /// </summary>
    public ImmutableArray<Postcondition> Postconditions { get; init => field = value.IsDefault ? [] : value; } = Postconditions.IsDefault ? [] : Postconditions;

    /// <summary>
    /// Gets the list of exceptions the method or accessor can throw, other than through its preconditions. It can contain exceptions that are also listed in <see cref="Preconditions"/>.
    /// </summary>
    public ImmutableArray<FullTypeName> Exceptions { get; init => field = value.IsDefault ? [] : value; } = Exceptions.IsDefault ? [] : Exceptions;
    #endregion

    #region Equality
    /// <inheritdoc/>
    public virtual bool Equals(MemberContract? other)
        => other is not null &&
           EqualityContract == other.EqualityContract &&
           Preconditions.SequenceEqual(other.Preconditions) &&
           Postconditions.SequenceEqual(other.Postconditions) &&
           Exceptions.SequenceEqual(other.Exceptions) &&
           NoThrow == other.NoThrow;

    /// <inheritdoc/>
    public override int GetHashCode()
        => HashCode.Combine(EqualityContract,
                            SequenceHash.Combine(Preconditions),
                            SequenceHash.Combine(Postconditions),
                            SequenceHash.Combine(Exceptions),
                            NoThrow);
    #endregion
}
