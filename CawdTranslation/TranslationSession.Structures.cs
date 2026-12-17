namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates readonly structures, including readonly record structures, to Dafny datatypes (see the Readonly Structures section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private void TranslateStructure(INamedTypeSymbol type)
    {
        List<TypeDeclarationSyntax> Parts = DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type);
        Location TypeLocation = Parts[0].Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Parts[0].Identifier);

        foreach (TypeDeclarationSyntax Part in Parts)
            SupportRules.CheckModifiers(Part.Modifiers, [SyntaxKind.ReadOnlyKeyword], type);

        SupportRules.CheckAttributes(type, AttributeTarget.Other);
        CheckStructureBases(type, TypeLocation);
        CheckStructureConstraints(type);
        CheckClassMembers(type);

        ClosureList.Clear();
        DafnyWriter Writer = new();
        string Name = Names.GetTypeName(type, IdentifierKind.Datatype, TypeLocation);
        string ConstructorName = Names.GetTypeName(type, IdentifierKind.DatatypeConstructor, TypeLocation);
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(type);

        Writer.Write("datatype", NameCounterpart);
        Writer.WriteSpace();
        Writer.Write(Name, NameCounterpart);
        WriteTypeParameters(Writer, type, NameCounterpart);
        Writer.WriteText(" = ", NameCounterpart);
        Writer.Write(ConstructorName, NameCounterpart);
        Writer.Write("(", NameCounterpart);

        for (int i = 0; i < FieldList.Count; i++)
        {
            if (i > 0)
                Writer.WriteText(", ", NameCounterpart);

            Counterpart FieldCounterpart = Counterpart.Of(FieldList[i].Identifier);

            Writer.Write(Names.GetFieldName(FieldList[i].Member), FieldCounterpart);
            Writer.WriteText(": ", FieldCounterpart);
            Types.WriteType(Writer, FieldList[i].Type, FieldCounterpart, FieldList[i].Identifier.GetLocation());
        }

        Writer.Write(")", NameCounterpart);
        Writer.WriteLine();
        Writer.Write("{", NameCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        bool IsFirst = true;

        WritePositionalProperties(Writer, type, ref IsFirst);

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !p.IsImplicitlyDeclared))
        {
            BodyText.WriteSeparator(Writer, ref IsFirst);
            _ = Recovery.Recover(() => WriteStructureConstructor(Writer, type, Constructor, Name, ConstructorName, FieldList));
        }

        WriteMembers(Writer, type, [.. Parts], ref IsFirst);

        if (type.IsRecord)
            WriteEqualityFunction(Writer, type, NameCounterpart, TypeLocation, ref IsFirst);

        Writer.Unindent();
        Writer.Write("}", NameCounterpart);
        Writer.WriteLine();
        WriteInvariantDeclarations(Writer, type, NameCounterpart);

        List<InstanceField> StaticFields = DeclarationRules.GetStaticFields(type);

        CheckConstFields(type);

        if (StaticFields.Count > 0)
            WriteStaticState(Writer, type, StaticFields, NameCounterpart, TypeLocation);

        WriteStaticInitializer(Writer, type, StaticFields, NameCounterpart, TypeLocation);
        WriteClosures(Writer);
        FileList.Add(Writer.ToFile($"{Name}.dfy"));
    }

    // A structure that implements an interface is not supported, except the IEquatable<T> interface that C# adds to a readonly record structure.
    private void CheckStructureBases(INamedTypeSymbol type, Location location)
    {
        foreach (INamedTypeSymbol Interface in type.Interfaces.Where(p => !IsGeneratedRecordInterface(type, p)))
            throw UnsupportedException.Create(UnsupportedCode.StructureWithBases, $"The structure {type.ToDisplayString()} implements the interface {Interface.ToDisplayString()}.", location);
    }

    // The type parameters of a structure can only have the notnull constraint.
    private static void CheckStructureConstraints(INamedTypeSymbol type)
    {
        foreach (ITypeParameterSymbol TypeParameter in type.TypeParameters)
            if (TypeParameter.HasReferenceTypeConstraint || TypeParameter.HasValueTypeConstraint || TypeParameter.HasUnmanagedTypeConstraint || TypeParameter.HasConstructorConstraint || !TypeParameter.ConstraintTypes.IsEmpty)
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedConstraint, $"The type parameter {TypeParameter.Name} of the structure {type.ToDisplayString()} has a constraint other than notnull.", DeclarationRules.GetLocation(TypeParameter));
    }

    // A constructor is a static method that declares a local variable for each field, runs its body, then builds the value of the structure from the variables.
    private void WriteStructureConstructor(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol constructor, string name, string constructorName, List<InstanceField> fieldList)
    {
        ConstructorLink Link = GetLink(constructor);
        Counterpart NameCounterpart = CounterpartRules.GetConstructorCounterpart(Link);
        Location NameLocation = DeclarationRules.GetLocation(constructor);
        ConstructorDeclarationSyntax? Syntax = Link.Syntax;

        if (Syntax is not null)
        {
            SupportRules.CheckMemberModifiers(Syntax.Modifiers, [], constructor);
            SupportRules.CheckAttributes(constructor, AttributeTarget.Other);
        }

        writer.WriteText("static method ", NameCounterpart);
        writer.Write(Names.GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(constructor), type.Name, NameLocation), NameCounterpart);
        WriteParameters(writer, constructor, Link.ParameterList);

        // The static method of a structure with invariants returns its subset type, and Dafny proves the invariant at its return.
        writer.WriteText(" returns (result: ", NameCounterpart);
        writer.Write(Invariants.HasInvariants(type) ? Names.GetTypeName(type, IdentifierKind.InvariantSubset, NameLocation) : name, NameCounterpart);
        Types.WriteOwnTypeArguments(writer, type, NameCounterpart);
        writer.Write(")", NameCounterpart);
        writer.WriteLine();
        WriteRequiresClauses(writer, constructor);
        BodyText.WriteFrame(writer, NameCounterpart);

        // In a postcondition, this is the created value.
        WriteEnsuresClauses(writer, constructor, isThrowing: false, thisReplacement: ContractConditions.ResultKeyword);

        // A constructor of a structure cannot throw.
        WriteBody(writer, constructor, Syntax?.Body, Syntax?.Body?.Statements ?? [], Syntax?.ExpressionBody, NameCounterpart, isThrowing: false, prologue: p => WriteStructureLocals(p, type, constructorName, Link, fieldList));
    }

    // var <<#field>>: <<type>> := <<initial>>; for each field, or the call of the constructor of a this initializer, followed by the assignments of a primary
    // constructor. The fields and auto-properties of this are then the local variables, and this is the value built from them.
    private void WriteStructureLocals(BodyContext context, INamedTypeSymbol type, string constructorName, ConstructorLink link, List<InstanceField> fieldList)
    {
        DafnyWriter Writer = context.Writer;

        context.StructureMembers = new(fieldList.Select(p => p.Member), SymbolEqualityComparer.Default);
        context.StructureValue = $"{constructorName}({string.Join(", ", fieldList.Select(p => Names.GetFieldName(p.Member)))})";

        if (link.Syntax?.Initializer is ConstructorInitializerSyntax Initializer)
        {
            WriteStructureInitializerCall(context, type, Initializer, fieldList);
            return;
        }

        foreach (InstanceField Field in fieldList)
        {
            Counterpart FieldCounterpart = Counterpart.Of(Field.Identifier);
            DafnyWriter? Value = Field.Initializer is EqualsValueClauseSyntax FieldInitializer ? Hoister.TranslateExpression(FieldInitializer.Value) : null;

            Writer.WriteText("var ", FieldCounterpart);
            Writer.Write(Names.GetFieldName(Field.Member), FieldCounterpart);
            Writer.WriteText(": ", FieldCounterpart);
            Types.WriteType(Writer, Field.Type, FieldCounterpart, Field.Identifier.GetLocation());

            if (Value is not null)
            {
                Writer.WriteText(" := ", FieldCounterpart);
                Writer.Append(Value);
            }
            else if (HasDefault(Field.Type))
            {
                Writer.WriteText(" := ", FieldCounterpart);
                WriteDefault(Writer, Field.Type, FieldCounterpart);
            }

            Writer.Write(";", FieldCounterpart);
            Writer.WriteLine();
        }

        foreach ((InstanceField Field, Action<DafnyWriter> Value, Counterpart AssignmentCounterpart) in GetPrimaryAssignments(link, fieldList))
        {
            Writer.Write(Names.GetFieldName(Field.Member), AssignmentCounterpart);
            Writer.WriteText(" := ", AssignmentCounterpart);
            Value(Writer);
            Writer.Write(";", AssignmentCounterpart);
            Writer.WriteLine();
        }
    }

    // this(<<arguments>>) calls another constructor first: var <<temporary>>: <<#structure>> := <<#structure>>.<<#otherName>>(<<arguments>>);, or the default
    // value for this() without a declared parameterless constructor, then var <<#field>>: <<type>> := <<temporary>>.<<#field>>; for each field. As in C#, the
    // field initializers are not evaluated.
    private void WriteStructureInitializerCall(BodyContext context, INamedTypeSymbol type, ConstructorInitializerSyntax initializer, List<InstanceField> fieldList)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart InitializerCounterpart = Counterpart.Of(initializer);
        Location InitializerLocation = initializer.GetLocation();
        IInvocationOperation Call = Sources.GetOperation<IInvocationOperation>(initializer);
        DafnyWriter Creation = new();

        if (Call.TargetMethod.IsImplicitlyDeclared)
        {
            WriteStructureDefault(Creation, type, InitializerCounterpart);
        }
        else
        {
            WriteStaticPrefix(Creation, type, InitializerCounterpart, InitializerLocation);
            Creation.Write(Names.GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(Call.TargetMethod.OriginalDefinition), type.Name, InitializerLocation), InitializerCounterpart);
            WriteArguments(Creation, Call.Arguments, InitializerCounterpart);
        }

        string Temporary = context.CreateTemporary();

        Writer.WriteText($"var {Temporary}: ", InitializerCounterpart);
        Types.WriteType(Writer, type, InitializerCounterpart, InitializerLocation);
        Writer.WriteText(" := ", InitializerCounterpart);
        Writer.Append(Creation);
        Writer.Write(";", InitializerCounterpart);
        Writer.WriteLine();

        foreach (InstanceField Field in fieldList)
        {
            Counterpart FieldCounterpart = Counterpart.Of(Field.Identifier);
            string FieldName = Names.GetFieldName(Field.Member);

            Writer.WriteText("var ", InitializerCounterpart);
            Writer.Write(FieldName, FieldCounterpart);
            Writer.WriteText(": ", InitializerCounterpart);
            Types.WriteType(Writer, Field.Type, FieldCounterpart, Field.Identifier.GetLocation());
            Writer.WriteText($" := {Temporary}.{FieldName};", InitializerCounterpart);
            Writer.WriteLine();
        }
    }

    // The assignments of a primary constructor: the properties of its positional parameters and its captured parameters.
    private List<(InstanceField Field, Action<DafnyWriter> Value, Counterpart Counterpart)> GetPrimaryAssignments(ConstructorLink link, List<InstanceField> fieldList)
    {
        List<(InstanceField Field, Action<DafnyWriter> Value, Counterpart Counterpart)> AssignmentList = [];

        if (link.Primary is null)
            return AssignmentList;

        foreach (PhaseOneAssignment Assignment in GetPhaseOneAssignments(link, out _))
            AssignmentList.Add((Assignment.Field, p => WriteAssignedValue(p, Assignment), Counterpart.Of(Assignment.Statement)));

        foreach (InstanceField Field in fieldList)
            if (Field.Member is IParameterSymbol Captured)
                AssignmentList.Add((Field, p => p.Write(Names.GetParameterName(Captured), Counterpart.Of(Field.Identifier)), Counterpart.Of(Field.Identifier)));

        return AssignmentList;
    }

    /// <summary>
    /// Gets whether a readonly structure has a default value: a structure of the compilation if all its fields have one, a structure declared in the framework
    /// if the framework manifest states it, and an external readonly structure, which is a datatype without fields.
    /// </summary>
    /// <param name="type">The structure.</param>
    /// <returns><see langword="true"/> if the structure has a default value; otherwise, <see langword="false"/>.</returns>
    public bool HasStructureDefault(INamedTypeSymbol type)
        => type.TypeKind == TypeKind.Struct && type.IsReadOnly &&
           (type.DeclaringSyntaxReferences.IsEmpty
               ? Framework.TryGetType(type.OriginalDefinition, out ManifestType? DeclaredType) ? DeclaredType.HasDefault : Externals.IsExternalType(type.OriginalDefinition)
               : DeclarationRules.GetInstanceFields(type.OriginalDefinition).All(p => HasDefault(p.Type)));

    // <<#constructorName>>(<<default1>>, ..., <<defaultN>>), with the default values of the fields, or <<#structure>><<typeArguments>>.<<#constructorName>> for a
    // structure without source, whose datatype has a constructor without fields.
    private void WriteStructureDefault(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart)
    {
        Dependencies.RequireType(type);

        if (type.DeclaringSyntaxReferences.IsEmpty)
        {
            writer.Write(Names.GetTypeName(type, IdentifierKind.Datatype, Location.None), counterpart);
            Types.WriteTypeArguments(writer, type, counterpart, Location.None);
            writer.Write(".", counterpart);
            writer.Write(Names.GetTypeName(type, IdentifierKind.DatatypeConstructor, Location.None), counterpart);
            return;
        }

        writer.Write(Names.GetTypeName(type, IdentifierKind.DatatypeConstructor, DeclarationRules.GetLocation(type)), counterpart);
        writer.Write("(", counterpart);

        ImmutableArray<InstanceField> FieldList = [.. DeclarationRules.GetInstanceFields(type.OriginalDefinition)];

        for (int i = 0; i < FieldList.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            WriteDefault(writer, FieldList[i].Type, counterpart);
        }

        writer.Write(")", counterpart);
    }
}
