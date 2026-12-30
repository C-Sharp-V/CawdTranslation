namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates statements (see the Statements section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="types">Writes the types.</param>
/// <param name="boxed">The boxed local variables.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="tuples">Translates tuples.</param>
/// <param name="patterns">Translates patterns.</param>
/// <param name="tasks">Translates asynchronous code.</param>
/// <param name="blocks">Writes the statements of hoisted operators.</param>
/// <param name="sequences">Translates sequences and LINQ calls.</param>
/// <param name="arrays">Translates arrays, indices and ranges.</param>
/// <param name="assignments">Translates expression statements.</param>
/// <param name="timeLimits">Translates the loops with a time limit.</param>
internal sealed partial class StatementWriter(SourceCompilations sources, DafnyNames names, MemberResolver members, MethodAnalysis analysis, InvariantConditions invariants, TypeWriter types, BoxedVariables boxed, ValueHoister hoister, ConversionWriter conversions, CallParts parts, ErrorRecovery recovery, DependencyTracker dependencies, TranslationState state, TupleWriter tuples, PatternWriter patterns, TaskWriter tasks, HoistedBlockWriter blocks, SequenceWriter sequences, ArrayWriter arrays, AssignmentWriter assignments, TimeLimitWriter timeLimits)
{
    private const string CellName = "Cell";

    /// <summary>
    /// Writes a statement.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="statement">The statement.</param>
    /// <exception cref="UnsupportedException">The statement is not supported.</exception>
    public void WriteStatement(BodyContext context, StatementSyntax statement)
    {
        switch (statement)
        {
            case BlockSyntax Block:
                WriteBlock(context, Block.Statements, Counterpart.Of(Block.OpenBraceToken), Counterpart.Of(Block.CloseBraceToken));
                break;
            case EmptyStatementSyntax:
                break;
            case LocalDeclarationStatementSyntax Declaration:
                WriteLocalDeclaration(context, Declaration);
                break;
            case ExpressionStatementSyntax Expression:
                assignments.WriteExpressionStatement(context, sources.GetOperation<IExpressionStatementOperation>(Expression).Operation, Counterpart.Of(Expression.SemicolonToken));
                break;
            case ReturnStatementSyntax Return:
                WriteReturn(context, sources.GetOperation<IReturnOperation>(Return).ReturnedValue, Counterpart.Of(Return.ReturnKeyword), Counterpart.Of(Return.SemicolonToken));
                break;
            case IfStatementSyntax If:
                WriteIf(context, If);
                break;
            case WhileStatementSyntax While:
                WriteWhile(context, While);
                break;
            case DoStatementSyntax Do:
                WriteDo(context, Do);
                break;
            case ForStatementSyntax For:
                WriteFor(context, For);
                break;
            case SwitchStatementSyntax Switch:
                WriteSwitch(context, Switch);
                break;
            case BreakStatementSyntax Break:
                WriteBreak(context, Break);
                break;
            case ContinueStatementSyntax Continue:
                WriteContinue(context, Continue);
                break;
            case ThrowStatementSyntax Throw:
                blocks.WriteThrow(context, Throw.Expression, Counterpart.Of(Throw.ThrowKeyword));
                break;
            case GotoStatementSyntax { RawKind: (int)SyntaxKind.GotoCaseStatement or (int)SyntaxKind.GotoDefaultStatement }:
                throw UnsupportedException.Create(UnsupportedCode.GotoCase, $"The statement {statement} is not supported.", statement.GetLocation());
            case TryStatementSyntax Try:
                WriteTry(context, Try);
                break;
            case CommonForEachStatementSyntax Foreach:
                WriteForeach(context, Foreach);
                break;
            case UsingStatementSyntax Using:
                WriteUsing(context, Using);
                break;
            case LockStatementSyntax Lock:
                WriteLock(context, Lock);
                break;
            case LocalFunctionStatementSyntax LocalFunction:
                context.LocalFunctionList.Add(LocalFunction);
                break;
            case YieldStatementSyntax:
                throw UnsupportedException.Create(UnsupportedCode.Iterator, $"The method {context.Method.ToDisplayString()} uses yield.", statement.GetLocation());
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedStatement, $"The statement {statement.Kind()} is not supported.", statement.GetLocation());
        }
    }

    /// <summary>
    /// Writes statements, where a <see langword="using"/> declaration is a <see langword="using"/> statement whose body is the rest of the block.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="statements">The statements.</param>
    /// <remarks>
    /// A using declaration is a using statement whose body is the rest of the block.
    /// </remarks>
    public void WriteStatements(BodyContext context, IEnumerable<StatementSyntax> statements)
    {
        List<StatementSyntax> StatementList = [.. statements];

        for (int i = 0; i < StatementList.Count; i++)
        {
            if (StatementList[i] is LocalDeclarationStatementSyntax { UsingKeyword.RawKind: not 0 } Using)
            {
                List<StatementSyntax> RestList = [.. StatementList.Skip(i + 1)];
                bool IsRestWritten = false;

                // If the declaration is abandoned before its body, the rest of the block is still translated.
                recovery.RecoverStatement(context, () => WriteUsingDeclaration(context, Using, RestList, () => IsRestWritten = true));

                if (!IsRestWritten)
                    WriteStatements(context, RestList);

                return;
            }

            StatementSyntax Statement = StatementList[i];

            recovery.RecoverStatement(context, () => WriteStatement(context, Statement));
        }
    }

    /// <summary>
    /// Writes the statements of a body.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="statements">The statements of the block body, or <see langword="null"/> if the body is not a block.</param>
    /// <param name="expressionBody">The expression body, if any.</param>
    public void WriteBodyStatements(BodyContext context, IEnumerable<StatementSyntax>? statements, ArrowExpressionClauseSyntax? expressionBody)
    {
        BodyContext? Previous = state.CurrentBody;
        state.CurrentBody = context;

        try
        {
            if (statements is not null)
                WriteStatements(context, statements);
            else if (expressionBody is not null)
                WriteExpressionBody(context, expressionBody);
        }
        finally
        {
            state.CurrentBody = Previous;
        }
    }

    /// <summary>
    /// Writes the type of the cell of a boxed local variable, <c>Cell&lt;&lt;&lt;type&gt;&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type of the variable.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public void WriteCellType(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart)
    {
        writer.WriteText($"{CellName}<", counterpart);
        types.WriteType(writer, type, counterpart, Location.None);
        writer.Write(">", counterpart);
    }

    // { <<statements>> }
    private void WriteBlock(BodyContext context, IEnumerable<StatementSyntax> statements, Counterpart open, Counterpart close)
    {
        DafnyWriter Writer = context.Writer;

        Writer.Write("{", open);
        Writer.WriteLine();
        Writer.Indent();

        WriteStatements(context, statements);

        Writer.Unindent();
        Writer.Write("}", close);
        Writer.WriteLine();
    }

    // A statement that is not a block is translated as a block that contains only that statement, since Dafny requires braces after if, else and while.
    private void WriteBranch(BodyContext context, StatementSyntax statement)
    {
        if (statement is BlockSyntax Block)
            WriteBlock(context, Block.Statements, Counterpart.Of(Block.OpenBraceToken), Counterpart.Of(Block.CloseBraceToken));
        else
            WriteBlock(context, [statement], Counterpart.Of(statement.GetFirstToken()), Counterpart.Of(statement.GetLastToken()));
    }

    // if <<condition>> { <<then>> } else { <<else>> }, where an else if is an else part that contains only an if statement.
    private void WriteIf(BodyContext context, IfStatementSyntax statement)
    {
        if (GuardRules.IsNeverNullGuard(statement, sources))
            return;

        DafnyWriter Writer = context.Writer;
        DafnyWriter Condition = hoister.TranslateValue(context, sources.GetOperation<IOperation>(statement.Condition));

        Writer.Write("if", Counterpart.Of(statement.IfKeyword));
        Writer.WriteSpace();
        Writer.Append(Condition);
        Writer.WriteLine();
        WriteBranch(context, statement.Statement);

        if (statement.Else is ElseClauseSyntax Else)
        {
            Writer.Write("else", Counterpart.Of(Else.ElseKeyword));
            Writer.WriteLine();
            WriteBranch(context, Else.Statement);
        }
    }

    // { <<body>> <<end>> }, where the end is the incrementors of a for loop and the statements of the hoisted parts of the condition.
    private void WriteLoopBody(BodyContext context, List<StatementSyntax> statements, JumpTarget target, Counterpart open, Counterpart close, Action writeEnd)
    {
        DafnyWriter Writer = context.Writer;

        Writer.Write("{", open);
        Writer.WriteLine();
        Writer.Indent();
        context.Checks?.WriteThisFacts(open);
        BodyText.WriteJumpTargetBody(context, target, () => WriteStatements(context, statements));
        writeEnd();
        context.Checks?.WriteLoopCheck(close);
        Writer.Unindent();
        Writer.Write("}", close);
        Writer.WriteLine();
        context.Checks?.WriteThisFacts(close);
    }

    // while <<condition>> { <<body>> }, without a decreases clause, unless the loop has a decreases call or a time limit.
    private void WriteWhile(BodyContext context, WhileStatementSyntax statement)
    {
        DafnyWriter Writer = context.Writer;
        List<StatementSyntax> BodyList = GetLoopStatements(statement.Statement, isDo: false, out List<InvocationExpressionSyntax> InvariantList, out InvocationExpressionSyntax? Decreases);
        string Counter = WriteLimitCounter(context, statement, statement.Condition, BodyList, Decreases, Counterpart.Of(statement.WhileKeyword));
        DafnyWriter Condition = TranslateLoopCondition(context, statement.Condition, out int FirstTemporary, out bool IsHoisted);

        context.Checks?.WriteLoopCheck(Counterpart.Of(statement.WhileKeyword));
        Writer.Write("while", Counterpart.Of(statement.WhileKeyword));
        Writer.WriteSpace();
        Writer.Append(Condition);
        Writer.WriteLine();
        WriteInvariantClauses(context, statement, InvariantList, bounds: null, Counterpart.Of(statement.WhileKeyword));
        WriteTermination(context, statement, Decreases, Counter, Condition, Counterpart.Of(statement.WhileKeyword));
        WriteLoopBody(context, BodyList, new JumpTarget(JumpTargetKind.Loop, 0, IsHoisted), GetOpenCounterpart(statement.Statement), GetCloseCounterpart(statement.Statement), () =>
        {
            if (IsHoisted)
                WriteConditionAgain(context, statement.Condition, FirstTemporary);
        });
        timeLimits.Close(Counter);
    }

    // The body is translated twice: the first iteration, in the block dc_k of the block dw_k, then the body of a while loop.
    private void WriteDo(BodyContext context, DoStatementSyntax statement)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart DoCounterpart = Counterpart.Of(statement.DoKeyword);
        int Number = ++context.DoCount;
        string Suffix = Number.ToString(CultureInfo.InvariantCulture);
        List<StatementSyntax> BodyList = GetLoopStatements(statement.Statement, isDo: true, out List<InvocationExpressionSyntax> InvariantList, out InvocationExpressionSyntax? Decreases);
        string Counter = WriteLimitCounter(context, statement, statement.Condition, BodyList, Decreases, DoCounterpart);

        Writer.WriteText($"label dw_{Suffix}:", DoCounterpart);
        Writer.WriteLine();
        Writer.Write("{", DoCounterpart);
        Writer.WriteLine();
        Writer.Indent();
        Writer.WriteText($"label dc_{Suffix}:", DoCounterpart);
        Writer.WriteLine();
        BodyText.WriteJumpTargetBody(context, new JumpTarget(JumpTargetKind.FirstIteration, Number, HasHoistedCondition: false), () => WriteBlock(context, BodyList, GetOpenCounterpart(statement.Statement), GetCloseCounterpart(statement.Statement)));

        DafnyWriter Condition = TranslateLoopCondition(context, statement.Condition, out int FirstTemporary, out bool IsHoisted);

        context.Checks?.WriteLoopCheck(DoCounterpart);
        Writer.Write("while", DoCounterpart);
        Writer.WriteSpace();
        Writer.Append(Condition);
        Writer.WriteLine();
        WriteInvariantClauses(context, statement, InvariantList, bounds: null, DoCounterpart);
        WriteTermination(context, statement, Decreases, Counter, Condition, DoCounterpart);
        WriteLoopBody(context, BodyList, new JumpTarget(JumpTargetKind.Loop, 0, IsHoisted), GetOpenCounterpart(statement.Statement), GetCloseCounterpart(statement.Statement), () =>
        {
            if (IsHoisted)
                WriteConditionAgain(context, statement.Condition, FirstTemporary);
        });
        timeLimits.Close(Counter);
        Writer.Unindent();
        Writer.Write("}", DoCounterpart);
        Writer.WriteLine();
    }

    // { <<initializers>> while <<condition>> { <<body>> <<incrementors>> } }
    private void WriteFor(BodyContext context, ForStatementSyntax statement)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart ForCounterpart = Counterpart.Of(statement.ForKeyword);
        int FirstTemporary = 0;
        bool IsHoisted = false;
        List<StatementSyntax> BodyList = GetLoopStatements(statement.Statement, isDo: false, out List<InvocationExpressionSyntax> InvariantList, out InvocationExpressionSyntax? Decreases);

        Writer.Write("{", ForCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        if (statement.Declaration is VariableDeclarationSyntax Declaration)
        {
            if (Declaration.Type is RefTypeSyntax)
                throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, "A ref local is not supported.", Declaration.Type.GetLocation());

            WriteVariableDeclaration(context, Declaration, Counterpart.Of(statement.FirstSemicolonToken));
        }

        foreach (ExpressionSyntax Initializer in statement.Initializers)
            assignments.WriteExpressionStatement(context, sources.GetOperation<IOperation>(Initializer), Counterpart.Of(statement.FirstSemicolonToken));

        string Counter = WriteLimitCounter(context, statement, statement.Condition, BodyList, Decreases, ForCounterpart);
        DafnyWriter? Condition = statement.Condition is ExpressionSyntax ConditionSyntax ? TranslateLoopCondition(context, ConditionSyntax, out FirstTemporary, out IsHoisted) : null;

        context.Checks?.WriteLoopCheck(ForCounterpart);
        Writer.Write("while", ForCounterpart);
        Writer.WriteSpace();

        if (Condition is not null)
            Writer.Append(Condition);
        else
            Writer.Write("true", ForCounterpart);

        Writer.WriteLine();
        WriteInvariantClauses(context, statement, InvariantList, bounds: null, ForCounterpart);
        WriteTermination(context, statement, Decreases, Counter, Condition, ForCounterpart);
        WriteLoopBody(context, BodyList, new JumpTarget(JumpTargetKind.ForLoop, 0, IsHoisted), ForCounterpart, ForCounterpart, () =>
        {
            foreach (ExpressionSyntax Incrementor in statement.Incrementors)
                assignments.WriteExpressionStatement(context, sources.GetOperation<IOperation>(Incrementor), Counterpart.Of(statement.SecondSemicolonToken));

            if (IsHoisted && statement.Condition is ExpressionSyntax Again)
                WriteConditionAgain(context, Again, FirstTemporary);
        });
        timeLimits.Close(Counter);
        Writer.Unindent();
        Writer.Write("}", ForCounterpart);
        Writer.WriteLine();
    }

    private static List<StatementSyntax> GetStatements(StatementSyntax statement)
        => statement is BlockSyntax Block ? [.. Block.Statements] : [statement];

    // var <<#name>>: <<type>> := <<value>>; for each declarator. A local constant gives no statement.
    private void WriteLocalDeclaration(BodyContext context, LocalDeclarationStatementSyntax declaration)
    {
        if (declaration.IsConst)
            return;

        if (declaration.AwaitKeyword != default)
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, "An await using declaration is not supported.", declaration.AwaitKeyword.GetLocation());

        if (declaration.UsingKeyword != default)
            throw new InvalidOperationException("A using declaration is translated with the rest of its block.");

        if (declaration.Declaration.Type is RefTypeSyntax || declaration.Modifiers.Count > 0)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, "A ref local is not supported.", declaration.Declaration.Type.GetLocation());

        WriteVariableDeclaration(context, declaration.Declaration, Counterpart.Of(declaration.SemicolonToken));
    }

    // break; leaves a loop, break dw_k; the first iteration of a do statement, and break sw_k; a switch statement.
    private static void WriteBreak(BodyContext context, BreakStatementSyntax statement)
    {
        Counterpart BreakCounterpart = Counterpart.Of(statement);
        JumpTarget Target = context.JumpTargetStack.Peek();

        BodyText.CheckJumpOutOfFinally(context, Target, statement);

        string Suffix = Target.Number.ToString(CultureInfo.InvariantCulture);
        string Text = Target.Kind == JumpTargetKind.FirstIteration ? $"break dw_{Suffix};" :
                      Target.Kind == JumpTargetKind.Switch ? $"break sw_{Suffix};" :
                      "break;";

        context.Writer.WriteText(Text, BreakCounterpart);
        context.Writer.WriteLine();
    }

    // continue applies to the innermost loop: continue; for a loop, and break dc_k; for the first iteration of a do statement.
    private static void WriteContinue(BodyContext context, ContinueStatementSyntax statement)
    {
        JumpTarget Target = context.JumpTargetStack.First(p => p.Kind != JumpTargetKind.Switch);

        BodyText.CheckJumpOutOfFinally(context, Target, statement);

        if (Target.Kind == JumpTargetKind.ForLoop)
            throw UnsupportedException.Create(UnsupportedCode.ContinueInFor, "A continue statement applies to a for loop.", statement.GetLocation());

        if (Target.HasHoistedCondition)
            throw UnsupportedException.Create(UnsupportedCode.ContinueWithHoistedCondition, "A continue statement applies to a loop whose condition contains a hoisted expression.", statement.GetLocation());

        string Text = Target.Kind == JumpTargetKind.FirstIteration ? $"break dc_{Target.Number.ToString(CultureInfo.InvariantCulture)};" : "continue;";

        context.Checks?.WriteLoopCheck(Counterpart.Of(statement));
        context.Writer.WriteText(Text, Counterpart.Of(statement));
        context.Writer.WriteLine();
    }

    // The condition of a loop is evaluated before each iteration. The statements of its hoisted parts are written before the loop, and again at the end of the
    // loop body, with assignments instead of declarations.
    private DafnyWriter TranslateLoopCondition(BodyContext context, ExpressionSyntax condition, out int firstTemporary, out bool isHoisted)
    {
        firstTemporary = context.TemporaryCount;

        // The condition is evaluated at the head of the loop, where no statement can apply the invariants over mutable state.
        state.IsAppliedToThis = true;

        DafnyWriter Condition;

        try
        {
            Condition = hoister.TranslateValue(context, sources.GetOperation<IOperation>(condition));
        }
        finally
        {
            state.IsAppliedToThis = false;
        }

        isHoisted = context.TemporaryCount != firstTemporary;
        return Condition;
    }

    private static Counterpart GetOpenCounterpart(StatementSyntax statement)
        => Counterpart.Of(statement is BlockSyntax Block ? Block.OpenBraceToken : statement.GetFirstToken());

    private static Counterpart GetCloseCounterpart(StatementSyntax statement)
        => Counterpart.Of(statement is BlockSyntax Block ? Block.CloseBraceToken : statement.GetLastToken());

    private void WriteConditionAgain(BodyContext context, ExpressionSyntax condition, int firstTemporary)
    {
        int TemporaryCount = context.TemporaryCount;

        context.TemporaryCount = firstTemporary;
        context.IsReassigning = true;

        try
        {
            _ = hoister.TranslateValue(context, sources.GetOperation<IOperation>(condition));
        }
        finally
        {
            context.IsReassigning = false;
            context.TemporaryCount = TemporaryCount;
        }
    }

    private void WriteVariableDeclaration(BodyContext context, VariableDeclarationSyntax declaration, Counterpart semicolon)
    {
        foreach (VariableDeclaratorSyntax Declarator in declaration.Variables)
            WriteDeclarator(context, declaration, Declarator, semicolon);
    }

    // An expression body is converted to { return <<expression>>; }, { <<expression>>; } for a void method, or { throw <<exception>>; }.
    private void WriteExpressionBody(BodyContext context, ArrowExpressionClauseSyntax expressionBody)
    {
        Counterpart Arrow = Counterpart.Of(expressionBody.ArrowToken);

        if (expressionBody.Expression is ThrowExpressionSyntax Throw)
        {
            blocks.WriteThrow(context, Throw.Expression, Counterpart.Of(Throw.ThrowKeyword));
            return;
        }

        foreach (IOperation Operation in sources.GetOperation<IBlockOperation>(expressionBody).Operations)
        {
            if (Operation is IReturnOperation Return)
                recovery.RecoverStatement(context, () => WriteReturn(context, Return.ReturnedValue, Arrow, Arrow));
            else if (Operation is IExpressionStatementOperation Statement)
                recovery.RecoverStatement(context, () => assignments.WriteExpressionStatement(context, Statement.Operation, Arrow));
        }
    }

    // var <<#name>>: <<type>> := <<value>>;, or var <<#name>>: <<type>>; without initializer.
    private void WriteDeclarator(BodyContext context, VariableDeclarationSyntax declaration, VariableDeclaratorSyntax declarator, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart TypeCounterpart = Counterpart.Of(declaration.Type);
        ILocalSymbol Local = sources.GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(declarator) as ILocalSymbol ?? throw new InvalidOperationException($"The declarator {declarator} declares no local variable.");

        if (TypeRules.IsTaskType(Local.Type))
        {
            tasks.WriteTaskVariable(context, declarator, Local);
            return;
        }

        if (boxed.IsBoxed(Local))
        {
            WriteBoxedDeclarator(context, declaration, declarator, Local);
            return;
        }

        DafnyWriter? Value = declarator.Initializer is EqualsValueClauseSyntax Initializer ? hoister.TranslateValue(context, sources.GetOperation<IVariableInitializerOperation>(Initializer).Value, isDirect: true) : null;

        Writer.Write("var", TypeCounterpart);
        Writer.WriteSpace();
        Writer.Write(names.GetLocalName(Local), Counterpart.Of(declarator.Identifier));
        Writer.Write(":", TypeCounterpart);
        Writer.WriteSpace();
        types.WriteType(Writer, Local.Type, TypeCounterpart, declaration.Type.GetLocation());

        if (Value is not null && declarator.Initializer is EqualsValueClauseSyntax Equals)
        {
            Writer.WriteSpace();
            Writer.Write(":=", Counterpart.Of(Equals.EqualsToken));
            Writer.WriteSpace();
            Writer.Append(Value);
        }

        Writer.Write(";", semicolon);
        Writer.WriteLine();
    }

    // return; or result := <<value>>; return;, with the Outcome of a method that can throw, and the values of its out and ref parameters.
    private void WriteReturn(BodyContext context, IOperation? value, Counterpart keyword, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;
        DafnyWriter? Value = value is null ? null : tasks.TranslateReturnedValue(context, value);
        bool HasOutcome = context.IsThrowing && (value is not null || context.ReferenceParameters.Count > 0);

        if (context.StructureValue is string StructureValue)
        {
            Writer.WriteText($"result := {StructureValue};", keyword);
            Writer.WriteLine();
        }

        if (Value is not null || HasOutcome)
            WriteReturnedResult(context, Value, HasOutcome, keyword, semicolon);

        BodyText.WriteReturnExit(context, keyword, semicolon);
    }

    // result := <<value>>;, where the value is in an outcome if the method can throw.
    private void WriteReturnedResult(BodyContext context, DafnyWriter? value, bool hasOutcome, Counterpart keyword, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;

        Writer.WriteText("result := ", keyword);

        if (hasOutcome)
            WriteNormalResult(context, value, keyword);
        else if (value is not null)
            Writer.Append(value);

        Writer.Write(";", semicolon);
        Writer.WriteLine();
    }

    // var <<#name>>: Cell<<<type>>> := new Cell<<<type>>>(<<value>>);
    private void WriteBoxedDeclarator(BodyContext context, VariableDeclarationSyntax declaration, VariableDeclaratorSyntax declarator, ILocalSymbol local)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart TypeCounterpart = Counterpart.Of(declaration.Type);
        EqualsValueClauseSyntax Initializer = declarator.Initializer ?? throw new System.InvalidOperationException($"The boxed variable {local.Name} has no initializer.");
        DafnyWriter Value = hoister.TranslateValue(context, sources.GetOperation<IVariableInitializerOperation>(Initializer).Value);

        Writer.Write("var", TypeCounterpart);
        Writer.WriteSpace();
        Writer.Write(names.GetLocalName(local), Counterpart.Of(declarator.Identifier));
        Writer.WriteText(": ", TypeCounterpart);
        WriteCellType(Writer, local.Type, TypeCounterpart);
        Writer.WriteText(" := new ", Counterpart.Of(Initializer.EqualsToken));
        WriteCellType(Writer, local.Type, TypeCounterpart);
        Writer.Write("(", TypeCounterpart);
        Writer.Append(Value);
        Writer.Write(")", TypeCounterpart);
        Writer.Write(";", TypeCounterpart);
        Writer.WriteLine();
    }

    // Normal(<<value>>), or Normal((<<value>>, <<#name1>>, ..., <<#nameN>>)) with the values of the out and ref parameters, and () as the value of a void method.
    private void WriteNormalResult(BodyContext context, DafnyWriter? value, Counterpart counterpart)
    {
        DafnyWriter Writer = context.Writer;
        bool IsTuple = context.ReferenceParameters.Count > 0;

        Writer.Write("Normal", counterpart);
        Writer.Write("(", counterpart);

        if (IsTuple)
            Writer.Write("(", counterpart);

        if (value is null)
            Writer.WriteText("()", counterpart);
        else
            Writer.Append(value);

        foreach (IParameterSymbol Parameter in context.ReferenceParameters)
        {
            Writer.WriteText(", ", counterpart);
            Writer.Write(names.GetParameterName(Parameter), counterpart);
        }

        if (IsTuple)
            Writer.Write(")", counterpart);

        Writer.Write(")", counterpart);
    }
}
