namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the declarations of enums and interfaces, and checks the rules common to type declarations (see the Class, Interface, Partial Classes and Interfaces, Nested Types and Enums sections of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Checks the attributes of a symbol: each must be ignored on its target (see the Attributes section).
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <param name="target">What the attributes apply to.</param>
    /// <exception cref="UnsupportedException">An attribute is not ignored on the target.</exception>
    public static void CheckAttributes(ISymbol symbol, AttributeTarget target)
    {
        foreach (AttributeData Attribute in symbol.GetAttributes())
            if (Attribute.AttributeClass is not INamedTypeSymbol Class || !AttributeRules.IsIgnored(Class, target))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAttribute, $"The attribute {Attribute.AttributeClass?.ToDisplayString()} is not supported.", Attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? GetLocation(symbol), Attribute.AttributeClass);
    }

    private void TranslateEnum(INamedTypeSymbol type)
    {
        EnumDeclarationSyntax Declaration = GetDeclarations<EnumDeclarationSyntax>(type)[0];
        Location TypeLocation = Declaration.Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Declaration.Identifier);

        CheckModifiers(Declaration.Modifiers, [], type);
        CheckAttributes(type, AttributeTarget.Enum);

        foreach (IFieldSymbol Member in type.GetMembers().OfType<IFieldSymbol>())
            CheckAttributes(Member, AttributeTarget.Other);

        DafnyWriter Writer = new();
        string Name = GetTypeName(type, IdentifierKind.Enum, TypeLocation);
        TypeSyntax? UnderlyingSyntax = Declaration.BaseList?.Types.FirstOrDefault()?.Type;
        INamedTypeSymbol Underlying = type.EnumUnderlyingType ?? throw UnsupportedKind(type);

        Writer.Write("newtype", NameCounterpart);
        Writer.WriteSpace();
        Writer.Write(Name, NameCounterpart);
        Writer.WriteSpace();
        Writer.Write("=", NameCounterpart);
        Writer.WriteSpace();
        WriteType(Writer, Underlying, UnderlyingSyntax is null ? NameCounterpart : Counterpart.Of(UnderlyingSyntax), TypeLocation);
        Writer.WriteLine();

        FileList.Add(Writer.ToFile($"{Name}.dfy"));
    }

    private void TranslateInterface(INamedTypeSymbol type)
    {
        List<InterfaceDeclarationSyntax> Parts = GetDeclarations<InterfaceDeclarationSyntax>(type);
        Location TypeLocation = Parts[0].Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Parts[0].Identifier);

        foreach (InterfaceDeclarationSyntax Part in Parts)
            CheckModifiers(Part.Modifiers, [], type);

        // An interface has no invariants: a tag is reported.
        _ = GetOwnInvariants(type);

        CheckAttributes(type, AttributeTarget.Other);
        CheckBases(type, TypeLocation);
        CheckInterfaceMembers(type);

        DafnyWriter Writer = new();
        string Name = GetTypeName(type, IdentifierKind.Interface, TypeLocation);

        Writer.Write("trait", NameCounterpart);
        Writer.WriteSpace();
        Writer.Write(Name, NameCounterpart);
        WriteTypeParameters(Writer, type, NameCounterpart);
        WriteExtends(Writer, type, [.. Parts], NameCounterpart);
        Writer.WriteLine();
        Writer.Write("{", NameCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        bool IsFirst = true;

        WriteMembers(Writer, type, Parts, ref IsFirst);

        Writer.Unindent();
        Writer.Write("}", NameCounterpart);
        Writer.WriteLine();

        FileList.Add(Writer.ToFile($"{Name}.dfy"));
    }

    // A member that is not supported is skipped when the members are written.
    private void CheckInterfaceMembers(INamedTypeSymbol type)
    {
        foreach (ISymbol Member in type.GetMembers())
            _ = RecoverSymbol(Member, () => CheckInterfaceMember(type, Member));
    }

    private static void CheckInterfaceMember(INamedTypeSymbol type, ISymbol member)
    {
        if (member.IsStatic)
            throw UnsupportedException.Create(UnsupportedCode.InterfaceStaticMember, $"The static member {member.Name} of the interface {type.ToDisplayString()} is not supported.", GetLocation(member));

        if (member is not (IMethodSymbol or IPropertySymbol))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedMemberKind, $"The member {member.Name} of the interface {type.ToDisplayString()} is not a method or a property.", GetLocation(member));

        if (!member.IsAbstract)
            throw UnsupportedException.Create(UnsupportedCode.InterfaceMemberWithBody, $"The member {member.Name} of the interface {type.ToDisplayString()} has a body.", GetLocation(member));
    }

    // The trait extends object, then the trait of each base, in the order of the symbol. A base listed in several parts has the place where it is first listed as its counterpart.
    private void WriteExtends(DafnyWriter writer, INamedTypeSymbol type, ImmutableArray<TypeDeclarationSyntax> parts, Counterpart nameCounterpart)
    {
        writer.WriteSpace();
        writer.Write("extends", nameCounterpart);
        writer.WriteSpace();
        writer.Write("object", nameCounterpart);

        IEnumerable<INamedTypeSymbol> Bases = type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object
            ? type.Interfaces.Where(p => !IsGeneratedRecordInterface(type, p)).Prepend(BaseType)
            : type.Interfaces.Where(p => !IsGeneratedRecordInterface(type, p));

        foreach (INamedTypeSymbol Base in Bases)
        {
            BaseTypeSyntax? BaseSyntax = FindBaseSyntax(parts, Base);
            Counterpart BaseCounterpart = BaseSyntax is null ? nameCounterpart : Counterpart.Of(BaseSyntax);
            Location BaseLocation = BaseSyntax?.GetLocation() ?? GetLocation(type);

            writer.Write(",", BaseCounterpart);
            writer.WriteSpace();
            WriteTraitType(writer, Base.WithNullableAnnotation(NullableAnnotation.NotAnnotated), BaseCounterpart, BaseLocation);
        }
    }

    private BaseTypeSyntax? FindBaseSyntax(ImmutableArray<TypeDeclarationSyntax> parts, INamedTypeSymbol baseType)
    {
        foreach (TypeDeclarationSyntax Part in parts)
            foreach (BaseTypeSyntax BaseSyntax in Part.BaseList?.Types ?? default)
                if (GetSemanticModel(Part.SyntaxTree).GetTypeInfo(BaseSyntax.Type).Type is ITypeSymbol Bound && Bound.Equals(baseType, SymbolEqualityComparer.Default))
                    return BaseSyntax;

        return null;
    }

    // The bases must not contain the same generic type twice with different type arguments, and two inherited methods with the same signature must be the same method.
    private void CheckBases(INamedTypeSymbol type, Location location)
    {
        List<INamedTypeSymbol> BaseList = GetVisibleBases(type);

        foreach (IGrouping<ISymbol?, INamedTypeSymbol> Group in BaseList.GroupBy(p => p.OriginalDefinition, SymbolEqualityComparer.Default))
            if (Group.Distinct(SymbolEqualityComparer.Default).Skip(1).Any())
                throw UnsupportedException.Create(UnsupportedCode.GenericBaseTwice, $"The bases of {type.ToDisplayString()} contain {Group.Key?.ToDisplayString()} with different type arguments.", location);

        Dictionary<string, IMethodSymbol> MethodTable = new(StringComparer.Ordinal);

        foreach (IMethodSymbol Method in BaseList.SelectMany(p => p.GetMembers().OfType<IMethodSymbol>()).Where(p => !p.IsStatic && p.MethodKind != MethodKind.Constructor && HasDafnyDeclaration(p)))
        {
            if (!Identifiers.TryGetRootMethod(Method, framework, out IMethodSymbol Root, out Unsupported Feature))
                throw new UnsupportedException(Feature);

            string Signature = Identifiers.GetSignature(Root);

            if (MethodTable.TryGetValue(Signature, out IMethodSymbol? Existing) && !Existing.Equals(Root, SymbolEqualityComparer.Default))
                throw UnsupportedException.Create(UnsupportedCode.InheritedSignatureConflict, $"{type.ToDisplayString()} inherits two different methods with the signature {Signature}: {Existing.ToDisplayString()} and {Root.ToDisplayString()}.", location);

            MethodTable[Signature] = Root;
        }
    }

    // A method of a base without source has a Dafny declaration only if the framework declares it, or if it is declared for an external type. Two methods
    // without declaration cannot conflict in Dafny.
    private bool HasDafnyDeclaration(IMethodSymbol method)
        => !method.ContainingType.DeclaringSyntaxReferences.IsEmpty ||
           framework.IsDeclaredMethod(method.OriginalDefinition) ||
           IsDeclaredExternalMethod(method);

    // The bases that the translation sees, directly or indirectly: from a type declared in the framework, only those that the manifest declares for it.
    private List<INamedTypeSymbol> GetVisibleBases(INamedTypeSymbol type)
    {
        List<INamedTypeSymbol> BaseList = [];
        Queue<INamedTypeSymbol> PendingQueue = new([type]);

        while (PendingQueue.Count > 0)
        {
            INamedTypeSymbol Current = PendingQueue.Dequeue();
            IEnumerable<INamedTypeSymbol> DirectBases = Current.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object
                ? Current.Interfaces.Where(p => !IsGeneratedRecordInterface(Current, p)).Prepend(BaseType)
                : Current.Interfaces.Where(p => !IsGeneratedRecordInterface(Current, p));

            foreach (INamedTypeSymbol Base in DirectBases.Where(p => framework.IsFollowed(Current, p) && !BaseList.Contains(p, SymbolEqualityComparer.Default)))
            {
                BaseList.Add(Base);
                PendingQueue.Enqueue(Base);
            }
        }

        return BaseList;
    }

    private static void CheckModifiers(SyntaxTokenList modifiers, ImmutableArray<SyntaxKind> supportedKinds, INamedTypeSymbol type)
    {
        foreach (SyntaxToken Modifier in modifiers)
        {
            bool IsIgnored = Modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or
                                                SyntaxKind.InternalKeyword or SyntaxKind.FileKeyword or SyntaxKind.PartialKeyword;

            if (!IsIgnored && !supportedKinds.Contains(Modifier.Kind()))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedModifier, $"The modifier {Modifier.ValueText} of {type.ToDisplayString()} is not supported.", Modifier.GetLocation());
        }
    }

    private static List<T> GetDeclarations<T>(INamedTypeSymbol type)
        where T : SyntaxNode
        => [.. type.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<T>()];
}
