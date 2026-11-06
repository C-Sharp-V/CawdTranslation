namespace CSharpV.Models;

/// <summary>
/// Specifies where a precondition, a postcondition or an invariant comes from.
/// </summary>
public enum ConditionSource
{
    /// <summary>
    /// The condition was written by hand, rather than obtained from the documentation of the method, property or type.
    /// </summary>
    Manual = 0,

    /// <summary>
    /// The condition was converted from documentation in which the author states it explicitly, such as a dedicated documentation tag.
    /// </summary>
    Declared = 1,

    /// <summary>
    /// The condition was inferred from documentation that does not state it explicitly, such as the description of an exception the method throws.
    /// </summary>
    Inferred = 2,
}
