namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;

/// <summary>
/// Declares the external types: the types of the referenced assemblies that the contract catalog knows (see the External Assemblies and External Types sections of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="externals">The external types.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="types">Writes the types.</param>
/// <param name="fileList">The Dafny files of the translation.</param>
/// <param name="generatedDeclarations">Generates the declarations, without body, of the types and members whose code is not translated: those of the framework, of external assemblies and of code generators.</param>
internal sealed class ExternalTypeWriter(FrameworkDescription framework, ExternalTypes externals, DafnyNames names, MemberResolver members, TypeWriter types, List<DafnyFile> fileList, GeneratedDeclarationWriter generatedDeclarations)
{
    private readonly HashSet<INamedTypeSymbol> ListedSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Records an external type that is listed by the client, whose members are all declared, whether they are used or not.
    /// </summary>
    /// <param name="type">The type.</param>
    public void AddListedType(INamedTypeSymbol type)
        => ListedSet.Add(type.OriginalDefinition);

    /// <summary>
    /// Translates an external type into the declarations generated from its metadata, with the members that translated code uses, and records its assembly as trusted.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">The type is not a class, an interface, an enum or a structure, or its base class is not resolved.</exception>
    public void TranslateExternalType(INamedTypeSymbol type)
    {
        DafnyWriter Writer = new();
        string Name;

        if (type.TypeKind == TypeKind.Enum)
        {
            Name = names.GetTypeName(type, IdentifierKind.Enum, Location.None);
            Writer.WriteText($"newtype {Name} = ", Counterpart.Approximate);
            types.WriteType(Writer, type.EnumUnderlyingType ?? throw SupportRules.UnsupportedKind(type), Counterpart.Approximate, Location.None);
            Writer.WriteLine();
        }
        else if (type.TypeKind == TypeKind.Struct)
        {
            Name = names.GetTypeName(type, IdentifierKind.Datatype, Location.None);
            WriteExternalStructure(Writer, type, Name, IsWritten);
        }
        else if (type.TypeKind == TypeKind.Interface)
        {
            Name = names.GetTypeName(type, IdentifierKind.Interface, Location.None);
            generatedDeclarations.WriteGeneratedTrait(Writer, type, Name, externals.GetExternalBases(type), IsWritten);
        }
        else if (type.TypeKind == TypeKind.Class)
        {
            Name = names.GetTypeName(type, IdentifierKind.Class, Location.None);
            WriteExternalClass(Writer, type, Name, IsWritten);
        }
        else
        {
            throw SupportRules.UnsupportedKind(type);
        }

        fileList.Add(new DafnyFile { Name = $"{Name}.dfy", Content = Writer.ToFile($"{Name}.dfy").Content });
        externals.AddTrustedAssembly(type.ContainingAssembly);
    }

    /// <summary>
    /// Writes the trait of an external or generated class, followed by its class, unless it is abstract or static.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="name">The name of the class.</param>
    /// <param name="isDeclared">Whether a member of the type is declared.</param>
    /// <exception cref="UnsupportedException">The base class is not resolved.</exception>
    /// <remarks>
    /// The trait of an external or generated class, followed by its class, unless it is abstract or static. The base class must be resolved.
    /// </remarks>
    public void WriteExternalClass(DafnyWriter writer, INamedTypeSymbol type, string name, Func<IMethodSymbol, bool> isDeclared)
    {
        if (type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object && !externals.IsResolvedType(BaseType))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The base class {BaseType.ToDisplayString()} of the external type {type.ToDisplayString()} has no source, and is not declared in the CAWD framework.", Location.None, BaseType);

        string TraitName = names.GetTypeName(type, IdentifierKind.Trait, Location.None);

        generatedDeclarations.WriteGeneratedTrait(writer, type, TraitName, externals.GetExternalBases(type), isDeclared);

        if (type.IsAbstract || type.IsStatic)
            return;

        writer.WriteLine();
        generatedDeclarations.WriteGeneratedClass(writer, type, name, TraitName, externals.GetExternalInheritedTypes(type), isDeclared, IsDeclaredWithoutBody);
    }

    /// <summary>
    /// Writes the datatype of an external or generated structure, without fields, whose default value exists. Only the static methods of a structure that is not readonly are declared.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="name">The name of the datatype.</param>
    /// <param name="isDeclared">Whether a member of the type is declared.</param>
    /// <remarks>
    /// datatype &lt;&lt;#name&gt;&gt;&lt;&lt;typeParameters&gt;&gt; = &lt;&lt;#constructor&gt;&gt;() { &lt;&lt;methods&gt;&gt; }: a readonly structure is a datatype without fields, whose default value exists.
    /// Only the static methods of a structure that is not readonly are declared, since its values are not supported.
    /// </remarks>
    public void WriteExternalStructure(DafnyWriter writer, INamedTypeSymbol type, string name, Func<IMethodSymbol, bool> isDeclared)
    {
        writer.WriteText($"datatype {name}", Counterpart.Approximate);
        generatedDeclarations.WriteGeneratedTypeParameters(writer, [.. TypeRules.GetAllTypeParameters(type)]);
        writer.WriteText($" = {names.GetTypeName(type, IdentifierKind.DatatypeConstructor, Location.None)}()", Counterpart.Approximate);
        writer.WriteLine();
        writer.Write("{", Counterpart.Approximate);
        writer.WriteLine();
        writer.Indent();

        foreach (IMethodSymbol Method in GeneratedDeclarationWriter.GetSortedMembers(type).Where(p => (type.IsReadOnly || p.IsStatic) && isDeclared(p)))
            generatedDeclarations.WriteGeneratedMethod(writer, Method, Method, isRedeclaration: false);

        writer.Unindent();
        writer.Write("}", Counterpart.Approximate);
        writer.WriteLine();
    }

    // A member of an external type is declared if translated code uses it, or if the client lists the type.
    private bool IsWritten(IMethodSymbol method)
        => (names.IsUsed(method) || ListedSet.Contains(method.ContainingType.OriginalDefinition)) && members.IsDeclaredExternalMethod(method);

    // A declared method of an external or generated type, or a method declared in the framework that is not a function.
    private bool IsDeclaredWithoutBody(IMethodSymbol method)
        => method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet &&
           (IsWritten(method) || members.IsDeclaredGeneratedMethod(method) || (framework.IsDeclaredMethod(method.OriginalDefinition) && !framework.IsFunction(method.OriginalDefinition, out _)));
}
