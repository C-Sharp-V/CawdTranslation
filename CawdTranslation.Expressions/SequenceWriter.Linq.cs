namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the sources and the queries of LINQ calls to Dafny expressions on sequences (see the LINQ section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="readOnlyMethods">Decides which methods cannot change the collections that they read.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed partial class SequenceWriter(FrameworkDescription framework, SourceCompilations sources, DafnyNames names, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, DefaultValues defaults, EqualityWriter equalities, TranslationState state, ReadOnlyMethodRules readOnlyMethods, IValueWriter valueWriter)
{
    /// <summary>
    /// The name of the function of the framework that gives the elements of a collection.
    /// </summary>
    public const string ElementsName = "Elements";

    // The quantifiers of the queries can have no trigger, when their sequence contains a lambda, which Dafny reports as a warning.
    private const string QuantifierAttribute = "{:nowarn}";

    /// <summary>
    /// Writes the sequence of a source: <c>&lt;&lt;source&gt;&gt;[..]</c> for an array, <c>&lt;&lt;source&gt;&gt;.Elements()</c> for a framework collection,
    /// and the sequence of a chain.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="source">The source.</param>
    /// <param name="counterpart">The counterpart of <c>[..]</c> and <c>.Elements()</c>.</param>
    /// <returns><see langword="true"/> if the expression is a source; otherwise, <see langword="false"/>.</returns>
    public bool TryWriteSequence(DafnyWriter writer, IOperation source, Counterpart counterpart)
    {
        IOperation Source = analysis.StripSequenceNullCheck(ProofRules.ResolveSequence(source));

        if (ProofRules.IsSequence(Source))
        {
            WriteHelperSequence(writer, Source);
            return true;
        }

        if (Source is IInvocationOperation Invocation && LinqRules.IsLinqChain(Invocation))
        {
            LinqRules.CheckLinqCall(Invocation);
            writer.Append(analysis.IsStatefulLinqCall(Invocation) ? WriteStatefulLinqCall(Invocation) : TranslateChain(Invocation));
            return true;
        }

        if (Source is IParameterReferenceOperation Reference && analysis.IsSequenceParameter(Reference.Parameter))
        {
            WriteSequenceParameter(writer, Reference);
            return true;
        }

        ITypeSymbol Type = OperationRules.GetDeclaredType(Source);

        if (Type is IArrayTypeSymbol { Rank: 1 })
        {
            writer.WriteText(IsBoundingArrays ? "ArrayElements(" : string.Empty, counterpart);
            valueWriter.WriteValue(writer, Source);
            writer.WriteText(IsBoundingArrays ? ")" : "[..]", counterpart);
            return true;
        }

        if (IsFrameworkCollection(Type))
        {
            valueWriter.WriteValue(writer, Source);
            writer.WriteText($".{ElementsName}()", counterpart);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Writes the result of a LINQ query.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="query">The call of the query.</param>
    /// <exception cref="UnsupportedException">The query is not supported.</exception>
    /// <remarks>
    /// The translation of a query, an expression of the type of its result.
    /// </remarks>
    public void WriteLinqQuery(DafnyWriter writer, IInvocationOperation query)
    {
        if (analysis.IsStatefulLinqCall(query))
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
                ValueText.WriteLinqSum(writer, query, Source, NameCounterpart);
                break;
            case ("Sum", true):
                {
                    DafnyWriter Selected = new();

                    ValueText.WriteParts(Selected, NameCounterpart, "LinqSelect(", Source, ", ", Argument, ")");
                    ValueText.WriteLinqSum(writer, query, Selected, NameCounterpart);
                    break;
                }

            case ("MaxBy", true):
                WriteLinqMaxBy(writer, query, Source, Argument, NameCounterpart);
                break;
            case ("Aggregate", true):
                WriteLinqAggregate(writer, query, Source, Argument, NameCounterpart);
                break;
            case ("Any", false):
                ValueText.WriteParts(writer, NameCounterpart, "(|", Source, "| > 0)");
                break;
            case ("Any", true):
            case ("All", true):
                {
                    string Bound = state.CreateBoundVariable();

                    GetIndexedForm(query, LinqRules.GetRequiredLinqArgument(query, 0), out DafnyWriter Element, out DafnyWriter? Lower, out DafnyWriter Upper);
                    ValueText.WriteParts(writer, NameCounterpart, query.TargetMethod.Name == "Any" ? "(exists " : "(forall ", Bound, $" {QuantifierAttribute} | ", Lower ?? Text("0", NameCounterpart), $" <= {Bound} < ", Upper, " :: ", Argument, "(", Element, $"[{Bound}]))");
                    break;
                }

            case ("Count", false):
                ValueText.WriteParts(writer, NameCounterpart, "(|", Source, "| as int32)");
                break;
            case ("Count", true):
                ValueText.WriteParts(writer, NameCounterpart, "(|LinqWhere(", Source, ", ", Argument, ")| as int32)");
                break;
            case ("Contains", true):
                {
                    string Bound = state.CreateBoundVariable();

                    GetIndexedForm(query, LinqRules.GetRequiredLinqArgument(query, 0), out DafnyWriter Element, out DafnyWriter? Lower, out DafnyWriter Upper);
                    ValueText.WriteParts(writer, NameCounterpart, $"(exists {Bound} {QuantifierAttribute} | ", Lower ?? Text("0", NameCounterpart), $" <= {Bound} < ", Upper, " :: ");
                    equalities.WriteEquality(writer, GetLinqElementType(query), p => ValueText.WriteParts(p, NameCounterpart, Element, $"[{Bound}]"), p => p.Append(Argument), NameCounterpart, QueryLocation);
                    writer.Write(")", NameCounterpart);
                    break;
                }

            case ("First", false):
                ValueText.WriteParts(writer, NameCounterpart, Source, "[0]");
                break;
            case ("First", true):
                ValueText.WriteParts(writer, NameCounterpart, "LinqWhere(", Source, ", ", Argument, ")[0]");
                break;
            case ("FirstOrDefault", _):
                {
                    DafnyWriter Matching = new();

                    if (HasArgument)
                        ValueText.WriteParts(Matching, NameCounterpart, "LinqWhere(", Source, ", ", Argument, ")");
                    else
                        Matching.Append(Source);

                    ValueText.WriteParts(writer, NameCounterpart, "(if |", Matching, "| > 0 then ", Matching, "[0] else ");
                    defaults.WriteDefaultValue(writer, query.Type, query);
                    writer.Write(")", NameCounterpart);
                    break;
                }

            default:
                {
                    string Bound = state.CreateBoundVariable();

                    ValueText.WriteParts(writer, NameCounterpart, "(|", Source, "| == |", Argument, $"| && forall {Bound} {QuantifierAttribute} | 0 <= {Bound} < |", Source, "| :: ");
                    equalities.WriteEquality(writer, GetLinqElementType(query), p => ValueText.WriteParts(p, NameCounterpart, Source, $"[{Bound}]"), p => ValueText.WriteParts(p, NameCounterpart, Argument, $"[{Bound}]"), NameCounterpart, QueryLocation);
                    writer.Write(")", NameCounterpart);
                    break;
                }
        }
    }

    /// <summary>
    /// Gets whether a type is a collection of the framework, or a class that derives from one, at any depth.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is such a collection; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A collection of the framework, or a class that derives from one, at any depth, whose trait extends the trait of its framework base, so that it has the
    /// Elements function of the base.
    /// </remarks>
    public bool IsFrameworkCollection(ITypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type as INamedTypeSymbol; Current is not null; Current = Current.BaseType)
            if (framework.TryGetType(Current.OriginalDefinition, out ManifestType? DeclaredType) && DeclaredType.IsCollection)
                return true;

        return false;
    }

    /// <summary>
    /// Translates the sequence of the source of a LINQ call, once, since it is written several times.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The source is not supported.</exception>
    public DafnyWriter TranslateLinqSource(IInvocationOperation invocation)
        => TranslateLinqSequence(invocation, LinqRules.GetRequiredLinqArgument(invocation, 0));

    /// <summary>
    /// Translates an argument of a LINQ call.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <param name="ordinal">The position of the parameter.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The argument is not supported.</exception>
    public DafnyWriter TranslateLinqArgument(IInvocationOperation invocation, int ordinal)
    {
        DafnyWriter Argument = new();

        valueWriter.WriteValue(Argument, LinqRules.GetRequiredLinqArgument(invocation, ordinal));
        return Argument;
    }

    // The elements of a value, written as those of the value. An old value is written with its operator, and the parts of a text by the writer of the helpers.
    private void WriteHelperSequence(DafnyWriter writer, IOperation sequence)
    {
        if (sequence is not IPropertyReferenceOperation { Instance: IOperation Instance })
            valueWriter.WriteValue(writer, sequence);
        else if (!TryWriteSequence(writer, Instance, Counterpart.Of(sequence.Syntax)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The elements of {Instance.Syntax} are not supported: it is not a span, an array, a framework collection or a LINQ chain.", sequence.Syntax.GetLocation());
    }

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
                ValueText.WriteParts(Result, NameCounterpart, "LinqSelect(", Source, ", ", TranslateLinqArgument(chain, 1), ")");
                break;
            case "Where":
                ValueText.WriteParts(Result, NameCounterpart, "LinqWhere(", Source, ", ", TranslateLinqArgument(chain, 1), ")");
                break;
            case "Append":
                ValueText.WriteParts(Result, NameCounterpart, "(", Source, " + [", TranslateLinqArgument(chain, 1), "])");
                break;
            case "Concat":
                ValueText.WriteParts(Result, NameCounterpart, "(", Source, " + ", TranslateLinqSequence(chain, LinqRules.GetRequiredLinqArgument(chain, 1)), ")");
                break;
            case "Skip":
                ValueText.WriteParts(Result, NameCounterpart, Source, "[LinqClamp(", TranslateLinqArgument(chain, 1), ", |", Source, "|)..]");
                break;
            case "Take":
                ValueText.WriteParts(Result, NameCounterpart, Source, "[..LinqClamp(", TranslateLinqArgument(chain, 1), ", |", Source, "|)]");
                break;
            default:
                ValueText.WriteParts(Result, NameCounterpart, "LinqReverse(", Source, ")");
                break;
        }

        return Result;
    }

    /// <summary>
    /// Gets the indexed form of a source, whose element at an index <c>i</c> is <c>&lt;&lt;element&gt;&gt;[i]</c>: the elements of an array, <c>Take</c> and <c>Skip</c> as bounds on the indexed form of their source, and the elements of the sequence of any other source.
    /// </summary>
    /// <param name="invocation">The call of the LINQ method or of the contract helper.</param>
    /// <param name="source">The source.</param>
    /// <param name="element">The array or the sequence.</param>
    /// <param name="lower">The first index, or <see langword="null"/> if it is 0.</param>
    /// <param name="upper">The index after the last one.</param>
    /// <exception cref="UnsupportedException">The source is not supported.</exception>
    public void GetIndexedForm(IInvocationOperation invocation, IOperation source, out DafnyWriter element, out DafnyWriter? lower, out DafnyWriter upper)
    {
        IOperation Source = ProofRules.ResolveSequence(source);

        if (Source is IPropertyReferenceOperation { Instance: IOperation Instance } Property && ProofRules.IsHelper(Property.Property))
        {
            GetIndexedForm(invocation, Instance, out element, out lower, out upper);
            return;
        }

        if (Source is IInvocationOperation { TargetMethod.Name: "Take" or "Skip" } Chain && LinqRules.IsLinqChain(Chain))
        {
            LinqRules.CheckLinqCall(Chain);
            GetIndexedForm(Chain, LinqRules.GetRequiredLinqArgument(Chain, 0), out element, out DafnyWriter? SourceLower, out DafnyWriter SourceUpper);

            Counterpart ChainCounterpart = LinqRules.GetLinqCounterpart(Chain);
            DafnyWriter Bound = new();

            if (SourceLower is null)
                ValueText.WriteParts(Bound, ChainCounterpart, "LinqClamp(", TranslateLinqArgument(Chain, 1), ", ", SourceUpper, ")");
            else
                ValueText.WriteParts(Bound, ChainCounterpart, "(", SourceLower, " + LinqClamp(", TranslateLinqArgument(Chain, 1), ", ", SourceUpper, " - ", SourceLower, "))");

            (lower, upper) = Chain.TargetMethod.Name == "Take" ? (SourceLower, Bound) : (Bound, SourceUpper);
            return;
        }

        element = new();
        upper = new();
        lower = null;

        if (OperationRules.GetDeclaredType(Source) is IArrayTypeSymbol { Rank: 1 })
        {
            Counterpart ArrayCounterpart = Counterpart.Of(Source.Syntax);

            valueWriter.WriteValue(element, Source);
            ValueText.WriteParts(upper, ArrayCounterpart, element, ".Length");
            return;
        }

        element.Append(TranslateLinqSequence(invocation, source));
        ValueText.WriteParts(upper, LinqRules.GetLinqCounterpart(invocation), "|", element, "|");
    }

    /// <summary>
    /// Translates the sequence of a source of a LINQ call or of a contract helper.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <param name="source">The source.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The source is not supported.</exception>
    public DafnyWriter TranslateLinqSequence(IInvocationOperation invocation, IOperation source)
    {
        DafnyWriter Sequence = new();

        return TryWriteSequence(Sequence, source, Counterpart.Of(source.Syntax))
            ? Sequence
            : throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The source {source.Syntax} of the {(ProofRules.IsHelper(invocation.TargetMethod) ? "contract helper" : "LINQ")} call {invocation.Syntax} is not an array, a framework collection or a LINQ chain.", source.Syntax.GetLocation());
    }

    // LinqReduce(<<s>>, <<f>>) without a seed, whose precondition states that the sequence is not empty, LinqAggregate(<<s>>, <<seed>>, <<f>>) with a seed,
    // and the result selector applied to it.
    private void WriteLinqAggregate(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, DafnyWriter first, Counterpart counterpart)
    {
        int ParameterCount = LinqRules.GetAggregateParameterCount(query);

        if (ParameterCount == 2)
        {
            ValueText.WriteParts(writer, counterpart, "LinqReduce(", sequence, ", ", first, ")");
            return;
        }

        DafnyWriter Fold = new();

        ValueText.WriteParts(Fold, counterpart, "LinqAggregate(", sequence, ", ", first, ", ", TranslateLinqArgument(query, 2), ")");
        WriteAggregateResult(writer, query, Fold, counterpart);
    }

    // LinqMaxBy<<suffix>>(<<sequence>>, <<key>>), whose precondition states that the sequence is not empty, for an element type that is a value type, since
    // MaxBy throws on an empty source. For an element type that can be null, MaxBy returns null on an empty source.
    private void WriteLinqMaxBy(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, DafnyWriter key, Counterpart counterpart)
    {
        ITypeSymbol ElementType = GetLinqElementType(query);
        string Function = $"LinqMaxBy{LinqRules.GetLinqIntegerSuffix(query.TargetMethod.TypeArguments[1])}(";

        if (ElementType.IsValueType && ElementType.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T)
        {
            ValueText.WriteParts(writer, counterpart, Function, sequence, ", ", key, ")");
            return;
        }

        if (!ElementType.IsReferenceType && !ElementType.IsValueType)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The element type {ElementType.ToDisplayString()} of {query.Syntax} is not known to be a value type or a reference type.", query.Syntax.GetLocation());

        ValueText.WriteParts(writer, counterpart, "(if |", sequence, "| > 0 then ", Function, sequence, ", ", key, ") else ");
        defaults.WriteDefaultValue(writer, query.Type, query);
        writer.Write(")", counterpart);
    }

    private static ITypeSymbol GetLinqElementType(IInvocationOperation query)
        => query.TargetMethod.TypeArguments.FirstOrDefault() ?? throw new InvalidOperationException($"The LINQ call {query.Syntax} has no element type.");

    // The fold, or the result selector applied to it.
    private void WriteAggregateResult(DafnyWriter writer, IInvocationOperation query, DafnyWriter fold, Counterpart counterpart)
    {
        if (LinqRules.GetAggregateParameterCount(query) < 4)
            writer.Append(fold);
        else
            ValueText.WriteParts(writer, counterpart, "(", TranslateLinqArgument(query, 3), ")(", fold, ")");
    }
}
