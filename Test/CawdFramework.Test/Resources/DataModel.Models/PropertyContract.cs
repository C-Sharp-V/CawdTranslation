namespace CSharpV.Models;

using System.Diagnostics;

/// <summary>
/// Represents the contract of a property or an indexer.
/// </summary>
/// <param name="Signature">The property signature, including its name and, for an indexer, its parameter types.</param>
/// <param name="InheritDoc">The full name of the member whose documentation is inherited, <see cref="FullMemberName.Empty"/> if the documentation is inherited from a member that is not named, or <see langword="null"/> if nothing is inherited.</param>
/// <param name="GetterContract">The contract of the <c>get</c> accessor, or <see langword="null"/> if the property has no <c>get</c> accessor.</param>
/// <param name="SetterContract">The contract of the <c>set</c> or <c>init</c> accessor, or <see langword="null"/> if the property has neither.</param>
[DebuggerDisplay("{Signature,nq}")]
public record PropertyContract(string Signature, FullMemberName? InheritDoc, MemberContract? GetterContract, MemberContract? SetterContract)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static PropertyContract Empty { get; } = new(string.Empty, InheritDoc: null, GetterContract: null, SetterContract: null);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the property signature, including its name and, for an indexer, its parameter types.
    /// </summary>
    public string Signature { get; init; } = Signature ?? string.Empty;
    #endregion
}
