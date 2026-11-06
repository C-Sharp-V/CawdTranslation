namespace CSharpV.Models;

using System.Diagnostics;

/// <summary>
/// Represents the contract of a method.
/// </summary>
/// <param name="Signature">The method signature, including its name and parameter types.</param>
/// <param name="InheritDoc">The full name of the member whose documentation is inherited, <see cref="FullMemberName.Empty"/> if the documentation is inherited from a member that is not named, or <see langword="null"/> if nothing is inherited.</param>
/// <param name="Contract">The method contract.</param>
[DebuggerDisplay("{Signature,nq}")]
public record MethodContract(string Signature, FullMemberName? InheritDoc, MemberContract Contract)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static MethodContract Empty { get; } = new(string.Empty, InheritDoc: null, MemberContract.Empty);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the method signature, including its name and parameter types.
    /// </summary>
    public string Signature { get; init; } = Signature ?? string.Empty;

    /// <summary>
    /// Gets the method contract.
    /// </summary>
    public MemberContract Contract { get; init; } = Contract ?? MemberContract.Empty;
    #endregion
}
