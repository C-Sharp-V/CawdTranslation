namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Decides which property getters are translated to functions.
/// </content>
internal sealed partial class MethodAnalysis
{
    private const string CompilerGeneratedAttributeName = "CompilerGeneratedAttribute";
    private const string CompilerServicesNamespace = "System.Runtime.CompilerServices";

    private readonly HashSet<IMethodSymbol> PureEligibleInProgressSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the expression of a <see langword="get"/> accessor or of a method whose body is an expression, or a <see langword="return"/> statement that only argument guards precede, with its conversion to the return type.
    /// </summary>
    /// <param name="getter">The accessor or the method.</param>
    /// <returns>The expression, or <see langword="null"/> for another accessor or method.</returns>
    /// <remarks>
    /// The expression of a get accessor, or of a method, with an expression body, or with a body that contains only a return statement with a value, after argument
    /// guards if any, with its conversion to the return type, or null for another accessor or method.
    /// </remarks>
    public IOperation? GetPureGetterExpression(IMethodSymbol getter)
    {
        ExpressionSyntax? Expression = getter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() switch
        {
            ArrowExpressionClauseSyntax Arrow => Arrow.Expression,
            AccessorDeclarationSyntax { ExpressionBody: ArrowExpressionClauseSyntax Arrow } => Arrow.Expression,
            AccessorDeclarationSyntax { Body: BlockSyntax Body } => GetGuardedReturnValue(Body),
            MethodDeclarationSyntax { ExpressionBody: ArrowExpressionClauseSyntax Arrow } => Arrow.Expression,
            MethodDeclarationSyntax { Body: BlockSyntax Body } => GetGuardedReturnValue(Body),
            _ => null,
        };

        return Expression is not null && sources.GetSemanticModel(Expression.SyntaxTree).GetOperation(Expression) is IOperation Operation ? OperationRules.GetConvertedOperation(Operation) : null;
    }

    // The value of the return statement of a body that contains only this statement, after argument guards if any, or null for another body.
    private ExpressionSyntax? GetGuardedReturnValue(BlockSyntax body)
        => body.Statements.LastOrDefault() is ReturnStatementSyntax { Expression: ExpressionSyntax Returned } && GetLeadingStatements(body).All(p => GuardRules.IsFunctionGuard(p, sources.GetSemanticModel(p.SyntaxTree)))
            ? Returned
            : null;

    private static IEnumerable<StatementSyntax> GetLeadingStatements(BlockSyntax body)
        => body.Statements.Take(body.Statements.Count - 1);

    /// <summary>
    /// Gets the argument guards that precede the <see langword="return"/> statement of an accessor or a method that has an expression, as given by <see cref="GetPureGetterExpression"/>.
    /// </summary>
    /// <param name="member">The accessor or the method.</param>
    /// <returns>The statements, or an empty array if there is none.</returns>
    public static ImmutableArray<StatementSyntax> GetFunctionGuards(IMethodSymbol member)
        => member.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() switch
        {
            AccessorDeclarationSyntax { Body: BlockSyntax Body } => [.. GetLeadingStatements(Body)],
            MethodDeclarationSyntax { Body: BlockSyntax Body } => [.. GetLeadingStatements(Body)],
            _ => [],
        };

    /// <summary>
    /// Gets the expressions that the body of the function of a member contains: the values and the conditions of its argument guards, then its expression.
    /// </summary>
    /// <param name="member">The accessor or the method.</param>
    /// <param name="expression">The expression of the member, as given by <see cref="GetPureGetterExpression"/>.</param>
    public IEnumerable<IOperation> GetFunctionParts(IMethodSymbol member, IOperation expression)
        => [.. GetFunctionGuards(member).SelectMany(GetGuardParts), expression];

    private IEnumerable<IOperation> GetGuardParts(StatementSyntax guard)
        => guard is IfStatementSyntax If
            ? GuardRules.IsNeverNullGuard(If, sources) ? [] : [sources.GetOperation<IOperation>(If.Condition)]
            : GuardRules.GetGuardValues(sources.GetOperation<IInvocationOperation>(((ExpressionStatementSyntax)guard).Expression));

    /// <summary>
    /// Gets whether a <see langword="get"/> accessor is a pure getter, as decided by its root method.
    /// </summary>
    /// <param name="getter">The accessor.</param>
    /// <returns><see langword="true"/> if the accessor is a pure getter; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Whether a get accessor is a pure getter is decided by its root method: an abstract or interface root makes it one, and so does a pure-eligible root.
    /// </remarks>
    public bool IsPureGetter(IMethodSymbol getter)
    {
        IMethodSymbol Root = names.GetRootMethod(getter);

        // The getter of a generated property is declared as a method, unless its root is a framework function.
        return Root.DeclaringSyntaxReferences.IsEmpty || excluded.IsExcludedMember(getter)
            ? Root.DeclaringSyntaxReferences.IsEmpty && framework.IsFunction(Root, out _)
            : Root.IsAbstract || Root.ContainingType.TypeKind == TypeKind.Interface || IsPureEligible(Root);
    }

    /// <summary>
    /// Gets whether a <see langword="get"/> accessor is pure-eligible: it belongs to an auto-property or to the property of a positional parameter, or its expression has no hoisted part.
    /// </summary>
    /// <param name="getter">The accessor.</param>
    /// <returns><see langword="true"/> if the accessor is pure-eligible; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A get accessor is pure-eligible if it belongs to an auto-property or to the property of a positional parameter of a record, or if its expression has no
    /// hoisted part: no call and no creation other than reads of pure getters and calls of framework functions, and no throw expression. A getter whose expression
    /// reads itself, directly or indirectly, is assumed to be pure-eligible while its expression is examined.
    /// </remarks>
    public bool IsPureEligible(IMethodSymbol getter)
    {
        if (getter.AssociatedSymbol?.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).Any(p => p is ParameterSyntax || (p is PropertyDeclarationSyntax Property && DeclarationRules.IsAutoProperty(Property))) == true)
            return true;

        if (GetPureGetterExpression(getter) is not IOperation Expression)
            return false;

        if (!PureEligibleInProgressSet.Add(getter.OriginalDefinition))
            return true;

        try
        {
            return GetFunctionParts(getter, Expression).All(p => FindHoistedPart(p, isEffectChecked: false, isFunction: true) is null);
        }
        finally
        {
            _ = PureEligibleInProgressSet.Remove(getter.OriginalDefinition);
        }
    }

    /// <summary>
    /// Gets whether the read of a property is translated in place, as a call of a function: the property has a pure getter, or the getter of an external type.
    /// </summary>
    /// <param name="getter">The <see langword="get"/> accessor.</param>
    /// <returns><see langword="true"/> if the read is translated in place; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A pure getter, or the getter of an external type, which is declared as a function: its read is a call translated in place.
    /// </remarks>
    public bool IsPureGetterRead(IMethodSymbol getter)
        => members.ResolveUncheckedMember(getter, Location.None).OriginalDefinition is IMethodSymbol Resolved && (IsPureGetter(Resolved) || IsExternalGetter(Resolved));

    /// <summary>
    /// Gets whether a method is an external getter: the <see langword="get"/> accessor of a property of an external type, other than an indexer, that is
    /// declared, neither virtual, abstract, an override nor declared in an interface, and that cannot throw. It is assumed to have no effect.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is an external getter; otherwise, <see langword="false"/>.</returns>
    public bool IsExternalGetter(IMethodSymbol method)
        => IsExternalGetterAccessor(method) && members.IsDeclaredExternalMethod(method.OriginalDefinition);

    /// <summary>
    /// Gets whether a method is an external getter, without the check that its declaration can be generated, which the generation itself uses.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is an external getter if its declaration can be generated; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// An external getter, without the check that its declaration can be generated, which generates it: the generation itself uses this test. A getter that
    /// implements an interface getter, or overrides another one, would have to be a method as the getter it follows, and a getter whose type needs nullable forms
    /// has type parameters, which only methods have.
    /// </remarks>
    public bool IsExternalGetterAccessor(IMethodSymbol method)
        => method is { MethodKind: MethodKind.PropertyGet, IsVirtual: false, IsAbstract: false, IsOverride: false, AssociatedSymbol: IPropertySymbol { IsIndexer: false } } &&
           method.ContainingType is { TypeKind: not TypeKind.Interface } Type &&
           externals.IsExternalType(Type.OriginalDefinition) &&
           !Identifiers.GetFollowedMethods(method.OriginalDefinition, framework).Any() &&
           GetNullableForms(method.OriginalDefinition, Location.None).Count == 0 &&
           !catalog.FrameworkMethodCanThrow(method.OriginalDefinition);

    /// <summary>
    /// Gets whether a method is an external getter that reads no mutable state: the getter of an auto-property, marked by the compiler, with an
    /// <see langword="init"/> accessor, whose value is fixed when the object is created. A get-only auto-property is not one, since the private accessors of a
    /// referenced type are not visible, and a private <see langword="set"/> accessor would look the same.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is an external getter that reads no mutable state; otherwise, <see langword="false"/>.</returns>
    public bool IsStateFreeExternalGetter(IMethodSymbol method)
        => IsExternalGetter(method) && IsStateFreeAccessor(method);

    /// <summary>
    /// Gets whether a method is the getter of an auto-property with an <see langword="init"/> accessor.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is such a getter; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The getter of an auto-property with an init accessor.
    /// </remarks>
    public static bool IsStateFreeAccessor(IMethodSymbol method)
        => method.AssociatedSymbol is IPropertySymbol { SetMethod.IsInitOnly: true } &&
           method.GetAttributes().Any(p => p.AttributeClass is { Name: CompilerGeneratedAttributeName } Attribute && Attribute.ContainingNamespace.ToDisplayString() == CompilerServicesNamespace);

    /// <summary>
    /// Gets the nullable forms of a method: one for each type parameter that the signature of its root method uses with the <c>?</c> annotation, if the declaration of the root method is generated from metadata.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <exception cref="UnsupportedException">The method is a constructor or has a source, and needs a nullable form.</exception>
    /// <remarks>
    /// The nullable forms of a method: one for each type parameter that the signature of its root method uses with the ? annotation, if the declaration of the
    /// root method is generated from metadata, those of the type parameters of the method first, in their order, then those of the type parameters of the types,
    /// from the outermost. A root method with source, or of a type declared in a Dafny model, which declares T? its own way, has none. A method with source that
    /// has a root method with nullable forms would need them in its body, which is not supported.
    /// </remarks>
    public List<NullableForm> GetNullableForms(IMethodSymbol method, Location location)
    {
        IMethodSymbol Root = names.GetRootMethod(method.OriginalDefinition);

        if (!Root.DeclaringSyntaxReferences.IsEmpty || (framework.TryGetType(Root.ContainingType, out ManifestType? DeclaredType) && DeclaredType.IsModeled))
            return [];

        HashSet<ITypeParameterSymbol> AnnotatedSet = new(SymbolEqualityComparer.Default);

        foreach (ITypeSymbol Type in Root.Parameters.Select(p => p.Type).Append(Root.ReturnType))
            AddAnnotatedTypeParameters(AnnotatedSet, Type);

        List<NullableForm> FormList = [.. Root.TypeParameters.Where(AnnotatedSet.Contains).Select(p => new NullableForm(method.OriginalDefinition.TypeParameters[p.Ordinal], names.GetNullableFormName(method.OriginalDefinition.TypeParameters[p.Ordinal], location)))];

        // A method with source that overrides or implements the root method would need the nullable form of a type parameter of its type: only a root method
        // that cannot be overridden or implemented has one, and T? stays not supported in the others, which the framework excludes, as IComparer<T>.Compare.
        if (IsSealedMember(Root))
            FormList.AddRange(TypeRules.GetAllTypeParameters(Root.ContainingType).Where(AnnotatedSet.Contains).Select(p => new NullableForm(p, names.GetTypeNullableFormName(Root, p, location))));

        // A Dafny constructor has no type parameters.
        return FormList.Count == 0 ? FormList :
               method.MethodKind == MethodKind.Constructor ? throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The constructor {method.ToDisplayString()} uses a nullable type parameter.", location) :
               !method.OriginalDefinition.DeclaringSyntaxReferences.IsEmpty ? throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The method {method.ToDisplayString()} overrides or implements {Root.ToDisplayString()}, whose signature uses a nullable type parameter.", location) :
               FormList;
    }

    // The type parameters that a type uses with the ? annotation, at any depth.
    private static void AddAnnotatedTypeParameters(HashSet<ITypeParameterSymbol> annotatedSet, ITypeSymbol type)
    {
        switch (type)
        {
            case ITypeParameterSymbol { NullableAnnotation: NullableAnnotation.Annotated } TypeParameter:
                _ = annotatedSet.Add(TypeParameter.OriginalDefinition);
                break;
            case IArrayTypeSymbol Array:
                AddAnnotatedTypeParameters(annotatedSet, Array.ElementType);
                break;
            case INamedTypeSymbol Named:
                foreach (ITypeSymbol Argument in Named.TypeArguments)
                    AddAnnotatedTypeParameters(annotatedSet, Argument);

                break;
            default:
                break;
        }
    }

    // A method that cannot be overridden or implemented: neither abstract nor virtual, nor a member of an interface.
    private static bool IsSealedMember(IMethodSymbol method)
        => !method.IsAbstract && !method.IsVirtual && !method.IsOverride && method.ContainingType.TypeKind != TypeKind.Interface;
}
