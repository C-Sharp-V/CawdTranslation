namespace CSharpV.Cawd.Translation.Analysis;

using System.Diagnostics;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Represents the condition of an <c>&lt;invariant&gt;</c> tag, bound in a synthetic instance method of its type.
/// </summary>
/// <param name="Type">The type whose documentation comment contains the tag.</param>
/// <param name="Attribute">The <c>condition</c> attribute of the tag.</param>
/// <param name="Text">The unescaped text of the condition.</param>
/// <param name="Operation">The operation of the bound condition.</param>
/// <param name="IsMutable">Whether the condition reads the guarded state of its type (see the Invariants Over Mutable State section of the specification).</param>
[DebuggerDisplay("{Text,nq}")]
internal record BoundInvariant(INamedTypeSymbol Type, XmlTextAttributeSyntax Attribute, string Text, IOperation Operation, bool IsMutable)
{
    /// <summary>
    /// Gets the counterpart of the <c>condition</c> attribute.
    /// </summary>
    public Counterpart AttributeCounterpart => Counterpart.Of(Attribute);
}
