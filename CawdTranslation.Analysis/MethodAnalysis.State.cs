namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Finds the parts of expressions that read mutable state or have an effect.
/// </content>
internal sealed partial class MethodAnalysis
{
    /// <summary>
    /// The name of the method that concatenates strings.
    /// </summary>
    public const string ConcatName = "Concat";

    private readonly HashSet<INamedTypeSymbol> StateFreeInProgressSet = new(SymbolEqualityComparer.Default);

    private readonly HashSet<IMethodSymbol> StateFreeGetterInProgressSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the first part of a computed expression that reads mutable state, has an effect, or is not supported in a lambda.
    /// </summary>
    /// <param name="operation">The expression.</param>
    /// <param name="member">The member whose local variables can be read if they never change, or <see langword="null"/> if no local variable can be read.</param>
    /// <param name="isAllowed">Gets whether a part that reads mutable state is allowed, in which case only its operands are examined, or <see langword="null"/> if none is.</param>
    /// <param name="isFunction">Whether the expression is in the body of a function, where a throw expression of an argument exception is an assertion.</param>
    /// <returns>The part, or <see langword="null"/> if the expression reads no mutable state.</returns>
    public IOperation? FindStatefulPart(IOperation operation, ISymbol? member, Func<IOperation, bool>? isAllowed = null, bool isFunction = false)
    {
        if (GetHelperPart(operation) is IOperation HelperPart)
            return FindStatefulPart(HelperPart, member, isAllowed, isFunction);

        if (operation.ConstantValue.HasValue || IsStateFreeLeaf(operation))
            return null;

        if (FindMutableSequence(operation) is IOperation Sequence)
            return Sequence;

        bool IsStateful = operation is ILocalReferenceOperation Local ? !IsReadableLocal(Local, member) : IsStatefulOperation(operation, isAllowed);

        return IsStateful
            ? operation
            : GuardRules.GetEvaluatedChildren(operation, isFunction)
                        .Where(p => !LinqRules.IsIgnoredComparerArgument(p))
                        .Select(p => FindStatefulPart(p, member, isAllowed, isFunction))
                        .FirstOrDefault(p => p is not null);
    }

    // The sequence that an operation gives to a contract helper or to a sequence parameter, if its elements can change.
    private IOperation? FindMutableSequence(IOperation operation)
        => GetHelperSequence(operation) is IOperation HelperSequence && !IsStateFreeLinqSource(HelperSequence) ? HelperSequence :
           GetSequenceArgument(operation) is IOperation Sequence && IsMutableSequence(Sequence) ? Sequence :
           null;

    // The part of an operation of a contract helper whose reads are those of the operation: the body of a lambda, which is that of a quantifier, and the sequence
    // held by a variable, where it is declared and where it is used.
    private static IOperation? GetHelperPart(IOperation operation)
        => operation switch
        {
            IDelegateCreationOperation when ProofRules.IsHelperLambda(operation, out IAnonymousFunctionOperation? Lambda) && Lambda.Body.Operations is [IReturnOperation { ReturnedValue: IOperation Value }] => Value,
            IIsPatternOperation IsPattern when ProofRules.IsSequenceVariable(IsPattern) => IsPattern.Value,
            ILocalReferenceOperation when ProofRules.IsSequence(operation) => ProofRules.ResolveSequence(operation),
            _ => null,
        };

    // The elements given to a contract helper are read by the helper.
    private static IOperation? GetHelperSequence(IOperation operation)
        => operation is IArgumentOperation { Parent: IInvocationOperation Invocation, Parameter.Type.OriginalDefinition.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } Argument && ProofRules.IsStateFreeHelper(Invocation.TargetMethod)
            ? Argument.Value
            : null;

    // The elements that a sequence parameter receives are read at the call. The literal null, which has no type, is rejected when the argument is written.
    private bool IsMutableSequence(IOperation sequence)
    {
        IOperation Source = StripSequenceNullCheck(sequence);

        return !OperationRules.IsNullLiteral(Source) && !IsStateFreeLinqSource(Source);
    }

    private bool IsReadableLocal(ILocalReferenceOperation local, ISymbol? member)
        => member is not null && (IsInPlaceConditionPart(local) || IsUnchangedLocal(member, local.Local));

    private bool IsStatefulOperation(IOperation operation, Func<IOperation, bool>? isAllowed)
        => OperationRules.IsCollectionStructureConversion(operation) || !IsStateFreeOperation(operation, isAllowed);

    // The value given to a sequence parameter, by an argument or by the receiver of a member of an extension block.
    private IOperation? GetSequenceArgument(IOperation operation)
        => operation switch
        {
            IArgumentOperation { Parameter: IParameterSymbol Parameter } Argument when IsSequenceParameter(Parameter.OriginalDefinition) => Argument.Value,
            IInvocationOperation { Instance: IOperation Instance, TargetMethod.ContainingType: { IsExtension: true, ExtensionParameter: IParameterSymbol Receiver } } when IsSequenceParameter(Receiver.OriginalDefinition) => Instance,
            IPropertyReferenceOperation { Instance: IOperation Instance, Property.ContainingType: { IsExtension: true, ExtensionParameter: IParameterSymbol Receiver } } when IsSequenceParameter(Receiver.OriginalDefinition) => Instance,
            _ => null,
        };

    /// <summary>
    /// Gets the first part of the body of the function of a member that reads mutable state, in its argument guards or in its expression.
    /// </summary>
    /// <param name="member">The accessor or the method.</param>
    /// <param name="expression">The expression of the member, as given by <see cref="GetPureGetterExpression"/>.</param>
    /// <param name="isAllowed">Gets whether a part that reads mutable state is allowed, or <see langword="null"/> if none is.</param>
    /// <returns>The part, or <see langword="null"/> if the body reads no mutable state.</returns>
    public IOperation? FindStatefulFunctionPart(IMethodSymbol member, IOperation expression, Func<IOperation, bool>? isAllowed = null)
        => GetFunctionParts(member, expression).Select(p => FindStatefulPart(p, member: null, isAllowed, isFunction: true)).FirstOrDefault(p => p is not null);

    // Whether an operation reads no mutable state, whatever its operands. The elements placeholder stands for the elements given to a collection builder, which
    // are checked as the next children of the collection.
    private bool IsStateFreeLeaf(IOperation operation)
        => operation is IParameterReferenceOperation or IInstanceReferenceOperation or IDelegateCreationOperation or ITypeOfOperation or ICollectionExpressionElementsPlaceholderOperation or IDiscardOperation ||
           (operation is ICoalesceOperation or IBinaryOperation or IIsPatternOperation && (IsSequenceParameterReference(operation) || IsSequenceNullTest(operation, out _)));

    // Whether an operation reads no mutable state, if its operands read none.
    private bool IsStateFreeOperation(IOperation operation, Func<IOperation, bool>? isAllowed)
        => operation is IRangeOperation or IConditionalOperation or ICoalesceOperation or IArgumentOperation or ICollectionExpressionOperation { Type.TypeKind: TypeKind.Struct } ||
           IsStateFreeMember(operation) ||
           IsStateFreeOperatorUse(operation) ||
           IsStateFreePattern(operation) ||
           (operation is IMemberReferenceOperation or IInvocationOperation && isAllowed?.Invoke(operation) == true);

    // A pattern that compares the value with constants, and declares no variable.
    private static bool IsStateFreePattern(IOperation operation)
        => operation is IIsPatternOperation or IConstantPatternOperation or IRelationalPatternOperation or INegatedPatternOperation or IBinaryPatternOperation or IDiscardPatternOperation;

    private bool IsStateFreeMember(IOperation operation)
        => operation switch
        {
            IFieldReferenceOperation Field => Field.Field.IsReadOnly || Field.Field.IsConst || MemberRules.IsTupleElement(Field.Field),
            IPropertyReferenceOperation Property when ProofRules.IsHelper(Property.Property) => IsStateFreeLinqSource(Property),
            IPropertyReferenceOperation Property when ProofRules.IsSequenceMember(Property) => true,
            IPropertyReferenceOperation Property => ProofRules.IsNamedCallPart(Property) || IsStateFreeProperty(Property.Property),
            IInvocationOperation Invocation => IsStateFreeInvocation(Invocation),
            IObjectCreationOperation Creation => IsStateFreeCreation(Creation),
            _ => false,
        };

    private bool IsStateFreeInvocation(IInvocationOperation invocation)
        => ProofRules.IsNamedCall(invocation) || (ProofRules.IsHelper(invocation.TargetMethod)
            ? ProofRules.IsStateFreeHelper(invocation.TargetMethod)
            : MemberRules.IsFunctionInvoke(invocation.TargetMethod) || IsStateFreeCall(invocation.TargetMethod) || (LinqRules.IsLinqMethod(invocation.TargetMethod) && IsStateFreeLinqCall(invocation)));

    private bool IsStateFreeCreation(IObjectCreationOperation creation)
        => ProofRules.IsNamedCall(creation) || (TypeRules.IsExternalValueType(creation.Type) && (MemberRules.IsExternalValueStringCreation(creation) || (creation.Constructor is IMethodSymbol Constructor && IsStateFreeCall(Constructor))));

    private bool IsStateFreeOperatorUse(IOperation operation)
        => operation switch
        {
            ISpreadOperation Spread => IsStateFreeLinqSource(Spread.Operand),
            IBinaryOperation Binary => IsStateFreeOperator(Binary),
            IUnaryOperation Unary => IsStateFreeOperatorMethod(Unary.OperatorMethod),
            IConversionOperation Conversion => IsStateFreeOperatorMethod(Conversion.OperatorMethod) || IsIndexConversion(Conversion),
            IImplicitIndexerReferenceOperation Implicit => IsStateFreeRange(Implicit),
            _ => false,
        };

    private static bool IsIndexConversion(IConversionOperation conversion)
        => conversion is { Type.Name: nameof(Index), Type.ContainingNamespace.Name: nameof(System), Operand.Type.SpecialType: SpecialType.System_Int32 };

    /// <summary>
    /// Gets whether the call of a method reads no mutable state: a framework function that reads none, a bitwise test of a flag, a member of a nullable value type, or a state-free pure method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the call reads no mutable state; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A framework function that reads no mutable state, a bitwise test of a flag, or a member of a nullable value type.
    /// </remarks>
    public bool IsStateFreeCall(IMethodSymbol method)
        => MemberRules.IsHasFlag(method) || MemberRules.IsEnumIsDefined(method) || MemberRules.IsNullableMember(method) || (members.IsFrameworkFunction(method) && framework.IsFunction(method.OriginalDefinition, out bool ReadsNoState) && ReadsNoState) || IsStateFreePureMethod(method);

    /// <summary>
    /// Gets whether the source of a LINQ call reads no mutable state: a chain, a sequence parameter, or a framework collection whose elements are read without mutable state.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true"/> if the source reads no mutable state; otherwise, <see langword="false"/>.</returns>
    public bool IsStateFreeLinqSource(IOperation source)
    {
        IOperation Source = ProofRules.ResolveSequence(source);

        return (Source is IPropertyReferenceOperation { Instance: IOperation Instance } Property && ProofRules.IsHelper(Property.Property) && IsStateFreeLinqSource(Instance)) ||
               LinqRules.IsLinqChain(Source) ||
               (Source is IInvocationOperation && ProofRules.IsSequence(Source)) ||
               IsSequenceParameterReference(Source) ||
               (OperationRules.GetDeclaredType(Source) is INamedTypeSymbol Named && framework.TryGetType(Named.OriginalDefinition, out ManifestType? DeclaredType) && DeclaredType.ElementsReadsNoState);
    }

    /// <summary>
    /// Gets whether an operator is built-in, or declared by the framework as a framework function that reads no mutable state.
    /// </summary>
    /// <param name="method">The method of the operator, or <see langword="null"/> for a built-in operator.</param>
    /// <returns><see langword="true"/> if the operator reads no mutable state; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A built-in operator, or the operator of a framework type that the framework declares as a framework function that reads no mutable state.
    /// </remarks>
    public bool IsStateFreeOperatorMethod(IMethodSymbol? method)
        => method is null || (IsFrameworkOperator(method) && framework.IsFunction(method.OriginalDefinition, out bool ReadsNoState) && ReadsNoState);

    /// <summary>
    /// Gets whether a get accessor is a state-free pure getter: its own root method, neither virtual, an override nor abstract, and either the get accessor of an
    /// auto-property, or of the property of a positional parameter of a record, that has no set accessor other than an init accessor, or a getter whose expression
    /// and contract conditions read no mutable state. A getter whose expression reads itself, directly or indirectly, is not state-free. The get accessor of a framework type is
    /// state-free if it is a framework function that reads no mutable state.
    /// </summary>
    /// <param name="getter">The get accessor.</param>
    /// <returns><see langword="true"/> if the getter is state-free; otherwise, <see langword="false"/>.</returns>
    public bool IsStateFreeGetter(IMethodSymbol getter)
    {
        IMethodSymbol Resolved = members.ResolveUncheckedMember(getter, Location.None).OriginalDefinition;

        return Resolved.DeclaringSyntaxReferences.IsEmpty
            ? IsStateFreeExternalGetter(Resolved) || (framework.IsFunction(Resolved, out bool ReadsNoState) && ReadsNoState)
            : !IsReplaceableAccessor(Resolved) && IsPureEligible(Resolved) && IsStateFreeSourceGetter(Resolved);
    }

    private bool IsStateFreeSourceGetter(IMethodSymbol getter)
        => GetPureGetterExpression(getter) is IOperation Expression
            ? IsStateFreeGetterExpression(getter, Expression)
            : getter.AssociatedSymbol is IPropertySymbol { SetMethod: null or { IsInitOnly: true } };

    // A getter whose expression reads itself, directly or indirectly, is found in the set.
    private bool IsStateFreeGetterExpression(IMethodSymbol getter, IOperation expression)
    {
        if (!StateFreeGetterInProgressSet.Add(getter))
            return false;

        try
        {
            return FindStatefulFunctionPart(getter, expression) is null && FindStatefulContractPart(getter) is null;
        }
        finally
        {
            _ = StateFreeGetterInProgressSet.Remove(getter);
        }
    }

    // Whether an accessor implements or overrides another one, or can be implemented or overridden.
    private bool IsReplaceableAccessor(IMethodSymbol accessor)
        => !names.GetRootMethod(accessor).Equals(accessor, SymbolEqualityComparer.Default) || accessor.IsVirtual || accessor.IsAbstract || accessor.IsOverride || accessor.ContainingType.TypeKind == TypeKind.Interface;

    /// <summary>
    /// Gets whether a lambda is stateful: its body is not a single expression that reads no mutable state and has no effect.
    /// </summary>
    /// <param name="lambda">The lambda.</param>
    /// <returns><see langword="true"/> if the lambda is stateful; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A lambda whose body is not a single expression that reads no mutable state and has no effect.
    /// </remarks>
    public bool IsStatefulLambda(IAnonymousFunctionOperation lambda)
        => lambda.Body.Operations is not [IReturnOperation { ReturnedValue: IOperation Value }] || FindStatefulPart(Value, DeclarationRules.GetContainingMember(lambda.Symbol)) is not null;

    /// <summary>
    /// Gets whether a LINQ call is stateful and translated to a loop: a lambda given to it, or to a chain of its source, is stateful, and the call is in a body,
    /// outside a lambda that is translated to a Dafny lambda.
    /// </summary>
    /// <param name="invocation">The LINQ call.</param>
    /// <returns><see langword="true"/> if the call is translated to a loop; otherwise, <see langword="false"/>.</returns>
    public bool IsStatefulLinqCall(IInvocationOperation invocation)
        => state.IsHoistingPossible && LinqRules.GetLinqLambdas(invocation).Any(IsStatefulLambda);

    // A part of the condition of the loop invariant or of the assertion being written, which is evaluated where it is written: a lambda in it sees the value
    // that the variable has there, in C# as in Dafny.
    private bool IsInPlaceConditionPart(IOperation operation)
        => state.InPlaceCondition is SyntaxNode Condition && Condition.SyntaxTree == operation.Syntax.SyntaxTree && Condition.Span.Contains(operation.Syntax.Span);

    /// <summary>
    /// Gets whether a local variable never changes, so that a local function or a lambda can capture it.
    /// </summary>
    /// <param name="member">The member that contains the variable.</param>
    /// <param name="local">The local variable.</param>
    /// <returns><see langword="true"/> if the variable never changes; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A local variable that a local function or a lambda can capture is initialized in its declaration, or is a foreach or catch variable, and is not the
    /// target of an assignment, an increment, a decrement or a ref or out argument anywhere in the containing member.
    /// </remarks>
    public bool IsUnchangedLocal(ISymbol member, ILocalSymbol local)
    {
        SyntaxNode? Declaration = local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        bool IsInitialized = Declaration is VariableDeclaratorSyntax { Initializer: not null } or ForEachStatementSyntax or CatchDeclarationSyntax ||
                             (Declaration is SingleVariableDesignationSyntax && Declaration.FirstAncestorOrSelf<ForEachVariableStatementSyntax>() is ForEachVariableStatementSyntax ForEach && ForEach.Variable.Span.Contains(Declaration.Span));

        return IsInitialized && !member.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).Any(p => sources.GetSemanticModel(p.SyntaxTree).GetOperation(p) is IOperation Body &&
            Body.DescendantsAndSelf().OfType<ILocalReferenceOperation>().Any(q => q.Local.Equals(local, SymbolEqualityComparer.Default) && OperationRules.IsWrittenReference(q)));
    }

    /// <summary>
    /// Finds the static method of <see cref="string"/> with a name and two string parameters.
    /// </summary>
    /// <param name="stringType">The type of strings.</param>
    /// <param name="functionName">The name of the method.</param>
    /// <returns>The method, or <see langword="null"/> if there is none.</returns>
    /// <remarks>
    /// The static method of System.String with this name and two string parameters, such as op_Equality or Concat.
    /// </remarks>
    public static IMethodSymbol? FindStringFunction(INamedTypeSymbol stringType, string functionName)
        => stringType.GetMembers(functionName).OfType<IMethodSymbol>().FirstOrDefault(p => p.IsStatic && p.Parameters.Length == 2 && p.Parameters.All(q => q.Type.SpecialType == SpecialType.System_String));

    /// <summary>
    /// Gets whether the comparison of two values of a type with <c>==</c> reads no mutable state.
    /// </summary>
    /// <param name="type">The type of both operands.</param>
    /// <returns><see langword="true"/> if the comparison reads no mutable state; otherwise, <see langword="false"/>.</returns>
    public bool IsStateFreeEquality(ITypeSymbol type)
        => type switch
        {
            INamedTypeSymbol { IsTupleType: true } Tuple => Tuple.TupleElements.All(p => IsStateFreeEquality(p.Type)),
            INamedTypeSymbol Named when Named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T => IsStateFreeEquality(Named.TypeArguments[0]),
            INamedTypeSymbol Named when GetEqualityFunction(Named) is IMethodSymbol Function => IsStateFreeFunction(Named, Function),
            _ => true,
        };

    /// <summary>
    /// Gets whether the equality function of a record or a readonly record structure reads no mutable state: all its fields are readonly, and their comparisons read no mutable state. A record whose comparison depends on itself is not state-free.
    /// </summary>
    /// <param name="type">The record or the structure.</param>
    /// <returns><see langword="true"/> if the equality function reads no mutable state; otherwise, <see langword="false"/>.</returns>
    public bool IsStateFreeRecordEquality(INamedTypeSymbol type)
    {
        INamedTypeSymbol Definition = type.OriginalDefinition;

        if (!StateFreeInProgressSet.Add(Definition))
            return false;

        try
        {
            // The expression of a declared Equals method reads no mutable state, which is checked when the equality function is written.
            return DeclarationRules.GetDeclaredEquals(Definition) is null
                ? DeclarationRules.GetInstanceFields(Definition).All(p => p.IsReadOnly && IsStateFreeEquality(p.Type))
                : DeclarationRules.GetInstanceFields(Definition).All(p => p.IsReadOnly);
        }
        finally
        {
            _ = StateFreeInProgressSet.Remove(Definition);
        }
    }

    /// <summary>
    /// Gets whether a method is generated or unverified, and is not translated.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is excluded; otherwise, <see langword="false"/>.</returns>
    public bool IsExcludedMethod(IMethodSymbol method)
        => excluded.IsExcludedMember(method);

    /// <summary>
    /// Gets the equality function of a type: a string, a record, a readonly record structure, or a framework type whose equality operator is a framework function.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The method, or <see langword="null"/> if the type has no equality function.</returns>
    /// <remarks>
    /// The equality function of a string, a record, a readonly record structure, or a framework type whose op_Equality operator is a framework function.
    /// </remarks>
    public IMethodSymbol? GetEqualityFunction(INamedTypeSymbol type)
    {
        IMethodSymbol? Operator = type.GetMembers(OperatorRules.EqualityOperatorName).OfType<IMethodSymbol>().FirstOrDefault(p => p.Parameters.Length == 2 && p.Parameters.All(q => q.Type.Equals(type, SymbolEqualityComparer.Default)));

        return Operator is null || type.SpecialType == SpecialType.System_String
            ? Operator
            : !type.DeclaringSyntaxReferences.IsEmpty
                ? type.IsRecord ? Operator : null
                : framework.IsFunction(Operator, out _) ? Operator : null;
    }

    /// <summary>
    /// Gets whether a method is an operator or a conversion of a type declared in the framework, other than <see cref="string"/>, that the framework declares as a framework function.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is such an operator; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// An operator or a conversion of a type declared in the framework, other than System.String, that the framework declares as a framework function.
    /// </remarks>
    public bool IsFrameworkOperator(IMethodSymbol method)
        => method.DeclaringSyntaxReferences.IsEmpty &&
           method.ContainingType.SpecialType != SpecialType.System_String &&
           framework.IsFunction(method.OriginalDefinition, out _);

    /// <summary>
    /// Gets whether a parameter is a sequence parameter: a parameter of type <c>IEnumerable&lt;T&gt;</c> that cannot be <see langword="null"/>, neither
    /// <see langword="ref"/>, <see langword="out"/>, <see langword="in"/> nor <see langword="params"/>, of a method, a constructor or an extension block with source.
    /// In generated code, whose nullable context is disabled by default, the type can also have no nullable annotation.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns><see langword="true"/> if the parameter is a sequence parameter; otherwise, <see langword="false"/>.</returns>
    public bool IsSequenceParameter(IParameterSymbol parameter)
        => parameter is { RefKind: RefKind.None, IsParams: false, Type: INamedTypeSymbol { NullableAnnotation: not NullableAnnotation.Annotated } Type } &&
           Type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T &&
           parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.Constructor } or INamedTypeSymbol { IsExtension: true } &&
           parameter.ContainingSymbol.ContainingType?.Name != ContractConditions.CatalogSyntheticTypeName &&
           sources.IsOwnSource(parameter.ContainingSymbol.OriginalDefinition) &&
           (Type.NullableAnnotation == NullableAnnotation.NotAnnotated || excluded.IsGeneratedMember(parameter.ContainingSymbol));

    /// <summary>
    /// Gets whether a parameter is a copied sequence parameter: that of <c>List&lt;T&gt;.AddRange</c>, which reads all the elements of its argument before it returns.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns><see langword="true"/> if the parameter is a copied sequence parameter; otherwise, <see langword="false"/>.</returns>
    public static bool IsCopiedSequenceParameter(IParameterSymbol parameter)
        => parameter.ContainingSymbol is IMethodSymbol { Name: "AddRange", IsStatic: false } Method &&
           IsList(Method.ContainingType) &&
           parameter.Type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T;

    /// <summary>
    /// Gets whether a type is <c>System.Collections.Generic.List&lt;T&gt;</c>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a list; otherwise, <see langword="false"/>.</returns>
    public static bool IsList(INamedTypeSymbol type)
        => type is { Name: "List", Arity: 1, ContainingType: null, DeclaringSyntaxReferences.IsEmpty: true } && type.ContainingNamespace.ToDisplayString() == "System.Collections.Generic";

    /// <summary>
    /// Gets whether an operation is a reference to a sequence parameter, after its implicit conversion and its null check if any.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a reference; otherwise, <see langword="false"/>.</returns>
    public bool IsSequenceParameterReference(IOperation operation)
        => StripSequenceNullCheck(operation) is IParameterReferenceOperation Reference && IsSequenceParameter(Reference.Parameter);

    /// <summary>
    /// Removes the implicit conversion of an operation and, if the operation is the <c>??</c> operator on a sequence parameter, the operator: a sequence parameter is never <see langword="null"/>, and the right operand is never evaluated.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The reference to the sequence parameter, or the operation without its implicit conversion.</returns>
    public IOperation StripSequenceNullCheck(IOperation operation)
    {
        IOperation Stripped = OperationRules.StripImplicitConversion(operation);

        return Stripped is ICoalesceOperation Coalesce && IsSequenceParameterReference(Coalesce.Value) ? StripSequenceNullCheck(Coalesce.Value) : Stripped;
    }

    /// <summary>
    /// Gets whether an operation compares a sequence parameter with <see langword="null"/>, which gives the same result at each evaluation, since a sequence parameter is never <see langword="null"/>.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="result">The result of the comparison.</param>
    /// <returns><see langword="true"/> if the operation is such a comparison; otherwise, <see langword="false"/>.</returns>
    public bool IsSequenceNullTest(IOperation operation, out bool result)
    {
        IOperation? Tested = operation switch
        {
            IIsPatternOperation { Pattern: IConstantPatternOperation Constant } IsPattern when OperationRules.IsNullLiteral(Constant.Value) => IsPattern.Value,
            IIsPatternOperation { Pattern: INegatedPatternOperation { Pattern: IConstantPatternOperation Constant } } IsNotPattern when OperationRules.IsNullLiteral(Constant.Value) => IsNotPattern.Value,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } Binary when OperationRules.IsNullLiteral(Binary.RightOperand) => Binary.LeftOperand,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } Binary when OperationRules.IsNullLiteral(Binary.LeftOperand) => Binary.RightOperand,
            _ => null,
        };

        result = operation is IIsPatternOperation { Pattern: INegatedPatternOperation } or IBinaryOperation { OperatorKind: BinaryOperatorKind.NotEquals };
        return Tested is not null && IsSequenceParameterReference(Tested);
    }

    private bool IsStateFreeFunction(INamedTypeSymbol type, IMethodSymbol function)
        => type.DeclaringSyntaxReferences.IsEmpty
            ? framework.IsFunction(function, out bool ReadsNoState) && ReadsNoState
            : IsStateFreeRecordEquality(type);

    // A LINQ chain or query whose sources read no mutable state: chains, and framework collections whose Elements function reads no mutable state. The sequence
    // of an array reads its elements, which can change, and a materialization to an array or a class is a creation.
    private bool IsStateFreeLinqCall(IInvocationOperation invocation)
    {
        bool HasSecondSource = invocation.TargetMethod.Name is "Concat" or "SequenceEqual";

        return (!LinqRules.MaterializationNames.Contains(invocation.TargetMethod.Name) || invocation.Type?.TypeKind == TypeKind.Struct) &&
               IsStateFreeLinqSource(LinqRules.GetRequiredLinqArgument(invocation, 0)) &&
               (!HasSecondSource || IsStateFreeLinqSource(LinqRules.GetRequiredLinqArgument(invocation, 1)));
    }

    // String concatenation and comparison need a framework function that reads no mutable state, and == and != on records and structures a state-free
    // equality function.
    private bool IsStateFreeOperator(IBinaryOperation binary)
    {
        ITypeSymbol? Type = binary.OperatorMethod?.Parameters[0].Type ?? OperationRules.StripReferenceConversion(binary.LeftOperand).Type ?? OperationRules.StripReferenceConversion(binary.RightOperand).Type;
        bool IsEquality = binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals;

        if (Type is INamedTypeSymbol { SpecialType: SpecialType.System_String } StringType)
        {
            string FunctionName = !IsEquality
                ? ConcatName
                : binary.OperatorKind == BinaryOperatorKind.Equals ? OperatorRules.EqualityOperatorName : OperatorRules.InequalityOperatorName;

            return FindStringFunction(StringType, FunctionName) is IMethodSymbol Function && framework.IsFunction(Function, out bool ReadsNoState) && ReadsNoState;
        }

        return IsEquality && Type is not null ? IsStateFreeEquality(Type) : IsStateFreeOperatorMethod(binary.OperatorMethod);
    }

    // An index from the end or a range on a string, which calls the framework functions get_Length, and get_Chars or Substring, or on a span, which calls
    // get_Length, and get_Item or Slice. get_Item reads the elements of a span, so only a range on a span reads no mutable state.
    private bool IsStateFreeRange(IImplicitIndexerReferenceOperation implicitIndexer)
        => (implicitIndexer.Instance.Type?.SpecialType == SpecialType.System_String || TypeRules.IsSpan(implicitIndexer.Instance.Type)) &&
           implicitIndexer.LengthSymbol is IPropertySymbol Length &&
           IsStateFreeProperty(Length) &&
           implicitIndexer.IndexerSymbol switch
           {
               IMethodSymbol Substring => IsStateFreeCall(Substring),
               IPropertySymbol Indexer => IsStateFreeProperty(Indexer),
               _ => false,
           };

    // The length of an array, the members of a nullable value type, the position in a loop, and a property whose get accessor is a state-free pure getter.
    private bool IsStateFreeProperty(IPropertySymbol property)
        => (MemberRules.IsArrayMember(property) && property.Name == MemberRules.LengthName) ||
           LoopInvariantRules.IsPositionProperty(property) ||
           MemberRules.IsNullableMember(property) ||
           (property.GetMethod is IMethodSymbol Getter && IsStateFreeGetter(Getter));
}
