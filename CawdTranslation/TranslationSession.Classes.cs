namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates the declarations of classes (see the Class section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private void TranslateClass(INamedTypeSymbol type)
    {
        CheckTopLevelStatements(type);

        List<TypeDeclarationSyntax> Parts = DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type);
        Location TypeLocation = Parts[0].Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Parts[0].Identifier);

        foreach (TypeDeclarationSyntax Part in Parts)
            SupportRules.CheckModifiers(Part.Modifiers, [SyntaxKind.AbstractKeyword, SyntaxKind.StaticKeyword, SyntaxKind.SealedKeyword], type);

        if (type.IsRecord)
            SupportRules.CheckRecord(type, TypeLocation);

        SupportRules.CheckAttributes(type, AttributeTarget.Other);
        CheckBaseClass(type, TypeLocation);
        CheckBases(type, TypeLocation);
        CheckClassMembers(type);

        DafnyWriter Writer = new();
        string Name = Names.GetTypeName(type, IdentifierKind.Class, TypeLocation);
        string TraitName = Names.GetTypeName(type, IdentifierKind.Trait, TypeLocation);

        Closures.ResetClosures();
        WriteTrait(Writer, type, [.. Parts], TraitName, NameCounterpart);

        if (!type.IsAbstract && !type.IsStatic)
        {
            Writer.WriteLine();
            WriteClassPart(Writer, type, Name, TraitName, NameCounterpart);
        }

        InvariantClauses.WriteInvariantDeclarations(Writer, type, NameCounterpart);

        List<InstanceField> StaticFields = DeclarationRules.GetStaticFields(type);

        StaticState.CheckConstFields(type);

        if (StaticFields.Count > 0)
            StaticState.WriteStaticState(Writer, type, StaticFields, NameCounterpart, TypeLocation);

        StaticState.WriteStaticInitializer(Writer, type, StaticFields, NameCounterpart, TypeLocation);
        Closures.WriteClosures(Writer);
        FileList.Add(Writer.ToFile($"{Name}.dfy"));
    }

    // The class that C# generates for top-level statements is declared by the compilation unit that contains them, and has no type declaration unless a
    // partial class Program completes it.
    private static void CheckTopLevelStatements(INamedTypeSymbol type)
    {
        if (type.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<CompilationUnitSyntax>().FirstOrDefault() is not CompilationUnitSyntax Unit)
            return;

        Location StatementLocation = Unit.Members.OfType<GlobalStatementSyntax>().First().GetLocation();
        throw UnsupportedException.Create(UnsupportedCode.TopLevelStatements, $"The top-level statements of {type.ToDisplayString()} are not supported.", StatementLocation);
    }

    // The trait contains the fields, the body methods of the constructors and the methods of the class.
    private void WriteTrait(DafnyWriter writer, INamedTypeSymbol type, ImmutableArray<TypeDeclarationSyntax> parts, string traitName, Counterpart nameCounterpart)
    {
        writer.Write("trait", nameCounterpart);
        writer.WriteSpace();
        writer.Write(traitName, nameCounterpart);
        TypeParameters.WriteTypeParameters(writer, type, nameCounterpart);
        WriteExtends(writer, type, parts, nameCounterpart);
        writer.WriteLine();
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        bool IsFirst = true;

        foreach (InstanceField Field in DeclarationRules.GetInstanceFields(type))
        {
            _ = Recovery.Recover(() => FieldDeclarations.WriteField(writer, Field));
            IsFirst = false;
        }

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !DeclarationRules.IsGeneratedCopyConstructor(p) && !Excluded.IsExcludedMember(p)))
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            _ = Recovery.Recover(() => Constructors.WriteConstructorBodyMethod(writer, Constructor));
        }

        WritePositionalProperties(writer, type, ref IsFirst);
        WriteMembers(writer, type, parts, ref IsFirst);

        if (type.IsRecord)
            WriteEqualityFunction(writer, type, nameCounterpart, DeclarationRules.GetLocation(type), ref IsFirst);

        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // The methods and the accessors of the properties, in the order of the parts and of declaration. A generated method or property is declared without body.
    private void WriteMembers(DafnyWriter writer, INamedTypeSymbol type, IEnumerable<TypeDeclarationSyntax> parts, ref bool isFirst)
    {
        HashSet<ISymbol> GeneratedSet = new(SymbolEqualityComparer.Default);

        foreach (MemberDeclarationSyntax Member in parts.SelectMany(p => p.Members))
        {
            Progress.StartMember(Member);

            SemanticModel Model = Sources.GetSemanticModel(Member.SyntaxTree);

            if (Member is MethodDeclarationSyntax Method)
            {
                IMethodSymbol MethodSymbol = Model.GetDeclaredSymbol(Method) ?? throw SupportRules.UnsupportedKind(type);

                if (DeclarationRules.IsRecordEqualityMember(type, MethodSymbol) || Recovery.IsUnsupportedSymbol(MethodSymbol))
                    continue;

                if (Excluded.IsExcludedMember(MethodSymbol))
                {
                    WriteGeneratedMember(writer, type, MethodSymbol.PartialDefinitionPart ?? MethodSymbol, GeneratedSet, ref isFirst);
                    continue;
                }

                BodyText.WriteSeparator(writer, ref isFirst);
                _ = Recovery.Recover(() => Methods.WriteMethod(writer, MethodSymbol, Method));
            }
            else if (Member is PropertyDeclarationSyntax Property)
            {
                IPropertySymbol PropertySymbol = Model.GetDeclaredSymbol(Property) ?? throw SupportRules.UnsupportedKind(type);

                if (Recovery.IsUnsupportedSymbol(PropertySymbol))
                    continue;

                if (Excluded.IsExcludedMember(PropertySymbol))
                {
                    WriteGeneratedMember(writer, type, PropertySymbol.PartialDefinitionPart ?? PropertySymbol, GeneratedSet, ref isFirst);
                    continue;
                }

                BodyText.WriteSeparator(writer, ref isFirst);
                _ = Recovery.Recover(() => Properties.WriteProperty(writer, PropertySymbol, Property));
            }
            else if (Member is ExtensionBlockDeclarationSyntax Block && !(Model.GetDeclaredSymbol(Block) is ISymbol BlockSymbol && Recovery.IsUnsupportedSymbol(BlockSymbol)))
            {
                ExtensionBlocks.WriteExtensionBlock(writer, Block, ref isFirst);
            }
        }
    }

    // The class extends only the trait, and contains the Dafny constructors.
    private void WriteClassPart(DafnyWriter writer, INamedTypeSymbol type, string name, string traitName, Counterpart nameCounterpart)
    {
        writer.Write("class", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        TypeParameters.WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText(" extends ", nameCounterpart);
        writer.Write(traitName, nameCounterpart);
        Types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteLine();
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        bool IsFirst = true;

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !DeclarationRules.IsGeneratedCopyConstructor(p) && !Excluded.IsExcludedMember(p) && !InitializerConstructors.NeedsInitializerConstructor(type, p)))
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            _ = Recovery.Recover(() => Constructors.WriteConstructor(writer, Constructor));
        }

        foreach ((IMethodSymbol Constructor, List<ISymbol> Members) in InitializerConstructors.GetInitializerConstructors(type))
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            _ = Recovery.Recover(() => Constructors.WriteConstructor(writer, Constructor, Members));
        }

        if (type.IsRecord)
            WriteWithConstructor(writer, type, nameCounterpart, ref IsFirst);

        Properties.WriteOverridingGetters(writer, type, ref IsFirst);
        WriteGeneratedRedeclarations(writer, type, ref IsFirst);
        Redeclarations.WriteFrameworkRedeclarations(writer, type, nameCounterpart, ref IsFirst);
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // A base class must have source and not be generated or unverified, or be a derivable class declared in the framework.
    private void CheckBaseClass(INamedTypeSymbol type, Location location)
    {
        if (type.BaseType is INamedTypeSymbol Generated && Excluded.IsGeneratedType(Generated))
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Generated.ToDisplayString()} of {type.ToDisplayString()} is generated code, which is not derivable.", location);

        if (type.BaseType is INamedTypeSymbol Unverified && Excluded.IsUnverifiedType(Unverified))
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Unverified.ToDisplayString()} of {type.ToDisplayString()} is unverified code, which is not derivable.", location);

        if (type.BaseType is not INamedTypeSymbol Base || Base.SpecialType == SpecialType.System_Object || !Base.DeclaringSyntaxReferences.IsEmpty)
            return;

        if (Framework.TryGetType(Base, out ManifestType? DeclaredType) && !DeclaredType.IsDerivable)
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Base.ToDisplayString()} of {type.ToDisplayString()} is declared in the CAWD framework, but is not derivable.", location);

        if (Externals.IsExternalType(Base.OriginalDefinition))
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Base.ToDisplayString()} of {type.ToDisplayString()} is an external type, which is not derivable.", location);
    }

    // A member that is not supported is skipped when the members are written.
    private void CheckClassMembers(INamedTypeSymbol type)
    {
        foreach (ISymbol Member in type.GetMembers().Where(p => !p.IsImplicitlyDeclared))
            _ = Recovery.RecoverSymbol(Member, () => CheckMember(type, Member));
    }

    // A generated member and an unverified member are checked for what their declaration without body can stand for. The accessors of an unverified property
    // are checked with the property.
    private void CheckMember(INamedTypeSymbol type, ISymbol member)
    {
        if (Excluded.IsGeneratedMember(member))
        {
            SupportRules.CheckGeneratedMember(type, member);
            return;
        }

        if (member is INamedTypeSymbol || !Excluded.IsUnverifiedMember(member))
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
