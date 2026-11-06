namespace CSharpV.Models;

using System.Diagnostics;

/// <summary>
/// Represents the full name of a type.
/// </summary>
/// <param name="Namespace">The namespace qualified name.</param>
/// <param name="TypeName">The type name.</param>
[DebuggerDisplay("{Namespace,nq}.{TypeName,nq}")]
public record FullTypeName(string Namespace, string TypeName)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static FullTypeName Empty { get; } = new(string.Empty, string.Empty);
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
    #endregion
}
