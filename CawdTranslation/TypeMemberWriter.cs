namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Checks and translates the members of types, in the order of their declaration (see the Class section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The excluded code.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="progress">Reports the progress of the translation.</param>
/// <param name="properties">Translates properties.</param>
/// <param name="methods">Translates methods.</param>
/// <param name="extensionBlocks">Translates extension blocks.</param>
/// <param name="generatedDeclarations">Generates the declarations, without body, of the types and members whose code is not translated: those of the framework, of external assemblies and of code generators.</param>
internal sealed class TypeMemberWriter(FrameworkDescription framework, SourceCompilations sources, ExcludedCode excluded, MemberResolver members, InvariantConditions invariants, ErrorRecovery recovery, TranslationProgress progress, PropertyWriter properties, MethodWriter methods, ExtensionWriter extensionBlocks, GeneratedDeclarationWriter generatedDeclarations)
{
    /// <summary>
    /// Writes the methods and the accessors of the properties of a type, in the order of the parts and of declaration. A generated or unverified member is declared without body.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="parts">The parts of its declaration.</param>
    /// <param name="isFirst">Whether no member was written yet.</param>
    public void WriteMembers(DafnyWriter writer, INamedTypeSymbol type, IEnumerable<TypeDeclarationSyntax> parts, ref bool isFirst)
    {
        HashSet<ISymbol> GeneratedSet = new(SymbolEqualityComparer.Default);

        foreach (MemberDeclarationSyntax Member in parts.SelectMany(p => p.Members))
        {
            progress.StartMember(Member);

            SemanticModel Model = sources.GetSemanticModel(Member.SyntaxTree);

            if (Member is MethodDeclarationSyntax Method)
                WriteMethodMember(writer, type, Model.GetDeclaredSymbol(Method) ?? throw SupportRules.UnsupportedKind(type), Method, GeneratedSet, ref isFirst);
            else if (Member is PropertyDeclarationSyntax Property)
                WritePropertyMember(writer, type, Model.GetDeclaredSymbol(Property) ?? throw SupportRules.UnsupportedKind(type), Property, GeneratedSet, ref isFirst);
            else if (Member is ExtensionBlockDeclarationSyntax Block && !(Model.GetDeclaredSymbol(Block) is ISymbol BlockSymbol && recovery.IsUnsupportedSymbol(BlockSymbol)))
                extensionBlocks.WriteExtensionBlock(writer, Block, ref isFirst);
        }
    }

    /// <summary>
    /// Checks the members of a class or a structure. A member that is not supported is skipped when the members are written.
    /// </summary>
    /// <param name="type">The type.</param>
    public void CheckClassMembers(INamedTypeSymbol type)
    {
        foreach (ISymbol Member in type.GetMembers().Where(p => !p.IsImplicitlyDeclared))
            _ = recovery.RecoverSymbol(Member, () => CheckMember(type, Member));
    }

    /// <summary>
    /// Writes the redeclaration of each generated instance method and accessor of a class written by hand, which Dafny requires in the class since the trait declares them without body.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="isFirst">Whether no member was written yet.</param>
    public void WriteGeneratedRedeclarations(DafnyWriter writer, INamedTypeSymbol type, ref bool isFirst)
    {
        foreach (IMethodSymbol Method in GeneratedDeclarationWriter.GetSortedMembers(type).Where(p => !p.IsStatic && p.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet && excluded.IsExcludedMember(p) && members.IsDeclaredGeneratedMember(p)))
        {
            BodyText.WriteSeparator(writer, ref isFirst);
            generatedDeclarations.WriteGeneratedMethod(writer, Method, Method, isRedeclaration: true);
        }
    }

    private void WriteMethodMember(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol method, MethodDeclarationSyntax syntax, HashSet<ISymbol> generatedSet, ref bool isFirst)
    {
        if (DeclarationRules.IsRecordEqualityMember(type, method) || recovery.IsUnsupportedSymbol(method))
            return;

        if (excluded.IsExcludedMember(method))
        {
            WriteGeneratedMember(writer, type, method.PartialDefinitionPart ?? method, generatedSet, ref isFirst);
            return;
        }

        BodyText.WriteSeparator(writer, ref isFirst);
        _ = recovery.Recover(() => methods.WriteMethod(writer, method, syntax));
    }

    private void WritePropertyMember(DafnyWriter writer, INamedTypeSymbol type, IPropertySymbol property, PropertyDeclarationSyntax syntax, HashSet<ISymbol> generatedSet, ref bool isFirst)
    {
        if (recovery.IsUnsupportedSymbol(property))
            return;

        if (excluded.IsExcludedMember(property))
        {
            WriteGeneratedMember(writer, type, property.PartialDefinitionPart ?? property, generatedSet, ref isFirst);
            return;
        }

        BodyText.WriteSeparator(writer, ref isFirst);
        _ = recovery.Recover(() => properties.WriteProperty(writer, property, syntax));
    }

    // The declaration without body of a generated method, or of the accessors of a generated property, of a type written by hand, once. A member whose
    // declaration cannot be generated is not declared. An instance method of a structure has the {:axiom} attribute, since a datatype has no abstract method.
    private void WriteGeneratedMember(DafnyWriter writer, INamedTypeSymbol type, ISymbol member, HashSet<ISymbol> writtenSet, ref bool isFirst)
    {
        if (!writtenSet.Add(member.OriginalDefinition))
            return;

        IEnumerable<IMethodSymbol> Methods = member is IPropertySymbol Property ? new[] { Property.GetMethod, Property.SetMethod }.OfType<IMethodSymbol>() : [(IMethodSymbol)member];

        foreach (IMethodSymbol Method in Methods.Where(members.IsDeclaredGeneratedMember))
        {
            BodyText.WriteSeparator(writer, ref isFirst);
            generatedDeclarations.WriteGeneratedMethod(writer, Method, Identifiers.GetFirstDeclaration(Method, framework), isRedeclaration: type.TypeKind == TypeKind.Struct && !Method.IsStatic);
        }
    }

    // A generated member and an unverified member are checked for what their declaration without body can stand for. The accessors of an unverified property
    // are checked with the property.
    private void CheckMember(INamedTypeSymbol type, ISymbol member)
    {
        if (excluded.IsGeneratedMember(member))
        {
            SupportRules.CheckGeneratedMember(type, member);
            return;
        }

        if (member is INamedTypeSymbol || !excluded.IsUnverifiedMember(member))
        {
            CheckClassMember(type, member);
            return;
        }

        if (member is not IMethodSymbol { AssociatedSymbol: IPropertySymbol })
            CheckUnverifiedMember(type, member);
    }

    private static void CheckClassMember(INamedTypeSymbol type, ISymbol member)
    {
        Location MemberLocation = DeclarationRules.GetLocation(member);

        if (member is IEventSymbol)
            throw UnsupportedException.Create(UnsupportedCode.EventDeclaration, $"The event {member.Name} of {type.ToDisplayString()} is not supported.", MemberLocation);

        if (member is IPropertySymbol { IsIndexer: true })
            throw UnsupportedException.Create(UnsupportedCode.IndexerDeclaration, $"The indexer of {type.ToDisplayString()} is not supported.", MemberLocation);

        // The declarations of guard polyfills are accepted and not translated.
        if (member is INamedTypeSymbol { IsExtension: true } Extension && Extension.GetMembers().Where(p => !p.IsImplicitlyDeclared).All(p => p is IMethodSymbol Polyfill && GuardRules.IsGuardPolyfill(Polyfill)))
            return;

        if (member is INamedTypeSymbol { IsExtension: true } Block)
            SupportRules.CheckExtensionBlock(Block);

        if (member is IMethodSymbol Method)
            CheckClassMethod(type, Method, MemberLocation);
    }

    // An unverified member of a type that is not unverified must be a method or a property, of a type without invariants.
    private void CheckUnverifiedMember(INamedTypeSymbol type, ISymbol member)
    {
        string? Kind = member switch
        {
            IFieldSymbol => "field",
            IEventSymbol => "event",
            IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => "constructor",
            IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } => "operator",
            _ => null,
        };

        if (Kind is not null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedUnverifiedMember, $"The unverified {Kind} {member.ToDisplayString()} of {type.ToDisplayString()} is not supported in a verified type.", DeclarationRules.GetLocation(member), member);

        if (invariants.HasInvariants(type) || invariants.GetMutableInvariantTypes(type).Count > 0)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedUnverifiedMember, $"The unverified member {member.ToDisplayString()} of {type.ToDisplayString()} is not supported, since the type has invariants.", DeclarationRules.GetLocation(member), member);
    }

    private static void CheckClassMethod(INamedTypeSymbol type, IMethodSymbol method, Location location)
    {
        if (method.MethodKind == MethodKind.Destructor)
            throw UnsupportedException.Create(UnsupportedCode.Finalizer, $"The finalizer of {type.ToDisplayString()} is not supported.", location);

        if (method.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion)
            throw UnsupportedException.Create(UnsupportedCode.UserDefinedOperator, $"The operator {method.Name} of {type.ToDisplayString()} is not supported.", location);

        if (method.MethodKind == MethodKind.ExplicitInterfaceImplementation)
            throw UnsupportedException.Create(UnsupportedCode.ExplicitInterfaceImplementation, $"The explicit interface implementation {method.ToDisplayString()} is not supported.", location);

        if (method.MethodKind == MethodKind.Ordinary && !method.IsOverride && FindHiddenMethod(type, method) is IMethodSymbol Hidden)
            throw UnsupportedException.Create(UnsupportedCode.MethodHiding, $"The method {method.ToDisplayString()} has the signature of {Hidden.ToDisplayString()}, which it doesn't override or implement.", location);
    }

    // A method hides a method of a base class or a base interface with the same name and parameter types that it neither overrides nor implements.
    private static IMethodSymbol? FindHiddenMethod(INamedTypeSymbol type, IMethodSymbol method)
    {
        IEnumerable<INamedTypeSymbol> BaseList = type.AllInterfaces;

        for (INamedTypeSymbol? Base = type.BaseType; Base is not null; Base = Base.BaseType)
            BaseList = BaseList.Prepend(Base);

        foreach (INamedTypeSymbol Base in BaseList)
            foreach (IMethodSymbol Candidate in Base.GetMembers(method.Name).OfType<IMethodSymbol>())
                if (HasSameParameters(Candidate, method) && !IsImplementedBy(type, Candidate, method))
                    return Candidate;

        return null;
    }

    private static bool HasSameParameters(IMethodSymbol first, IMethodSymbol second)
        => first.TypeParameters.Length == second.TypeParameters.Length &&
           first.Parameters.Length == second.Parameters.Length &&
           first.Parameters.Zip(second.Parameters, (p, q) => p.Type.Equals(q.Type, SymbolEqualityComparer.Default) && p.RefKind == q.RefKind).All(p => p);

    private static bool IsImplementedBy(INamedTypeSymbol type, IMethodSymbol candidate, IMethodSymbol method)
        => candidate.ContainingType.TypeKind == TypeKind.Interface && SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(candidate), method);
}
