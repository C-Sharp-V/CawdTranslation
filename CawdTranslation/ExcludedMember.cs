namespace CSharpV.Cawd.Translation;

using System.Diagnostics;

/// <summary>
/// Represents a member of a type declared in the framework whose declaration cannot be generated.
/// </summary>
/// <param name="Id">The documentation comment ID of the member.</param>
/// <param name="Feature">The feature that prevents the generation.</param>
[DebuggerDisplay("{Id,nq}")]
internal record ExcludedMember(string Id, Unsupported Feature);
