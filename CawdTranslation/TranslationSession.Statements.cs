namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates statements (see the Statements section of the specification). The expressions of a statement are translated first, into fragments, so that the statements of their hoisted parts are written before it.
/// </content>
internal sealed partial class TranslationSession
{
    private BodyContext? CurrentBody;

    private void WriteStatement(BodyContext context, StatementSyntax statement)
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
                WriteExpressionStatement(context, GetOperation<IExpressionStatementOperation>(Expression).Operation, Counterpart.Of(Expression.SemicolonToken));
                break;
            case ReturnStatementSyntax Return:
                WriteReturn(context, GetOperation<IReturnOperation>(Return).ReturnedValue, Counterpart.Of(Return.ReturnKeyword), Counterpart.Of(Return.SemicolonToken));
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
                WriteThrow(context, Throw.Expression, Counterpart.Of(Throw.ThrowKeyword));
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

    private TOperation GetOperation<TOperation>(SyntaxNode node)
        where TOperation : class, IOperation
        => GetSemanticModel(node.SyntaxTree).GetOperation(node) as TOperation ?? throw new InvalidOperationException($"The node {node} has no operation of the expected kind.");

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

    private static List<StatementSyntax> GetStatements(StatementSyntax statement)
        => statement is BlockSyntax Block ? [.. Block.Statements] : [statement];

    /// <summary>
    /// Translates the value of an expression into a fragment. The statements of its hoisted parts are written to the body first.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="operation">The operation of the expression.</param>
    /// <param name="isDirect">Whether the expression is in a direct position, where a call or a creation is translated in place.</param>
    /// <param name="write">Writes the expression, or <see langword="null"/> to write its value.</param>
    /// <returns>The fragment.</returns>
    private DafnyWriter TranslateValue(BodyContext context, IOperation operation, bool isDirect = false, Action<DafnyWriter>? write = null)
    {
        DafnyWriter Fragment = new();
        IOperation? PreviousDirect = context.DirectOperation;
        bool WasHoistingReads = context.IsHoistingReads;

        IOperation? Direct = isDirect ? StripNoOpConversion(StripTaskWrappers(operation)) : null;

        context.DirectOperation = Direct;
        context.IsHoistingReads = operation.DescendantsAndSelf().Any(p => IsHoistedCall(p) && !(p == Direct && !IsAlwaysHoisted(p)));

        try
        {
            DeclarePatternVariables(context, operation);

            if (write is null)
                WriteValue(Fragment, operation);
            else
                write(Fragment);
        }
        finally
        {
            context.DirectOperation = PreviousDirect;
            context.IsHoistingReads = WasHoistingReads;
        }

        return Fragment;
    }

    // A conversion to the type of its operand, such as that of a target-typed new(), doesn't change the value.
    private static IOperation StripNoOpConversion(IOperation operation)
        => operation is IConversionOperation Conversion && Conversion.Operand.Type is ITypeSymbol Type && Type.Equals(Conversion.Type, SymbolEqualityComparer.Default)
            ? StripNoOpConversion(Conversion.Operand)
            : operation;

    // A call of a method that can throw is hoisted even in a direct position.
    private bool IsAlwaysHoisted(IOperation operation)
        => operation switch
        {
            IInvocationOperation Frozen when IsFrozenCreation(Frozen.TargetMethod) => CanThrow(Frozen.TargetMethod),
            IInvocationOperation Invocation => !IsFrameworkFunction(Invocation.TargetMethod) && !IsFunctionInvoke(Invocation.TargetMethod) && !IsLinqMethod(Invocation.TargetMethod) && (HasReferenceArguments(Invocation) || CanThrow(ResolveCalled(Invocation))),
            IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter } Property => CanThrow(ResolveMember(Getter, Property.Syntax.GetLocation())),
            IObjectCreationOperation { Initializer: not null } => true,
            _ => false,
        };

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

    private void WriteVariableDeclaration(BodyContext context, VariableDeclarationSyntax declaration, Counterpart semicolon)
    {
        foreach (VariableDeclaratorSyntax Declarator in declaration.Variables)
            WriteDeclarator(context, declaration, Declarator, semicolon);
    }

    // var <<#name>>: <<type>> := <<value>>;, or var <<#name>>: <<type>>; without initializer.
    private void WriteDeclarator(BodyContext context, VariableDeclarationSyntax declaration, VariableDeclaratorSyntax declarator, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart TypeCounterpart = Counterpart.Of(declaration.Type);
        ILocalSymbol Local = GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(declarator) as ILocalSymbol ?? throw new InvalidOperationException($"The declarator {declarator} declares no local variable.");

        if (IsTaskType(Local.Type))
        {
            WriteTaskVariable(context, declarator, Local);
            return;
        }

        if (IsBoxed(Local))
        {
            WriteBoxedDeclarator(context, declaration, declarator, Local);
            return;
        }

        DafnyWriter? Value = declarator.Initializer is EqualsValueClauseSyntax Initializer ? TranslateValue(context, GetOperation<IVariableInitializerOperation>(Initializer).Value, isDirect: true) : null;

        Writer.Write("var", TypeCounterpart);
        Writer.WriteSpace();
        Writer.Write(GetLocalName(Local), Counterpart.Of(declarator.Identifier));
        Writer.Write(":", TypeCounterpart);
        Writer.WriteSpace();
        WriteType(Writer, Local.Type, TypeCounterpart, declaration.Type.GetLocation());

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

    /// <summary>
    /// Gets the name of a local variable: the hash of the documentation comment ID of the member that contains it, followed by its name.
    /// </summary>
    /// <param name="local">The local variable.</param>
    /// <returns>The name.</returns>
    public string GetLocalName(ILocalSymbol local)
        => GetName(IdentifierKind.Variable, Identifiers.GetLocalId(GetContainerId(local.ContainingSymbol), local.Name), local.Name, GetLocation(local));

    // return; or result := <<value>>; return;, with the Outcome of a method that can throw, and the values of its out and ref parameters.
    private void WriteReturn(BodyContext context, IOperation? value, Counterpart keyword, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;
        DafnyWriter? Value = value is null ? null : TranslateReturnedValue(context, value);
        bool HasOutcome = context.IsThrowing && (value is not null || context.ReferenceParameters.Count > 0);

        if (context.StructureValue is string StructureValue)
        {
            Writer.WriteText($"result := {StructureValue};", keyword);
            Writer.WriteLine();
        }

        if (Value is not null || HasOutcome)
        {
            Writer.WriteText("result := ", keyword);

            if (HasOutcome)
                WriteNormalResult(context, Value, keyword);
            else if (Value is not null)
                Writer.Append(Value);

            Writer.Write(";", semicolon);
            Writer.WriteLine();
        }

        WriteReturnExit(context, keyword, semicolon);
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
            Writer.Write(GetParameterName(Parameter), counterpart);
        }

        if (IsTuple)
            Writer.Write(")", counterpart);

        Writer.Write(")", counterpart);
    }

    // if <<condition>> { <<then>> } else { <<else>> }, where an else if is an else part that contains only an if statement.
    private void WriteIf(BodyContext context, IfStatementSyntax statement)
    {
        if (IsNeverNullGuard(statement))
            return;

        DafnyWriter Writer = context.Writer;
        DafnyWriter Condition = TranslateValue(context, GetOperation<IOperation>(statement.Condition));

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

    // The condition of a loop is evaluated before each iteration. The statements of its hoisted parts are written before the loop, and again at the end of the
    // loop body, with assignments instead of declarations.
    private DafnyWriter TranslateLoopCondition(BodyContext context, ExpressionSyntax condition, out int firstTemporary, out bool isHoisted)
    {
        firstTemporary = context.TemporaryCount;

        DafnyWriter Condition = TranslateValue(context, GetOperation<IOperation>(condition));

        isHoisted = context.TemporaryCount != firstTemporary;
        return Condition;
    }

    private void WriteConditionAgain(BodyContext context, ExpressionSyntax condition, int firstTemporary)
    {
        int TemporaryCount = context.TemporaryCount;

        context.TemporaryCount = firstTemporary;
        context.IsReassigning = true;

        try
        {
            _ = TranslateValue(context, GetOperation<IOperation>(condition));
        }
        finally
        {
            context.IsReassigning = false;
            context.TemporaryCount = TemporaryCount;
        }
    }

    // { <<body>> <<end>> }, where the end is the incrementors of a for loop and the statements of the hoisted parts of the condition.
    private void WriteLoopBody(BodyContext context, StatementSyntax body, JumpTarget target, Counterpart open, Counterpart close, Action writeEnd)
    {
        DafnyWriter Writer = context.Writer;

        Writer.Write("{", open);
        Writer.WriteLine();
        Writer.Indent();
        WriteJumpTargetBody(context, target, () => WriteStatements(context, GetStatements(body)));
        writeEnd();
        Writer.Unindent();
        Writer.Write("}", close);
        Writer.WriteLine();
    }

    private static Counterpart GetOpenCounterpart(StatementSyntax statement)
        => Counterpart.Of(statement is BlockSyntax Block ? Block.OpenBraceToken : statement.GetFirstToken());

    private static Counterpart GetCloseCounterpart(StatementSyntax statement)
        => Counterpart.Of(statement is BlockSyntax Block ? Block.CloseBraceToken : statement.GetLastToken());

    // while <<condition>> { <<body>> }, without a decreases clause.
    private void WriteWhile(BodyContext context, WhileStatementSyntax statement)
    {
        DafnyWriter Writer = context.Writer;
        DafnyWriter Condition = TranslateLoopCondition(context, statement.Condition, out int FirstTemporary, out bool IsHoisted);

        Writer.Write("while", Counterpart.Of(statement.WhileKeyword));
        Writer.WriteSpace();
        Writer.Append(Condition);
        Writer.WriteLine();
        WriteLoopBody(context, statement.Statement, new JumpTarget(JumpTargetKind.Loop, 0, IsHoisted), GetOpenCounterpart(statement.Statement), GetCloseCounterpart(statement.Statement), () =>
        {
            if (IsHoisted)
                WriteConditionAgain(context, statement.Condition, FirstTemporary);
        });
    }

    private static void WriteJumpTargetBody(BodyContext context, JumpTarget target, Action write)
    {
        context.JumpTargetStack.Push(target);

        try
        {
            write();
        }
        finally
        {
            _ = context.JumpTargetStack.Pop();
        }
    }

    // The body is translated twice: the first iteration, in the block dc_k of the block dw_k, then the body of a while loop.
    private void WriteDo(BodyContext context, DoStatementSyntax statement)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart DoCounterpart = Counterpart.Of(statement.DoKeyword);
        int Number = ++context.DoCount;
        string Suffix = Number.ToString(CultureInfo.InvariantCulture);

        Writer.WriteText($"label dw_{Suffix}:", DoCounterpart);
        Writer.WriteLine();
        Writer.Write("{", DoCounterpart);
        Writer.WriteLine();
        Writer.Indent();
        Writer.WriteText($"label dc_{Suffix}:", DoCounterpart);
        Writer.WriteLine();
        WriteJumpTargetBody(context, new JumpTarget(JumpTargetKind.FirstIteration, Number, HasHoistedCondition: false), () => WriteBranch(context, statement.Statement));

        DafnyWriter Condition = TranslateLoopCondition(context, statement.Condition, out int FirstTemporary, out bool IsHoisted);

        Writer.Write("while", DoCounterpart);
        Writer.WriteSpace();
        Writer.Append(Condition);
        Writer.WriteLine();
        WriteLoopBody(context, statement.Statement, new JumpTarget(JumpTargetKind.Loop, 0, IsHoisted), GetOpenCounterpart(statement.Statement), GetCloseCounterpart(statement.Statement), () =>
        {
            if (IsHoisted)
                WriteConditionAgain(context, statement.Condition, FirstTemporary);
        });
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
            WriteExpressionStatement(context, GetOperation<IOperation>(Initializer), Counterpart.Of(statement.FirstSemicolonToken));

        DafnyWriter? Condition = statement.Condition is ExpressionSyntax ConditionSyntax ? TranslateLoopCondition(context, ConditionSyntax, out FirstTemporary, out IsHoisted) : null;

        Writer.Write("while", ForCounterpart);
        Writer.WriteSpace();

        if (Condition is not null)
            Writer.Append(Condition);
        else
            Writer.Write("true", ForCounterpart);

        Writer.WriteLine();
        WriteLoopBody(context, statement.Statement, new JumpTarget(JumpTargetKind.ForLoop, 0, IsHoisted), ForCounterpart, ForCounterpart, () =>
        {
            foreach (ExpressionSyntax Incrementor in statement.Incrementors)
                WriteExpressionStatement(context, GetOperation<IOperation>(Incrementor), Counterpart.Of(statement.SecondSemicolonToken));

            if (IsHoisted && statement.Condition is ExpressionSyntax Again)
                WriteConditionAgain(context, Again, FirstTemporary);
        });
        Writer.Unindent();
        Writer.Write("}", ForCounterpart);
        Writer.WriteLine();
    }

    // A using declaration is a using statement whose body is the rest of the block.
    private void WriteStatements(BodyContext context, IEnumerable<StatementSyntax> statements)
    {
        List<StatementSyntax> StatementList = [.. statements];

        for (int i = 0; i < StatementList.Count; i++)
        {
            if (StatementList[i] is LocalDeclarationStatementSyntax { UsingKeyword.RawKind: not 0 } Using)
            {
                List<StatementSyntax> RestList = [.. StatementList.Skip(i + 1)];
                bool IsRestWritten = false;

                // If the declaration is abandoned before its body, the rest of the block is still translated.
                RecoverStatement(context, () => WriteUsingDeclaration(context, Using, RestList, () => IsRestWritten = true));

                if (!IsRestWritten)
                    WriteStatements(context, RestList);

                return;
            }

            StatementSyntax Statement = StatementList[i];

            RecoverStatement(context, () => WriteStatement(context, Statement));
        }
    }

    // break; leaves a loop, break dw_k; the first iteration of a do statement, and break sw_k; a switch statement.
    private static void WriteBreak(BodyContext context, BreakStatementSyntax statement)
    {
        Counterpart BreakCounterpart = Counterpart.Of(statement);
        JumpTarget Target = context.JumpTargetStack.Peek();

        CheckJumpOutOfFinally(context, Target, statement);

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

        CheckJumpOutOfFinally(context, Target, statement);

        if (Target.Kind == JumpTargetKind.ForLoop)
            throw UnsupportedException.Create(UnsupportedCode.ContinueInFor, "A continue statement applies to a for loop.", statement.GetLocation());

        if (Target.HasHoistedCondition)
            throw UnsupportedException.Create(UnsupportedCode.ContinueWithHoistedCondition, "A continue statement applies to a loop whose condition contains a hoisted expression.", statement.GetLocation());

        string Text = Target.Kind == JumpTargetKind.FirstIteration ? $"break dc_{Target.Number.ToString(CultureInfo.InvariantCulture)};" : "continue;";

        context.Writer.WriteText(Text, Counterpart.Of(statement));
        context.Writer.WriteLine();
    }

    private static bool IsArgumentException(ITypeSymbol? type)
    {
        for (ITypeSymbol? Type = type; Type is not null; Type = Type.BaseType)
            if (Type is INamedTypeSymbol Named && AttributeRules.GetFullName(Named) == ArgumentExceptionName)
                return true;

        return false;
    }

    /// <summary>
    /// Writes the statements of a body.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="statements">The statements of the block body, or <see langword="null"/> if the body is not a block.</param>
    /// <param name="expressionBody">The expression body, if any.</param>
    private void WriteBodyStatements(BodyContext context, IEnumerable<StatementSyntax>? statements, ArrowExpressionClauseSyntax? expressionBody)
    {
        BodyContext? Previous = CurrentBody;
        CurrentBody = context;

        try
        {
            if (statements is not null)
                WriteStatements(context, statements);
            else if (expressionBody is not null)
                WriteExpressionBody(context, expressionBody);
        }
        finally
        {
            CurrentBody = Previous;
        }
    }

    // An expression body is converted to { return <<expression>>; }, { <<expression>>; } for a void method, or { throw <<exception>>; }.
    private void WriteExpressionBody(BodyContext context, ArrowExpressionClauseSyntax expressionBody)
    {
        Counterpart Arrow = Counterpart.Of(expressionBody.ArrowToken);

        if (expressionBody.Expression is ThrowExpressionSyntax Throw)
        {
            WriteThrow(context, Throw.Expression, Counterpart.Of(Throw.ThrowKeyword));
            return;
        }

        foreach (IOperation Operation in GetOperation<IBlockOperation>(expressionBody).Operations)
        {
            if (Operation is IReturnOperation Return)
                RecoverStatement(context, () => WriteReturn(context, Return.ReturnedValue, Arrow, Arrow));
            else if (Operation is IExpressionStatementOperation Statement)
                RecoverStatement(context, () => WriteExpressionStatement(context, Statement.Operation, Arrow));
        }
    }
}
