namespace CSharpV.Cawd.Translation.Core;

using System.Collections.Immutable;
using System.Diagnostics;

/// <summary>
/// Represents the <c>requires</c> and <c>ensures</c> clauses of a method or a function without body of the Dafny model of a derivable class, in the framework
/// manifest. A class derived from the derivable class redeclares the member with these clauses.
/// </summary>
/// <param name="Id">The documentation comment ID of the method or accessor.</param>
/// <param name="Clauses">The clauses, each on a single line, in the order of the model.</param>
[DebuggerDisplay("{Id,nq}")]
internal record ManifestMemberClauses(string Id, ImmutableArray<string> Clauses);
