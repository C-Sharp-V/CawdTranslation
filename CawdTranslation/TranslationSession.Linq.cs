namespace CSharpV.Cawd.Translation;

using System;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates LINQ calls to Dafny expressions on sequences: chains, queries and materializations (see the LINQ section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The quantifiers of the queries can have no trigger, when their sequence contains a lambda, which Dafny reports as a warning.
    private const string QuantifierAttribute = "{:nowarn}";

    // A query or a materialization, written where a value is expected. A chain is translated only as the source of another call, a spread element or the
    // collection of a foreach statement.
    private void WriteLinqCall(DafnyWriter writer, IInvocationOperation invocation)
    {
        string Name = invocation.TargetMethod.Name;
        Location CallLocation = invocation.Syntax.GetLocation();

        LinqRules.CheckLinqCall(invocation);

        if (LinqRules.ChainNames.Contains(Name))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {invocation.Syntax} is not consumed in the expression where it is written.", CallLocation);

        if (LinqRules.QueryNames.Contains(Name))
        {
            WriteLinqQuery(writer, invocation);
            return;
        }

        if (invocation.Type is not IArrayTypeSymbol ArrayType)
        {
            IOperation Source = LinqRules.GetRequiredLinqArgument(invocation, 0);

            WriteCollection(writer, invocation, invocation.Type, [(Source, true, Counterpart.Of(Source.Syntax))], LinqRules.GetLinqCounterpart(invocation));
            return;
        }

        DafnyWriter Sequence = TranslateLinqSource(invocation);

        WriteArrayFromSequence(writer, invocation, ArrayType, Sequence, LinqRules.GetLinqCounterpart(invocation));
    }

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

        if (Source is IInvocationOperation Invocation && LinqRules.IsLinqChain(Invocation))
        {
            LinqRules.CheckLinqCall(Invocation);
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
        => TranslateLinqSequence(invocation, LinqRules.GetRequiredLinqArgument(invocation, 0));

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

        WriteValue(Argument, LinqRules.GetRequiredLinqArgument(invocation, ordinal));
        return Argument;
    }

    private string CreateBoundVariable()
        => CurrentBody is BodyContext Context ? Context.CreateBoundVariable() : $"i_{(++FunctionBoundCount).ToString(CultureInfo.InvariantCulture)}";

    // The sequence of a chain.
    private DafnyWriter TranslateChain(IInvocationOperation chain)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(chain);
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
                WriteParts(Result, NameCounterpart, "(", Source, " + ", TranslateLinqSequence(chain, LinqRules.GetRequiredLinqArgument(chain, 1)), ")");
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

        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(query);
        DafnyWriter Source = TranslateLinqSource(query);
        bool HasArgument = LinqRules.GetLinqArgument(query, 1) is not null;
        DafnyWriter Argument = query.TargetMethod.Name == "SequenceEqual" ? TranslateLinqSequence(query, LinqRules.GetRequiredLinqArgument(query, 1)) : HasArgument ? TranslateLinqArgument(query, 1) : new();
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
        => WriteParts(writer, counterpart, $"LinqSum{LinqRules.GetLinqIntegerSuffix(query.TargetMethod.ReturnType)}(", sequence, ")");

    // LinqMaxBy<<suffix>>(<<sequence>>, <<key>>), whose precondition states that the sequence is not empty, for an element type that is a value type, since
    // MaxBy throws on an empty source. For an element type that can be null, MaxBy returns null on an empty source.
    private void WriteLinqMaxBy(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, DafnyWriter key, Counterpart counterpart)
    {
        ITypeSymbol ElementType = GetLinqElementType(query);
        string Function = $"LinqMaxBy{LinqRules.GetLinqIntegerSuffix(query.TargetMethod.TypeArguments[1])}(";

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

    // LinqReduce(<<s>>, <<f>>) without a seed, whose precondition states that the sequence is not empty, LinqAggregate(<<s>>, <<seed>>, <<f>>) with a seed,
    // and the result selector applied to it.
    private void WriteLinqAggregate(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, DafnyWriter first, Counterpart counterpart)
    {
        int ParameterCount = LinqRules.GetAggregateParameterCount(query);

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
        if (LinqRules.GetAggregateParameterCount(query) < 4)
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
