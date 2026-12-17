namespace CSharpV.Cawd.Translation;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Hoists the parts of expressions that Dafny doesn't allow in an expression into statements written before the statement that contains them (see the Call Hoisting section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // var <<temporary>>: bool := <<left>>; if <<temporary>> { <<temporary>> := <<right>>; }, with !<<temporary>> for ||, and for implies, whose temporary starts
    // with !(<<left>>), so that a false left operand gives true without evaluating the right operand.
    private void WriteHoistedLogical(DafnyWriter writer, IBinaryOperation binary)
    {
        BodyContext Context = Hoister.GetCurrentBody(binary);
        DafnyWriter Main = Context.Writer;
        Counterpart WholeCounterpart = Counterpart.Of(binary.Syntax);
        bool IsImpliesOperator = OperatorRules.IsImplies(binary.OperatorKind);
        DafnyWriter Left = new();

        if (IsImpliesOperator)
            Left.WriteText("!(", WholeCounterpart);

        WriteValue(Left, binary.LeftOperand);

        if (IsImpliesOperator)
            Left.Write(")", WholeCounterpart);

        string Temporary = Context.CreateTemporary();

        BodyText.WriteTemporary(Context, Temporary, p => p.Write("bool", WholeCounterpart), Left, WholeCounterpart);
        Main.WriteText(binary.OperatorKind == BinaryOperatorKind.ConditionalOr || IsImpliesOperator ? $"if !{Temporary}" : $"if {Temporary}", WholeCounterpart);
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, binary.RightOperand, WholeCounterpart);
        writer.Write(Temporary, WholeCounterpart);
    }

    // { <<temporary>> := <<value>>; }, where the statements of the hoisted parts of the value are written in the block.
    private void WriteHoistedAssignmentBlock(DafnyWriter main, string temporary, IOperation value, Counterpart counterpart)
    {
        main.Write("{", counterpart);
        main.WriteLine();
        main.Indent();

        if (OperationRules.StripImplicitConversion(value) is IThrowOperation Throw)
        {
            WriteThrowOperation(Hoister.GetCurrentBody(value), Throw);
            main.Unindent();
            main.Write("}", counterpart);
            main.WriteLine();
            return;
        }

        DafnyWriter Value = new();
        WriteValue(Value, value);

        main.WriteText($"{temporary} := ", counterpart);
        main.Append(Value);
        main.Write(";", counterpart);
        main.WriteLine();
        main.Unindent();
        main.Write("}", counterpart);
        main.WriteLine();
    }

    // var <<temporary>>: <<type>>; if <<condition>> { <<temporary>> := <<whenTrue>>; } else { <<temporary>> := <<whenFalse>>; }
    private void WriteHoistedConditional(DafnyWriter writer, IConditionalOperation conditional, ConditionalExpressionSyntax syntax)
    {
        BodyContext Context = Hoister.GetCurrentBody(conditional);
        DafnyWriter Main = Context.Writer;
        Counterpart WholeCounterpart = Counterpart.Of(syntax);
        ITypeSymbol Type = conditional.Type ?? throw new InvalidOperationException($"The conditional expression {syntax} has no type.");
        DafnyWriter Condition = new();

        WriteValue(Condition, conditional.Condition);

        string Temporary = Context.CreateTemporary();

        BodyText.WriteTemporary(Context, Temporary, p => Types.WriteType(p, Type, WholeCounterpart, syntax.GetLocation()), value: null, WholeCounterpart);
        Main.WriteText("if ", WholeCounterpart);
        Main.Append(Condition);
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, conditional.WhenTrue, Counterpart.Of(syntax.QuestionToken));
        Main.Write("else", Counterpart.Of(syntax.ColonToken));
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, conditional.WhenFalse ?? throw new InvalidOperationException($"The conditional expression {syntax} has no else part."), Counterpart.Of(syntax.ColonToken));
        writer.Write(Temporary, WholeCounterpart);
    }
}
