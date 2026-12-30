namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Recognizes the statements and the methods that check the arguments of a method.
/// </summary>
internal static class GuardRules
{
    /// <summary>
    /// The full name of <see cref="System.ArgumentNullException"/>.
    /// </summary>
    public const string ArgumentNullExceptionName = "System.ArgumentNullException";

    /// <summary>
    /// The full name of <see cref="System.ArgumentOutOfRangeException"/>.
    /// </summary>
    public const string ArgumentOutOfRangeExceptionName = "System.ArgumentOutOfRangeException";

    /// <summary>
    /// The name of the throw helper that tests <see langword="null"/>.
    /// </summary>
    public const string ThrowIfNullName = "ThrowIfNull";

    /// <summary>
    /// The name of the throw helper that tests <see langword="null"/> and the empty string.
    /// </summary>
    public const string ThrowIfNullOrEmptyName = "ThrowIfNullOrEmpty";

    /// <summary>
    /// The name of the throw helper that tests <see langword="null"/> and the strings that have only white space.
    /// </summary>
    public const string ThrowIfNullOrWhiteSpaceName = "ThrowIfNullOrWhiteSpace";

    /// <summary>
    /// The name of the throw helper that tests negative values.
    /// </summary>
    public const string ThrowIfNegativeName = "ThrowIfNegative";

    private const string GuardPrefix = "ThrowIf";
    private const string GuidName = "System.Guid";
    private const string CallerArgumentExpressionName = "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute";

    /// <summary>
    /// The comparisons that hold when the throw helpers of <see cref="System.ArgumentOutOfRangeException"/> do not throw, with the constant compared if there is one, by name of helper.
    /// </summary>
    /// <remarks>
    /// The asserted condition of the comparison helpers of ArgumentOutOfRangeException: the operator, and the constant compared with x, or null if x is compared with y.
    /// </remarks>
    public static readonly ImmutableDictionary<string, (string Operator, string? Constant)> ComparisonGuardTable = new Dictionary<string, (string Operator, string? Constant)>
    {
        ["ThrowIfZero"] = ("!=", "0"),
        [ThrowIfNegativeName] = (">=", "0"),
        ["ThrowIfNegativeOrZero"] = (">", "0"),
        ["ThrowIfEqual"] = ("!=", null),
        ["ThrowIfNotEqual"] = ("==", null),
        ["ThrowIfGreaterThan"] = ("<=", null),
        ["ThrowIfGreaterThanOrEqual"] = ("<", null),
        ["ThrowIfLessThan"] = (">=", null),
        ["ThrowIfLessThanOrEqual"] = (">", null),
    }.ToImmutableDictionary(StringComparer.Ordinal);

    // The types of .NET whose Equals and CompareTo methods always agree with their operators.
    private static readonly ImmutableHashSet<string> OrderedTypeSet = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "System.TimeSpan",
        "System.DateTime",
        "System.DateOnly",
        "System.TimeOnly",
        "System.Int128",
        "System.UInt128",
        "System.Numerics.BigInteger");

    private static readonly ImmutableHashSet<string> GuardClassSet = ImmutableHashSet.Create(StringComparer.Ordinal, ArgumentNullExceptionName, TypeRules.ArgumentExceptionName, ArgumentOutOfRangeExceptionName);

    /// <summary>
    /// Gets the exception class that declares a throw helper, or that a polyfill extends.
    /// </summary>
    /// <param name="method">The method.</param>
    public static INamedTypeSymbol GetGuardClass(IMethodSymbol method)
        => method.ContainingType is { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol Receiver } ? Receiver : method.ContainingType;

    /// <summary>
    /// Gets whether a type is supported as the type of the values that a throw helper of <see cref="System.ArgumentOutOfRangeException"/> compares.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="helperName">The name of the throw helper.</param>
    /// <returns><see langword="true"/> if the type is supported; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Integer types and char are supported by all helpers, and float, double and decimal by all but ThrowIfNegative, which throws for negative zero. The other types have no comparison with zero, and bool, enums, string and Guid have no ordered comparison.
    /// </remarks>
    public static bool IsGuardOperandType(ITypeSymbol type, string helperName)
        => type is INamedTypeSymbol Named &&
           ComparisonGuardTable.TryGetValue(helperName, out (string Operator, string? Constant) Guard) &&
           (TypeRules.IsIntegerType(type) ||
            type.SpecialType == SpecialType.System_Char ||
            ((TypeRules.IsFloatType(type) || TypeRules.IsDecimalType(type)) && helperName != ThrowIfNegativeName) ||
            (Guard.Constant is null && IsOperatorComparison(Named, isOrdered: Guard.Operator is not ("==" or "!="))));

    // Whether a type is supported only by the helpers that compare two values.
    private static bool IsOperatorComparison(INamedTypeSymbol type, bool isOrdered)
        => (!isOrdered && (TypeRules.IsSimpleEquality(type) || type.SpecialType == SpecialType.System_String || IsNetType(type, p => p == GuidName))) ||
           IsNetType(type, OrderedTypeSet.Contains);

    private static bool IsNetType(INamedTypeSymbol type, Func<string, bool> isExpectedName)
        => type.DeclaringSyntaxReferences.IsEmpty && isExpectedName(AttributeRules.GetFullName(type));

    /// <summary>
    /// Gets whether a method is one of the throw helpers of the argument exceptions, or a polyfill of one.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is an argument guard; otherwise, <see langword="false"/>.</returns>
    public static bool IsArgumentGuard(IMethodSymbol method)
        => method.IsStatic &&
           method.Name.StartsWith(GuardPrefix, StringComparison.Ordinal) &&
           GuardClassSet.Contains(AttributeRules.GetFullName(GetGuardClass(method))) &&
           (!method.ContainingType.IsExtension || IsGuardPolyfill(method));

    /// <summary>
    /// Gets whether a method is an extension member that declares a throw helper of an argument exception, with the parameters of the helper.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is a polyfill; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A guard polyfill is a static member of an extension block without receiver on an argument exception class, with the name and the number of parameters of a
    /// throw helper of .NET, whose last parameter has the type string and the CallerArgumentExpression attribute, and whose other parameters have the type
    /// object for ThrowIfNull, string for the string helpers, and a type that the comparison helpers accept, the same for both values.
    /// </remarks>
    public static bool IsGuardPolyfill(IMethodSymbol method)
        => method is { IsStatic: true, ContainingType: { IsExtension: true, ExtensionParameter: IParameterSymbol { Name.Length: 0 } } } &&
           !method.DeclaringSyntaxReferences.IsEmpty &&
           HasArgumentExpressionParameter(method) &&
           method.Name switch
           {
               ThrowIfNullName => IsSingleValueGuard(method, ArgumentNullExceptionName, SpecialType.System_Object),
               ThrowIfNullOrEmptyName or ThrowIfNullOrWhiteSpaceName => IsSingleValueGuard(method, TypeRules.ArgumentExceptionName, SpecialType.System_String),
               _ => IsComparisonGuard(method),
           };

    private static bool HasArgumentExpressionParameter(IMethodSymbol method)
        => method.Parameters.LastOrDefault() is IParameterSymbol { Type.SpecialType: SpecialType.System_String } Last &&
           Last.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == CallerArgumentExpressionName);

    private static bool IsSingleValueGuard(IMethodSymbol method, string className, SpecialType valueType)
        => AttributeRules.GetFullName(GetGuardClass(method)) == className && method.Parameters.Length == 2 && method.Parameters[0].Type.SpecialType == valueType;

    private static bool IsComparisonGuard(IMethodSymbol method)
    {
        ImmutableArray<IParameterSymbol> ParameterList = method.Parameters;

        return AttributeRules.GetFullName(GetGuardClass(method)) == ArgumentOutOfRangeExceptionName &&
               ComparisonGuardTable.TryGetValue(method.Name, out (string Operator, string? Constant) Guard) &&
               (Guard.Constant is not null
                   ? ParameterList.Length == 2 && IsGuardOperandType(ParameterList[0].Type, method.Name)
                   : ParameterList.Length == 3 && IsGuardOperandType(ParameterList[0].Type, method.Name) && ParameterList[1].Type.Equals(ParameterList[0].Type, SymbolEqualityComparer.Default));
    }

    /// <summary>
    /// Gets the <see langword="throw"/> statement that is the only statement of a branch.
    /// </summary>
    /// <param name="branch">The branch.</param>
    /// <returns>The statement, or <see langword="null"/> if the branch is anything else.</returns>
    public static ThrowStatementSyntax? GetGuardThrow(StatementSyntax branch)
        => branch switch
        {
            ThrowStatementSyntax { Expression: not null } Throw => Throw,
            BlockSyntax { Statements: [ThrowStatementSyntax { Expression: not null } Throw] } => Throw,
            _ => null,
        };

    /// <summary>
    /// Gets whether a statement throws if a parameter or a local variable is <see langword="null"/>, while its type cannot be <see langword="null"/>: its translation is empty, since the condition never holds.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <param name="sources">The compilations of the translation.</param>
    /// <returns><see langword="true"/> if the translation of the statement is empty; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// if (x is null) throw e;, or with x == null, where x is a parameter or a local variable whose type cannot be null: the translation is empty, as for
    /// ThrowIfNull, since the condition never holds.
    /// </remarks>
    public static bool IsNeverNullGuard(IfStatementSyntax statement, SourceCompilations sources)
        => statement.Else is null &&
           GetGuardThrow(statement.Statement) is not null &&
           GetNullTestedOperand(sources.GetOperation<IOperation>(statement.Condition)) is IOperation Tested &&
           OperationRules.StripImplicitConversion(Tested) is IOperation Operand and (IParameterReferenceOperation or ILocalReferenceOperation) &&
           TypeRules.IsNeverNull(OperationRules.GetDeclaredType(Operand));

    // The operand compared with null by a condition, or null for another condition.
    private static IOperation? GetNullTestedOperand(IOperation condition)
        => condition switch
        {
            IIsPatternOperation { Pattern: IConstantPatternOperation { Value.ConstantValue: { HasValue: true, Value: null } } } IsPattern => IsPattern.Value,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary when Binary.RightOperand.ConstantValue is { HasValue: true, Value: null } => Binary.LeftOperand,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary when Binary.LeftOperand.ConstantValue is { HasValue: true, Value: null } => Binary.RightOperand,
            _ => null,
        };

    /// <summary>
    /// Gets whether a statement can precede the <see langword="return"/> statement of a function: a call of a throw helper, or an <see langword="if"/> statement without <see langword="else"/> that throws an argument exception.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <param name="model">The semantic model of the statement.</param>
    /// <returns><see langword="true"/> if the statement is such a guard; otherwise, <see langword="false"/>.</returns>
    public static bool IsFunctionGuard(StatementSyntax statement, SemanticModel model)
        => statement switch
        {
            ExpressionStatementSyntax { Expression: InvocationExpressionSyntax Invocation } => model.GetSymbolInfo(Invocation).Symbol is IMethodSymbol Method && IsArgumentGuard(Method),
            IfStatementSyntax { Else: null } If => GetGuardThrow(If.Statement) is { Expression: ExpressionSyntax Exception } && TypeRules.IsArgumentException(model.GetTypeInfo(Exception).Type),
            _ => false,
        };

    /// <summary>
    /// Gets the values that the assertion of a call of a throw helper contains: without its conversion to the type of the parameter for a value tested alone, and with it for the values of a comparison.
    /// </summary>
    /// <param name="invocation">The call.</param>
    public static IEnumerable<IOperation> GetGuardValues(IInvocationOperation invocation)
    {
        bool IsComparison = ComparisonGuardTable.TryGetValue(invocation.TargetMethod.Name, out (string Operator, string? Constant) Guard);
        int ValueCount = IsComparison && Guard.Constant is null ? 2 : 1;

        return invocation.Arguments.Where(p => p.Parameter?.Ordinal < ValueCount).Select(p => IsComparison ? p.Value : OperationRules.StripImplicitConversion(p.Value));
    }

    /// <summary>
    /// Gets whether an operation is a <see langword="throw"/> expression of an argument exception.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such an expression; otherwise, <see langword="false"/>.</returns>
    public static bool IsArgumentThrow(IOperation operation)
        => OperationRules.StripImplicitConversion(operation) is IThrowOperation { Exception: IOperation Exception } && TypeRules.IsArgumentException(OperationRules.StripImplicitConversion(Exception).Type);

    /// <summary>
    /// Gets the parts of an expression that its translation evaluates, starting with the expression itself: not the right operand of <c>??</c> if the left operand is
    /// never <see langword="null"/> and, in a function, not the <see langword="throw"/> expressions of argument exceptions, which are assertions.
    /// </summary>
    /// <param name="operation">The expression.</param>
    /// <param name="isFunction">Whether the expression is in the body of a function.</param>
    public static IEnumerable<IOperation> GetEvaluatedParts(IOperation operation, bool isFunction)
    {
        yield return operation;

        // The body of a lambda is not the body of the function that contains it.
        bool IsChildInFunction = isFunction && operation is not IAnonymousFunctionOperation;

        foreach (IOperation Part in GetEvaluatedChildren(operation, IsChildInFunction).SelectMany(p => GetEvaluatedParts(p, IsChildInFunction)))
            yield return Part;
    }

    /// <summary>
    /// Gets the operands of an expression that its translation evaluates (see <see cref="GetEvaluatedParts"/>).
    /// </summary>
    /// <param name="operation">The expression.</param>
    /// <param name="isFunction">Whether the expression is in the body of a function.</param>
    public static IEnumerable<IOperation> GetEvaluatedChildren(IOperation operation, bool isFunction)
        => operation switch
        {
            ICoalesceOperation Coalesce when IsNeverNullCoalesce(Coalesce) || (isFunction && IsArgumentThrow(Coalesce.WhenNull)) => [Coalesce.Value],
            IConditionalOperation when isFunction => operation.ChildOperations.Where(p => !IsArgumentThrow(p)),
            _ => operation.ChildOperations,
        };

    // Whether the translation of x ?? y is that of x, since the type of x cannot be null. The values of external value types have their own rules.
    private static bool IsNeverNullCoalesce(ICoalesceOperation coalesce)
        => coalesce.Value.Type is { TypeKind: TypeKind.Class or TypeKind.Interface or TypeKind.Array } &&
           !TypeRules.IsExternalValueType(coalesce.Value.Type) &&
           TypeRules.IsNeverNull(OperationRules.GetDeclaredType(coalesce.Value));
}
