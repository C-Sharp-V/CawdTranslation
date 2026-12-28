namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Writes the statements of the hoisted operators that evaluate an operand only under a condition, with their throw expressions (see the Call Hoisting and Throw Expression sections of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class HoistedBlockWriter(SourceCompilations sources, TypeWriter types, ValueHoister hoister, ConversionWriter conversions, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes a hoisted logical operator: a temporary variable with the left operand, to which the right operand is assigned under its condition.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The operator.</param>
    /// <exception cref="UnsupportedException">An operand is not supported.</exception>
    /// <remarks>
    /// var &lt;&lt;temporary&gt;&gt;: bool := &lt;&lt;left&gt;&gt;; if &lt;&lt;temporary&gt;&gt; { &lt;&lt;temporary&gt;&gt; := &lt;&lt;right&gt;&gt;; }, with !&lt;&lt;temporary&gt;&gt; for ||, and for implies, whose temporary starts
    /// with !(&lt;&lt;left&gt;&gt;), so that a false left operand gives true without evaluating the right operand.
    /// </remarks>
    public void WriteHoistedLogical(DafnyWriter writer, IBinaryOperation binary)
    {
        BodyContext Context = hoister.GetCurrentBody(binary);
        DafnyWriter Main = Context.Writer;
        Counterpart WholeCounterpart = Counterpart.Of(binary.Syntax);
        bool IsImpliesOperator = OperatorRules.IsImplies(binary.OperatorKind);
        DafnyWriter Left = new();

        if (IsImpliesOperator)
            Left.WriteText("!(", WholeCounterpart);

        valueWriter.WriteValue(Left, binary.LeftOperand);

        if (IsImpliesOperator)
            Left.Write(")", WholeCounterpart);

        string Temporary = Context.CreateTemporary();

        BodyText.WriteTemporary(Context, Temporary, p => p.Write("bool", WholeCounterpart), Left, WholeCounterpart);
        Main.WriteText(binary.OperatorKind == BinaryOperatorKind.ConditionalOr || IsImpliesOperator ? $"if !{Temporary}" : $"if {Temporary}", WholeCounterpart);
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, binary.RightOperand, WholeCounterpart);
        writer.Write(Temporary, WholeCounterpart);
    }

    /// <summary>
    /// Writes a block that assigns a value to a temporary variable, <c>{ &lt;&lt;temporary&gt;&gt; := &lt;&lt;value&gt;&gt;; }</c>, where the statements of the hoisted parts of the value are written in the block.
    /// </summary>
    /// <param name="main">The writer of the body.</param>
    /// <param name="temporary">The temporary variable.</param>
    /// <param name="value">The value, or a throw expression.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The value is not supported.</exception>
    public void WriteHoistedAssignmentBlock(DafnyWriter main, string temporary, IOperation value, Counterpart counterpart)
    {
        main.Write("{", counterpart);
        main.WriteLine();
        main.Indent();

        if (OperationRules.StripImplicitConversion(value) is IThrowOperation Throw)
        {
            WriteThrowOperation(hoister.GetCurrentBody(value), Throw);
            main.Unindent();
            main.Write("}", counterpart);
            main.WriteLine();
            return;
        }

        DafnyWriter Value = new();
        valueWriter.WriteValue(Value, value);

        main.WriteText($"{temporary} := ", counterpart);
        main.Append(Value);
        main.Write(";", counterpart);
        main.WriteLine();
        main.Unindent();
        main.Write("}", counterpart);
        main.WriteLine();
    }

    /// <summary>
    /// Writes a hoisted conditional expression: the declaration of a temporary variable, followed by an <see langword="if"/> statement that assigns it in each branch.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="conditional">The expression.</param>
    /// <param name="syntax">The syntax of the expression.</param>
    /// <exception cref="UnsupportedException">A part of the expression is not supported.</exception>
    public void WriteHoistedConditional(DafnyWriter writer, IConditionalOperation conditional, ConditionalExpressionSyntax syntax)
    {
        BodyContext Context = hoister.GetCurrentBody(conditional);
        DafnyWriter Main = Context.Writer;
        Counterpart WholeCounterpart = Counterpart.Of(syntax);
        IOperation WhenFalse = conditional.WhenFalse ?? throw new InvalidOperationException($"The conditional expression {syntax} has no else part.");
        ITypeSymbol Type = OperationRules.GetBranchType(conditional, conditional.WhenTrue, WhenFalse);
        DafnyWriter Condition = new();

        valueWriter.WriteValue(Condition, conditional.Condition);

        string Temporary = Context.CreateTemporary();

        BodyText.WriteTemporary(Context, Temporary, p => types.WriteType(p, Type, WholeCounterpart, syntax.GetLocation()), value: null, WholeCounterpart);
        Main.WriteText("if ", WholeCounterpart);
        Main.Append(Condition);
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, conditional.WhenTrue, Counterpart.Of(syntax.QuestionToken));
        Main.Write("else", Counterpart.Of(syntax.ColonToken));
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, WhenFalse, Counterpart.Of(syntax.ColonToken));
        writer.Write(Temporary, WholeCounterpart);
    }

    /// <summary>
    /// Writes a throw: <c>assert false;</c> for an argument exception, or the evaluation of another exception followed by an exception exit.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="exception">The exception, or <see langword="null"/> to throw the exception handled by a catch block again.</param>
    /// <param name="keyword">The counterpart of the <see langword="throw"/> keyword.</param>
    /// <exception cref="UnsupportedException">The exception is not supported.</exception>
    /// <remarks>
    /// A throw of an argument exception is translated to assert false;, and its exception is not evaluated. Another exception is evaluated into a temporary
    /// variable, followed by an exception exit, and throw; in a catch block is an exception exit with the handled exception.
    /// </remarks>
    public void WriteThrow(BodyContext context, ExpressionSyntax? exception, Counterpart keyword)
    {
        if (exception is null)
        {
            TryRegion Region = context.TryRegionStack.First(p => p.IsCatch);

            BodyText.WriteExceptionExit(context, $"r_{Region.Number.ToString(CultureInfo.InvariantCulture)}", keyword);
            return;
        }

        IOperation Exception = sources.GetOperation<IOperation>(exception);

        if (TypeRules.IsArgumentException(Exception.Type))
        {
            context.Writer.WriteText("assert false;", keyword);
            context.Writer.WriteLine();
            return;
        }

        INamedTypeSymbol Type = Exception.Type as INamedTypeSymbol ?? throw new InvalidOperationException($"The exception {exception} has no type.");
        DafnyWriter Value = hoister.TranslateValue(context, Exception, isDirect: true);
        string Temporary = context.CreateTemporary();

        BodyText.WriteTemporary(context, Temporary, p => conversions.WriteNonNullTypeName(p, Type, keyword, exception.GetLocation()), Value, keyword);
        BodyText.WriteExceptionExit(context, Temporary, keyword);
    }

    /// <summary>
    /// Writes a throw expression, in a branch of a hoisted operator, as a throw statement in the block of its branch.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="throwOperation">The throw expression.</param>
    /// <exception cref="UnsupportedException">The exception is not supported.</exception>
    public void WriteThrowOperation(BodyContext context, IThrowOperation throwOperation)
        => WriteThrow(context, (throwOperation.Syntax as ThrowExpressionSyntax)?.Expression, GetThrowCounterpart(throwOperation));

    /// <summary>
    /// Gets the counterpart of the translation of a throw expression, its <see langword="throw"/> keyword.
    /// </summary>
    /// <param name="throwOperation">The throw expression, with its implicit conversion if any.</param>
    public static Counterpart GetThrowCounterpart(IOperation throwOperation)
        => throwOperation.Syntax is ThrowExpressionSyntax Syntax ? Counterpart.Of(Syntax.ThrowKeyword) : Counterpart.Of(throwOperation.Syntax);
}
