namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates enums to Dafny types (see the Enums section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="fileList">The Dafny files of the translation.</param>
internal sealed class EnumWriter(DafnyNames names, TypeWriter types, List<DafnyFile> fileList)
{
    /// <summary>
    /// Translates an enum.
    /// </summary>
    /// <param name="type">The enum.</param>
    /// <exception cref="UnsupportedException">The enum is not supported.</exception>
    public void TranslateEnum(INamedTypeSymbol type)
    {
        EnumDeclarationSyntax Declaration = DeclarationRules.GetDeclarations<EnumDeclarationSyntax>(type)[0];
        Location TypeLocation = Declaration.Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Declaration.Identifier);

        SupportRules.CheckModifiers(Declaration.Modifiers, [], type);
        SupportRules.CheckAttributes(type, AttributeTarget.Enum);

        foreach (IFieldSymbol Member in type.GetMembers().OfType<IFieldSymbol>())
            SupportRules.CheckAttributes(Member, AttributeTarget.Other);

        DafnyWriter Writer = new();
        string Name = names.GetTypeName(type, IdentifierKind.Enum, TypeLocation);
        TypeSyntax? UnderlyingSyntax = Declaration.BaseList?.Types.FirstOrDefault()?.Type;
        INamedTypeSymbol Underlying = type.EnumUnderlyingType ?? throw SupportRules.UnsupportedKind(type);

        Writer.Write("newtype", NameCounterpart);
        Writer.WriteSpace();
        Writer.Write(Name, NameCounterpart);
        Writer.WriteSpace();
        Writer.Write("=", NameCounterpart);
        Writer.WriteSpace();
        types.WriteType(Writer, Underlying, UnderlyingSyntax is null ? NameCounterpart : Counterpart.Of(UnderlyingSyntax), TypeLocation);
        Writer.WriteLine();

        fileList.Add(Writer.ToFile($"{Name}.dfy"));
    }
}
