namespace CSharpV.Models;

using System.Diagnostics;

/// <summary>
/// Represents a precondition of a method or accessor.
/// </summary>
/// <param name="Condition">The C# boolean expression that must be true for a call to the method or accessor to be valid.</param>
/// <param name="Exception">The full type name of the exception the method or accessor throws if the condition is not met.</param>
/// <param name="Description">A user-friendly description of the precondition in plain text.</param>
/// <param name="Source">Where the precondition comes from.</param>
[DebuggerDisplay("{Condition,nq}")]
public record Precondition(string Condition, FullTypeName Exception, string Description, ConditionSource Source)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static Precondition Empty { get; } = new(string.Empty, FullTypeName.Empty, string.Empty, ConditionSource.Manual);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the C# boolean expression that must be true for a call to the method or accessor to be valid.
    /// </summary>
    public string Condition { get; init; } = Condition ?? string.Empty;

    /// <summary>
    /// Gets the full type name of the exception the method or accessor throws if the condition is not met.
    /// </summary>
    public FullTypeName Exception { get; init; } = Exception ?? FullTypeName.Empty;

    /// <summary>
    /// Gets a user-friendly description of the precondition in plain text.
    /// </summary>
    public string Description { get; init; } = Description ?? string.Empty;
    #endregion
}
