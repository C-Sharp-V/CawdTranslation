namespace CSharpV.Cawd.Translation.Core;

using System.Diagnostics;

/// <summary>
/// Represents a method or an accessor that the framework declares as a Dafny function, in the framework manifest.
/// </summary>
/// <param name="Id">The documentation comment ID of the method or accessor.</param>
/// <param name="ReadsNoState">Whether the function reads no mutable state, so that a lambda can call it.</param>
/// <param name="HasBody">Whether the function has a body in its Dafny model. A class derived from a derivable class redeclares the functions without body.</param>
[DebuggerDisplay("{Id,nq}")]
internal record ManifestFunction(string Id, bool ReadsNoState, bool HasBody)
{
    /// <summary>
    /// Gets a value indicating whether the function has a <c>requires</c> clause in its Dafny model. The default is <see langword="false"/>.
    /// </summary>
    public bool HasPrecondition { get; init; }
}
