namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates readonly structures to datatypes (see the Structures section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="invariantClauses">Translates the invariants of types.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="argumentLists">Translates the arguments of calls.</param>
/// <param name="closures">Translates closures to classes.</param>
/// <param name="methodParts">Translates the parts of methods.</param>
/// <param name="staticState">Translates static members.</param>
/// <param name="chains">Finds the chains of constructors.</param>
/// <param name="constructors">Translates constructors.</param>
/// <param name="fileList">The Dafny files of the translation.</param>
/// <param name="baseTypes">Translates the base lists of types, and checks their bases.</param>
/// <param name="records">Translates the members that C# generates for records: the properties of positional parameters, the equality and the copy of <see langword="with"/> expressions.</param>
/// <param name="typeMembers">Checks and translates the members of types, in the order of their declaration.</param>
internal sealed class StructureWriter(SourceCompilations sources, DafnyNames names, InvariantConditions invariants, TypeWriter types, ValueHoister hoister, DefaultValues defaults, CallParts parts, ErrorRecovery recovery, TypeParameterWriter typeParameters, InvariantWriter invariantClauses, ContractWriter contracts, ParameterWriter parameterLists, ArgumentWriter argumentLists, ClosureWriter closures, MethodPartWriter methodParts, StaticStateWriter staticState, ConstructorChains chains, ConstructorWriter constructors, List<DafnyFile> fileList, BaseWriter baseTypes, RecordWriter records, TypeMemberWriter typeMembers)
{
    /// <summary>
    /// Translates a structure.
    /// </summary>
    /// <param name="type">The structure.</param>
    /// <exception cref="UnsupportedException">The structure is not supported.</exception>
    public void TranslateStructure(INamedTypeSymbol type)
    {
        List<TypeDeclarationSyntax> Parts = DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type);
        Location TypeLocation = Parts[0].Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Parts[0].Identifier);

        foreach (TypeDeclarationSyntax Part in Parts)
            SupportRules.CheckModifiers(Part.Modifiers, [SyntaxKind.ReadOnlyKeyword], type);

        SupportRules.CheckAttributes(type, AttributeTarget.Other);
        CheckStructureBases(type, TypeLocation);
        CheckStructureConstraints(type);
        typeMembers.CheckClassMembers(type);

        closures.ResetClosures();
        DafnyWriter Writer = new();
        string Name = names.GetTypeName(type, IdentifierKind.Datatype, TypeLocation);
        string ConstructorName = names.GetTypeName(type, IdentifierKind.DatatypeConstructor, TypeLocation);
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(type);

        Writer.Write("datatype", NameCounterpart);
        Writer.WriteSpace();
        Writer.Write(Name, NameCounterpart);
        typeParameters.WriteTypeParameters(Writer, type, NameCounterpart);
        Writer.WriteText(" = ", NameCounterpart);
        Writer.Write(ConstructorName, NameCounterpart);
        Writer.Write("(", NameCounterpart);

        for (int i = 0; i < FieldList.Count; i++)
        {
            if (i > 0)
                Writer.WriteText(", ", NameCounterpart);

            Counterpart FieldCounterpart = Counterpart.Of(FieldList[i].Identifier);

            Writer.Write(names.GetFieldName(FieldList[i].Member), FieldCounterpart);
            Writer.WriteText(": ", FieldCounterpart);
            types.WriteVariableType(Writer, FieldList[i].Member, FieldList[i].Type, FieldCounterpart, FieldList[i].Identifier.GetLocation());
        }

        Writer.Write(")", NameCounterpart);
        Writer.WriteLine();
        Writer.Write("{", NameCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        bool IsFirst = true;

        records.WritePositionalProperties(Writer, type, ref IsFirst);

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !p.IsImplicitlyDeclared))
        {
            BodyText.WriteSeparator(Writer, ref IsFirst);
            _ = recovery.Recover(() => WriteStructureConstructor(Writer, type, Constructor, Name, ConstructorName, FieldList));
        }

        typeMembers.WriteMembers(Writer, type, [.. Parts], ref IsFirst);

        if (type.IsRecord)
            records.WriteEqualityFunction(Writer, type, NameCounterpart, TypeLocation, ref IsFirst);

        Writer.Unindent();
        Writer.Write("}", NameCounterpart);
        Writer.WriteLine();
        invariantClauses.WriteInvariantDeclarations(Writer, type, NameCounterpart);

        List<InstanceField> StaticFields = DeclarationRules.GetStaticFields(type);

        staticState.CheckConstFields(type);

        if (StaticFields.Count > 0)
            staticState.WriteStaticState(Writer, type, StaticFields, NameCounterpart, TypeLocation);

        staticState.WriteStaticInitializer(Writer, type, StaticFields, NameCounterpart, TypeLocation);
        closures.WriteClosures(Writer);
        fileList.Add(Writer.ToFile($"{Name}.dfy"));
    }

    // A structure that implements an interface is not supported, except the IEquatable<T> interface that C# adds to a readonly record structure.
    private void CheckStructureBases(INamedTypeSymbol type, Location location)
    {
        foreach (INamedTypeSymbol Interface in type.Interfaces.Where(p => !baseTypes.IsGeneratedRecordInterface(type, p)))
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
        ConstructorLink Link = ConstructorChains.GetLink(constructor);
        Counterpart NameCounterpart = CounterpartRules.GetConstructorCounterpart(Link);
        Location NameLocation = DeclarationRules.GetLocation(constructor);
        ConstructorDeclarationSyntax? Syntax = Link.Syntax;

        if (Syntax is not null)
        {
            SupportRules.CheckMemberModifiers(Syntax.Modifiers, [], constructor);
            SupportRules.CheckAttributes(constructor, AttributeTarget.Other);
        }

        writer.WriteText("static method ", NameCounterpart);
        writer.Write(names.GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(constructor), type.Name, NameLocation), NameCounterpart);
        parameterLists.WriteParameters(writer, constructor, Link.ParameterList);

        // The static method of a structure with invariants returns its subset type, and Dafny proves the invariant at its return.
        writer.WriteText(" returns (result: ", NameCounterpart);
        writer.Write(invariants.HasInvariants(type) ? names.GetTypeName(type, IdentifierKind.InvariantSubset, NameLocation) : name, NameCounterpart);
        types.WriteOwnTypeArguments(writer, type, NameCounterpart);
        writer.Write(")", NameCounterpart);
        writer.WriteLine();
        contracts.WriteRequiresClauses(writer, constructor);
        BodyText.WriteFrame(writer, NameCounterpart);

        // In a postcondition, this is the created value.
        contracts.WriteEnsuresClauses(writer, constructor, isThrowing: false, thisReplacement: ContractConditions.ResultKeyword);

        // A constructor of a structure cannot throw.
        methodParts.WriteBody(writer, constructor, Syntax?.Body, Syntax?.Body?.Statements ?? [], Syntax?.ExpressionBody, NameCounterpart, isThrowing: false, prologue: p => WriteStructureLocals(p, type, constructorName, Link, fieldList));
    }

    // var <<#field>>: <<type>> := <<initial>>; for each field, or the call of the constructor of a this initializer, followed by the assignments of a primary
    // constructor. The fields and auto-properties of this are then the local variables, and this is the value built from them.
    private void WriteStructureLocals(BodyContext context, INamedTypeSymbol type, string constructorName, ConstructorLink link, List<InstanceField> fieldList)
    {
        DafnyWriter Writer = context.Writer;

        context.StructureMembers = new(fieldList.Select(p => p.Member), SymbolEqualityComparer.Default);
        context.StructureValue = $"{constructorName}({string.Join(", ", fieldList.Select(p => names.GetFieldName(p.Member)))})";

        if (link.Syntax?.Initializer is ConstructorInitializerSyntax Initializer)
        {
            WriteStructureInitializerCall(context, type, Initializer, fieldList);
            return;
        }

        foreach (InstanceField Field in fieldList)
        {
            Counterpart FieldCounterpart = Counterpart.Of(Field.Identifier);
            DafnyWriter? Value = Field.Initializer is EqualsValueClauseSyntax FieldInitializer ? hoister.TranslateExpression(FieldInitializer.Value) : null;

            Writer.WriteText("var ", FieldCounterpart);
            Writer.Write(names.GetFieldName(Field.Member), FieldCounterpart);
            Writer.WriteText(": ", FieldCounterpart);
            types.WriteVariableType(Writer, Field.Member, Field.Type, FieldCounterpart, Field.Identifier.GetLocation());

            if (Value is not null)
            {
                Writer.WriteText(" := ", FieldCounterpart);
                Writer.Append(Value);
            }
            else if (defaults.HasDefault(Field.Type))
            {
                Writer.WriteText(" := ", FieldCounterpart);
                defaults.WriteDefault(Writer, Field.Type, FieldCounterpart);
            }

            Writer.Write(";", FieldCounterpart);
            Writer.WriteLine();
        }

        foreach ((InstanceField Field, Action<DafnyWriter> Value, Counterpart AssignmentCounterpart) in GetPrimaryAssignments(link, fieldList))
        {
            Writer.Write(names.GetFieldName(Field.Member), AssignmentCounterpart);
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
        IInvocationOperation Call = sources.GetOperation<IInvocationOperation>(initializer);
        DafnyWriter Creation = new();

        if (Call.TargetMethod.IsImplicitlyDeclared)
        {
            defaults.WriteStructureDefault(Creation, type, InitializerCounterpart);
        }
        else
        {
            parts.WriteStaticPrefix(Creation, type, InitializerCounterpart, InitializerLocation);
            Creation.Write(names.GetConstructorName(Call.TargetMethod, InitializerLocation), InitializerCounterpart);
            argumentLists.WriteArguments(Creation, Call.Arguments, InitializerCounterpart);
        }

        string Temporary = context.CreateTemporary();

        Writer.WriteText($"var {Temporary}: ", InitializerCounterpart);
        types.WriteType(Writer, type, InitializerCounterpart, InitializerLocation);
        Writer.WriteText(" := ", InitializerCounterpart);
        Writer.Append(Creation);
        Writer.Write(";", InitializerCounterpart);
        Writer.WriteLine();

        foreach (InstanceField Field in fieldList)
        {
            Counterpart FieldCounterpart = Counterpart.Of(Field.Identifier);
            string FieldName = names.GetFieldName(Field.Member);

            Writer.WriteText("var ", InitializerCounterpart);
            Writer.Write(FieldName, FieldCounterpart);
            Writer.WriteText(": ", InitializerCounterpart);
            types.WriteVariableType(Writer, Field.Member, Field.Type, FieldCounterpart, Field.Identifier.GetLocation());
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

        foreach (PhaseOneAssignment Assignment in chains.GetPhaseOneAssignments(link, out _))
            AssignmentList.Add((Assignment.Field, p => constructors.WriteAssignedValue(p, Assignment), Counterpart.Of(Assignment.Statement)));

        foreach (InstanceField Field in fieldList)
            if (Field.Member is IParameterSymbol Captured)
                AssignmentList.Add((Field, p => p.Write(names.GetParameterName(Captured), Counterpart.Of(Field.Identifier)), Counterpart.Of(Field.Identifier)));

        return AssignmentList;
    }
}
