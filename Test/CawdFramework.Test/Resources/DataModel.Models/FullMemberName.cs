namespace CSharpV.Models;

using System.Diagnostics;

/// <summary>
/// Represents the full name of a method or a property.
/// </summary>
/// <param name="Namespace">The namespace qualified name.</param>
/// <param name="TypeName">The type name.</param>
/// <param name="Signature">The member signature: a method signature, including its name and parameter types, or a property signature, including its name and, for an indexer, its parameter types.</param>
[DebuggerDisplay("{Namespace,nq}.{TypeName,nq}.{Signature,nq}")]
public record FullMemberName(string Namespace, string TypeName, string Signature)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// As the value of <see cref="MethodContract.InheritDoc"/> or <see cref="PropertyContract.InheritDoc"/>, it means that the documentation is inherited from a member that is not named.
    /// </summary>
    public static FullMemberName Empty { get; } = new(string.Empty, string.Empty, string.Empty);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the namespace qualified name.
    /// </summary>
    public string Namespace { get; init; } = Namespace ?? string.Empty;

    /// <summary>
    /// Gets the type name.
    /// </summary>
    public string TypeName { get; init; } = TypeName ?? string.Empty;

    /// <summary>
    /// Gets the member signature: a method signature, including its name and parameter types, or a property signature, including its name and, for an indexer, its parameter types.
    /// </summary>
    public string Signature { get; init; } = Signature ?? string.Empty;
    #endregion
}
