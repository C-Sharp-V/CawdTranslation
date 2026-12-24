namespace CSharpV.Cawd.Translation.Expressions;

using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// The ghost variable of a member that holds the instances of a class that the member has modified and not yet checked.
/// </summary>
/// <param name="Type">The class, with the type arguments of the assigned instances.</param>
/// <param name="Name">The name of the variable.</param>
[DebuggerDisplay("{Name,nq}")]
internal sealed record UncheckedSet(INamedTypeSymbol Type, string Name);
