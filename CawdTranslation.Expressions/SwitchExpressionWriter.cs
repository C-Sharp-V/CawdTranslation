namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates <see langword="switch"/> expressions, in place when they need no hoisting, and as the tests of the arms otherwise (see the Switch Expression section of the specification).
/// </summary>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="patterns">Translates patterns.</param>
/// <param name="blocks">Writes the statements of the hoisted operators that evaluate an operand only under a condition, with their throw expressions.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class SwitchExpressionWriter(MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, ErrorRecovery recovery, PatternWriter patterns, HoistedBlockWriter blocks, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes a <see langword="switch"/> expression.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="switchExpression">The expression.</param>
    /// <exception cref="UnsupportedException">A pattern or a value is not supported.</exception>
    public void WriteSwitchExpression(DafnyWriter writer, ISwitchExpressionOperation switchExpression)
    {
        ITypeSymbol InputType = OperationRules.GetDeclaredType(switchExpression.Value);

        if (IsInlineSwitch(switchExpression))
            WriteInlineSwitch(writer, switchExpression, InputType);
        else
            WriteHoistedSwitch(writer, switchExpression, InputType);
    }

    // The last arm has the pattern _ without guard, and no arm has pattern variables, a guard or a result with a hoisted part, or a throw expression.
    private bool IsInlineSwitch(ISwitchExpressionOperation switchExpression)
    {
        ISwitchExpressionArmOperation Last = switchExpression.Arms[^1];

        return Last.Pattern is IDiscardPatternOperation && Last.Guard is null &&
               switchExpression.Arms.All(p => !OperationRules.HasPatternVariables(p.Pattern) && (p.Guard is null || !analysis.NeedsHoisting(p.Guard)) && !analysis.NeedsHoisting(p.Value));
    }

    // (if <<condition1>> then <<result1>> else if <<condition2>> then <<result2>> ... else <<resultN>>)
    private void WriteInlineSwitch(DafnyWriter writer, ISwitchExpressionOperation switchExpression, ITypeSymbol inputType)
    {
        Counterpart SwitchCounterpart = GetSwitchCounterpart(switchExpression);
        DafnyWriter Value = new();

        bool IsAbandoned = false;

        recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(Value, switchExpression.Value));
        writer.Write("(", SwitchCounterpart);

        for (int i = 0; i < switchExpression.Arms.Length - 1; i++)
        {
            ISwitchExpressionArmOperation Arm = switchExpression.Arms[i];
            Counterpart ArmCounterpart = Counterpart.Of(Arm.Syntax);

            recovery.WriteSibling(ref IsAbandoned, () =>
            {
                writer.WriteText("if ", ArmCounterpart);
                WriteArmCondition(writer, Arm, Value, inputType, ArmCounterpart);
                writer.WriteText(" then ", ArmCounterpart);
                valueWriter.WriteValue(writer, Arm.Value);
                writer.WriteText(" else ", ArmCounterpart);
            });
        }

        recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(writer, switchExpression.Arms[^1].Value));
        writer.Write(")", SwitchCounterpart);
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
    }

    // The value is evaluated into a temporary variable, and the arms are tested as the sections of a switch statement, each assigning its result to a
    // temporary variable that replaces the expression. If no arm matches, the last else part is assert false;.
    private void WriteHoistedSwitch(DafnyWriter writer, ISwitchExpressionOperation switchExpression, ITypeSymbol inputType)
    {
        BodyContext Context = hoister.GetCurrentBody(switchExpression);
        Counterpart SwitchCounterpart = GetSwitchCounterpart(switchExpression);
        Location SwitchLocation = switchExpression.Syntax.GetLocation();
        ITypeSymbol Type = switchExpression.Type ?? throw new InvalidOperationException($"The switch expression {switchExpression.Syntax} has no type.");
        DafnyWriter Value = new();

        valueWriter.WriteValue(Value, switchExpression.Value);

        if (switchExpression.Value is not (ILocalReferenceOperation or IParameterReferenceOperation))
            Value = hoister.WriteValueTemporary(Context, Value, inputType, Counterpart.Of(switchExpression.Value.Syntax), SwitchLocation);

        string Result = Context.CreateTemporary();

        BodyText.WriteTemporary(Context, Result, p => types.WriteType(p, Type, SwitchCounterpart, SwitchLocation), value: null, SwitchCounterpart);
        WriteSwitchArms(Context, switchExpression, 0, Value, inputType, Result);
        writer.Write(Result, SwitchCounterpart);
    }

    // The condition of the pattern of an arm, followed by && and its guard if it has one.
    private void WriteArmCondition(DafnyWriter writer, ISwitchExpressionArmOperation arm, DafnyWriter value, ITypeSymbol inputType, Counterpart counterpart)
    {
        if (arm.Guard is null)
        {
            patterns.WritePatternCondition(writer, arm.Pattern, value, inputType, counterpart);
            return;
        }

        writer.Write("(", counterpart);
        patterns.WritePatternCondition(writer, arm.Pattern, value, inputType, counterpart);
        writer.WriteText(" && ", counterpart);
        valueWriter.WriteValue(writer, arm.Guard);
        writer.Write(")", counterpart);
    }

    private void WriteSwitchArms(BodyContext context, ISwitchExpressionOperation switchExpression, int index, DafnyWriter value, ITypeSymbol inputType, string result)
    {
        DafnyWriter Main = context.Writer;

        if (index >= switchExpression.Arms.Length)
        {
            Main.WriteText("assert false;", GetSwitchCounterpart(switchExpression));
            Main.WriteLine();
            return;
        }

        ISwitchExpressionArmOperation Arm = switchExpression.Arms[index];
        Counterpart ArmCounterpart = Counterpart.Of(Arm.Syntax);

        if (Arm.Pattern is IDiscardPatternOperation && Arm.Guard is null)
        {
            WriteArmResult(context, Arm, result, ArmCounterpart);
            return;
        }

        string Test = context.CreateTemporary();
        DafnyWriter Condition = new();

        patterns.WritePatternCondition(Condition, Arm.Pattern, value, inputType, ArmCounterpart);
        BodyText.WriteTemporary(context, Test, p => p.Write("bool", ArmCounterpart), Condition, ArmCounterpart);

        if (OperationRules.HasPatternVariables(Arm.Pattern) || Arm.Guard is not null)
        {
            Main.WriteText($"if {Test}", ArmCounterpart);
            Main.WriteLine();
            BodyText.WriteInBlock(Main, ArmCounterpart, () =>
            {
                patterns.WritePatternBindings(Main, Arm.Pattern, value, inputType);

                if (Arm.Guard is not null)
                {
                    DafnyWriter Guard = new();

                    valueWriter.WriteValue(Guard, Arm.Guard);
                    Main.WriteText($"{Test} := ", ArmCounterpart);
                    Main.Append(Guard);
                    Main.Write(";", ArmCounterpart);
                    Main.WriteLine();
                }
            });
        }

        Main.WriteText($"if {Test}", ArmCounterpart);
        Main.WriteLine();
        BodyText.WriteInBlock(Main, ArmCounterpart, () => WriteArmResult(context, Arm, result, ArmCounterpart));
        Main.Write("else", ArmCounterpart);
        Main.WriteLine();
        BodyText.WriteInBlock(Main, ArmCounterpart, () => WriteSwitchArms(context, switchExpression, index + 1, value, inputType, result));
    }

    private static Counterpart GetSwitchCounterpart(ISwitchExpressionOperation switchExpression)
        => switchExpression.Syntax is SwitchExpressionSyntax Syntax ? Counterpart.Of(Syntax.SwitchKeyword) : Counterpart.Of(switchExpression.Syntax);

    // <<result>> := <<value>>;, or the translation of the throw statement for a throw expression.
    private void WriteArmResult(BodyContext context, ISwitchExpressionArmOperation arm, string result, Counterpart counterpart)
    {
        if (OperationRules.StripImplicitConversion(arm.Value) is IThrowOperation Throw)
        {
            blocks.WriteThrowOperation(context, Throw);
            return;
        }

        DafnyWriter Value = new();

        valueWriter.WriteValue(Value, arm.Value);
        context.Writer.WriteText($"{result} := ", counterpart);
        context.Writer.Append(Value);
        context.Writer.Write(";", counterpart);
        context.Writer.WriteLine();
    }
}
