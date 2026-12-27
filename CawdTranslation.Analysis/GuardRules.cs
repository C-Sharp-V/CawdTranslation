namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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

    private const string GuardPrefix = "ThrowIf";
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
        ["ThrowIfNegative"] = (">=", "0"),
        ["ThrowIfNegativeOrZero"] = (">", "0"),
        ["ThrowIfEqual"] = ("!=", null),
        ["ThrowIfNotEqual"] = ("==", null),
        ["ThrowIfGreaterThan"] = ("<=", null),
        ["ThrowIfGreaterThanOrEqual"] = ("<", null),
        ["ThrowIfLessThan"] = (">=", null),
        ["ThrowIfLessThanOrEqual"] = (">", null),
    }.ToImmutableDictionary(StringComparer.Ordinal);

    private static readonly ImmutableHashSet<string> GuardClassSet = ImmutableHashSet.Create(StringComparer.Ordinal, ArgumentNullExceptionName, TypeRules.ArgumentExceptionName, ArgumentOutOfRangeExceptionName);

    /// <summary>
    /// Gets the exception class that declares a throw helper, or that a polyfill extends.
    /// </summary>
    /// <param name="method">The method.</param>
    public static INamedTypeSymbol GetGuardClass(IMethodSymbol method)
        => method.ContainingType is { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol Receiver } ? Receiver : method.ContainingType;

    /// <summary>
    /// Gets whether a type is supported as the type of the values that a throw helper compares.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="isOrdered">Whether the values are compared by order.</param>
    /// <returns><see langword="true"/> if the type is supported; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Integer types and char for the comparisons with zero and the ordered comparisons, and the types with a direct == for ThrowIfEqual and ThrowIfNotEqual.
    /// </remarks>
    public static bool IsGuardOperandType(ITypeSymbol type, bool isOrdered)
        => TypeRules.IsIntegerType(type) || type.SpecialType == SpecialType.System_Char || (!isOrdered && type is INamedTypeSymbol Named && TypeRules.IsSimpleEquality(Named));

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

        if (AttributeRules.GetFullName(GetGuardClass(method)) != ArgumentOutOfRangeExceptionName || !ComparisonGuardTable.TryGetValue(method.Name, out (string Operator, string? Constant) Guard))
            return false;

        bool IsOrdered = Guard.Operator is not ("==" or "!=") || Guard.Constant is not null;

        return Guard.Constant is not null
            ? ParameterList.Length == 2 && IsGuardOperandType(ParameterList[0].Type, IsOrdered)
            : ParameterList.Length == 3 && IsGuardOperandType(ParameterList[0].Type, IsOrdered) && ParameterList[1].Type.Equals(ParameterList[0].Type, SymbolEqualityComparer.Default);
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
}
