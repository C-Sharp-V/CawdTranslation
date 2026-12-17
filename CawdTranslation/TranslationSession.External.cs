namespace CSharpV.Cawd.Translation;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <content>
/// Declares the external types: the types of the referenced assemblies that the contract catalog knows, with declarations generated from their metadata, as the
/// framework builder generates those of the framework (see the External Assemblies and External Types sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // An instance member declared by an external type is a member of the Dafny type of the receiver only if the external type is a base that the receiver's
    // type follows: a type declared in the framework only extends the bases that the manifest declares for it.
    private void CheckExternalReceiver(ITypeSymbol? receiverType, IMethodSymbol method, Location location)
    {
        INamedTypeSymbol DeclaringType = method.ContainingType;

        if (method.IsStatic ||
            receiverType is not INamedTypeSymbol Receiver ||
            SymbolEqualityComparer.Default.Equals(Receiver.OriginalDefinition, DeclaringType.OriginalDefinition) ||
            !method.DeclaringSyntaxReferences.IsEmpty ||
            Framework.IsDeclaredMethod(method.OriginalDefinition) ||
            !Members.IsDeclaredExternalMethod(method) ||
            Framework.IsFollowed(Receiver, DeclaringType))
        {
            return;
        }

        throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {method.ToDisplayString()} of the external type {DeclaringType.ToDisplayString()} is used through {Receiver.ToDisplayString()}, which doesn't derive from it in the CAWD framework.", location);
    }

    /// <summary>
    /// Translates an external type into the declarations generated from its metadata, and records its assembly as trusted.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">The type is not a class, an interface, an enum or a structure, or its base class is not resolved.</exception>
    private void TranslateExternalType(INamedTypeSymbol type)
    {
        DafnyWriter Writer = new();
        string Name;

        if (type.TypeKind == TypeKind.Enum)
        {
            Name = Names.GetTypeName(type, IdentifierKind.Enum, Location.None);
            Writer.WriteText($"newtype {Name} = ", Counterpart.Approximate);
            Types.WriteType(Writer, type.EnumUnderlyingType ?? throw SupportRules.UnsupportedKind(type), Counterpart.Approximate, Location.None);
            Writer.WriteLine();
        }
        else if (type.TypeKind == TypeKind.Struct)
        {
            Name = Names.GetTypeName(type, IdentifierKind.Datatype, Location.None);
            WriteExternalStructure(Writer, type, Name, Members.IsDeclaredExternalMethod);
        }
        else if (type.TypeKind == TypeKind.Interface)
        {
            Name = Names.GetTypeName(type, IdentifierKind.Interface, Location.None);
            WriteGeneratedTrait(Writer, type, Name, Externals.GetExternalBases(type), Members.IsDeclaredExternalMethod);
        }
        else if (type.TypeKind == TypeKind.Class)
        {
            Name = Names.GetTypeName(type, IdentifierKind.Class, Location.None);
            WriteExternalClass(Writer, type, Name, Members.IsDeclaredExternalMethod);
        }
        else
        {
            throw SupportRules.UnsupportedKind(type);
        }

        FileList.Add(new DafnyFile { Name = $"{Name}.dfy", Content = Writer.ToFile($"{Name}.dfy").Content });
        Externals.AddTrustedAssembly(type.ContainingAssembly);
    }

    // The trait of an external or generated class, followed by its class, unless it is abstract or static. The base class must be resolved.
    private void WriteExternalClass(DafnyWriter writer, INamedTypeSymbol type, string name, Func<IMethodSymbol, bool> isDeclared)
    {
        if (type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object && !Externals.IsResolvedType(BaseType))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The base class {BaseType.ToDisplayString()} of the external type {type.ToDisplayString()} has no source, and is not declared in the CAWD framework.", Location.None, BaseType);

        string TraitName = Names.GetTypeName(type, IdentifierKind.Trait, Location.None);

        WriteGeneratedTrait(writer, type, TraitName, Externals.GetExternalBases(type), isDeclared);

        if (type.IsAbstract || type.IsStatic)
            return;

        writer.WriteLine();
        WriteGeneratedClass(writer, type, name, TraitName, Externals.GetExternalInheritedTypes(type), isDeclared, IsDeclaredWithoutBody);
    }

    // A declared method of an external or generated type, or a method declared in the framework that is not a function.
    private bool IsDeclaredWithoutBody(IMethodSymbol method)
        => method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet &&
           (Members.IsDeclaredExternalMethod(method) || Members.IsDeclaredGeneratedMethod(method) || (Framework.IsDeclaredMethod(method.OriginalDefinition) && !Framework.IsFunction(method.OriginalDefinition, out _)));

    // datatype <<#name>><<typeParameters>> = <<#constructor>>() { <<methods>> }: a readonly structure is a datatype without fields, whose default value exists.
    // Only the static methods of a structure that is not readonly are declared, since its values are not supported.
    private void WriteExternalStructure(DafnyWriter writer, INamedTypeSymbol type, string name, Func<IMethodSymbol, bool> isDeclared)
    {
        writer.WriteText($"datatype {name}", Counterpart.Approximate);
        WriteGeneratedTypeParameters(writer, [.. TypeRules.GetAllTypeParameters(type)]);
        writer.WriteText($" = {Names.GetTypeName(type, IdentifierKind.DatatypeConstructor, Location.None)}()", Counterpart.Approximate);
        writer.WriteLine();
        writer.Write("{", Counterpart.Approximate);
        writer.WriteLine();
        writer.Indent();

        foreach (IMethodSymbol Method in GetSortedMembers(type).Where(p => (type.IsReadOnly || p.IsStatic) && isDeclared(p)))
            WriteGeneratedMethod(writer, Method, Method, isRedeclaration: false);

        writer.Unindent();
        writer.Write("}", Counterpart.Approximate);
        writer.WriteLine();
    }
}
