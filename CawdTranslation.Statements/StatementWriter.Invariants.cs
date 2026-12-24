namespace CSharpV.Cawd.Translation.Statements;

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

/// <content>
/// Translates the invariants of loops (see the Loop Invariants section of the specification).
/// </content>
internal sealed partial class StatementWriter
{
    // The statements of the body of a loop without its invariant calls, which are the first statements of a block, or the last ones for a do statement.
    private List<StatementSyntax> GetLoopStatements(StatementSyntax body, bool isDo, out List<InvocationExpressionSyntax> invariantList)
    {
        List<StatementSyntax> StatementList = GetStatements(body);

        invariantList = [];

        if (body is not BlockSyntax)
            return StatementList;

        SemanticModel Model = sources.GetSemanticModel(body.SyntaxTree);

        if (isDo)
        {
            int Start = StatementList.Count;

            while (Start > 0 && LoopInvariantRules.IsInvariantCall(Model, StatementList[Start - 1], out InvocationExpressionSyntax? Invocation))
            {
                invariantList.Insert(0, Invocation);
                Start--;
            }

            return [.. StatementList.Take(Start)];
        }

        int Count = 0;

        while (Count < StatementList.Count && LoopInvariantRules.IsInvariantCall(Model, StatementList[Count], out InvocationExpressionSyntax? Invocation))
        {
            invariantList.Add(Invocation);
            Count++;
        }

        return [.. StatementList.Skip(Count)];
    }

    // Whether the while statement of a foreach statement gets the bounds of its index variable: it has invariants, or a position read in its body refers to it.
    private bool HasPositionBounds(CommonForEachStatementSyntax statement, List<InvocationExpressionSyntax> invariantList)
    {
        if (invariantList.Count > 0)
            return true;

        SemanticModel Model = sources.GetSemanticModel(statement.SyntaxTree);

        return statement.Statement.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(p => LoopInvariantRules.IsPositionRead(Model, p) && LoopInvariantRules.FindPositionLoop(Model, p) == statement);
    }

    // invariant <<bounds>>, then invariant <<condition>> for each invariant call, in the order of the source.
    private void WriteInvariantClauses(BodyContext context, StatementSyntax loop, List<InvocationExpressionSyntax> invariantList, string? bounds, Counterpart loopCounterpart)
    {
        DafnyWriter Writer = context.Writer;
        SemanticModel Model = sources.GetSemanticModel(loop.SyntaxTree);

        Writer.Indent();
        context.Checks?.WriteLoopClauses(loopCounterpart);

        if (bounds is not null)
        {
            Writer.WriteText($"invariant {bounds}", loopCounterpart);
            Writer.WriteLine();
        }

        foreach (InvocationExpressionSyntax Invariant in invariantList)
        {
            DafnyWriter Value = TranslateInvariantCondition(context, Model, loop, Invariant.ArgumentList.Arguments[0].Expression);

            Writer.Write("invariant", Counterpart.Of(Invariant));
            Writer.WriteSpace();
            Writer.Append(Value);
            Writer.WriteLine();
        }

        Writer.Unindent();
    }

    // The condition is translated as a condition of a contract, with its position reads translated with the index variables of their foreach statements.
    private DafnyWriter TranslateInvariantCondition(BodyContext context, SemanticModel model, StatementSyntax loop, ExpressionSyntax conditionSyntax)
    {
        IOperation Condition = sources.GetOperation<IOperation>(conditionSyntax);

        state.InPlaceCondition = conditionSyntax;
        state.IsAppliedToThis = true;

        try
        {
            if (analysis.FindHoistedPart(Condition, isEffectChecked: false) is IOperation Part)
                throw UnsupportedException.Create(UnsupportedCode.ConditionNeedsHoisting, $"The condition {conditionSyntax} of the loop invariant {analysis.GetHoistedConditionText(Part)}.", conditionSyntax.GetLocation());

            CheckInvariantScope(Condition, loop, conditionSyntax);

            foreach (MemberAccessExpressionSyntax Read in conditionSyntax.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Where(p => LoopInvariantRules.IsPositionRead(model, p)))
                state.LoopPositionTable[Read] = GetPositionText(context, model, loop, Read);

            return hoister.TranslateValue(context, Condition);
        }
        finally
        {
            state.LoopPositionTable.Clear();
            state.InPlaceCondition = null;
            state.IsAppliedToThis = false;
        }
    }

    // (j_k as int32) in an invariant of the foreach statement k, and ((j_k - 1) as int32) in an invariant of a loop nested in its body, where j_k has already
    // been incremented for the current element.
    private static string GetPositionText(BodyContext context, SemanticModel model, StatementSyntax loop, MemberAccessExpressionSyntax read)
    {
        if (LoopInvariantRules.FindPositionLoop(model, read) is not CommonForEachStatementSyntax Enclosing || !context.ForeachNumberTable.TryGetValue(Enclosing, out int Number))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLoopPositionReceiver, $"The loop position {read} is not read on the collection of an enclosing foreach statement, written as a name or a chain of member accesses.", read.GetLocation());

        string Index = $"j_{Number.ToString(CultureInfo.InvariantCulture)}";

        return Enclosing == loop ? $"({Index} as int32)" : $"(({Index} - 1) as int32)";
    }

    // The local variables of the condition must be in scope at the head of the translated while statement: declared outside the loop, or in the initializers
    // of a for statement. The lambdas of the condition can declare their own.
    private static void CheckInvariantScope(IOperation condition, StatementSyntax loop, ExpressionSyntax conditionSyntax)
    {
        TextSpan? ForDeclarationSpan = loop is ForStatementSyntax { Declaration: VariableDeclarationSyntax ForDeclaration } ? ForDeclaration.Span : null;

        foreach (ILocalReferenceOperation Local in condition.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            foreach (SyntaxReference Reference in Local.Local.DeclaringSyntaxReferences)
            {
                SyntaxNode Declaration = Reference.GetSyntax();

                if (Declaration.SyntaxTree == loop.SyntaxTree && loop.Span.Contains(Declaration.Span) && !conditionSyntax.Span.Contains(Declaration.Span) && ForDeclarationSpan?.Contains(Declaration.Span) != true)
                    throw UnsupportedException.Create(UnsupportedCode.LoopInvariantOutOfScope, $"The loop invariant {conditionSyntax} uses the variable {Local.Local.Name}, which is declared in the loop.", Local.Syntax.GetLocation());
            }
        }
    }
}
