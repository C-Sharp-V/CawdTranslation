namespace CSharpV.Cawd.Translation;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the declarations of fields and of the backing fields of auto-properties (see the Fields section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
internal sealed class FieldDeclarationWriter(DafnyNames names, TypeWriter types)
{
    /// <summary>
    /// Writes the declaration of a field: <c>var &lt;&lt;#name&gt;&gt;: &lt;&lt;type&gt;&gt;</c>, or <c>const</c> for a readonly field, the backing field of a property with no <c>set</c> accessor, or a captured parameter.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="field">The field.</param>
    /// <param name="writeValue">Writes the type and the value of a constant, or <see langword="null"/> if the field is not a constant.</param>
    /// <exception cref="UnsupportedException">The type of the field is not supported.</exception>
    /// <remarks>
    /// var &lt;&lt;#name&gt;&gt;: &lt;&lt;type&gt;&gt;, or const for a readonly field, the backing field of a property with no set accessor, or a captured parameter.
    /// </remarks>
    public void WriteField(DafnyWriter writer, InstanceField field, Action<DafnyWriter>? writeValue = null)
    {
        Counterpart NameCounterpart = Counterpart.Of(field.Identifier);
        Location NameLocation = field.Identifier.GetLocation();
        TypeSyntax? TypeSyntax = field.Identifier.Parent switch
        {
            PropertyDeclarationSyntax Property => Property.Type,
            ParameterSyntax Parameter => Parameter.Type,
            _ => null,
        };

        if (field.Member is IFieldSymbol Field)
        {
            FieldDeclarationSyntax Declaration = Field.DeclaringSyntaxReferences[0].GetSyntax().AncestorsAndSelf().OfType<FieldDeclarationSyntax>().First();
            TypeSyntax = Declaration.Declaration.Type;

            if (Declaration.Modifiers.Any(SyntaxKind.VolatileKeyword))
                throw UnsupportedException.Create(UnsupportedCode.SharedState, $"The volatile field {Field.Name} is not supported.", NameLocation);

            SupportRules.CheckMemberModifiers(Declaration.Modifiers, [SyntaxKind.ReadOnlyKeyword, SyntaxKind.NewKeyword, SyntaxKind.RequiredKeyword, SyntaxKind.StaticKeyword], Field);
            SupportRules.CheckAttributes(Field, AttributeTarget.Other);
        }

        writer.Write(field.IsReadOnly ? "const" : "var", NameCounterpart);
        writer.WriteSpace();
        writer.Write(names.GetFieldName(field.Member), NameCounterpart);
        writer.Write(":", NameCounterpart);
        writer.WriteSpace();
        types.WriteVariableType(writer, field.Member, field.Type, TypeSyntax is null ? NameCounterpart : Counterpart.Of(TypeSyntax), NameLocation);
        writeValue?.Invoke(writer);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the variable of an initializer that is only evaluated: <c>var _</c>, with the type of the field if Dafny cannot infer it from a value that is <see langword="null"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="field">The field.</param>
    /// <param name="counterpart">The counterpart of the variable.</param>
    /// <exception cref="UnsupportedException">The type of the field is not supported.</exception>
    public void WriteDiscard(DafnyWriter writer, InstanceField field, Counterpart counterpart)
    {
        writer.WriteText("var _", counterpart);

        if (field.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T || (TypeRules.IsExternalValueType(field.Type) && field.Type.NullableAnnotation == NullableAnnotation.Annotated))
        {
            writer.WriteText(": ", counterpart);
            types.WriteType(writer, field.Type, counterpart, field.Identifier.GetLocation());
        }
    }
}
