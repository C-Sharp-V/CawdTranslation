namespace CSharpV.Cawd.Translation.Analysis;

using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Represents an instance field of a class: a field, or the backing field of an auto-property.
/// </summary>
/// <param name="Member">The field, or the auto-property.</param>
/// <param name="Type">The type of the field.</param>
/// <param name="Identifier">The name of the field or of the property in its declaration.</param>
/// <param name="Initializer">The initializer of the field or of the property, if any.</param>
/// <param name="IsReadOnly">Whether the field is <see langword="readonly"/>: a <see langword="readonly"/> field, or the backing field of a property with no <see langword="set"/> accessor.</param>
/// <param name="IsRequired">Whether the member is <see langword="required"/>.</param>
[DebuggerDisplay("{Member.Name,nq}")]
internal record InstanceField(ISymbol Member, ITypeSymbol Type, SyntaxToken Identifier, EqualsValueClauseSyntax? Initializer, bool IsReadOnly, bool IsRequired);
