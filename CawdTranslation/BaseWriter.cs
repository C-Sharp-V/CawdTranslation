namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the base lists of types, and checks their bases (see the Interfaces section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="types">Writes the types.</param>
internal sealed class BaseWriter(FrameworkDescription framework, SourceCompilations sources, MemberResolver members, TypeWriter types)
{
    private const string EquatableName = "System.IEquatable`1";

    /// <summary>
    /// Gets whether an interface of a type is the <c>IEquatable&lt;T&gt;</c> interface that C# adds to a record or a readonly record structure, which is not one of its bases in the translation.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="interfaceType">The interface.</param>
    /// <returns><see langword="true"/> if the interface is added by C#; otherwise, <see langword="false"/>.</returns>
    public bool IsGeneratedRecordInterface(INamedTypeSymbol type, INamedTypeSymbol interfaceType)
        => type.IsRecord &&
           AttributeRules.GetFullName(interfaceType.OriginalDefinition) == EquatableName &&
           interfaceType.TypeArguments[0].Equals(type, SymbolEqualityComparer.Default) &&
           FindBaseSyntax([.. DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type)], interfaceType) is null;

    /// <summary>
    /// Writes the clause of a trait that extends <c>object</c>, then the trait of each base, in the order of the symbol.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="parts">The parts of its declaration.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type.</param>
    /// <exception cref="UnsupportedException">A base is not supported.</exception>
    /// <remarks>
    /// The trait extends object, then the trait of each base, in the order of the symbol. A base listed in several parts has the place where it is first listed as its counterpart.
    /// </remarks>
    public void WriteExtends(DafnyWriter writer, INamedTypeSymbol type, ImmutableArray<TypeDeclarationSyntax> parts, Counterpart nameCounterpart)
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
            Location BaseLocation = BaseSyntax?.GetLocation() ?? DeclarationRules.GetLocation(type);

            writer.Write(",", BaseCounterpart);
            writer.WriteSpace();
            types.WriteTraitType(writer, Base.WithNullableAnnotation(NullableAnnotation.NotAnnotated), BaseCounterpart, BaseLocation);
        }
    }

    /// <summary>
    /// Finds the first place where a base is listed in the parts of a declaration.
    /// </summary>
    /// <param name="parts">The parts of the declaration.</param>
    /// <param name="baseType">The base.</param>
    /// <returns>The syntax, or <see langword="null"/> if the base is not listed.</returns>
    public BaseTypeSyntax? FindBaseSyntax(ImmutableArray<TypeDeclarationSyntax> parts, INamedTypeSymbol baseType)
    {
        foreach (TypeDeclarationSyntax Part in parts)
            foreach (BaseTypeSyntax BaseSyntax in Part.BaseList?.Types ?? default)
                if (sources.GetSemanticModel(Part.SyntaxTree).GetTypeInfo(BaseSyntax.Type).Type is ITypeSymbol Bound && Bound.Equals(baseType, SymbolEqualityComparer.Default))
                    return BaseSyntax;

        return null;
    }

    /// <summary>
    /// Checks that the bases of a type don't contain the same generic type twice with different type arguments, and that two inherited methods with the same signature are the same method.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The bases are not supported.</exception>
    public void CheckBases(INamedTypeSymbol type, Location location)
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

            string Signature = Identifiers.GetRootSignature(Root, framework);

            if (MethodTable.TryGetValue(Signature, out IMethodSymbol? Existing) && !Existing.Equals(Root, SymbolEqualityComparer.Default))
                throw UnsupportedException.Create(UnsupportedCode.InheritedSignatureConflict, $"{type.ToDisplayString()} inherits two different methods with the signature {Signature}: {Existing.ToDisplayString()} and {Root.ToDisplayString()}.", location);

            MethodTable[Signature] = Root;
        }
    }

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

    // A method of a base without source has a Dafny declaration only if the framework declares it, or if it is declared for an external type. Two methods
    // without declaration cannot conflict in Dafny.
    private bool HasDafnyDeclaration(IMethodSymbol method)
        => !method.ContainingType.DeclaringSyntaxReferences.IsEmpty ||
           framework.IsDeclaredMethod(method.OriginalDefinition) ||
           members.IsDeclaredExternalMethod(method);
}
