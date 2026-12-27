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

/// <summary>
/// Translates properties to functions and methods (see the Properties and Auto-Properties sections of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="normalizations">Translates normalizing accessors.</param>
/// <param name="annotationSignatures">Finds the methods that have a dispatcher.</param>
/// <param name="methodParts">Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare.</param>
/// <param name="functions">Translates the parts of the functions of pure getters and pure methods.</param>
/// <param name="dispatchers">Translates the dispatchers of the members whose types differ in nullable annotations from those of the member they override or implement.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="staticState">Translates the static fields, the static constructors and the static auto-properties of types.</param>
internal sealed class PropertyWriter(DafnyNames names, ContractConditions conditions, MethodAnalysis analysis, NormalizationWriter normalizations, AnnotationSignatures annotationSignatures, MethodPartWriter methodParts, FunctionWriter functions, DispatcherWriter dispatchers, MutableInvariantWriter mutableInvariants, StaticStateWriter staticState)
{
    /// <summary>
    /// Writes the accessors of a property.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="property">The property.</param>
    /// <param name="syntax">The declaration of the property.</param>
    /// <exception cref="UnsupportedException">The property is not supported.</exception>
    public void WriteProperty(DafnyWriter writer, IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        CheckProperty(property, syntax);

        if (property.IsStatic && DeclarationRules.IsAutoProperty(syntax))
        {
            staticState.WriteStaticAutoProperty(writer, property, syntax);
            return;
        }

        bool IsAuto = DeclarationRules.IsAutoProperty(syntax);
        bool IsFirst = true;

        if (property.GetMethod is IMethodSymbol Getter)
        {
            IsFirst = false;
            WriteGetter(writer, property, Getter, syntax);
        }

        // The assignments of a property of the guarded state are checked where they are written, and bypass the accessor.
        if (property.SetMethod is IMethodSymbol { IsInitOnly: false } Setter && mutableInvariants.FindGuardedType(property) is null)
        {
            BodyText.WriteSeparator(writer, ref IsFirst);
            WriteSetter(writer, property, Setter, syntax, IsAuto);
        }
    }

    /// <summary>
    /// Writes the body of an accessor, or the expression body of the property for a <c>get</c> accessor.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="accessor">The accessor.</param>
    /// <param name="syntax">The declaration of the property.</param>
    /// <param name="kind">The kind of the declaration of the accessor.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the property.</param>
    /// <param name="isThrowing">Whether the accessor can throw.</param>
    /// <exception cref="UnsupportedException">A statement is not supported.</exception>
    /// <remarks>
    /// The body of an accessor, or the expression body of the property for a get accessor.
    /// </remarks>
    public void WriteAccessorBody(DafnyWriter writer, IMethodSymbol accessor, PropertyDeclarationSyntax syntax, SyntaxKind kind, Counterpart nameCounterpart, bool isThrowing)
    {
        if (syntax.ExpressionBody is ArrowExpressionClauseSyntax PropertyBody)
        {
            methodParts.WriteBody(writer, accessor, body: null, [], PropertyBody, nameCounterpart, isThrowing);
            return;
        }

        AccessorDeclarationSyntax Accessor = syntax.AccessorList?.Accessors.First(p => p.IsKind(kind)) ?? throw new InvalidOperationException($"The property {syntax.Identifier} has no accessor list.");

        methodParts.WriteBody(writer, accessor, Accessor.Body, Accessor.Body?.Statements ?? [], Accessor.ExpressionBody, nameCounterpart, isThrowing);
    }

    /// <summary>
    /// Writes, in a class that is not abstract, the function of each virtual pure getter that it has or inherits, whose body calls the implementation function of the most derived override.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="isFirst">Whether no member was written yet.</param>
    public void WriteOverridingGetters(DafnyWriter writer, INamedTypeSymbol type, ref bool isFirst)
    {
        HashSet<string> WrittenSet = new(StringComparer.Ordinal);

        for (INamedTypeSymbol? Current = type; Current is not null && !Current.DeclaringSyntaxReferences.IsEmpty; Current = Current.BaseType)
        {
            foreach (IPropertySymbol Property in Current.GetMembers().OfType<IPropertySymbol>())
            {
                if (Property.GetMethod is not IMethodSymbol { IsAbstract: false } Getter || !(Getter.IsVirtual || Getter.IsOverride) || !analysis.IsPureGetter(Getter))
                    continue;

                PropertyDeclarationSyntax Syntax = Property.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<PropertyDeclarationSyntax>().First();
                Location NameLocation = Syntax.Identifier.GetLocation();
                string Name = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(Getter)), Getter.Name, NameLocation);

                if (!WrittenSet.Add(Name))
                    continue;

                Counterpart NameCounterpart = Counterpart.Of(Syntax.Identifier);
                string ImplementationName = names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(Getter), Getter.Name, NameLocation);

                BodyText.WriteSeparator(writer, ref isFirst);
                functions.WriteFunctionHeader(writer, Name, Property.Type, Syntax, Getter, isStateFree: false);
                writer.Write("{", NameCounterpart);
                writer.WriteLine();
                writer.Indent();
                writer.WriteText($"{ImplementationName}()", NameCounterpart);
                writer.WriteLine();
                writer.Unindent();
                writer.Write("}", NameCounterpart);
                writer.WriteLine();
            }
        }
    }

    private void CheckProperty(IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        Location NameLocation = syntax.Identifier.GetLocation();

        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.VirtualKeyword, SyntaxKind.OverrideKeyword, SyntaxKind.SealedKeyword, SyntaxKind.AbstractKeyword, SyntaxKind.RequiredKeyword, SyntaxKind.StaticKeyword], property);
        SupportRules.CheckAttributes(property, AttributeTarget.Other);

        if (syntax.ExplicitInterfaceSpecifier is not null)
            throw UnsupportedException.Create(UnsupportedCode.ExplicitInterfaceImplementation, $"The explicit interface implementation {property.ToDisplayString()} is not supported.", NameLocation);

        if (property.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of {property.ToDisplayString()} is not supported.", syntax.Type.GetLocation());

        CheckAccessors(property, syntax);
        CheckAccessorBodies(property, syntax);
    }

    private void CheckAccessors(IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        // An accessor cannot have a dispatcher with the types of the accessor it overrides or implements: their types must be the same.
        foreach (IMethodSymbol Accessor in new[] { property.GetMethod, property.SetMethod }.OfType<IMethodSymbol>())
            _ = annotationSignatures.GetAnnotationSignature(Accessor);

        foreach (AccessorDeclarationSyntax Accessor in GetAccessors(syntax))
            SupportRules.CheckMemberModifiers(Accessor.Modifiers, [], property);

        // An init accessor, or the set accessor of a property of the guarded state, has no method, and its preconditions are translated only where an assignment
        // bypasses it: they are checked here.
        if (property.SetMethod is IMethodSymbol Bypassed && (Bypassed.IsInitOnly || mutableInvariants.FindGuardedType(property) is not null))
            foreach (BoundCondition Condition in conditions.GetPreconditions(Bypassed))
                ContractWriter.CheckBypassedPrecondition(Condition);
    }

    private void CheckAccessorBodies(IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        Location NameLocation = syntax.Identifier.GetLocation();
        SyntaxList<AccessorDeclarationSyntax> Accessors = GetAccessors(syntax);
        List<AccessorDeclarationSyntax> WithBodyList = [.. Accessors.Where(p => p.Body is not null || p.ExpressionBody is not null)];

        if (WithBodyList.FirstOrDefault(p => p.IsKind(SyntaxKind.InitAccessorDeclaration)) is AccessorDeclarationSyntax InitWithBody)
        {
            CheckInitAccessor(property, InitWithBody, WithBodyList.Count > 1, NameLocation);
            return;
        }

        CheckAutoAccessors(property, syntax, WithBodyList.Count, Accessors.Count);
    }

    // An init accessor with a body is a normalization, and is the only accessor with a body.
    private void CheckInitAccessor(IPropertySymbol property, AccessorDeclarationSyntax accessor, bool hasOtherBody, Location location)
    {
        if (!DeclarationRules.IsNormalizingInit(accessor) || hasOtherBody)
            throw UnsupportedException.Create(UnsupportedCode.InitAccessorWithBody, $"The init accessor of {property.ToDisplayString()} has a body that is not a normalization.", location);

        normalizations.CheckNormalization(property, location);
    }

    // Either all accessors have a body, or none has one, and only an auto-property has an initializer.
    private static void CheckAutoAccessors(IPropertySymbol property, PropertyDeclarationSyntax syntax, int withBodyCount, int accessorCount)
    {
        Location NameLocation = syntax.Identifier.GetLocation();
        bool IsAbstract = property.IsAbstract || syntax.Parent is InterfaceDeclarationSyntax;

        if (!IsAbstract && withBodyCount > 0 && withBodyCount < accessorCount)
            throw UnsupportedException.Create(UnsupportedCode.PropertyWithMixedAccessors, $"The property {property.ToDisplayString()} has accessors with and without body.", NameLocation);

        if (syntax.Initializer is not null && !DeclarationRules.IsAutoProperty(syntax))
            throw UnsupportedException.Create(UnsupportedCode.PropertyInitializer, $"The property {property.ToDisplayString()} has an initializer, but is not an auto-property.", NameLocation);
    }

    private static SyntaxList<AccessorDeclarationSyntax> GetAccessors(PropertyDeclarationSyntax syntax)
        => syntax.AccessorList?.Accessors ?? default;

    private void WriteGetter(DafnyWriter writer, IPropertySymbol property, IMethodSymbol getter, PropertyDeclarationSyntax syntax)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(getter)), getter.Name, NameLocation);

        if (!analysis.IsPureGetter(getter))
        {
            WriteGetterMethod(writer, getter, syntax);
            return;
        }

        bool IsAbstract = getter.IsAbstract || property.ContainingType.TypeKind == TypeKind.Interface;

        if (IsAbstract)
        {
            // An abstract override getter gets no function, since the function it overrides already has no body.
            if (!getter.IsOverride)
                functions.WriteFunctionHeader(writer, Name, property.Type, syntax, getter, isStateFree: false);

            return;
        }

        if (!analysis.IsPureEligible(getter))
            throw UnsupportedException.Create(UnsupportedCode.PureGetterNotEligible, $"The get accessor of {property.ToDisplayString()} overrides or implements a pure getter, but is not pure-eligible.", NameLocation);

        bool IsVirtual = getter.IsVirtual || getter.IsOverride;

        if (!IsVirtual)
        {
            // A getter whose type differs from that of the getter it implements gets a dispatcher function with that type.
            if (annotationSignatures.GetAnnotationSignature(getter) is IMethodSymbol Signature)
            {
                string DispatchedName = names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(getter), getter.Name, NameLocation);

                dispatchers.WriteAnnotationFunctionDispatcher(writer, syntax, getter, Signature, Name, DispatchedName);
                writer.WriteLine();
                functions.WriteFunctionHeader(writer, DispatchedName, property.Type, syntax, getter, isStateFree: false);
                functions.WritePureGetterBody(writer, property, getter, NameCounterpart);
                return;
            }

            BodyText.WriteStaticModifier(writer, getter, NameCounterpart);
            functions.WriteFunctionHeader(writer, Name, property.Type, syntax, getter, isStateFree: analysis.IsStateFreeGetter(getter));
            functions.WritePureGetterBody(writer, property, getter, NameCounterpart);
            return;
        }

        string ImplementationName = names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(getter), getter.Name, NameLocation);

        if (getter.IsVirtual)
        {
            functions.WriteFunctionHeader(writer, Name, property.Type, syntax, getter, isStateFree: false);
            writer.WriteLine();
        }

        functions.WriteFunctionHeader(writer, ImplementationName, property.Type, syntax, getter, isStateFree: false);
        functions.WritePureGetterBody(writer, property, getter, NameCounterpart);
    }

    private void WriteSetter(DafnyWriter writer, IPropertySymbol property, IMethodSymbol setter, PropertyDeclarationSyntax syntax, bool isAuto)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(setter)), setter.Name, NameLocation);
        bool IsThrowing = analysis.CanThrow(setter);

        if (setter.IsAbstract || property.ContainingType.TypeKind == TypeKind.Interface)
        {
            methodParts.WriteAccessorHeader(writer, setter, Name, NameCounterpart, IsThrowing);
            return;
        }

        IMethodSymbol? Signature = annotationSignatures.GetAnnotationSignature(setter);

        if (setter.IsVirtual || setter.IsOverride || Signature is not null)
        {
            string ImplementationName = names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(setter), setter.Name, NameLocation);

            WriteAccessorDispatcher(writer, setter, Signature, Name, ImplementationName, NameCounterpart, IsThrowing);
            writer.WriteLine();
            Name = ImplementationName;
        }

        BodyText.WriteStaticModifier(writer, setter, NameCounterpart);
        methodParts.WriteAccessorHeader(writer, setter, Name, NameCounterpart, IsThrowing);

        if (isAuto)
            WriteSetterBody(writer, property, setter, NameCounterpart, IsThrowing);
        else
            WriteAccessorBody(writer, setter, syntax, SyntaxKind.SetAccessorDeclaration, NameCounterpart, IsThrowing);
    }

    // A get accessor that is not a pure getter is a method with no parameter that returns the type of the property, with the body of the accessor.
    private void WriteGetterMethod(DafnyWriter writer, IMethodSymbol getter, PropertyDeclarationSyntax syntax)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(getter)), getter.Name, NameLocation);
        bool IsThrowing = analysis.CanThrow(getter);

        IMethodSymbol? Signature = annotationSignatures.GetAnnotationSignature(getter);

        if (getter.IsVirtual || getter.IsOverride || Signature is not null)
        {
            string ImplementationName = names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(getter), getter.Name, NameLocation);

            WriteAccessorDispatcher(writer, getter, Signature, Name, ImplementationName, NameCounterpart, IsThrowing);
            writer.WriteLine();
            Name = ImplementationName;
        }

        BodyText.WriteStaticModifier(writer, getter, NameCounterpart);
        methodParts.WriteAccessorHeader(writer, getter, Name, NameCounterpart, IsThrowing);
        WriteAccessorBody(writer, getter, syntax, SyntaxKind.GetAccessorDeclaration, NameCounterpart, IsThrowing);
    }

    // The dispatcher method of a virtual or overriding accessor, or of an accessor whose types differ from those of the accessor it overrides or implements.
    private void WriteAccessorDispatcher(DafnyWriter writer, IMethodSymbol accessor, IMethodSymbol? signature, string name, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        if (signature is not null)
        {
            dispatchers.WriteAnnotationDispatcher(writer, accessor, syntax: null, signature, name, implementationName, nameCounterpart, isThrowing);
            return;
        }

        methodParts.WriteAccessorHeader(writer, accessor, name, nameCounterpart, isThrowing);
        methodParts.WriteDispatcherBody(writer, accessor, implementationName, nameCounterpart, isThrowing);
    }

    // The set accessor of an auto-property assigns its backing field.
    private void WriteSetterBody(DafnyWriter writer, IPropertySymbol property, IMethodSymbol setter, Counterpart nameCounterpart, bool isThrowing)
    {
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        if (isThrowing)
        {
            writer.WriteText("result := Normal(());", nameCounterpart);
            writer.WriteLine();
        }

        writer.Write(names.GetFieldName(property), nameCounterpart);
        writer.WriteText(" := ", nameCounterpart);
        writer.Write(names.GetParameterName(setter.Parameters[0]), nameCounterpart);
        writer.Write(";", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }
}
