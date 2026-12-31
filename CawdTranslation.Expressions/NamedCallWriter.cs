namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the contract helpers on calls, <c>Succeeds</c> and <c>IsSafeCall</c> (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="sources">The compilations of the program.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="catalog">The conditions of the contract catalog.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="rules">Finds the calls whose result depends only on their arguments.</param>
/// <param name="facts">Writes the functions that name a call.</param>
/// <param name="argumentLists">Translates the arguments of calls.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class NamedCallWriter(SourceCompilations sources, ContractConditions conditions, CatalogConditions catalog, MethodAnalysis analysis, NamedCallRules rules, CallResultFacts facts, ArgumentWriter argumentLists, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes a call of <c>Succeeds</c>: the function that names the result of the call, or the value of the argument if it is not the call of an ordinary method.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="helper">The call of the helper.</param>
    /// <exception cref="UnsupportedException">The result of the call can depend on something else than its arguments.</exception>
    public void WriteSucceeds(DafnyWriter writer, IInvocationOperation helper)
    {
        IOperation Value = OperationRules.StripImplicitConversion(LinqRules.GetRequiredLinqArgument(helper, 0));

        if (Value is not IInvocationOperation Call || !analysis.IsHoistedCall(Call))
        {
            valueWriter.WriteValue(writer, Value);
            return;
        }

        CheckReason(helper, Call, rules.FindReason(Call.TargetMethod, Call.Arguments));
        WriteFunction(writer, CallResultFacts.CallResultFunction, Call.TargetMethod, Call.Arguments, helper);
    }

    /// <summary>
    /// Writes a call of <c>IsSafeCall</c>: the function that states that the call doesn't throw, or its value if the arguments are constants and the call can be run.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="helper">The call of the helper.</param>
    /// <exception cref="UnsupportedException">The argument is not a call, or whether the call throws can depend on something else than its arguments.</exception>
    public void WriteIsSafeCall(DafnyWriter writer, IInvocationOperation helper)
    {
        if (!TryGetCall(helper, out IMethodSymbol Method, out ImmutableArray<IArgumentOperation> Arguments))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The argument of {helper.Syntax} is not a call or a creation.", helper.Syntax.GetLocation());

        CheckReason(helper, helper.Arguments[0].Value, sources.IsOwnSource(Method.ContainingType) ? rules.FindReason(Method, Arguments) : NamedCallRules.FindArgumentReason(Method, Arguments));

        if (Arguments.All(p => p.Value.ConstantValue.HasValue) && SafeCalls.TryRun(Identifiers.GetMemberId(Method), GetConstants(Arguments), out bool IsSafe))
            writer.WriteText(IsSafe ? "true" : "false", LinqRules.GetLinqCounterpart(helper));
        else
            WriteFunction(writer, CallResultFacts.SafeCallFunction, Method, Arguments, helper);
    }

    /// <summary>
    /// Writes, at the beginning of a body, whether the calls named by the preconditions of the called methods throw, for the arguments that are constants.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="nodes">The code of the body.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The type of a parameter is not supported.</exception>
    public void WriteSafetyFacts(DafnyWriter writer, IEnumerable<SyntaxNode> nodes, Counterpart counterpart)
    {
        HashSet<string> FactSet = [];

        foreach (IOperation Operation in nodes.Select(sources.FindOperation).OfType<IOperation>().SelectMany(p => p.DescendantsAndSelf()))
        {
            (IMethodSymbol? Method, ImmutableArray<IArgumentOperation> Arguments) = GetCall(Operation);

            if (Method is null || !Arguments.Any(p => p.Value.ConstantValue.HasValue))
                continue;

            foreach (IInvocationOperation Helper in GetSafeCalls(Method))
            {
                if (TryGetFact(Helper, Arguments, counterpart, out string Fact) && FactSet.Add(Fact))
                {
                    writer.WriteText(Fact, counterpart);
                    writer.WriteLine();
                }
            }
        }
    }

    private static bool TryGetCall(IInvocationOperation helper, out IMethodSymbol method, out ImmutableArray<IArgumentOperation> arguments)
    {
        (IMethodSymbol? Method, arguments) = GetCall(OperationRules.StripImplicitConversion(helper.Arguments[0].Value));
        method = Method ?? helper.TargetMethod;

        return Method is not null;
    }

    private static (IMethodSymbol? Method, ImmutableArray<IArgumentOperation> Arguments) GetCall(IOperation operation)
        => operation switch
        {
            IInvocationOperation Invocation => (Invocation.TargetMethod, Invocation.Arguments),
            IObjectCreationOperation Creation => (Creation.Constructor, Creation.Arguments),
            _ => (null, []),
        };

    private static IEnumerable<object?> GetConstants(ImmutableArray<IArgumentOperation> arguments)
        => arguments.OrderBy(p => p.Parameter?.Ordinal ?? 0).Select(p => p.Value.ConstantValue.Value);

    private static void CheckReason(IInvocationOperation helper, IOperation call, string? reason)
    {
        if (reason is not null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The call {call.Syntax} is not supported in the contract helper {helper.TargetMethod.Name}: {reason}.", call.Syntax.GetLocation());
    }

    // The calls that the preconditions of a method name with the helper. The condition that is not valid is reported with its method.
    private List<IInvocationOperation> GetSafeCalls(IMethodSymbol method)
    {
        IMethodSymbol Method = sources.ToSourceSymbol(method.OriginalDefinition);

        try
        {
            IEnumerable<IOperation> OperationList = sources.IsOwnSource(Method)
                ? conditions.GetPreconditions(Method).Select(p => p.Operation)
                : catalog.GetConditions(Method).Where(p => !p.IsPostcondition).Select(p => p.Operation).OfType<IOperation>();

            return [.. OperationList.SelectMany(p => p.DescendantsAndSelf()).OfType<IInvocationOperation>().Where(p => p.TargetMethod.Name == ProofRules.IsSafeCallName && ProofRules.IsHelper(p.TargetMethod))];
        }
        catch (UnsupportedException)
        {
            return [];
        }
    }

    // The arguments of the named call are constants, or parameters of the method whose arguments are constants.
    private bool TryGetFact(IInvocationOperation helper, ImmutableArray<IArgumentOperation> arguments, Counterpart counterpart, out string fact)
    {
        List<IOperation> ValueList = [];

        fact = string.Empty;

        if (!TryGetCall(helper, out IMethodSymbol Method, out ImmutableArray<IArgumentOperation> CallArguments) || NamedCallRules.FindArgumentReason(Method, CallArguments) is not null)
            return false;

        foreach (IArgumentOperation Argument in CallArguments.OrderBy(p => p.Parameter?.Ordinal ?? 0))
        {
            IOperation Value = OperationRules.StripImplicitConversion(Argument.Value);

            if (Value is IParameterReferenceOperation Reference)
                Value = arguments.FirstOrDefault(p => p.Parameter?.Name == Reference.Parameter.Name)?.Value ?? Value;

            ValueList.Add(Value);
        }

        if (!ValueList.TrueForAll(p => p.ConstantValue.HasValue) || !SafeCalls.TryRun(Identifiers.GetMemberId(Method), ValueList.Select(p => p.ConstantValue.Value), out bool IsSafe))
            return false;

        DafnyWriter Writer = new();

        Writer.WriteText(IsSafe ? "assume {:axiom} " : "assume {:axiom} !", counterpart);
        facts.WriteFunction(Writer, CallResultFacts.SafeCallFunction, Method, CallArguments, [.. ValueList.Select(TranslateConstant)], counterpart, helper.Syntax.GetLocation());
        Writer.Write(";", counterpart);
        fact = Writer.Text;
        return true;
    }

    private string TranslateConstant(IOperation value)
    {
        DafnyWriter Text = new();

        valueWriter.WriteValue(Text, value);
        return Text.Text;
    }

    private void WriteFunction(DafnyWriter writer, string function, IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments, IInvocationOperation helper)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(helper);
        DafnyWriter Arguments = new();

        argumentLists.WriteArguments(Arguments, [.. arguments.Where(p => !ProofRules.IsInvariantCulture(p.Value))], NameCounterpart);
        facts.WriteFunction(writer, function, method, arguments, CallText.GetArguments(Arguments.Text), NameCounterpart, helper.Syntax.GetLocation());
    }
}
