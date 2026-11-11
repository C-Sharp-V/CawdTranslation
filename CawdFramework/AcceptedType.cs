namespace CSharpV.Cawd.Framework;

using System.Diagnostics;

/// <summary>
/// Represents a .NET type that a review of the audit report accepted as left to the contract catalog, so that the report doesn't flag it.
/// </summary>
/// <param name="Id">The documentation comment ID of the type.</param>
/// <param name="Reason">Why the type is left to the contract catalog.</param>
[DebuggerDisplay("{Id,nq}")]
internal record AcceptedType(string Id, string Reason);
