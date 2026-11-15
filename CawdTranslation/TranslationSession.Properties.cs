namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates properties: auto-properties, accessor methods and pure getters (see the Properties section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private readonly HashSet<IMethodSymbol> PureEligibleInProgressSet = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IMethodSymbol> StateFreeGetterInProgressSet = new(SymbolEqualityComparer.Default);
    private int FunctionBoundCount;

    /// <summary>
    /// Gets whether a property declaration is an auto-property: in a class, not abstract, and with accessors that have no body.
    /// </summary>
    /// <param name="syntax">The declaration of the property.</param>
    /// <returns><see langword="true"/> if the property is an auto-property; otherwise, <see langword="false"/>.</returns>
    public static bool IsAutoProperty(PropertyDeclarationSyntax syntax)
        => syntax.Parent is not InterfaceDeclarationSyntax &&
           !syntax.Modifiers.Any(SyntaxKind.AbstractKeyword) &&
           syntax.ExpressionBody is null &&
           syntax.AccessorList is AccessorListSyntax Accessors &&
           Accessors.Accessors.All(p => (p.Body is null && p.ExpressionBody is null) || (p.IsKind(SyntaxKind.InitAccessorDeclaration) && IsNormalizingInit(p)));

    private void WriteProperty(DafnyWriter writer, IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        CheckProperty(property, syntax);

        if (property.IsStatic && IsAutoProperty(syntax))
        {
            WriteStaticAutoProperty(writer, property, syntax);
            return;
        }

        bool IsAuto = IsAutoProperty(syntax);
        bool IsFirst = true;

        if (property.GetMethod is IMethodSymbol Getter)
        {
            IsFirst = false;
            WriteGetter(writer, property, Getter, syntax);
        }

        if (property.SetMethod is IMethodSymbol { IsInitOnly: false } Setter)
        {
            WriteSeparator(writer, ref IsFirst);
            WriteSetter(writer, property, Setter, syntax, IsAuto);
        }
    }

    private void CheckProperty(IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        Location NameLocation = syntax.Identifier.GetLocation();

        CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.VirtualKeyword, SyntaxKind.OverrideKeyword, SyntaxKind.SealedKeyword, SyntaxKind.AbstractKeyword, SyntaxKind.RequiredKeyword, SyntaxKind.StaticKeyword], property);
        CheckAttributes(property, AttributeTarget.Other);

        if (syntax.ExplicitInterfaceSpecifier is not null)
            throw UnsupportedException.Create(UnsupportedCode.ExplicitInterfaceImplementation, $"The explicit interface implementation {property.ToDisplayString()} is not supported.", NameLocation);

        if (property.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of {property.ToDisplayString()} is not supported.", syntax.Type.GetLocation());

        // An accessor cannot have a dispatcher with the types of the accessor it overrides or implements: their types must be the same.
        foreach (IMethodSymbol Accessor in new[] { property.GetMethod, property.SetMethod }.OfType<IMethodSymbol>())
            _ = GetAnnotationSignature(Accessor);

        IEnumerable<AccessorDeclarationSyntax> Accessors = syntax.AccessorList?.Accessors ?? default;
        bool IsAbstract = property.IsAbstract || syntax.Parent is InterfaceDeclarationSyntax;
        int WithBodyCount = Accessors.Count(p => p.Body is not null || p.ExpressionBody is not null);

        foreach (AccessorDeclarationSyntax Accessor in Accessors)
            CheckMemberModifiers(Accessor.Modifiers, [], property);

        // An init accessor has no method, and its preconditions are translated only where an assignment bypasses it: they are checked here.
        if (property.SetMethod is { IsInitOnly: true } Init)
            foreach (BoundCondition Condition in GetPreconditions(Init))
                CheckBypassedPrecondition(Condition);

        if (Accessors.FirstOrDefault(p => p.IsKind(SyntaxKind.InitAccessorDeclaration) && (p.Body is not null || p.ExpressionBody is not null)) is AccessorDeclarationSyntax InitWithBody)
        {
            if (!IsNormalizingInit(InitWithBody) || WithBodyCount > 1)
                throw UnsupportedException.Create(UnsupportedCode.InitAccessorWithBody, $"The init accessor of {property.ToDisplayString()} has a body that is not a normalization.", NameLocation);

            CheckNormalization(property, NameLocation);
            return;
        }

        if (!IsAbstract && WithBodyCount > 0 && WithBodyCount < Accessors.Count())
            throw UnsupportedException.Create(UnsupportedCode.PropertyWithMixedAccessors, $"The property {property.ToDisplayString()} has accessors with and without body.", NameLocation);

        if (syntax.Initializer is not null && !IsAutoProperty(syntax))
            throw UnsupportedException.Create(UnsupportedCode.PropertyInitializer, $"The property {property.ToDisplayString()} has an initializer, but is not an auto-property.", NameLocation);
    }

    // A normalizing init accessor has the form init => field = <<normalization>>; or init { field = <<normalization>>; }.
    private static bool IsNormalizingInit(AccessorDeclarationSyntax accessor)
    {
        ExpressionSyntax? Expression = accessor.ExpressionBody?.Expression ??
                                       (accessor.Body?.Statements is [ExpressionStatementSyntax Statement] ? Statement.Expression : null);

        return Expression is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Left: FieldExpressionSyntax };
    }

    // Whether a get accessor is a pure getter is decided by its root method: an abstract or interface root makes it one, and so does a pure-eligible root.
    private bool IsPureGetter(IMethodSymbol getter)
    {
        IMethodSymbol Root = GetRootMethod(getter);

        // The getter of a generated property is declared as a method, unless its root is a framework function.
        return Root.DeclaringSyntaxReferences.IsEmpty || IsExcludedMember(getter)
            ? Root.DeclaringSyntaxReferences.IsEmpty && framework.IsFunction(Root, out _)
            : Root.IsAbstract || Root.ContainingType.TypeKind == TypeKind.Interface || IsPureEligible(Root);
    }

    // A get accessor is pure-eligible if it belongs to an auto-property or to the property of a positional parameter of a record, or if its expression has no
    // hoisted part: no call and no creation other than reads of pure getters and calls of framework functions, and no throw expression. A getter whose expression
    // reads itself, directly or indirectly, is assumed to be pure-eligible while its expression is examined.
    private bool IsPureEligible(IMethodSymbol getter)
    {
        if (getter.AssociatedSymbol?.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).Any(p => p is ParameterSyntax || (p is PropertyDeclarationSyntax Property && IsAutoProperty(Property))) == true)
            return true;

        if (GetPureGetterExpression(getter) is not IOperation Expression)
            return false;

        if (!PureEligibleInProgressSet.Add(getter.OriginalDefinition))
            return true;

        try
        {
            return !NeedsHoisting(Expression);
        }
        finally
        {
            _ = PureEligibleInProgressSet.Remove(getter.OriginalDefinition);
        }
    }

    // The expression of a get accessor, or of a method, with an expression body, or with a body that contains only a return statement with a value, with its
    // conversion to the return type, or null for another accessor or method.
    private IOperation? GetPureGetterExpression(IMethodSymbol getter)
    {
        ExpressionSyntax? Expression = getter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() switch
        {
            ArrowExpressionClauseSyntax Arrow => Arrow.Expression,
            AccessorDeclarationSyntax { ExpressionBody: ArrowExpressionClauseSyntax Arrow } => Arrow.Expression,
            AccessorDeclarationSyntax { Body.Statements: [ReturnStatementSyntax { Expression: ExpressionSyntax Returned }] } => Returned,
            MethodDeclarationSyntax { ExpressionBody: ArrowExpressionClauseSyntax Arrow } => Arrow.Expression,
            MethodDeclarationSyntax { Body.Statements: [ReturnStatementSyntax { Expression: ExpressionSyntax Returned }] } => Returned,
            _ => null,
        };

        return Expression is not null && GetSemanticModel(Expression.SyntaxTree).GetOperation(Expression) is IOperation Operation ? GetConvertedOperation(Operation) : null;
    }

    private void WriteGetter(DafnyWriter writer, IPropertySymbol property, IMethodSymbol getter, PropertyDeclarationSyntax syntax)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(getter)), getter.Name, NameLocation);

        if (!IsPureGetter(getter))
        {
            WriteGetterMethod(writer, getter, syntax);
            return;
        }

        bool IsAbstract = getter.IsAbstract || property.ContainingType.TypeKind == TypeKind.Interface;

        if (IsAbstract)
        {
            // An abstract override getter gets no function, since the function it overrides already has no body.
            if (!getter.IsOverride)
                WriteFunctionHeader(writer, Name, property.Type, syntax, getter, isStateFree: false);

            return;
        }

        if (!IsPureEligible(getter))
            throw UnsupportedException.Create(UnsupportedCode.PureGetterNotEligible, $"The get accessor of {property.ToDisplayString()} overrides or implements a pure getter, but is not pure-eligible.", NameLocation);

        bool IsVirtual = getter.IsVirtual || getter.IsOverride;

        if (!IsVirtual)
        {
            // A getter whose type differs from that of the getter it implements gets a dispatcher function with that type.
            if (GetAnnotationSignature(getter) is IMethodSymbol Signature)
            {
                string DispatchedName = GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(getter), getter.Name, NameLocation);

                WriteAnnotationFunctionDispatcher(writer, syntax, getter, Signature, Name, DispatchedName);
                writer.WriteLine();
                WriteFunctionHeader(writer, DispatchedName, property.Type, syntax, getter, isStateFree: false);
                WritePureGetterBody(writer, property, getter, NameCounterpart);
                return;
            }

            WriteStaticModifier(writer, getter, NameCounterpart);
            WriteFunctionHeader(writer, Name, property.Type, syntax, getter, isStateFree: IsStateFreeGetter(getter));
            WritePureGetterBody(writer, property, getter, NameCounterpart);
            return;
        }

        string ImplementationName = GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(getter), getter.Name, NameLocation);

        if (getter.IsVirtual)
        {
            WriteFunctionHeader(writer, Name, property.Type, syntax, getter, isStateFree: false);
            writer.WriteLine();
        }

        WriteFunctionHeader(writer, ImplementationName, property.Type, syntax, getter, isStateFree: false);
        WritePureGetterBody(writer, property, getter, NameCounterpart);
    }

    // The accessors of a static property are static methods or functions.
    private static void WriteStaticModifier(DafnyWriter writer, IMethodSymbol accessor, Counterpart nameCounterpart)
    {
        if (!accessor.IsStatic)
            return;

        writer.Write("static", nameCounterpart);
        writer.WriteSpace();
    }

    // The body of a pure getter: its expression, or the backing field of an auto-property.
    private void WritePureGetterBody(DafnyWriter writer, IPropertySymbol property, IMethodSymbol getter, Counterpart nameCounterpart)
    {
        if (GetPureGetterExpression(getter) is not IOperation Expression)
        {
            WriteBackingFieldBody(writer, property, nameCounterpart);
            return;
        }

        WriteFunctionBody(writer, Expression, nameCounterpart);
    }

    // { <<expression>> }, the body of a function.
    private void WriteFunctionBody(DafnyWriter writer, IOperation expression, Counterpart nameCounterpart)
    {
        FunctionBoundCount = 0;
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        WriteValue(writer, expression);
        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // A get accessor that is not a pure getter is a method with no parameter that returns the type of the property, with the body of the accessor.
    private void WriteGetterMethod(DafnyWriter writer, IMethodSymbol getter, PropertyDeclarationSyntax syntax)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(getter)), getter.Name, NameLocation);
        bool IsThrowing = CanThrow(getter);

        IMethodSymbol? Signature = GetAnnotationSignature(getter);

        if (getter.IsVirtual || getter.IsOverride || Signature is not null)
        {
            string ImplementationName = GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(getter), getter.Name, NameLocation);

            WriteAccessorDispatcher(writer, getter, Signature, Name, ImplementationName, NameCounterpart, IsThrowing);
            writer.WriteLine();
            Name = ImplementationName;
        }

        WriteStaticModifier(writer, getter, NameCounterpart);
        WriteAccessorHeader(writer, getter, Name, NameCounterpart, IsThrowing);
        WriteAccessorBody(writer, getter, syntax, SyntaxKind.GetAccessorDeclaration, NameCounterpart, IsThrowing);
    }

    // The body of an accessor, or the expression body of the property for a get accessor.
    private void WriteAccessorBody(DafnyWriter writer, IMethodSymbol accessor, PropertyDeclarationSyntax syntax, SyntaxKind kind, Counterpart nameCounterpart, bool isThrowing)
    {
        if (syntax.ExpressionBody is ArrowExpressionClauseSyntax PropertyBody)
        {
            WriteBody(writer, accessor, body: null, [], PropertyBody, nameCounterpart, isThrowing);
            return;
        }

        AccessorDeclarationSyntax Accessor = syntax.AccessorList?.Accessors.First(p => p.IsKind(kind)) ?? throw new InvalidOperationException($"The property {syntax.Identifier} has no accessor list.");

        WriteBody(writer, accessor, Accessor.Body, Accessor.Body?.Statements ?? [], Accessor.ExpressionBody, nameCounterpart, isThrowing);
    }

    // function <<#name>>(): <<type>>, or (): (result: <<type>>) if the getter has postconditions, followed by the requires clauses of the getter, reads * unless
    // the getter is state-free, and its ensures clauses.
    private void WriteFunctionHeader(DafnyWriter writer, string name, ITypeSymbol type, PropertyDeclarationSyntax syntax, IMethodSymbol getter, bool isStateFree)
        => WriteFunctionHeader(writer, name, type, syntax.Identifier, syntax.Type, getter, isStateFree);

    // The same header, for a property declared by its identifier and its type, such as the property of a positional parameter of a record.
    private void WriteFunctionHeader(DafnyWriter writer, string name, ITypeSymbol type, SyntaxToken identifier, TypeSyntax? typeSyntax, IMethodSymbol getter, bool isStateFree)
    {
        Counterpart NameCounterpart = Counterpart.Of(identifier);

        writer.Write("function", NameCounterpart);
        writer.WriteSpace();
        writer.Write(name, NameCounterpart);
        writer.WriteText("(): ", NameCounterpart);
        WriteFunctionResultType(writer, type, typeSyntax is null ? NameCounterpart : Counterpart.Of(typeSyntax), identifier.GetLocation(), getter, NameCounterpart);
        writer.WriteLine();
        WriteRequiresClauses(writer, getter);
        WriteFunctionTail(writer, getter, isStateFree, NameCounterpart);
    }

    // <<type>>, or (result: <<type>>) if the getter has postconditions, which name the result.
    private void WriteFunctionResultType(DafnyWriter writer, ITypeSymbol type, Counterpart typeCounterpart, Location location, IMethodSymbol getter, Counterpart nameCounterpart)
    {
        bool HasPostconditions = GetBoundConditions(getter).Any(p => p.Condition.IsPostcondition) || HasAttributeEnsuresClauses(getter);

        if (HasPostconditions)
            writer.WriteText($"({ResultKeyword}: ", nameCounterpart);

        WriteType(writer, type, typeCounterpart, location);

        if (HasPostconditions)
            writer.Write(")", nameCounterpart);
    }

    private void WriteBackingFieldBody(DafnyWriter writer, IPropertySymbol property, Counterpart nameCounterpart)
    {
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        writer.WriteText("this.", nameCounterpart);
        writer.Write(GetFieldName(property), nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    private void WriteSetter(DafnyWriter writer, IPropertySymbol property, IMethodSymbol setter, PropertyDeclarationSyntax syntax, bool isAuto)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(setter)), setter.Name, NameLocation);
        bool IsThrowing = CanThrow(setter);

        if (setter.IsAbstract || property.ContainingType.TypeKind == TypeKind.Interface)
        {
            WriteAccessorHeader(writer, setter, Name, NameCounterpart, IsThrowing);
            return;
        }

        IMethodSymbol? Signature = GetAnnotationSignature(setter);

        if (setter.IsVirtual || setter.IsOverride || Signature is not null)
        {
            string ImplementationName = GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(setter), setter.Name, NameLocation);

            WriteAccessorDispatcher(writer, setter, Signature, Name, ImplementationName, NameCounterpart, IsThrowing);
            writer.WriteLine();
            Name = ImplementationName;
        }

        WriteStaticModifier(writer, setter, NameCounterpart);
        WriteAccessorHeader(writer, setter, Name, NameCounterpart, IsThrowing);

        if (isAuto)
            WriteSetterBody(writer, property, setter, NameCounterpart, IsThrowing);
        else
            WriteAccessorBody(writer, setter, syntax, SyntaxKind.SetAccessorDeclaration, NameCounterpart, IsThrowing);
    }

    // The dispatcher method of a virtual or overriding accessor, or of an accessor whose types differ from those of the accessor it overrides or implements.
    private void WriteAccessorDispatcher(DafnyWriter writer, IMethodSymbol accessor, IMethodSymbol? signature, string name, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        if (signature is not null)
        {
            WriteAnnotationDispatcher(writer, accessor, syntax: null, signature, name, implementationName, nameCounterpart, isThrowing);
            return;
        }

        WriteAccessorHeader(writer, accessor, name, nameCounterpart, isThrowing);
        WriteDispatcherBody(writer, accessor, implementationName, nameCounterpart, isThrowing);
    }

    // method <<#name>>(<<parameters>>) returns (<<results>>), followed by the frame clause, for a get or a set accessor.
    private void WriteAccessorHeader(DafnyWriter writer, IMethodSymbol accessor, string name, Counterpart nameCounterpart, bool isThrowing)
    {
        writer.Write("method", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        WriteParameters(writer, accessor, syntax: null);
        WriteReturns(writer, GetResultType(accessor), referenceParameters: [], nameCounterpart, GetLocation(accessor), isThrowing);
        writer.WriteLine();
        WriteFrameWithContracts(writer, accessor, nameCounterpart, isThrowing);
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

        writer.Write(GetFieldName(property), nameCounterpart);
        writer.WriteText(" := ", nameCounterpart);
        writer.Write(GetParameterName(setter.Parameters[0]), nameCounterpart);
        writer.Write(";", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // A class that is not abstract gets, for each virtual pure getter that it has or inherits, the function whose body calls the implementation function of the most derived override.
    private void WriteOverridingGetters(DafnyWriter writer, INamedTypeSymbol type, ref bool isFirst)
    {
        HashSet<string> WrittenSet = new(StringComparer.Ordinal);

        for (INamedTypeSymbol? Current = type; Current is not null && !Current.DeclaringSyntaxReferences.IsEmpty; Current = Current.BaseType)
        {
            foreach (IPropertySymbol Property in Current.GetMembers().OfType<IPropertySymbol>())
            {
                if (Property.GetMethod is not IMethodSymbol { IsAbstract: false } Getter || !(Getter.IsVirtual || Getter.IsOverride) || !IsPureGetter(Getter))
                    continue;

                PropertyDeclarationSyntax Syntax = Property.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<PropertyDeclarationSyntax>().First();
                Location NameLocation = Syntax.Identifier.GetLocation();
                string Name = GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(Getter)), Getter.Name, NameLocation);

                if (!WrittenSet.Add(Name))
                    continue;

                Counterpart NameCounterpart = Counterpart.Of(Syntax.Identifier);
                string ImplementationName = GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(Getter), Getter.Name, NameLocation);

                WriteSeparator(writer, ref isFirst);
                WriteFunctionHeader(writer, Name, Property.Type, Syntax, Getter, isStateFree: false);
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
}
