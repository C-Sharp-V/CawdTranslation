namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Writes the functions that name a call by its method and its arguments, for the contract helpers <c>Succeeds</c> and <c>IsSafeCall</c>, and what the result of a call says about them (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="types">Writes the types.</param>
/// <param name="rules">Finds the calls whose result depends only on their arguments.</param>
internal sealed class CallResultFacts(TypeWriter types, NamedCallRules rules)
{
    /// <summary>
    /// The name of the function that names the result of a call.
    /// </summary>
    public const string CallResultFunction = "CallResult";

    /// <summary>
    /// The name of the function that states that a call doesn't throw.
    /// </summary>
    public const string SafeCallFunction = "IsSafeCall";

    /// <summary>
    /// Gets whether the result of a call is that of a function that a condition can name.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="method">The called method.</param>
    /// <returns><see langword="true"/> if the result of the call has a name; otherwise, <see langword="false"/>.</returns>
    public bool HasFact(IOperation call, IMethodSymbol method)
        => call is IInvocationOperation Invocation && call.Parent is not IExpressionStatementOperation && rules.IsNamed(method) && rules.FindReason(Invocation.TargetMethod, Invocation.Arguments) is null;

    /// <summary>
    /// Writes, after a call, that its result is that of the function: <c>assume {:axiom} &lt;&lt;result&gt;&gt; == CallResult&lt;&lt;&lt;types&gt;&gt;&gt;(&lt;&lt;number&gt;&gt;, &lt;&lt;arguments&gt;&gt;);</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="call">The call.</param>
    /// <param name="method">The called method.</param>
    /// <param name="text">The text of the translated call.</param>
    /// <param name="result">The variable that holds the result.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The type of a parameter is not supported.</exception>
    public void WriteFact(DafnyWriter writer, IOperation call, IMethodSymbol method, string text, string result, Counterpart counterpart)
    {
        if (!HasFact(call, method))
            return;

        IInvocationOperation Invocation = (IInvocationOperation)call;

        // The translated call has the arguments in the order of the parameters, without those of the out parameters.
        List<string> TextList = CallText.GetArguments(text);
        IEnumerable<IArgumentOperation> ValueArguments = Invocation.Arguments.Where(p => p.Parameter?.RefKind != RefKind.Out).OrderBy(p => p.Parameter?.Ordinal ?? 0);
        List<string> ValueList = [.. ValueArguments.Zip(TextList).Where(p => !ProofRules.IsInvariantCulture(p.First.Value)).Select(p => p.Second)];

        writer.WriteText($"assume {{:axiom}} {result} == ", counterpart);
        WriteFunction(writer, CallResultFunction, Invocation.TargetMethod, Invocation.Arguments, ValueList, counterpart, call.Syntax.GetLocation());
        writer.Write(";", counterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes a function that names a call: <c>&lt;&lt;function&gt;&gt;&lt;(&lt;&lt;types&gt;&gt;)&gt;(&lt;&lt;number&gt;&gt;, (&lt;&lt;arguments&gt;&gt;))</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="function">The name of the function.</param>
    /// <param name="method">The called method or constructor.</param>
    /// <param name="arguments">The arguments. The invariant culture is left out, since its value never changes.</param>
    /// <param name="textList">The translated arguments, in the order of the parameters, without those that are left out.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type of a parameter is not supported.</exception>
    public void WriteFunction(DafnyWriter writer, string function, IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments, List<string> textList, Counterpart counterpart, Location location)
    {
        HashSet<int> CultureSet = [.. arguments.Where(p => ProofRules.IsInvariantCulture(p.Value)).Select(p => p.Parameter?.Ordinal ?? 0)];
        bool IsFirst = true;

        writer.WriteText($"{function}<(", counterpart);

        foreach (IParameterSymbol Parameter in method.Parameters.Where(p => p.RefKind != RefKind.Out && !CultureSet.Contains(p.Ordinal)))
        {
            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            types.WriteType(writer, Parameter.Type, counterpart, location);
            IsFirst = false;
        }

        writer.WriteText($")>({GetNumber(method)}, ({string.Join(", ", textList)}))", counterpart);
    }

    // The number of a method is the beginning of the hash of its documentation comment ID, as for the names of identifiers.
    private static string GetNumber(IMethodSymbol method)
        => $"0x{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Identifiers.GetMemberId(method.OriginalDefinition))).AsSpan(0, 8))}";
}
