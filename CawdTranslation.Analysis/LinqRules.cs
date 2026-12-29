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
/// Recognizes the LINQ calls that the translation supports, and reads their arguments.
/// </summary>
internal static class LinqRules
{
    /// <summary>
    /// The name of the method that creates a frozen set.
    /// </summary>
    public const string ToFrozenSetName = "ToFrozenSet";

    /// <summary>
    /// The name of the method that creates a frozen dictionary.
    /// </summary>
    public const string ToFrozenDictionaryName = "ToFrozenDictionary";

    private const string FrozenDictionaryName = "System.Collections.Frozen.FrozenDictionary";
    private const string FrozenSetName = "System.Collections.Frozen.FrozenSet";
    private const string ToImmutableArrayName = "ToImmutableArray";
    private const string EnumerableName = "System.Linq.Enumerable";
    private const string MemoryExtensionsName = "System.MemoryExtensions";
    private const string ImmutableArrayExtensionsName = "System.Linq.ImmutableArrayExtensions";
    private const string ImmutableArrayName = "System.Collections.Immutable.ImmutableArray";

    /// <summary>
    /// The names of the methods that give a sequence.
    /// </summary>
    public static readonly ImmutableArray<string> ChainNames = ["Select", "Where", "Append", "Concat", "Skip", "Take", "Reverse"];

    /// <summary>
    /// The names of the methods that give a value computed from a sequence.
    /// </summary>
    public static readonly ImmutableArray<string> QueryNames = ["Any", "All", "Count", "Contains", "First", "FirstOrDefault", "SequenceEqual", "Sum", "MaxBy", "Aggregate"];

    /// <summary>
    /// The names of the methods that copy the result of a query to a collection.
    /// </summary>
    public static readonly ImmutableArray<string> MaterializationNames = ["ToArray", "ToList", ToImmutableArrayName];

    /// <summary>
    /// Gets whether a method is a LINQ extension method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is a LINQ extension method; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The extension methods of Enumerable and ImmutableArrayExtensions, ImmutableArray.ToImmutableArray, and the Contains methods of MemoryExtensions that take
    /// a span and a value, to which C# 14 binds Contains on an array.
    /// </remarks>
    public static bool IsLinqMethod(IMethodSymbol method)
        => (method.ReducedFrom ?? method) is { IsExtensionMethod: true, ContainingType: INamedTypeSymbol Type } Method &&
           (AttributeRules.GetFullName(Type) is EnumerableName or ImmutableArrayExtensionsName || (AttributeRules.GetFullName(Type) == ImmutableArrayName && Method.Name == ToImmutableArrayName) || IsSpanContains(Method));

    /// <summary>
    /// Gets whether a method is a Contains method of MemoryExtensions that takes a span and a value, and optionally a comparer, translated as the LINQ query Contains.
    /// </summary>
    /// <param name="method">The method, not reduced.</param>
    /// <returns><see langword="true"/> if the method is such a Contains method; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// C# binds Contains to the overload with an optional comparer when the element type doesn't implement IEquatable, which is supported only when the comparer
    /// is omitted.
    /// </remarks>
    public static bool IsSpanContains(IMethodSymbol method)
        => method is { Name: "Contains", IsGenericMethod: true, Parameters: [IParameterSymbol Span, IParameterSymbol Value, .. ImmutableArray<IParameterSymbol> Rest], ContainingType: INamedTypeSymbol Type } &&
           AttributeRules.GetFullName(Type) == MemoryExtensionsName &&
           TypeRules.IsSpan(Span.Type) &&
           Value.Type.Equals(method.TypeArguments[0], SymbolEqualityComparer.Default) &&
           Rest is [] or [{ Type: INamedTypeSymbol { Name: "IEqualityComparer" } }];

    /// <summary>
    /// Gets whether an operation is the call of a LINQ method that gives a sequence.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a call; otherwise, <see langword="false"/>.</returns>
    public static bool IsLinqChain(IOperation operation)
        => operation is IInvocationOperation Invocation && IsLinqMethod(Invocation.TargetMethod) && ChainNames.Contains(Invocation.TargetMethod.Name);

    /// <summary>
    /// Gets whether a call copies the result of a query to a collection.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <returns><see langword="true"/> if the call copies the result of a query; otherwise, <see langword="false"/>.</returns>
    public static bool IsLinqMaterialization(IInvocationOperation invocation)
        => IsLinqMethod(invocation.TargetMethod) && MaterializationNames.Contains(invocation.TargetMethod.Name);

    /// <summary>
    /// Gets whether a method creates a frozen dictionary or a frozen set.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method creates a frozen collection; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// ToFrozenDictionary with a key selector, and an element selector or not, or ToFrozenSet, with an optional comparer.
    /// </remarks>
    public static bool IsFrozenCreation(IMethodSymbol method)
        => (method.ReducedFrom ?? method).OriginalDefinition is { IsExtensionMethod: true, ContainingType: INamedTypeSymbol Type } Method &&
           ((AttributeRules.GetFullName(Type) == FrozenDictionaryName && Method.Name == ToFrozenDictionaryName && Method.Parameters.Length >= 2 && TypeRules.IsFuncType(Method.Parameters[1].Type)) ||
            (AttributeRules.GetFullName(Type) == FrozenSetName && Method.Name == ToFrozenSetName));

    /// <summary>
    /// Checks that the call of a LINQ method is supported.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The method or its overload is not supported, or the call is not written in its reduced form.</exception>
    /// <remarks>
    /// A LINQ call is written in its reduced form, &lt;&lt;source&gt;&gt;.&lt;&lt;name&gt;&gt;(&lt;&lt;arguments&gt;&gt;), with a method and an overload of the specification.
    /// </remarks>
    public static void CheckLinqCall(IInvocationOperation invocation)
    {
        IMethodSymbol Method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
        string Name = Method.Name;
        Location CallLocation = invocation.Syntax.GetLocation();

        if (!ChainNames.Contains(Name) && !QueryNames.Contains(Name) && !MaterializationNames.Contains(Name))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ method {Name} is not supported.", CallLocation);

        if (invocation.Syntax is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax MemberAccess } || SkipParentheses(MemberAccess.Expression) != GetLinqArgument(invocation, 0)?.Syntax)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ call {invocation.Syntax} is not written in its reduced form.", CallLocation);

        if (!IsSupportedOverload(Method, invocation))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The overload of the LINQ method {Name} in {invocation.Syntax} is not supported.", CallLocation);
    }

    /// <summary>
    /// Gets the value of an argument of a LINQ call.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <param name="ordinal">The position of the parameter, 0 for the source of the call.</param>
    /// <returns>The value, or <see langword="null"/> if the call doesn't give the argument.</returns>
    /// <remarks>
    /// The value of the argument of a parameter, by its ordinal in the method that is not reduced, where the source is the parameter 0, or null if it is omitted.
    /// </remarks>
    public static IOperation? GetLinqArgument(IInvocationOperation invocation, int ordinal)
        => invocation.Arguments.FirstOrDefault(p => p.Parameter?.Ordinal == ordinal) is IArgumentOperation { ArgumentKind: not ArgumentKind.DefaultValue } Argument
            ? Argument.Value
            : null;

    /// <summary>
    /// Gets the value of an argument of a LINQ call that must be present.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <param name="ordinal">The position of the parameter, 0 for the source of the call.</param>
    /// <exception cref="InvalidOperationException">The call doesn't give the argument.</exception>
    public static IOperation GetRequiredLinqArgument(IInvocationOperation invocation, int ordinal)
        => GetLinqArgument(invocation, ordinal) ?? throw new InvalidOperationException($"The LINQ call {invocation.Syntax} has no argument {ordinal}.");

    /// <summary>
    /// Gets the counterpart of the function that translates a LINQ call, the name of the method.
    /// </summary>
    /// <param name="invocation">The call.</param>
    public static Counterpart GetLinqCounterpart(IInvocationOperation invocation)
        => invocation.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax MemberAccess } ? Counterpart.Of(MemberAccess.Name) : Counterpart.Of(invocation.Syntax);

    /// <summary>
    /// Gets the suffix of the functions of the framework for the type of the integers of a LINQ call.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The suffix, or <see langword="null"/> if the type is not supported.</returns>
    /// <remarks>
    /// The suffix of the framework functions of Sum and MaxBy for the type of the elements or of the keys, Int32 or Int64, or null for another type.
    /// </remarks>
    public static string? GetLinqIntegerSuffix(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_Int32 ? "Int32" : type.SpecialType == SpecialType.System_Int64 ? "Int64" : null;

    /// <summary>
    /// Gets the number of parameters of the overload of <c>Aggregate</c> that a query calls, including its source.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <remarks>
    /// The number of parameters of an overload of Aggregate, the source included: 2 without a seed, 3 with a seed, and 4 with a result selector.
    /// </remarks>
    public static int GetAggregateParameterCount(IInvocationOperation query)
        => (query.TargetMethod.ReducedFrom ?? query.TargetMethod).Parameters.Length;

    /// <summary>
    /// Gets whether a comparer is equivalent to the default one.
    /// </summary>
    /// <param name="comparer">The comparer, or <see langword="null"/> if there is none.</param>
    /// <returns><see langword="true"/> if the comparer is absent, <see langword="null"/> or an ordinal string comparer; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// An omitted optional comparer, or null, selects the default comparer. StringComparer.Ordinal compares strings as their == operator, which is ordinal, so it
    /// is the default comparer of a query on strings.
    /// </remarks>
    public static bool IsDefaultComparer(IOperation? comparer)
        => comparer is null || (comparer.ConstantValue.HasValue && comparer.ConstantValue.Value is null) || IsOrdinalStringComparer(comparer);

    /// <summary>
    /// Gets whether an operation is the argument of a LINQ call that gives an ordinal string comparer, which the translation ignores.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such an argument; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The comparer argument of a LINQ query that selects the default comparer, which the translation doesn't write, and which therefore reads no state.
    /// </remarks>
    public static bool IsIgnoredComparerArgument(IOperation operation)
        => operation is IArgumentOperation { Parent: IInvocationOperation Invocation, Parameter.Ordinal: > 0 } Argument &&
           IsLinqMethod(Invocation.TargetMethod) &&
           Argument.Parameter.Type is INamedTypeSymbol { Name: "IEqualityComparer" } &&
           IsOrdinalStringComparer(Argument.Value);

    /// <summary>
    /// Gets the lambdas of a chain of LINQ calls.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <remarks>
    /// The lambdas given to a LINQ call, to the chains of its source, and to the chains of its arguments.
    /// </remarks>
    public static IEnumerable<IAnonymousFunctionOperation> GetLinqLambdas(IInvocationOperation invocation)
    {
        foreach (IArgumentOperation Argument in invocation.Arguments)
        {
            IOperation Value = OperationRules.StripImplicitConversion(Argument.Value);

            if (Value is IDelegateCreationOperation { Target: IAnonymousFunctionOperation Lambda })
                yield return Lambda;
            else if (Value is IInvocationOperation Chain && IsLinqChain(Chain))
                foreach (IAnonymousFunctionOperation Nested in GetLinqLambdas(Chain))
                    yield return Nested;
        }
    }

    /// <summary>
    /// Gets the sources that a chain of LINQ calls enumerates: its first source and the arguments of <c>Concat</c>, through the nested chains.
    /// </summary>
    /// <param name="chain">The chain.</param>
    public static IEnumerable<IOperation> GetChainSources(IInvocationOperation chain)
    {
        foreach (int Ordinal in chain.TargetMethod.Name == "Concat" ? new[] { 0, 1 } : [0])
        {
            IOperation Source = OperationRules.StripImplicitConversion(GetRequiredLinqArgument(chain, Ordinal));

            if (Source is IInvocationOperation Nested && IsLinqChain(Nested))
                foreach (IOperation NestedSource in GetChainSources(Nested))
                    yield return NestedSource;
            else
                yield return Source;
        }
    }

    /// <summary>
    /// Gets whether a syntax node is a lambda given to a LINQ call.
    /// </summary>
    /// <param name="node">The syntax node.</param>
    /// <param name="model">The semantic model of the syntax tree of the node.</param>
    /// <returns><see langword="true"/> if the node is a lambda given to a LINQ call; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A lambda given to a LINQ call is translated with the call, and can throw: its body is analyzed with the body that contains it.
    /// </remarks>
    public static bool IsLinqLambda(SyntaxNode node, SemanticModel model)
        => node is AnonymousFunctionExpressionSyntax &&
           model.GetOperation(node) is IAnonymousFunctionOperation { Parent: IDelegateCreationOperation { Parent: IArgumentOperation { Parent: IInvocationOperation Invocation } } } &&
           IsLinqMethod(Invocation.TargetMethod);

    // The operations of an expression skip its parentheses.
    private static ExpressionSyntax SkipParentheses(ExpressionSyntax expression)
        => expression is ParenthesizedExpressionSyntax Parenthesized ? SkipParentheses(Parenthesized.Expression) : expression;

    // The overloads whose lambda takes the index of the element, that take a comparer other than the default one, or a default value, are not supported. The
    // comparer of Contains on a span can only be omitted, as C# does when the element type doesn't implement IEquatable.
    private static bool IsSupportedOverload(IMethodSymbol method, IInvocationOperation invocation)
    {
        ImmutableArray<IParameterSymbol> ParameterList = method.Parameters;
        bool HasFunction = HasElementFunction(ParameterList);

        return method.Name switch
        {
            "Select" or "Where" or "All" => HasFunction,
            "Append" or "Concat" => ParameterList.Length == 2,
            "Contains" or "SequenceEqual" => ParameterList.Length == 2 || (ParameterList.Length == 3 && HasSupportedComparer(method, invocation)),
            "Skip" or "Take" => ParameterList.Length == 2 && ParameterList[1].Type.SpecialType == SpecialType.System_Int32,
            "Any" or "Count" or "First" or "FirstOrDefault" => ParameterList.Length == 1 || HasFunction,
            "Sum" or "MaxBy" => HasIntegerValues(method, invocation, HasFunction),
            "Aggregate" => ParameterList.Length >= 2,
            _ => ParameterList.Length == 1,
        };
    }

    // Whether the only argument of a method, after the sequence, is a function of one parameter.
    private static bool HasElementFunction(ImmutableArray<IParameterSymbol> parameterList)
        => parameterList.Length == 2 && TypeRules.IsFuncType(parameterList[1].Type) && ((INamedTypeSymbol)parameterList[1].Type).TypeArguments.Length == 2;

    // Whether Sum or MaxBy applies to integers.
    private static bool HasIntegerValues(IMethodSymbol method, IInvocationOperation invocation, bool hasFunction)
        => method.Name == "Sum"
            ? (method.Parameters.Length == 1 || hasFunction) && GetLinqIntegerSuffix(invocation.TargetMethod.ReturnType) is not null
            : hasFunction && GetLinqIntegerSuffix(invocation.TargetMethod.TypeArguments[1]) is not null;

    // Whether the comparer of Contains or SequenceEqual is the default one.
    private static bool HasSupportedComparer(IMethodSymbol method, IInvocationOperation invocation)
        => method.Name == "SequenceEqual" ? IsDefaultComparer(GetLinqArgument(invocation, 2)) : IsSpanContains(method) && GetLinqArgument(invocation, 2) is null;

    // StringComparer.Ordinal, converted to IEqualityComparer<string?>.
    private static bool IsOrdinalStringComparer(IOperation comparer)
        => (comparer is IConversionOperation { IsImplicit: true } Conversion ? Conversion.Operand : comparer) is IPropertyReferenceOperation { Property: { IsStatic: true, Name: "Ordinal", ContainingType: { Name: "StringComparer", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } } };
}
