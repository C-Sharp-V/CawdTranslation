namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Immutable;
using System.Diagnostics;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// The condition of a <c>&lt;precondition&gt;</c> or <c>&lt;postcondition&gt;</c> tag that applies to a code member: a method, a constructor or an accessor.
/// </summary>
/// <param name="Member">The code member.</param>
/// <param name="IsPostcondition">Whether the tag is a postcondition.</param>
/// <param name="Attribute">The <c>condition</c> attribute of the tag.</param>
/// <param name="Text">The unescaped text of the condition.</param>
/// <param name="PositionList">The position in the source of each character of the text.</param>
[DebuggerDisplay("{Text,nq}")]
internal record ContractCondition(IMethodSymbol Member, bool IsPostcondition, XmlTextAttributeSyntax Attribute, string Text, ImmutableArray<int> PositionList)
{
    /// <summary>
    /// Gets the counterpart of the tokens added for the condition, such as <c>requires</c>: the <c>condition</c> attribute.
    /// </summary>
    public Counterpart AttributeCounterpart => Counterpart.Of(Attribute);
}
