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
/// Translates the invariants of loops and the calls that state why they end (see the Loop Invariants section of the specification).
/// </content>
internal sealed partial class StatementWriter
{
    // The statements of the body of a loop without its invariant calls and its decreases call, which are the first statements of a block, or the last ones for a do statement.
    private List<StatementSyntax> GetLoopStatements(StatementSyntax body, bool isDo, out List<InvocationExpressionSyntax> invariantList, out InvocationExpressionSyntax? decreases)
    {
        List<StatementSyntax> StatementList = GetStatements(body);

        invariantList = [];
        decreases = null;

        if (body is not BlockSyntax)
            return StatementList;

        SemanticModel Model = sources.GetSemanticModel(body.SyntaxTree);
        List<(InvocationExpressionSyntax Invocation, bool IsDecreases)> CallList = [];

        foreach (StatementSyntax Statement in isDo ? StatementList.AsEnumerable().Reverse() : StatementList)
        {
            if (!LoopInvariantRules.IsLoopCall(Model, Statement, out InvocationExpressionSyntax? Invocation, out bool IsDecreases))
                break;

            CallList.Add((Invocation, IsDecreases));
        }

        if (isDo)
            CallList.Reverse();

        foreach ((InvocationExpressionSyntax Invocation, bool IsDecreases) in CallList)
        {
            if (!IsDecreases)
                invariantList.Add(Invocation);
            else
                decreases = decreases is null ? Invocation : throw UnsupportedException.Create(UnsupportedCode.UnsupportedLoopTermination, $"The call {Invocation} is the second call of Loop.Decreases in the same loop.", Invocation.GetLocation());
        }

        return isDo ? [.. StatementList.SkipLast(CallList.Count)] : [.. StatementList.Skip(CallList.Count)];
    }

    // The ghost variable of the elapsed checks of a loop. A decreases call replaces them.
    private string WriteLimitCounter(BodyContext context, StatementSyntax loop, ExpressionSyntax? condition, List<StatementSyntax> body, InvocationExpressionSyntax? decreases, Counterpart loopCounterpart)
        => decreases is null ? timeLimits.WriteCounter(context, loop, condition, body, loopCounterpart) : string.Empty;

    // decreases <<value1>>, ..., <<valueN>> for a decreases call, or the clause of the elapsed checks if there are some.
    private void WriteTermination(BodyContext context, StatementSyntax loop, InvocationExpressionSyntax? decreases, string counter, DafnyWriter? condition, Counterpart loopCounterpart)
    {
        DafnyWriter Writer = context.Writer;

        if (decreases is null)
        {
            timeLimits.WriteDecreases(Writer, counter, condition, loopCounterpart);
            return;
        }

        Counterpart CallCounterpart = Counterpart.Of(decreases);
        string Separator = "decreases ";

        Writer.Indent();

        foreach (ExpressionSyntax Value in GetDecreasesValues(decreases))
        {
            DafnyWriter Text = TranslateLoopExpression(context, loop, Value, isInvariant: false);

            Writer.WriteText(Separator, CallCounterpart);
            Writer.Append(Text);
            Separator = ", ";
        }

        Writer.WriteLine();
        Writer.Unindent();
    }

    // The values in the order of the parameters, without their conversion to long.
    private List<ExpressionSyntax> GetDecreasesValues(InvocationExpressionSyntax decreases)
    {
        List<IOperation> ValueList = [];

        foreach (IArgumentOperation Argument in sources.GetOperation<IInvocationOperation>(decreases).Arguments.OrderBy(p => p.Parameter?.Ordinal))
        {
            if (Argument.ArgumentKind == ArgumentKind.ParamArray)
                ValueList.AddRange(Argument.Value is IArrayCreationOperation { Initializer: IArrayInitializerOperation Initializer } ? Initializer.ElementValues : []);
            else if (Argument.Parameter?.IsParams == true)
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedLoopTermination, $"The argument {Argument.Value.Syntax} of Loop.Decreases is an array.", Argument.Value.Syntax.GetLocation());
            else
                ValueList.Add(Argument.Value);
        }

        List<IOperation> OperandList = [.. ValueList.Select(OperationRules.StripImplicitConversion)];

        foreach (IOperation Operand in OperandList.Where(p => p.Type is null || !TypeRules.IsIntegerType(p.Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLoopTermination, $"The type of the value {Operand.Syntax} of Loop.Decreases is not an integer type.", Operand.Syntax.GetLocation());

        return [.. OperandList.Select(p => p.Syntax).OfType<ExpressionSyntax>()];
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

        Writer.Indent();
        context.Checks?.WriteLoopClauses(loopCounterpart);
        context.Facts?.WriteLoopClauses();

        if (bounds is not null)
        {
            Writer.WriteText($"invariant {bounds}", loopCounterpart);
            Writer.WriteLine();
        }

        foreach (InvocationExpressionSyntax Invariant in invariantList)
        {
            DafnyWriter Value = TranslateLoopExpression(context, loop, Invariant.ArgumentList.Arguments[0].Expression, isInvariant: true);

            Writer.Write("invariant", Counterpart.Of(Invariant));
            Writer.WriteSpace();
            Writer.Append(Value);
            Writer.WriteLine();
        }

        Writer.Unindent();
    }

    // The condition of an invariant, or a value of a decreases call, is translated as a condition of a contract. The position reads of an invariant are translated
    // with the index variables of their foreach statements.
    private DafnyWriter TranslateLoopExpression(BodyContext context, StatementSyntax loop, ExpressionSyntax conditionSyntax, bool isInvariant)
    {
        SemanticModel Model = sources.GetSemanticModel(loop.SyntaxTree);
        IOperation Condition = sources.GetOperation<IOperation>(conditionSyntax);

        state.InPlaceCondition = conditionSyntax;
        state.IsAppliedToThis = true;

        try
        {
            if (analysis.FindHoistedPart(Condition, isEffectChecked: false) is IOperation Part)
                throw UnsupportedException.Create(UnsupportedCode.ConditionNeedsHoisting, $"The {(isInvariant ? $"condition {conditionSyntax} of the loop invariant" : $"value {conditionSyntax} of Loop.Decreases")} {analysis.GetHoistedConditionText(Part)}.", conditionSyntax.GetLocation());

            CheckInvariantScope(Condition, loop, conditionSyntax, isInvariant);

            foreach (MemberAccessExpressionSyntax Read in conditionSyntax.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Where(p => isInvariant && LoopInvariantRules.IsPositionRead(Model, p)))
                state.LoopPositionTable[Read] = GetPositionText(context, Model, loop, Read);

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
    private static void CheckInvariantScope(IOperation condition, StatementSyntax loop, ExpressionSyntax conditionSyntax, bool isInvariant)
    {
        TextSpan? ForDeclarationSpan = loop is ForStatementSyntax { Declaration: VariableDeclarationSyntax ForDeclaration } ? ForDeclaration.Span : null;

        foreach (ILocalReferenceOperation Local in condition.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            foreach (SyntaxReference Reference in Local.Local.DeclaringSyntaxReferences)
            {
                SyntaxNode Declaration = Reference.GetSyntax();

                if (Declaration.SyntaxTree == loop.SyntaxTree && loop.Span.Contains(Declaration.Span) && !conditionSyntax.Span.Contains(Declaration.Span) && ForDeclarationSpan?.Contains(Declaration.Span) != true)
                    throw UnsupportedException.Create(UnsupportedCode.LoopInvariantOutOfScope, $"The {(isInvariant ? $"loop invariant {conditionSyntax}" : $"value {conditionSyntax} of Loop.Decreases")} uses the variable {Local.Local.Name}, which is declared in the loop.", Local.Syntax.GetLocation());
            }
        }
    }
}
