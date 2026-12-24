namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates classes to a trait with their members, and a class with their constructors (see the Class section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="externals">The external types.</param>
/// <param name="excluded">The excluded code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="invariantClauses">Translates the invariants of types.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="untranslatedWrites">Finds the assignments of the state read by invariants in code that is not translated.</param>
/// <param name="initializerConstructors">Finds the initializer constructors.</param>
/// <param name="closures">Translates closures to classes.</param>
/// <param name="fieldDeclarations">Translates the declarations of fields.</param>
/// <param name="staticState">Translates static members.</param>
/// <param name="properties">Translates properties.</param>
/// <param name="redeclarations">Translates the inherited members of the framework.</param>
/// <param name="constructors">Translates constructors.</param>
/// <param name="fileList">The Dafny files of the translation.</param>
/// <param name="baseTypes">Translates the base lists of types, and checks their bases.</param>
/// <param name="records">Translates the members that C# generates for records: the properties of positional parameters, the equality and the copy of <see langword="with"/> expressions.</param>
/// <param name="typeMembers">Checks and translates the members of types, in the order of their declaration.</param>
internal sealed class ClassWriter(FrameworkDescription framework, ExternalTypes externals, ExcludedCode excluded, DafnyNames names, TypeWriter types, ErrorRecovery recovery, TypeParameterWriter typeParameters, InvariantWriter invariantClauses, MutableInvariantWriter mutableInvariants, UntranslatedWrites untranslatedWrites, InitializerConstructors initializerConstructors, ClosureWriter closures, FieldDeclarationWriter fieldDeclarations, StaticStateWriter staticState, PropertyWriter properties, RedeclarationWriter redeclarations, ConstructorWriter constructors, List<DafnyFile> fileList, BaseWriter baseTypes, RecordWriter records, TypeMemberWriter typeMembers)
{
    /// <summary>
    /// Translates a class.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <exception cref="UnsupportedException">The class is not supported.</exception>
    public void TranslateClass(INamedTypeSymbol type)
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
        baseTypes.CheckBases(type, TypeLocation);
        typeMembers.CheckClassMembers(type);

        DafnyWriter Writer = new();
        string Name = names.GetTypeName(type, IdentifierKind.Class, TypeLocation);
        string TraitName = names.GetTypeName(type, IdentifierKind.Trait, TypeLocation);

        closures.ResetClosures();
        WriteTrait(Writer, type, [.. Parts], TraitName, NameCounterpart);

        if (!type.IsAbstract && !type.IsStatic)
        {
            Writer.WriteLine();
            WriteClassPart(Writer, type, Name, TraitName, NameCounterpart);
        }

        invariantClauses.WriteInvariantDeclarations(Writer, type, NameCounterpart);
        mutableInvariants.WriteAxiom(Writer, type, NameCounterpart);
        _ = recovery.Recover(() => untranslatedWrites.CheckWrites(type));

        List<InstanceField> StaticFields = DeclarationRules.GetStaticFields(type);

        staticState.CheckConstFields(type);

        if (StaticFields.Count > 0)
            staticState.WriteStaticState(Writer, type, StaticFields, NameCounterpart, TypeLocation);

        staticState.WriteStaticInitializer(Writer, type, StaticFields, NameCounterpart, TypeLocation);
        closures.WriteClosures(Writer);
        fileList.Add(Writer.ToFile($"{Name}.dfy"));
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

    // A base class must have source and not be generated or unverified, or be a derivable class declared in the framework.
    private void CheckBaseClass(INamedTypeSymbol type, Location location)
    {
        if (type.BaseType is INamedTypeSymbol Generated && excluded.IsGeneratedType(Generated))
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Generated.ToDisplayString()} of {type.ToDisplayString()} is generated code, which is not derivable.", location);

        if (type.BaseType is INamedTypeSymbol Unverified && excluded.IsUnverifiedType(Unverified))
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Unverified.ToDisplayString()} of {type.ToDisplayString()} is unverified code, which is not derivable.", location);

        if (type.BaseType is not INamedTypeSymbol Base || Base.SpecialType == SpecialType.System_Object || !Base.DeclaringSyntaxReferences.IsEmpty)
            return;

        if (framework.TryGetType(Base, out ManifestType? DeclaredType) && !DeclaredType.IsDerivable)
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Base.ToDisplayString()} of {type.ToDisplayString()} is declared in the CAWD framework, but is not derivable.", location);

        if (externals.IsExternalType(Base.OriginalDefinition))
            throw UnsupportedException.Create(UnsupportedCode.FrameworkBaseClass, $"The base class {Base.ToDisplayString()} of {type.ToDisplayString()} is an external type, which is not derivable.", location);
    }

    // The trait contains the fields, the body methods of the constructors and the methods of the class.
    private void WriteTrait(DafnyWriter writer, INamedTypeSymbol type, ImmutableArray<TypeDeclarationSyntax> parts, string traitName, Counterpart nameCounterpart)
    {
        writer.Write("trait", nameCounterpart);
        writer.WriteSpace();
        writer.Write(traitName, nameCounterpart);
        typeParameters.WriteTypeParameters(writer, type, nameCounterpart);
        baseTypes.WriteExtends(writer, type, parts, nameCounterpart);
        writer.WriteLine();
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        bool IsFirst = true;

        foreach (InstanceField Field in DeclarationRules.GetInstanceFields(type))
        {
            _ = recovery.Recover(() => fieldDeclarations.WriteField(writer, Field));
            IsFirst = false;
        }

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !DeclarationRules.IsGeneratedCopyConstructor(p) && !excluded.IsExcludedMember(p)))
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            _ = recovery.Recover(() => constructors.WriteConstructorBodyMethod(writer, Constructor));
        }

        records.WritePositionalProperties(writer, type, ref IsFirst);
        typeMembers.WriteMembers(writer, type, parts, ref IsFirst);

        if (type.IsRecord)
            records.WriteEqualityFunction(writer, type, nameCounterpart, DeclarationRules.GetLocation(type), ref IsFirst);

        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // The class extends only the trait, and contains the Dafny constructors.
    private void WriteClassPart(DafnyWriter writer, INamedTypeSymbol type, string name, string traitName, Counterpart nameCounterpart)
    {
        writer.Write("class", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        typeParameters.WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText(" extends ", nameCounterpart);
        writer.Write(traitName, nameCounterpart);
        types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteLine();
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        bool IsFirst = true;

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !DeclarationRules.IsGeneratedCopyConstructor(p) && !excluded.IsExcludedMember(p) && !initializerConstructors.NeedsInitializerConstructor(type, p)))
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            _ = recovery.Recover(() => constructors.WriteConstructor(writer, Constructor));
        }

        foreach ((IMethodSymbol Constructor, List<ISymbol> Members) in initializerConstructors.GetInitializerConstructors(type))
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            _ = recovery.Recover(() => constructors.WriteConstructor(writer, Constructor, Members));
        }

        if (type.IsRecord)
            records.WriteWithConstructor(writer, type, nameCounterpart, ref IsFirst);

        properties.WriteOverridingGetters(writer, type, ref IsFirst);
        typeMembers.WriteGeneratedRedeclarations(writer, type, ref IsFirst);
        redeclarations.WriteFrameworkRedeclarations(writer, type, nameCounterpart, ref IsFirst);
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }
}
