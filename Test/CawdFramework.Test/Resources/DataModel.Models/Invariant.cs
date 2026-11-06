namespace CSharpV.Models;

using System.Diagnostics;

/// <summary>
/// Represents an invariant of a declaring type.
/// </summary>
/// <param name="Condition">The C# boolean expression that is true for an instance of the declaring type after any of its constructors returns, and before and after each call to one of its public methods or accessors.</param>
/// <param name="Description">A user-friendly description of the invariant in plain text.</param>
/// <param name="Source">Where the invariant comes from.</param>
[DebuggerDisplay("{Condition,nq}")]
public record Invariant(string Condition, string Description, ConditionSource Source)
{
    #region Init
    /// <summary>
    /// Gets the empty instance, with all members set to their default value.
    /// </summary>
    public static Invariant Empty { get; } = new(string.Empty, string.Empty, ConditionSource.Manual);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the C# boolean expression that is true for an instance of the declaring type after any of its constructors returns, and before and after each call to one of its public methods or accessors.
    /// </summary>
    public string Condition { get; init; } = Condition ?? string.Empty;

    /// <summary>
    /// Gets a user-friendly description of the invariant in plain text.
    /// </summary>
    public string Description { get; init; } = Description ?? string.Empty;
    #endregion
}
