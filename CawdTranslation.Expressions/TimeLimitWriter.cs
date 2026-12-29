namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the loops that end when a stopwatch reaches a limit, with a ghost variable that bounds the number of checks before the limit is reached (see the Loops With a Time Limit section of the specification).
/// </summary>
/// <param name="rules">Finds the checks of loops.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class TimeLimitWriter(TimeLimitRules rules, DafnyNames names, CallParts parts, TranslationState state, IValueWriter valueWriter)
{
    private const string LessThanName = "op_LessThan";

    // The checks of the loops being written, with the name of the ghost variable of their loop.
    private readonly Dictionary<SyntaxNode, (TimeLimitCheck Check, string Counter)> CheckTable = [];

    /// <summary>
    /// Writes the declaration of the ghost variable of a loop that has elapsed checks, before the loop, <c>ghost var lc_&lt;&lt;k&gt;&gt;: nat := *;</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="loop">The loop.</param>
    /// <param name="condition">The condition of the loop, or <see langword="null"/> if there is none.</param>
    /// <param name="body">The statements of the body of the loop.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <returns>The name of the variable, or an empty string if the loop has no elapsed check.</returns>
    public string WriteCounter(BodyContext context, StatementSyntax loop, ExpressionSyntax? condition, List<StatementSyntax> body, Counterpart counterpart)
    {
        List<TimeLimitCheck> CheckList = rules.FindChecks(loop, condition, body);

        if (CheckList.Count == 0)
            return string.Empty;

        string Counter = context.CreateLimitCounter();

        foreach (TimeLimitCheck Check in CheckList)
            CheckTable[Check.Syntax] = (Check, Counter);

        context.Writer.WriteText($"ghost var {Counter}: nat := *;", counterpart);
        context.Writer.WriteLine();
        return Counter;
    }

    /// <summary>
    /// Writes the clause that proves the end of a loop that has elapsed checks, <c>decreases lc_&lt;&lt;k&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="counter">The name of the ghost variable, or an empty string if the loop has no elapsed check.</param>
    /// <param name="condition">The translated condition of the loop, or <see langword="null"/> if there is none.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <remarks>
    /// When a check is in the condition, the clause is <c>decreases if &lt;&lt;condition&gt;&gt; then lc_&lt;&lt;k&gt;&gt; + 1 else 0</c>: Dafny checks that the value decreases also in the last iteration, where the
    /// limit is reached and the variable doesn't change.
    /// </remarks>
    public void WriteDecreases(DafnyWriter writer, string counter, DafnyWriter? condition, Counterpart counterpart)
    {
        if (counter.Length == 0)
            return;

        writer.Indent();

        if (condition is not null && CheckTable.Values.Any(p => p.Counter == counter && p.Check.IsInCondition))
        {
            writer.WriteText("decreases if ", counterpart);
            writer.Append(condition);
            writer.WriteText($" then {counter} + 1 else 0", counterpart);
        }
        else
        {
            writer.WriteText($"decreases {counter}", counterpart);
        }

        writer.WriteLine();
        writer.Unindent();
    }

    /// <summary>
    /// Forgets the elapsed checks of a loop, after the loop.
    /// </summary>
    /// <param name="counter">The name of the ghost variable, or an empty string if the loop has no elapsed check.</param>
    public void Close(string counter)
    {
        foreach (SyntaxNode Syntax in CheckTable.Where(p => p.Value.Counter == counter).Select(p => p.Key).ToList())
            _ = CheckTable.Remove(Syntax);
    }

    /// <summary>
    /// Writes the value of an expression and, if it is an elapsed check of a loop, the statement that follows its evaluation.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The expression.</param>
    /// <param name="writeValue">Writes the value.</param>
    /// <exception cref="UnsupportedException">The limit is not supported.</exception>
    /// <remarks>
    /// if !&lt;&lt;value&gt;&gt; { assert &lt;&lt;limit&gt;&gt; &lt; MaxValue; assume {:axiom} lc_&lt;&lt;k&gt;&gt; &gt; 0; lc_&lt;&lt;k&gt;&gt; := lc_&lt;&lt;k&gt;&gt; - 1; }, without ! if the value is true when the limit is not reached.
    /// </remarks>
    public void WriteCheckedValue(DafnyWriter writer, IOperation operation, Action<DafnyWriter> writeValue)
    {
        if (!CheckTable.TryGetValue(operation.Syntax, out (TimeLimitCheck Check, string Counter) Entry) || state.CurrentBody is not BodyContext Context)
        {
            writeValue(writer);
            return;
        }

        DafnyWriter Main = Context.Writer;
        DafnyWriter Value = new();
        Counterpart CheckCounterpart = Counterpart.Of(operation.Syntax);

        writeValue(Value);
        writer.Append(Value);

        Main.WriteText(Entry.Check.IsReachedWhenTrue ? "if !" : "if ", CheckCounterpart);
        Main.Append(Value);
        Main.WriteLine();
        Main.Write("{", CheckCounterpart);
        Main.WriteLine();
        Main.Indent();
        WriteFiniteLimit(Context, Entry.Check.Limit);
        Main.WriteText($"assume {{:axiom}} {Entry.Counter} > 0;", CheckCounterpart);
        Main.WriteLine();
        Main.WriteText($"{Entry.Counter} := {Entry.Counter} - 1;", CheckCounterpart);
        Main.WriteLine();
        Main.Unindent();
        Main.Write("}", CheckCounterpart);
        Main.WriteLine();
    }

    // assert <<limit>> < MaxValue;, where the limit is written again: it reads nothing that can change.
    private void WriteFiniteLimit(BodyContext context, IOperation limit)
    {
        DafnyWriter Main = context.Writer;
        Counterpart LimitCounterpart = Counterpart.Of(limit.Syntax);
        Location LimitLocation = limit.Syntax.GetLocation();
        IFieldSymbol MaxValue = rules.GetMaxValue(limit.Type) ?? throw new InvalidOperationException($"The type of the limit {limit.Syntax} has no maximum value.");
        IMethodSymbol LessThan = MaxValue.ContainingType.GetMembers(LessThanName).OfType<IMethodSymbol>().First();
        bool WasHoistingReads = context.IsHoistingReads;

        void WriteMaxValue(DafnyWriter p)
        {
            parts.WriteStaticPrefix(p, MaxValue.ContainingType, LimitCounterpart, LimitLocation);
            p.WriteText($"{names.GetFieldName(MaxValue)}()", LimitCounterpart);
        }

        context.IsHoistingReads = false;

        try
        {
            DafnyWriter Condition = new();

            parts.WriteStaticFunctionCall(Condition, MaxValue.ContainingType, LessThan, [p => valueWriter.WriteValue(p, limit), WriteMaxValue], LimitCounterpart, LimitLocation);
            Main.WriteText("assert ", LimitCounterpart);
            Main.Append(Condition);
            Main.Write(";", LimitCounterpart);
            Main.WriteLine();
        }
        finally
        {
            context.IsHoistingReads = WasHoistingReads;
        }
    }
}
