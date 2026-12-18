namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Declares the types produced by a code generator that translated code uses (see the Generated Code section of the specification).
/// </summary>
/// <param name="externals">The external types.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="fileList">The Dafny files of the translation.</param>
/// <param name="generatedDeclarations">Generates the declarations, without body, of the types and members whose code is not translated: those of the framework, of external assemblies and of code generators.</param>
/// <param name="externalDeclarations">Declares the external types: the types of the referenced assemblies that the contract catalog knows.</param>
/// <param name="enums">Translates enums to Dafny types.</param>
internal sealed class GeneratedTypeWriter(ExternalTypes externals, DafnyNames names, MemberResolver members, List<DafnyFile> fileList, GeneratedDeclarationWriter generatedDeclarations, ExternalTypeWriter externalDeclarations, EnumWriter enums)
{
    /// <summary>
    /// Declares a generated type that translated code uses, as an external type, without recording its assembly as trusted. An enum is translated, since it has
    /// no code to verify.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">The type is not a class, an interface, an enum or a structure, or its base class is not resolved.</exception>
    public void TranslateGeneratedType(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Enum)
        {
            enums.TranslateEnum(type);
            return;
        }

        DafnyWriter Writer = new();
        string Name;

        if (type.TypeKind == TypeKind.Struct)
        {
            Name = names.GetTypeName(type, IdentifierKind.Datatype, Location.None);
            externalDeclarations.WriteExternalStructure(Writer, type, Name, members.IsDeclaredGeneratedMethod);
        }
        else if (type.TypeKind == TypeKind.Interface)
        {
            Name = names.GetTypeName(type, IdentifierKind.Interface, Location.None);
            generatedDeclarations.WriteGeneratedTrait(Writer, type, Name, externals.GetExternalBases(type), members.IsDeclaredGeneratedMethod);
        }
        else if (type.TypeKind == TypeKind.Class)
        {
            Name = names.GetTypeName(type, IdentifierKind.Class, Location.None);
            externalDeclarations.WriteExternalClass(Writer, type, Name, members.IsDeclaredGeneratedMethod);
        }
        else
        {
            throw SupportRules.UnsupportedKind(type);
        }

        fileList.Add(new DafnyFile { Name = $"{Name}.dfy", Content = Writer.ToFile($"{Name}.dfy").Content });
    }
}
