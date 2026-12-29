namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the static fields, the static constructors and the static auto-properties of types (see the Static Members section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="fields">Translates the accesses to fields.</param>
/// <param name="initialization">Finds the static readonly fields whose value is known.</param>
/// <param name="methodParts">Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare.</param>
/// <param name="functions">Translates the parts of the functions of pure getters and pure methods.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="fieldDeclarations">Translates the declarations of fields and of the backing fields of auto-properties.</param>
/// <param name="contracts">Translates the contracts.</param>
internal sealed class StaticStateWriter(DafnyNames names, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, DefaultValues defaults, FieldWriter fields, StaticInitialization initialization, MethodPartWriter methodParts, FunctionWriter functions, MutableInvariantWriter mutableInvariants, FieldDeclarationWriter fieldDeclarations, ContractWriter contracts)
{
    /// <summary>
    /// Writes the static state of a type: a trait with the static fields, and the function that returns its single instance.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="staticFields">The static fields.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type of a field is not supported.</exception>
    /// <remarks>
    /// The static state is a trait with the static fields, and the function that returns its single instance.
    /// </remarks>
    public void WriteStaticState(DafnyWriter writer, INamedTypeSymbol type, List<InstanceField> staticFields, Counterpart nameCounterpart, Location location)
    {
        if (type.TypeParameters.Length > 0 || type.ContainingType?.IsGenericType == true)
            throw UnsupportedException.Create(UnsupportedCode.StaticFieldInGenericType, $"The generic class {type.ToDisplayString()} has static fields or static auto-properties.", location);

        foreach (InstanceField Field in staticFields.Where(p => p.Initializer is null && !defaults.HasDefault(p.Type)))
            throw UnsupportedException.Create(UnsupportedCode.StaticFieldWithoutInitializer, $"The static field {Field.Member.Name} has no default value and no initializer.", Field.Identifier.GetLocation());

        string StateName = names.GetTypeName(type, IdentifierKind.StaticStateTrait, location);

        writer.WriteLine();
        writer.Write("trait", nameCounterpart);
        writer.WriteSpace();
        writer.Write(StateName, nameCounterpart);
        writer.WriteText(" extends object", nameCounterpart);
        writer.WriteLine();
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        foreach (InstanceField Field in staticFields)
            fieldDeclarations.WriteField(writer, Field, initialization.IsKnownValue(type, Field) ? p => WriteKnownValue(p, Field) : null);

        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
        writer.WriteLine();
        writer.WriteText("function {:axiom} ", nameCounterpart);
        writer.Write(names.GetTypeName(type, IdentifierKind.StaticStateFunction, location), nameCounterpart);

        List<(CreationFacts Facts, string Value)> FactList = [];

        foreach (InstanceField Field in staticFields)
            if (initialization.GetCreationFacts(type, Field) is CreationFacts Facts)
                FactList.Add((Facts, $"{ContractConditions.ResultKeyword}.{names.GetFieldName(Field.Member)}"));

        writer.WriteText(FactList.Count > 0 ? $"(): ({ContractConditions.ResultKeyword}: " : "(): ", nameCounterpart);
        writer.Write(StateName, nameCounterpart);

        if (FactList.Count > 0)
            writer.Write(")", nameCounterpart);

        writer.WriteLine();

        foreach ((CreationFacts Facts, string Value) in FactList)
            contracts.WriteCreationFacts(writer, Facts, Value);
    }

    // The value of a static readonly field that is known everywhere: := <<initializer>>.
    private void WriteKnownValue(DafnyWriter writer, InstanceField field)
    {
        if (field.Initializer is not EqualsValueClauseSyntax Initializer)
            return;

        DafnyWriter Value = hoister.TranslateExpression(Initializer.Value);

        writer.WriteText(" := ", Counterpart.Of(Initializer));
        writer.Append(Value);
    }

    /// <summary>
    /// Writes the static initializer method, which verifies the initializers of the static fields and the static constructor, and is never called.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="staticFields">The static fields.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">An initializer or the static constructor is not supported.</exception>
    /// <remarks>
    /// The static initializer method verifies the initializers of the static fields and the static constructor. It is never called.
    /// </remarks>
    public void WriteStaticInitializer(DafnyWriter writer, INamedTypeSymbol type, List<InstanceField> staticFields, Counterpart nameCounterpart, Location location)
    {
        IMethodSymbol? StaticConstructor = type.StaticConstructors.FirstOrDefault(p => !p.IsImplicitlyDeclared);
        ConstructorDeclarationSyntax? Syntax = GetConstructorSyntax(StaticConstructor);

        List<SyntaxNode> InitializerList = [.. staticFields.Select(p => p.Initializer).OfType<SyntaxNode>()];

        if (StaticConstructor is null || Syntax is null)
        {
            if (InitializerList.Count > 0)
            {
                WriteInitializerSignature(writer, type, nameCounterpart, location);
                WriteInitializerBody(writer, type, staticFields, InitializerList, nameCounterpart);
            }

            return;
        }

        SupportRules.CheckMemberModifiers(Syntax.Modifiers, [SyntaxKind.StaticKeyword], StaticConstructor);
        SupportRules.CheckAttributes(StaticConstructor, AttributeTarget.Other);

        // The body of the static constructor follows the initialization of the static fields. The method cannot throw.
        Counterpart MethodCounterpart = Counterpart.Of(Syntax.Identifier);
        WriteInitializerSignature(writer, type, MethodCounterpart, location);
        methodParts.WriteBody(writer, StaticConstructor, Syntax.Body, Syntax.Body?.Statements ?? [], Syntax.ExpressionBody, MethodCounterpart, isThrowing: false, prologue: p => staticFields.ForEach(q => WriteStaticFieldInitialization(p.Writer, q)), InitializerList);
    }

    private void WriteInitializerSignature(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        writer.WriteLine();
        writer.Write("method", counterpart);
        writer.WriteSpace();
        writer.Write(names.GetTypeName(type, IdentifierKind.StaticInitializer, location), counterpart);
        writer.WriteText("()", counterpart);
        writer.WriteLine();
        BodyText.WriteFrame(writer, counterpart);
    }

    private static ConstructorDeclarationSyntax? GetConstructorSyntax(IMethodSymbol? constructor)
        => constructor?.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<ConstructorDeclarationSyntax>().FirstOrDefault();

    // The body of the static initializer method of a type without static constructor.
    private void WriteInitializerBody(DafnyWriter writer, INamedTypeSymbol type, List<InstanceField> staticFields, List<SyntaxNode> initializerList, Counterpart methodCounterpart)
    {
        writer.Write("{", methodCounterpart);
        writer.WriteLine();
        writer.Indent();

        // The implicit static constructor of the class gives the context of the hoisted parts of the initializers.
        if (type.StaticConstructors.FirstOrDefault() is IMethodSymbol ImplicitConstructor)
        {
            BodyContext Context = new(writer, ImplicitConstructor, isThrowing: false, []);

            mutableInvariants.StartBody(Context, hasThis: false, initializerList, methodCounterpart);
            methodParts.WritePrologue(Context, _ => staticFields.ForEach(p => WriteStaticFieldInitialization(writer, p)));
            Context.Checks?.WriteExitCheck();
        }
        else
        {
            staticFields.ForEach(p => WriteStaticFieldInitialization(writer, p));
        }

        writer.Unindent();

        writer.Write("}", methodCounterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Checks the types of the <see langword="const"/> fields of a type, which have no declaration.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">The type of a field is not supported.</exception>
    public void CheckConstFields(INamedTypeSymbol type)
    {
        foreach (IFieldSymbol Field in type.GetMembers().OfType<IFieldSymbol>().Where(p => p.IsConst && !p.IsImplicitlyDeclared))
        {
            SupportRules.CheckAttributes(Field, AttributeTarget.Other);
            types.WriteType(new DafnyWriter(), Field.Type, Counterpart.Approximate, DeclarationRules.GetLocation(Field));
        }
    }

    /// <summary>
    /// Writes the accessors of a static auto-property, which read and assign its backing field in the static state.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="property">The property.</param>
    /// <param name="syntax">The declaration of the property.</param>
    /// <exception cref="UnsupportedException">The type of the property is not supported.</exception>
    /// <remarks>
    /// The get accessor of a static auto-property reads its backing field in the static state, and its set accessor assigns it.
    /// </remarks>
    public void WriteStaticAutoProperty(DafnyWriter writer, IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        bool IsFirst = true;

        if (property.GetMethod is IMethodSymbol Getter)
        {
            IsFirst = false;
            writer.WriteText("static ", NameCounterpart);
            functions.WriteFunctionHeader(writer, names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Getter), Getter.Name, NameLocation), property.Type, syntax, Getter, isStateFree: analysis.IsStateFreeGetter(Getter));
            writer.Write("{", NameCounterpart);
            writer.WriteLine();
            writer.Indent();
            fields.WriteStaticFieldAccess(writer, property, NameCounterpart);
            writer.WriteLine();
            writer.Unindent();
            writer.Write("}", NameCounterpart);
            writer.WriteLine();
        }

        if (property.SetMethod is IMethodSymbol { IsInitOnly: false } Setter)
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            writer.WriteText("static ", NameCounterpart);
            methodParts.WriteAccessorHeader(writer, Setter, names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Setter), Setter.Name, NameLocation), NameCounterpart, isThrowing: false);
            writer.Write("{", NameCounterpart);
            writer.WriteLine();
            writer.Indent();
            fields.WriteStaticFieldAccess(writer, property, NameCounterpart);
            writer.WriteText(" := ", NameCounterpart);
            writer.Write(names.GetParameterName(Setter.Parameters[0]), NameCounterpart);
            writer.Write(";", NameCounterpart);
            writer.WriteLine();
            writer.Unindent();
            writer.Write("}", NameCounterpart);
            writer.WriteLine();
        }
    }

    // A field that is not readonly gets its initializer, or its default value. The initializer of a readonly field is only evaluated, since a const field cannot be assigned.
    private void WriteStaticFieldInitialization(DafnyWriter writer, InstanceField field)
    {
        if (field.Initializer is EqualsValueClauseSyntax Initializer)
        {
            Counterpart InitializerCounterpart = Counterpart.Of(Initializer);
            DafnyWriter Value = hoister.TranslateExpression(Initializer.Value);

            if (field.IsReadOnly)
                fieldDeclarations.WriteDiscard(writer, field, InitializerCounterpart);
            else
                fields.WriteStaticFieldAccess(writer, field.Member, InitializerCounterpart);

            writer.WriteText(" := ", InitializerCounterpart);
            writer.Append(Value);
            writer.Write(";", InitializerCounterpart);
            writer.WriteLine();
        }
        else if (!field.IsReadOnly && defaults.HasDefault(field.Type))
        {
            Counterpart FieldCounterpart = Counterpart.Of(field.Identifier);

            fields.WriteStaticFieldAccess(writer, field.Member, FieldCounterpart);
            writer.WriteText(" := ", FieldCounterpart);
            defaults.WriteDefault(writer, field.Type, FieldCounterpart);
            writer.Write(";", FieldCounterpart);
            writer.WriteLine();
        }
    }
}
