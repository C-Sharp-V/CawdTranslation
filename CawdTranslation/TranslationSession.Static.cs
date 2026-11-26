namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates static members: the static state, static properties and static initialization (see the Static Members section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets the static fields of a class, other than <see langword="const"/> fields, including the backing fields of its static auto-properties, in the order of the parts and of declaration.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The fields.</returns>
    public static List<InstanceField> GetStaticFields(INamedTypeSymbol type)
    {
        List<InstanceField> FieldList = [];

        foreach (TypeDeclarationSyntax Part in GetDeclarations<TypeDeclarationSyntax>(type))
        {
            foreach (MemberDeclarationSyntax Member in Part.Members)
            {
                if (Member is FieldDeclarationSyntax Declaration)
                {
                    foreach (VariableDeclaratorSyntax Declarator in Declaration.Declaration.Variables)
                        if (type.GetMembers(Declarator.Identifier.ValueText).OfType<IFieldSymbol>().FirstOrDefault() is IFieldSymbol { IsStatic: true, IsConst: false } Field)
                            FieldList.Add(new(Field, Field.Type, Declarator.Identifier, Declarator.Initializer, Field.IsReadOnly, Field.IsRequired));
                }
                else if (Member is PropertyDeclarationSyntax PropertySyntax && IsAutoProperty(PropertySyntax) &&
                         type.GetMembers(PropertySyntax.Identifier.ValueText).OfType<IPropertySymbol>().FirstOrDefault() is IPropertySymbol { IsStatic: true } Property)
                {
                    FieldList.Add(new(Property, Property.Type, PropertySyntax.Identifier, PropertySyntax.Initializer, Property.SetMethod is null || Property.SetMethod.IsInitOnly, Property.IsRequired));
                }
            }
        }

        return FieldList;
    }

    // The static state is a trait with the static fields, and the function that returns its single instance.
    private void WriteStaticState(DafnyWriter writer, INamedTypeSymbol type, List<InstanceField> staticFields, Counterpart nameCounterpart, Location location)
    {
        if (type.TypeParameters.Length > 0 || type.ContainingType?.IsGenericType == true)
            throw UnsupportedException.Create(UnsupportedCode.StaticFieldInGenericType, $"The generic class {type.ToDisplayString()} has static fields or static auto-properties.", location);

        foreach (InstanceField Field in staticFields.Where(p => p.Initializer is null && !HasDefault(p.Type)))
            throw UnsupportedException.Create(UnsupportedCode.StaticFieldWithoutInitializer, $"The static field {Field.Member.Name} has no default value and no initializer.", Field.Identifier.GetLocation());

        string StateName = GetTypeName(type, IdentifierKind.StaticStateTrait, location);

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
            WriteField(writer, Field, IsExternalValueConstantField(type, Field) ? p => WriteExternalValueConstantInitializer(p, Field) : null);

        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
        writer.WriteLine();
        writer.WriteText("function {:axiom} ", nameCounterpart);
        writer.Write(GetTypeName(type, IdentifierKind.StaticStateFunction, location), nameCounterpart);
        writer.WriteText("(): ", nameCounterpart);
        writer.Write(StateName, nameCounterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the access to a field of the static state of a class: the call of the function of the static state, followed by the name of the field.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The static field, or the static auto-property.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    public void WriteStaticFieldAccess(DafnyWriter writer, ISymbol member, Counterpart counterpart)
    {
        writer.Write(GetTypeName(member.ContainingType, IdentifierKind.StaticStateFunction, GetLocation(member)), counterpart);
        writer.WriteText("().", counterpart);
        writer.Write(GetFieldName(member), counterpart);
    }

    // The static initializer method verifies the initializers of the static fields and the static constructor. It is never called.
    private void WriteStaticInitializer(DafnyWriter writer, INamedTypeSymbol type, List<InstanceField> staticFields, Counterpart nameCounterpart, Location location)
    {
        IMethodSymbol? StaticConstructor = type.StaticConstructors.FirstOrDefault(p => !p.IsImplicitlyDeclared);
        ConstructorDeclarationSyntax? Syntax = StaticConstructor?.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<ConstructorDeclarationSyntax>().FirstOrDefault();

        if (Syntax is null && staticFields.All(p => p.Initializer is null))
            return;

        Counterpart MethodCounterpart = Syntax is null ? nameCounterpart : Counterpart.Of(Syntax.Identifier);

        if (StaticConstructor is not null && Syntax is not null)
        {
            CheckMemberModifiers(Syntax.Modifiers, [SyntaxKind.StaticKeyword], StaticConstructor);
            CheckAttributes(StaticConstructor, AttributeTarget.Other);
        }

        writer.WriteLine();
        writer.Write("method", MethodCounterpart);
        writer.WriteSpace();
        writer.Write(GetTypeName(type, IdentifierKind.StaticInitializer, location), MethodCounterpart);
        writer.WriteText("()", MethodCounterpart);
        writer.WriteLine();
        WriteFrame(writer, MethodCounterpart);

        // The body of the static constructor follows the initialization of the static fields. The method cannot throw.
        if (StaticConstructor is not null && Syntax is not null)
        {
            WriteBody(writer, StaticConstructor, Syntax.Body, Syntax.Body?.Statements ?? [], Syntax.ExpressionBody, MethodCounterpart, isThrowing: false, prologue: p => staticFields.ForEach(q => WriteStaticFieldInitialization(p.Writer, q)));
            return;
        }

        writer.Write("{", MethodCounterpart);
        writer.WriteLine();
        writer.Indent();

        // The implicit static constructor of the class gives the context of the hoisted parts of the initializers.
        if (type.StaticConstructors.FirstOrDefault() is IMethodSymbol ImplicitConstructor)
            WritePrologue(new BodyContext(writer, ImplicitConstructor, isThrowing: false, []), _ => staticFields.ForEach(p => WriteStaticFieldInitialization(writer, p)));
        else
            staticFields.ForEach(p => WriteStaticFieldInitialization(writer, p));

        writer.Unindent();

        writer.Write("}", MethodCounterpart);
        writer.WriteLine();
    }

    // A field that is not readonly gets its initializer, or its default value. The initializer of a readonly field is only evaluated, since a const field cannot be assigned.
    private void WriteStaticFieldInitialization(DafnyWriter writer, InstanceField field)
    {
        if (field.Initializer is EqualsValueClauseSyntax Initializer)
        {
            Counterpart InitializerCounterpart = Counterpart.Of(Initializer);
            DafnyWriter Value = TranslateExpression(Initializer.Value);

            if (field.IsReadOnly)
                writer.WriteText("var _", InitializerCounterpart);
            else
                WriteStaticFieldAccess(writer, field.Member, InitializerCounterpart);

            writer.WriteText(" := ", InitializerCounterpart);
            writer.Append(Value);
            writer.Write(";", InitializerCounterpart);
            writer.WriteLine();
        }
        else if (!field.IsReadOnly && HasDefault(field.Type))
        {
            Counterpart FieldCounterpart = Counterpart.Of(field.Identifier);

            WriteStaticFieldAccess(writer, field.Member, FieldCounterpart);
            writer.WriteText(" := ", FieldCounterpart);
            WriteDefault(writer, field.Type, FieldCounterpart);
            writer.Write(";", FieldCounterpart);
            writer.WriteLine();
        }
    }

    // A const field gives no declaration, but its type must be supported.
    private void CheckConstFields(INamedTypeSymbol type)
    {
        foreach (IFieldSymbol Field in type.GetMembers().OfType<IFieldSymbol>().Where(p => p.IsConst && !p.IsImplicitlyDeclared))
        {
            CheckAttributes(Field, AttributeTarget.Other);
            WriteType(new DafnyWriter(), Field.Type, Counterpart.Approximate, GetLocation(Field));
        }
    }

    // The get accessor of a static auto-property reads its backing field in the static state, and its set accessor assigns it.
    private void WriteStaticAutoProperty(DafnyWriter writer, IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        bool IsFirst = true;

        if (property.GetMethod is IMethodSymbol Getter)
        {
            IsFirst = false;
            writer.WriteText("static ", NameCounterpart);
            WriteFunctionHeader(writer, GetName(IdentifierKind.Method, Identifiers.GetSignature(Getter), Getter.Name, NameLocation), property.Type, syntax, Getter, isStateFree: IsStateFreeGetter(Getter));
            writer.Write("{", NameCounterpart);
            writer.WriteLine();
            writer.Indent();
            WriteStaticFieldAccess(writer, property, NameCounterpart);
            writer.WriteLine();
            writer.Unindent();
            writer.Write("}", NameCounterpart);
            writer.WriteLine();
        }

        if (property.SetMethod is IMethodSymbol { IsInitOnly: false } Setter)
        {
            WriteSeparator(writer, ref IsFirst);
            writer.WriteText("static ", NameCounterpart);
            WriteAccessorHeader(writer, Setter, GetName(IdentifierKind.Method, Identifiers.GetSignature(Setter), Setter.Name, NameLocation), NameCounterpart, isThrowing: false);
            writer.Write("{", NameCounterpart);
            writer.WriteLine();
            writer.Indent();
            WriteStaticFieldAccess(writer, property, NameCounterpart);
            writer.WriteText(" := ", NameCounterpart);
            writer.Write(GetParameterName(Setter.Parameters[0]), NameCounterpart);
            writer.Write(";", NameCounterpart);
            writer.WriteLine();
            writer.Unindent();
            writer.Write("}", NameCounterpart);
            writer.WriteLine();
        }
    }
}
