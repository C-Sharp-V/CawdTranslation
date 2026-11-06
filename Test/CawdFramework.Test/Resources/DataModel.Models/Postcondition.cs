namespace CSharpV.Models;

using System.Diagnostics;

/// <summary>
/// Represents a postcondition of a method or accessor.
/// </summary>
/// <param name="Condition">The C# boolean expression that is true when the method or accessor returns.</param>
/// <param name="Description">A user-friendly description of the postcondition in plain text.</param>
/// <param name="Source">Where the postcondition comes from.</param>
[DebuggerDisplay("{Condition,nq}")]
public record Postcondition(string Condition, string Description, ConditionSource Source)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static Postcondition Empty { get; } = new(string.Empty, string.Empty, ConditionSource.Manual);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the C# boolean expression that is true when the method or accessor returns.
    /// </summary>
    public string Condition { get; init; } = Condition ?? string.Empty;

    /// <summary>
    /// Gets a user-friendly description of the postcondition in plain text.
    /// </summary>
    public string Description { get; init; } = Description ?? string.Empty;
    #endregion
}
