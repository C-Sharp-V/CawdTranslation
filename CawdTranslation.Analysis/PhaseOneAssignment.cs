namespace CSharpV.Cawd.Translation.Analysis;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Represents a phase one assignment of a constructor: a leading assignment of its body, or the assignment of a positional property, or of a captured parameter, by a primary constructor (see the Phase One Assignments section of the specification).
/// </summary>
/// <param name="Field">The assigned field.</param>
/// <param name="Value">The assigned expression, or <see langword="null"/> if the value is a parameter of the constructor.</param>
/// <param name="Parameter">The parameter whose value is assigned, if <paramref name="Value"/> is <see langword="null"/>.</param>
/// <param name="Target">The syntax of the target of the assignment, for the counterparts and the facts.</param>
/// <param name="Statement">The syntax of the whole assignment, for the counterparts.</param>
internal record PhaseOneAssignment(InstanceField Field, ExpressionSyntax? Value, IParameterSymbol? Parameter, SyntaxToken Target, SyntaxNode Statement);
