namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates LINQ calls to Dafny expressions on sequences: chains, queries and materializations (see the LINQ section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string EnumerableName = "System.Linq.Enumerable";
    private const string ImmutableArrayExtensionsName = "System.Linq.ImmutableArrayExtensions";
    private const string ImmutableArrayName = "System.Collections.Immutable.ImmutableArray";
    private const string ToImmutableArrayName = "ToImmutableArray";

    // The quantifiers of the queries can have no trigger, when their sequence contains a lambda, which Dafny reports as a warning.
    private const string QuantifierAttribute = "{:nowarn}";

    private static readonly ImmutableArray<string> ChainNames = ["Select", "Where", "Append", "Concat", "Skip", "Take", "Reverse"];
    private static readonly ImmutableArray<string> QueryNames = ["Any", "All", "Count", "Contains", "First", "FirstOrDefault", "SequenceEqual", "Sum", "MaxBy", "Aggregate"];
    private static readonly ImmutableArray<string> MaterializationNames = ["ToArray", "ToList", ToImmutableArrayName];

    private static bool IsLinqMethod(IMethodSymbol method)
        => (method.ReducedFrom ?? method) is { IsExtensionMethod: true, ContainingType: INamedTypeSymbol Type } Method &&
           (AttributeRules.GetFullName(Type) is EnumerableName or ImmutableArrayExtensionsName || (AttributeRules.GetFullName(Type) == ImmutableArrayName && Method.Name == ToImmutableArrayName));

    private static bool IsLinqChain(IOperation operation)
        => operation is IInvocationOperation Invocation && IsLinqMethod(Invocation.TargetMethod) && ChainNames.Contains(Invocation.TargetMethod.Name);

    private static bool IsLinqMaterialization(IInvocationOperation invocation)
        => IsLinqMethod(invocation.TargetMethod) && MaterializationNames.Contains(invocation.TargetMethod.Name);

    // A query or a materialization, written where a value is expected. A chain is translated only as the source of another call, a spread element or the
    // collection of a foreach statement.
    private void WriteLinqCall(DafnyWriter writer, IInvocationOperation invocation)
    {
        string Name = invocation.TargetMethod.Name;
        Location CallLocation = invocation.Syntax.GetLocation();

        CheckLinqCall(invocation);

        if (ChainNames.Contains(Name))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {invocation.Syntax} is not consumed in the expression where it is written.", CallLocation);

        if (QueryNames.Contains(Name))
        {
            WriteLinqQuery(writer, invocation);
            return;
        }

        if (invocation.Type is not IArrayTypeSymbol ArrayType)
        {
            IOperation Source = GetRequiredLinqArgument(invocation, 0);

            WriteCollection(writer, invocation, invocation.Type, [(Source, true, Counterpart.Of(Source.Syntax))], GetLinqCounterpart(invocation));
            return;
        }

        DafnyWriter Sequence = TranslateLinqSource(invocation);

        WriteArrayFromSequence(writer, invocation, ArrayType, Sequence, GetLinqCounterpart(invocation));
    }

    // A LINQ call is written in its reduced form, <<source>>.<<name>>(<<arguments>>), with a method and an overload of the specification.
    private static void CheckLinqCall(IInvocationOperation invocation)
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

    // The operations of an expression skip its parentheses.
    private static ExpressionSyntax SkipParentheses(ExpressionSyntax expression)
        => expression is ParenthesizedExpressionSyntax Parenthesized ? SkipParentheses(Parenthesized.Expression) : expression;

    // The overloads whose lambda takes the index of the element, that take a comparer other than the default one, or a default value, are not supported.
    private static bool IsSupportedOverload(IMethodSymbol method, IInvocationOperation invocation)
    {
        ImmutableArray<IParameterSymbol> ParameterList = method.Parameters;
        bool HasFunction = ParameterList.Length == 2 && TypeRules.IsFuncType(ParameterList[1].Type) && ((INamedTypeSymbol)ParameterList[1].Type).TypeArguments.Length == 2;

        return method.Name switch
        {
            "Select" or "Where" or "All" => HasFunction,
            "Append" or "Concat" or "Contains" => ParameterList.Length == 2,
            "Skip" or "Take" => ParameterList.Length == 2 && ParameterList[1].Type.SpecialType == SpecialType.System_Int32,
            "Any" or "Count" or "First" or "FirstOrDefault" => ParameterList.Length == 1 || HasFunction,
            "SequenceEqual" => ParameterList.Length == 2 || (ParameterList.Length == 3 && IsDefaultComparer(GetLinqArgument(invocation, 2))),
            "Sum" => (ParameterList.Length == 1 || HasFunction) && GetLinqIntegerSuffix(invocation.TargetMethod.ReturnType) is not null,
            "MaxBy" => HasFunction && GetLinqIntegerSuffix(invocation.TargetMethod.TypeArguments[1]) is not null,
            "Aggregate" => ParameterList.Length >= 2,
            _ => ParameterList.Length == 1,
        };
    }

    // The suffix of the framework functions of Sum and MaxBy for the type of the elements or of the keys, Int32 or Int64, or null for another type.
    private static string? GetLinqIntegerSuffix(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_Int32 ? "Int32" : type.SpecialType == SpecialType.System_Int64 ? "Int64" : null;

    // An omitted optional comparer, or null, selects the default comparer. StringComparer.Ordinal compares strings as their == operator, which is ordinal, so it
    // is the default comparer of a query on strings.
    private static bool IsDefaultComparer(IOperation? comparer)
        => comparer is null || (comparer.ConstantValue.HasValue && comparer.ConstantValue.Value is null) || IsOrdinalStringComparer(comparer);

    // StringComparer.Ordinal, converted to IEqualityComparer<string?>.
    private static bool IsOrdinalStringComparer(IOperation comparer)
        => (comparer is IConversionOperation { IsImplicit: true } Conversion ? Conversion.Operand : comparer) is IPropertyReferenceOperation { Property: { IsStatic: true, Name: "Ordinal", ContainingType: { Name: "StringComparer", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } } };

    // The comparer argument of a LINQ query that selects the default comparer, which the translation doesn't write, and which therefore reads no state.
    private static bool IsIgnoredComparerArgument(IOperation operation)
        => operation is IArgumentOperation { Parent: IInvocationOperation Invocation, Parameter.Ordinal: > 0 } Argument &&
           IsLinqMethod(Invocation.TargetMethod) &&
           Argument.Parameter.Type is INamedTypeSymbol { Name: "IEqualityComparer" } &&
           IsOrdinalStringComparer(Argument.Value);

    // The value of the argument of a parameter, by its ordinal in the method that is not reduced, where the source is the parameter 0, or null if it is omitted.
    private static IOperation? GetLinqArgument(IInvocationOperation invocation, int ordinal)
        => invocation.Arguments.FirstOrDefault(p => p.Parameter?.Ordinal == ordinal) is IArgumentOperation { ArgumentKind: not ArgumentKind.DefaultValue } Argument
            ? Argument.Value
            : null;

    private static IOperation GetRequiredLinqArgument(IInvocationOperation invocation, int ordinal)
        => GetLinqArgument(invocation, ordinal) ?? throw new InvalidOperationException($"The LINQ call {invocation.Syntax} has no argument {ordinal}.");

    // The tokens of the translation of a LINQ call have the name of the method as their counterpart.
    private static Counterpart GetLinqCounterpart(IInvocationOperation invocation)
        => invocation.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax MemberAccess } ? Counterpart.Of(MemberAccess.Name) : Counterpart.Of(invocation.Syntax);

    /// <summary>
    /// Writes the sequence of a source: <c>&lt;&lt;source&gt;&gt;[..]</c> for an array, <c>&lt;&lt;source&gt;&gt;.Elements()</c> for a framework collection,
    /// and the sequence of a chain.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="source">The source.</param>
    /// <param name="counterpart">The counterpart of <c>[..]</c> and <c>.Elements()</c>.</param>
    /// <returns><see langword="true"/> if the expression is a source; otherwise, <see langword="false"/>.</returns>
    private bool TryWriteSequence(DafnyWriter writer, IOperation source, Counterpart counterpart)
    {
        IOperation Source = OperationRules.StripImplicitConversion(source);

        if (Source is IInvocationOperation Invocation && IsLinqChain(Invocation))
        {
            CheckLinqCall(Invocation);
            writer.Append(IsStatefulLinqCall(Invocation) ? WriteStatefulLinqCall(Invocation) : TranslateChain(Invocation));
            return true;
        }

        if (Source is IParameterReferenceOperation Reference && IsSequenceParameter(Reference.Parameter))
        {
            WriteSequenceParameter(writer, Reference);
            return true;
        }

        ITypeSymbol Type = OperationRules.GetDeclaredType(Source);

        if (Type is IArrayTypeSymbol { Rank: 1 })
        {
            WriteValue(writer, Source);
            writer.WriteText("[..]", counterpart);
            return true;
        }

        if (IsFrameworkCollection(Type))
        {
            WriteValue(writer, Source);
            writer.WriteText($".{ElementsName}()", counterpart);
            return true;
        }

        return false;
    }

    // A collection of the framework, or a class that derives from one, at any depth, whose trait extends the trait of its framework base, so that it has the
    // Elements function of the base.
    private bool IsFrameworkCollection(ITypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type as INamedTypeSymbol; Current is not null; Current = Current.BaseType)
            if (framework.TryGetType(Current.OriginalDefinition, out ManifestType? DeclaredType) && DeclaredType.IsCollection)
                return true;

        return false;
    }

    // The sequence of the source of a LINQ call, translated once, since it is written several times.
    private DafnyWriter TranslateLinqSource(IInvocationOperation invocation)
        => TranslateLinqSequence(invocation, GetRequiredLinqArgument(invocation, 0));

    private DafnyWriter TranslateLinqSequence(IInvocationOperation invocation, IOperation source)
    {
        DafnyWriter Sequence = new();

        return TryWriteSequence(Sequence, source, Counterpart.Of(source.Syntax))
            ? Sequence
            : throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The source {source.Syntax} of the LINQ call {invocation.Syntax} is not an array, a framework collection or a LINQ chain.", source.Syntax.GetLocation());
    }

    private DafnyWriter TranslateLinqArgument(IInvocationOperation invocation, int ordinal)
    {
        DafnyWriter Argument = new();

        WriteValue(Argument, GetRequiredLinqArgument(invocation, ordinal));
        return Argument;
    }

    private string CreateBoundVariable()
        => CurrentBody is BodyContext Context ? Context.CreateBoundVariable() : $"i_{(++FunctionBoundCount).ToString(CultureInfo.InvariantCulture)}";

    // The sequence of a chain.
    private DafnyWriter TranslateChain(IInvocationOperation chain)
    {
        Counterpart NameCounterpart = GetLinqCounterpart(chain);
        DafnyWriter Source = TranslateLinqSource(chain);
        DafnyWriter Result = new();

        switch (chain.TargetMethod.Name)
        {
            // Select and Reverse are framework functions, so that the sequence is not read in a lambda, which would need a reads clause on an array.
            case "Select":
                WriteParts(Result, NameCounterpart, "LinqSelect(", Source, ", ", TranslateLinqArgument(chain, 1), ")");
                break;
            case "Where":
                WriteParts(Result, NameCounterpart, "LinqWhere(", Source, ", ", TranslateLinqArgument(chain, 1), ")");
                break;
            case "Append":
                WriteParts(Result, NameCounterpart, "(", Source, " + [", TranslateLinqArgument(chain, 1), "])");
                break;
            case "Concat":
                WriteParts(Result, NameCounterpart, "(", Source, " + ", TranslateLinqSequence(chain, GetRequiredLinqArgument(chain, 1)), ")");
                break;
            case "Skip":
                WriteParts(Result, NameCounterpart, Source, "[LinqClamp(", TranslateLinqArgument(chain, 1), ", |", Source, "|)..]");
                break;
            case "Take":
                WriteParts(Result, NameCounterpart, Source, "[..LinqClamp(", TranslateLinqArgument(chain, 1), ", |", Source, "|)]");
                break;
            default:
                WriteParts(Result, NameCounterpart, "LinqReverse(", Source, ")");
                break;
        }

        return Result;
    }

    // The translation of a query, an expression of the type of its result.
    private void WriteLinqQuery(DafnyWriter writer, IInvocationOperation query)
    {
        if (IsStatefulLinqCall(query))
        {
            writer.Append(WriteStatefulLinqCall(query));
            return;
        }

        Counterpart NameCounterpart = GetLinqCounterpart(query);
        DafnyWriter Source = TranslateLinqSource(query);
        bool HasArgument = GetLinqArgument(query, 1) is not null;
        DafnyWriter Argument = query.TargetMethod.Name == "SequenceEqual" ? TranslateLinqSequence(query, GetRequiredLinqArgument(query, 1)) : HasArgument ? TranslateLinqArgument(query, 1) : new();
        Location QueryLocation = query.Syntax.GetLocation();

        switch (query.TargetMethod.Name, HasArgument)
        {
            case ("Sum", false):
                WriteLinqSum(writer, query, Source, NameCounterpart);
                break;
            case ("Sum", true):
                {
                    DafnyWriter Selected = new();

                    WriteParts(Selected, NameCounterpart, "LinqSelect(", Source, ", ", Argument, ")");
                    WriteLinqSum(writer, query, Selected, NameCounterpart);
                    break;
                }

            case ("MaxBy", true):
                WriteLinqMaxBy(writer, query, Source, Argument, NameCounterpart);
                break;
            case ("Aggregate", true):
                WriteLinqAggregate(writer, query, Source, Argument, NameCounterpart);
                break;
            case ("Any", false):
                WriteParts(writer, NameCounterpart, "(|", Source, "| > 0)");
                break;
            case ("Any", true):
            case ("All", true):
                {
                    string Bound = CreateBoundVariable();

                    WriteParts(writer, NameCounterpart, query.TargetMethod.Name == "Any" ? "(exists " : "(forall ", Bound, $" {QuantifierAttribute} | 0 <= {Bound} < |", Source, "| :: ", Argument, "(", Source, $"[{Bound}]))");
                    break;
                }

            case ("Count", false):
                WriteParts(writer, NameCounterpart, "(|", Source, "| as int32)");
                break;
            case ("Count", true):
                WriteParts(writer, NameCounterpart, "(|LinqWhere(", Source, ", ", Argument, ")| as int32)");
                break;
            case ("Contains", true):
                {
                    string Bound = CreateBoundVariable();

                    WriteParts(writer, NameCounterpart, $"(exists {Bound} {QuantifierAttribute} | 0 <= {Bound} < |", Source, "| :: ");
                    WriteEquality(writer, GetLinqElementType(query), p => WriteParts(p, NameCounterpart, Source, $"[{Bound}]"), p => p.Append(Argument), NameCounterpart, QueryLocation);
                    writer.Write(")", NameCounterpart);
                    break;
                }

            case ("First", false):
                WriteParts(writer, NameCounterpart, Source, "[0]");
                break;
            case ("First", true):
                WriteParts(writer, NameCounterpart, "LinqWhere(", Source, ", ", Argument, ")[0]");
                break;
            case ("FirstOrDefault", _):
                {
                    DafnyWriter Matching = new();

                    if (HasArgument)
                        WriteParts(Matching, NameCounterpart, "LinqWhere(", Source, ", ", Argument, ")");
                    else
                        Matching.Append(Source);

                    WriteParts(writer, NameCounterpart, "(if |", Matching, "| > 0 then ", Matching, "[0] else ");
                    WriteDefaultValue(writer, query.Type, query);
                    writer.Write(")", NameCounterpart);
                    break;
                }

            default:
                {
                    string Bound = CreateBoundVariable();

                    WriteParts(writer, NameCounterpart, "(|", Source, "| == |", Argument, $"| && forall {Bound} {QuantifierAttribute} | 0 <= {Bound} < |", Source, "| :: ");
                    WriteEquality(writer, GetLinqElementType(query), p => WriteParts(p, NameCounterpart, Source, $"[{Bound}]"), p => WriteParts(p, NameCounterpart, Argument, $"[{Bound}]"), NameCounterpart, QueryLocation);
                    writer.Write(")", NameCounterpart);
                    break;
                }
        }
    }

    private static ITypeSymbol GetLinqElementType(IInvocationOperation query)
        => query.TargetMethod.TypeArguments.FirstOrDefault() ?? throw new InvalidOperationException($"The LINQ call {query.Syntax} has no element type.");

    // LinqSum<<suffix>>(<<sequence>>), whose precondition states that no partial sum overflows.
    private static void WriteLinqSum(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, Counterpart counterpart)
        => WriteParts(writer, counterpart, $"LinqSum{GetLinqIntegerSuffix(query.TargetMethod.ReturnType)}(", sequence, ")");

    // LinqMaxBy<<suffix>>(<<sequence>>, <<key>>), whose precondition states that the sequence is not empty, for an element type that is a value type, since
    // MaxBy throws on an empty source. For an element type that can be null, MaxBy returns null on an empty source.
    private void WriteLinqMaxBy(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, DafnyWriter key, Counterpart counterpart)
    {
        ITypeSymbol ElementType = GetLinqElementType(query);
        string Function = $"LinqMaxBy{GetLinqIntegerSuffix(query.TargetMethod.TypeArguments[1])}(";

        if (ElementType.IsValueType && ElementType.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T)
        {
            WriteParts(writer, counterpart, Function, sequence, ", ", key, ")");
            return;
        }

        if (!ElementType.IsReferenceType && !ElementType.IsValueType)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The element type {ElementType.ToDisplayString()} of {query.Syntax} is not known to be a value type or a reference type.", query.Syntax.GetLocation());

        WriteParts(writer, counterpart, "(if |", sequence, "| > 0 then ", Function, sequence, ", ", key, ") else ");
        WriteDefaultValue(writer, query.Type, query);
        writer.Write(")", counterpart);
    }

    // The number of parameters of an overload of Aggregate, the source included: 2 without a seed, 3 with a seed, and 4 with a result selector.
    private static int GetAggregateParameterCount(IInvocationOperation query)
        => (query.TargetMethod.ReducedFrom ?? query.TargetMethod).Parameters.Length;

    // LinqReduce(<<s>>, <<f>>) without a seed, whose precondition states that the sequence is not empty, LinqAggregate(<<s>>, <<seed>>, <<f>>) with a seed,
    // and the result selector applied to it.
    private void WriteLinqAggregate(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, DafnyWriter first, Counterpart counterpart)
    {
        int ParameterCount = GetAggregateParameterCount(query);

        if (ParameterCount == 2)
        {
            WriteParts(writer, counterpart, "LinqReduce(", sequence, ", ", first, ")");
            return;
        }

        DafnyWriter Fold = new();

        WriteParts(Fold, counterpart, "LinqAggregate(", sequence, ", ", first, ", ", TranslateLinqArgument(query, 2), ")");
        WriteAggregateResult(writer, query, Fold, counterpart);
    }

    // The fold, or the result selector applied to it.
    private void WriteAggregateResult(DafnyWriter writer, IInvocationOperation query, DafnyWriter fold, Counterpart counterpart)
    {
        if (GetAggregateParameterCount(query) < 4)
            writer.Append(fold);
        else
            WriteParts(writer, counterpart, "(", TranslateLinqArgument(query, 3), ")(", fold, ")");
    }

    // Writes text and translated fragments in order, the text with the given counterpart.
    private static void WriteParts(DafnyWriter writer, Counterpart counterpart, params ReadOnlySpan<object> parts)
    {
        foreach (object Part in parts)
        {
            if (Part is DafnyWriter Fragment)
                writer.Append(Fragment);
            else
                writer.WriteText((string)Part, counterpart);
        }
    }
}
