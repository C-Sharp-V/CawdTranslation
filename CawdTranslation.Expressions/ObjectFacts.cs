namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Globalization;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes, in the body of a member, what the proof of the contract helpers <c>IsUnmodified</c> and <c>ModifiesOnly</c> needs.
/// </summary>
/// <param name="contracts">Writes the conditions of contracts.</param>
/// <param name="rules">Finds the methods that change only their receiver.</param>
/// <param name="context">The context of the body.</param>
internal sealed class ObjectFacts(ContractWriter contracts, ReceiverChangeRules rules, BodyContext context) : IObjectFacts
{
    private int CallCount;

    /// <inheritdoc cref="IObjectFacts.WriteLoopClauses"/>
    public void WriteLoopClauses()
        => contracts.WriteLoopFrameClauses(context.Writer, context.Method);

    /// <inheritdoc cref="IObjectFacts.WriteCallFacts"/>
    /// <remarks>
    /// ghost var fr_&lt;&lt;n&gt;&gt; := &lt;&lt;receiver&gt;&gt;; label fl_&lt;&lt;n&gt;&gt;: {}, then the call, then
    /// assume {:axiom} forall o: object | old@fl_&lt;&lt;n&gt;&gt;(allocated(o)) &amp;&amp; o != fr_&lt;&lt;n&gt;&gt; :: unchanged@fl_&lt;&lt;n&gt;&gt;(o);.
    /// </remarks>
    public void WriteCallFacts(IMethodSymbol method, string call, Counterpart counterpart)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(call);

        bool IsConstructor = method.MethodKind == MethodKind.Constructor;

        if (IsConstructor ? !rules.ChangesOnlyNewObject(method) : !rules.ChangesOnlyReceiver(method))
            return;

        string Number = (++CallCount).ToString(CultureInfo.InvariantCulture);
        string Exclusion = string.Empty;

        if (!IsConstructor)
        {
            WriteLine($"ghost var fr_{Number} := {CallText.GetReceiver(call)};", counterpart);
            Exclusion = $" && o != fr_{Number}";
        }

        WriteLine($"label fl_{Number}: {{}}", counterpart);

        Action? Next = context.Writer.NextLineAction;

        context.Writer.NextLineAction = () =>
        {
            Next?.Invoke();
            WriteLine($"assume {{:axiom}} forall o: object {{:nowarn}} | old@fl_{Number}(allocated(o)){Exclusion} :: unchanged@fl_{Number}(o);", counterpart);
        };
    }

    private void WriteLine(string text, Counterpart counterpart)
    {
        context.Writer.WriteText(text, counterpart);
        context.Writer.WriteLine();
    }
}
