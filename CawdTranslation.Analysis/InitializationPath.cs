namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// The code that the initializers of static fields run: their expressions, and those of the members that they use, directly or indirectly.
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="type">The type whose static fields are being initialized: using one of its members doesn't run its initializers again.</param>
/// <param name="conditions">The conditions of contracts, or <see langword="null"/> to follow the code that runs only. With them, the path has what the translation of the initializers depends on: the conditions of the methods, and the initializers of the static readonly fields.</param>
/// <remarks>
/// Only the operations listed here are followed. Any other one, and any call whose target is not known, makes the path incomplete, so that code that is not
/// recognized can only make a value unknown.
/// </remarks>
internal sealed class InitializationPath(SourceCompilations sources, INamedTypeSymbol type, ContractConditions? conditions = null)
{
    private readonly Stack<IOperation> PendingStack = new();

    private readonly HashSet<ISymbol> FollowedSet = new(SymbolEqualityComparer.Default);

    private readonly HashSet<ISymbol> ReadSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the static fields and the static auto-properties with a source that the code uses.
    /// </summary>
    public IReadOnlyCollection<ISymbol> StaticFields => ReadSet;

    /// <summary>
    /// Gets a value indicating whether all the code is known.
    /// </summary>
    public bool IsComplete { get; private set; } = true;

    /// <summary>
    /// Adds the code that an initializer, or the body of a member, runs.
    /// </summary>
    /// <param name="node">The syntax of the initializer or of the body.</param>
    public void Add(SyntaxNode node)
    {
        AddCode(node);
        FollowPending();
    }

    /// <summary>
    /// Adds the code that an expression runs.
    /// </summary>
    /// <param name="operation">The expression.</param>
    public void Add(IOperation operation)
    {
        PendingStack.Push(operation);
        FollowPending();
    }

    /// <summary>
    /// Gets the initializers of the static or of the instance fields and properties of a type, in a part of its declaration.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="isStatic">Whether to get the initializers of static members.</param>
    /// <returns>The initializers, in the order of declaration.</returns>
    public static IEnumerable<EqualsValueClauseSyntax> GetInitializers(TypeDeclarationSyntax part, bool isStatic)
        => part.Members.Where(p => p.Modifiers.Any(SyntaxKind.StaticKeyword) == isStatic).SelectMany(GetMemberInitializers);

    private static IEnumerable<EqualsValueClauseSyntax> GetMemberInitializers(MemberDeclarationSyntax member)
        => member switch
        {
            BaseFieldDeclarationSyntax Field => Field.Declaration.Variables.Select(p => p.Initializer).OfType<EqualsValueClauseSyntax>(),
            PropertyDeclarationSyntax { Initializer: EqualsValueClauseSyntax Initializer } => [Initializer],
            _ => [],
        };

    private void FollowPending()
    {
        while (PendingStack.Count > 0)
            Follow(PendingStack.Pop());
    }

    private void AddCode(SyntaxNode node)
    {
        if (sources.FindOperation(node) is IOperation Operation)
            PendingStack.Push(Operation);
        else
            IsComplete = false;
    }

    private void Follow(IOperation operation)
    {
        if (operation.ConstantValue.HasValue)
            return;

        // The code of a delegate runs when it is invoked, which is never followed.
        if (operation is IDelegateCreationOperation Creation)
        {
            if (Creation.Target is IMethodReferenceOperation { Instance: IOperation Instance })
                PendingStack.Push(Instance);

            return;
        }

        if (!IsPlainOperation(operation) && !TryFollowUse(operation))
            IsComplete = false;

        foreach (IOperation Child in operation.ChildOperations)
            PendingStack.Push(Child);
    }

    // The operations that run no code other than that of their children.
    private static bool IsPlainOperation(IOperation operation)
        => IsPlainStatement(operation) || IsPlainPattern(operation) ||
           operation is IArgumentOperation or IParenthesizedOperation or IConditionalOperation or IConditionalAccessOperation or IConditionalAccessInstanceOperation or
                        IDefaultValueOperation or ILocalReferenceOperation or IParameterReferenceOperation or IInstanceReferenceOperation or IArrayCreationOperation or
                        IArrayInitializerOperation or IArrayElementReferenceOperation or ITupleOperation or IIsTypeOperation or ITypeOfOperation or IThrowOperation or
                        ISwitchExpressionOperation or ISwitchExpressionArmOperation or IObjectOrCollectionInitializerOperation or IMemberInitializerOperation or
                        IInterpolatedStringOperation or IInterpolatedStringTextOperation or ICollectionExpressionElementsPlaceholderOperation or IDiscardOperation or
                        IDeclarationExpressionOperation;

    private static bool IsPlainStatement(IOperation operation)
        => operation is IFieldInitializerOperation or IPropertyInitializerOperation or IVariableInitializerOperation or IVariableDeclarationGroupOperation or
                        IVariableDeclarationOperation or IVariableDeclaratorOperation or ISimpleAssignmentOperation or IExpressionStatementOperation or IBlockOperation or
                        IMethodBodyOperation or IConstructorBodyOperation or IReturnOperation or IForLoopOperation or IWhileLoopOperation or IBranchOperation or
                        IEmptyOperation or ITryOperation or ICatchClauseOperation or ISwitchOperation or ISwitchCaseOperation or ISingleValueCaseClauseOperation or
                        IPatternCaseClauseOperation or IDefaultCaseClauseOperation or ILocalFunctionOperation;

    private static bool IsPlainPattern(IOperation operation)
        => operation is IIsPatternOperation or IConstantPatternOperation or IRelationalPatternOperation or ITypePatternOperation or IDeclarationPatternOperation or
                        IDiscardPatternOperation or INegatedPatternOperation or IBinaryPatternOperation;

    // Follows the members that an operation uses, and returns false if it can run code that is not known.
    private bool TryFollowUse(IOperation operation)
        => operation switch
        {
            IFieldReferenceOperation Field => TryFollowField(Field.Field),
            IPropertyReferenceOperation Property => TryFollowProperty(Property),
            IInvocationOperation Invocation => TryFollowMethod(Invocation.TargetMethod, Invocation),
            IObjectCreationOperation { Constructor: IMethodSymbol Constructor } Creation => TryFollowMethod(Constructor, Creation),
            IBinaryOperation Binary => (Binary.OperatorMethod is null || Binary.OperatorKind is not BinaryOperatorKind.ConditionalAnd and not BinaryOperatorKind.ConditionalOr) && TryFollowOperator(Binary.OperatorMethod, Binary),
            IUnaryOperation Unary => TryFollowOperator(Unary.OperatorMethod, Unary),
            IIncrementOrDecrementOperation Increment => TryFollowOperator(Increment.OperatorMethod, Increment),
            ICompoundAssignmentOperation { InConversion.IsUserDefined: false, OutConversion.IsUserDefined: false } Compound => TryFollowOperator(Compound.OperatorMethod, Compound),
            IConversionOperation { OperatorMethod: IMethodSymbol Operator } Conversion => TryFollowMethod(Operator, Conversion),
            IConversionOperation => true,
            ICoalesceOperation Coalesce => !Coalesce.ValueConversion.IsUserDefined,
            IInterpolationOperation Interpolation => IsInertValue(Interpolation.Expression),
            ICollectionExpressionOperation Collection => Collection.Type is IArrayTypeSymbol || (Collection.Type is INamedTypeSymbol Named && IsInertExternal(Named)),
            _ => false,
        };

    // A concatenation of strings calls the ToString method of its operands.
    private bool TryFollowOperator(IMethodSymbol? method, IOperation operation)
        => method is null
            ? operation.Type?.SpecialType != SpecialType.System_String || operation.ChildOperations.All(IsInertValue)
            : TryFollowMethod(method, operation);

    private bool TryFollowField(IFieldSymbol field)
    {
        if (!field.IsStatic || field.IsConst)
            return true;

        IFieldSymbol Source = GetSource(field);

        if (HasSource(Source))
            AddStaticField(Source, Source.ContainingType);

        return true;
    }

    private void AddStaticField(ISymbol member, INamedTypeSymbol containing)
    {
        AddStaticInitializers(containing);

        if (ReadSet.Add(member) && conditions is not null && DeclarationRules.GetStaticFields(containing).FirstOrDefault(p => p.Member.Equals(member, SymbolEqualityComparer.Default)) is { IsReadOnly: true, Initializer: EqualsValueClauseSyntax Initializer })
            AddCode(Initializer);
    }

    private bool TryFollowProperty(IPropertyReferenceOperation reference)
    {
        IPropertySymbol Source = GetSource(reference.Property);

        if (!HasSource(Source))
            return IsInertUse(reference, Source.ContainingType);

        AddStaticInitializers(Source.ContainingType);

        SyntaxNode Declaration = Source.DeclaringSyntaxReferences[0].GetSyntax();

        if (Source.IsStatic && Declaration is PropertyDeclarationSyntax Syntax && DeclarationRules.IsAutoProperty(Syntax))
        {
            AddStaticField(Source, Source.ContainingType);
            return true;
        }

        // The property of a positional parameter of a record has no code.
        return !IsReplaceable(Source) &&
               (Declaration is ParameterSyntax || new[] { Source.GetMethod, Source.SetMethod }.OfType<IMethodSymbol>().All(TryFollowBody));
    }

    private bool TryFollowMethod(IMethodSymbol method, IOperation use)
    {
        // The body of a local function is a part of the body that declares it, and the constructor of object, which the others call implicitly, does nothing.
        if (method.MethodKind == MethodKind.LocalFunction || method is { MethodKind: MethodKind.Constructor, ContainingType.SpecialType: SpecialType.System_Object })
            return true;

        IMethodSymbol Source = GetSource(method.ReducedFrom ?? method);

        if (!HasSource(Source))
            return method.MethodKind != MethodKind.DelegateInvoke && method.TypeArguments.All(IsInertType) && IsInertUse(use, method.ContainingType);

        AddStaticInitializers(Source.ContainingType);
        return Source.MethodKind == MethodKind.Constructor ? TryFollowConstructor(Source) : !IsReplaceable(Source) && TryFollowBody(Source);
    }

    private bool TryFollowBody(IMethodSymbol method)
    {
        IMethodSymbol Implementation = method.PartialImplementationPart ?? method;

        if (!FollowedSet.Add(Implementation))
            return true;

        if (Implementation.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not SyntaxNode Declaration || Implementation.IsExtern)
            return false;

        AddConditions(Implementation);

        // An accessor without a body reads or assigns the backing field of the property.
        if (Declaration is not AccessorDeclarationSyntax { Body: null, ExpressionBody: null })
            AddCode(Declaration);

        return true;
    }

    // The initializers of all the instance members run, and a constructor of the base class, any of them since the call can be implicit.
    private bool TryFollowConstructor(IMethodSymbol constructor)
    {
        if (!FollowedSet.Add(constructor))
            return true;

        AddConditions(constructor);
        AddConstructorCode(constructor);

        if (constructor.ContainingType.BaseType is not { SpecialType: not SpecialType.System_Object and not SpecialType.System_ValueType } BaseType)
            return true;

        INamedTypeSymbol SourceType = sources.ToSourceType(BaseType.OriginalDefinition);

        if (!HasSource(SourceType))
            return false;

        AddStaticInitializers(SourceType);
        return SourceType.InstanceConstructors.All(TryFollowConstructor);
    }

    // The initializers of the instance members, and the body of the constructor or the arguments of the base class.
    private void AddConstructorCode(IMethodSymbol constructor)
    {
        foreach (EqualsValueClauseSyntax Initializer in DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(constructor.ContainingType).SelectMany(p => GetInitializers(p, isStatic: false)))
            AddCode(Initializer);

        foreach (SyntaxNode Declaration in constructor.DeclaringSyntaxReferences.Select(p => p.GetSyntax()))
        {
            if (Declaration is ConstructorDeclarationSyntax)
                AddCode(Declaration);
            else if (Declaration is TypeDeclarationSyntax { BaseList: BaseListSyntax BaseList })
                foreach (PrimaryConstructorBaseTypeSyntax Base in BaseList.Types.OfType<PrimaryConstructorBaseTypeSyntax>())
                    AddCode(Base);
        }
    }

    private void AddConditions(IMethodSymbol method)
    {
        if (conditions is null)
            return;

        foreach (BoundCondition Condition in conditions.GetBoundConditions(method))
            PendingStack.Push(Condition.Operation);
    }

    // The first use of a type runs the initializers of all its static fields, and its static constructor. The translation of a member doesn't depend on them.
    private void AddStaticInitializers(INamedTypeSymbol used)
    {
        if (conditions is not null || used.Equals(type, SymbolEqualityComparer.Default) || !FollowedSet.Add(used))
            return;

        foreach (EqualsValueClauseSyntax Initializer in DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(used).SelectMany(p => GetInitializers(p, isStatic: true)))
            AddCode(Initializer);

        foreach (SyntaxNode Declaration in used.StaticConstructors.SelectMany(p => p.DeclaringSyntaxReferences).Select(p => p.GetSyntax()).OfType<ConstructorDeclarationSyntax>())
            AddCode(Declaration);
    }

    // The member of the source, in the compilation of the translation when the member comes from a copy where a condition is bound.
    private T GetSource<T>(T member)
        where T : class, ISymbol
    {
        T Definition = (T)member.OriginalDefinition;

        if (Definition.ContainingType is null || Definition.ContainingType.IsExtension)
            return Definition;

        T Source = sources.ToSourceSymbol(Definition);
        INamedTypeSymbol Original = sources.ToOriginalType(Source.ContainingType);

        return Original.Equals(Source.ContainingType, SymbolEqualityComparer.Default)
            ? Source
            : Original.GetMembers(Source.Name).OfType<T>().FirstOrDefault(p => Identifiers.GetMemberId(p) == Identifiers.GetMemberId(Source)) ?? Source;
    }

    // Roslyn gives the syntax of a tuple type as its declaration, but a tuple is a type of .NET.
    private bool HasSource(ISymbol symbol)
        => (symbol as INamedTypeSymbol ?? symbol.ContainingType) is not INamedTypeSymbol { IsTupleType: true } && HasDeclaration(symbol);

    private bool HasDeclaration(ISymbol symbol)
        => !symbol.DeclaringSyntaxReferences.IsEmpty || symbol.ContainingType is INamedTypeSymbol { DeclaringSyntaxReferences.IsEmpty: false } || sources.HasAssembly(symbol.ContainingAssembly.Identity.Name);

    // Whether a call can run the code of a derived type.
    private static bool IsReplaceable(ISymbol member)
        => member.IsAbstract || member.ContainingType.TypeKind == TypeKind.Interface || ((member.IsVirtual || member.IsOverride) && !member.IsSealed && !member.ContainingType.IsSealed);

    // Whether a use of a member without a source gives it nothing through which it could call the code of the compilations.
    private bool IsInertUse(IOperation use, INamedTypeSymbol containing)
        => containing.TypeArguments.All(IsInertType) && use.ChildOperations.Where(p => p is not IObjectOrCollectionInitializerOperation).All(IsInertValue);

    private bool IsInertValue(IOperation operation)
        => operation switch
        {
            { ConstantValue.HasValue: true } => true,
            IArgumentOperation Argument => IsInertValue(Argument.Value),
            IConversionOperation { OperatorMethod: null } Conversion => IsInertValue(Conversion.Operand),
            IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ImplicitReceiver, Type: INamedTypeSymbol Created } => IsInertExternal(Created),
            _ => operation.Type is ITypeSymbol ValueType && IsInertType(ValueType),
        };

    // Whether the values of a type can hold neither a delegate nor an instance of a type with a source.
    private bool IsInertType(ITypeSymbol valueType)
        => valueType switch
        {
            IArrayTypeSymbol Array => IsInertType(Array.ElementType),
            INamedTypeSymbol Named => Named.TypeKind == TypeKind.Enum || Named.SpecialType == SpecialType.System_String || ((Named.IsValueType || TypeRules.IsExternalValueType(Named)) && IsInertExternal(Named)),
            _ => false,
        };

    private bool IsInertExternal(INamedTypeSymbol named)
        => !HasSource(named) && named.TypeArguments.All(IsInertType);
}
