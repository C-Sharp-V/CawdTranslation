namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates <see langword="switch"/> statements (see the Switch Statement section of the specification).
/// </content>
internal sealed partial class StatementWriter
{
    // var <<temporary>>: <<type>> := <<value>>; label sw_k: { <<tests>> }, where the default section is tested last.
    private void WriteSwitch(BodyContext context, SwitchStatementSyntax statement)
    {
        ISwitchOperation Switch = sources.GetOperation<ISwitchOperation>(statement);
        DafnyWriter Writer = context.Writer;
        Counterpart SwitchCounterpart = Counterpart.Of(statement.SwitchKeyword);
        ITypeSymbol Type = OperationRules.GetDeclaredType(Switch.Value);
        int Number = ++context.SwitchCount;
        DafnyWriter Value = hoister.WriteValueTemporary(context, hoister.TranslateValue(context, Switch.Value, isDirect: true), Type, SwitchCounterpart, statement.Expression.GetLocation());
        List<ISwitchCaseOperation> CaseList = [.. Switch.Cases.Where(p => !IsDefaultCase(p)), .. Switch.Cases.Where(IsDefaultCase)];

        Writer.WriteText($"label sw_{Number.ToString(CultureInfo.InvariantCulture)}:", SwitchCounterpart);
        Writer.WriteLine();
        Writer.Write("{", SwitchCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        if (CaseList.Count > 0)
            BodyText.WriteJumpTargetBody(context, new JumpTarget(JumpTargetKind.Switch, Number, HasHoistedCondition: false), () => WriteSwitchTests(context, CaseList, 0, Value, Type));

        Writer.Unindent();
        Writer.Write("}", SwitchCounterpart);
        Writer.WriteLine();
    }

    // var <<test>>: bool := <<condition>>; if <<test>> { <<bindings>> <<test>> := <<guard>>; } if <<test>> { <<statements>> } else { <<nextTests>> }
    private void WriteSwitchTests(BodyContext context, List<ISwitchCaseOperation> caseList, int index, DafnyWriter value, ITypeSymbol type)
    {
        ISwitchCaseOperation Case = caseList[index];
        SwitchSectionSyntax Section = (SwitchSectionSyntax)Case.Syntax;

        if (IsDefaultCase(Case))
        {
            WriteStatements(context, Section.Statements);
            return;
        }

        DafnyWriter Writer = context.Writer;
        Counterpart LabelCounterpart = Counterpart.Of(Section.Labels[0].Keyword);
        List<IPatternOperation> PatternList = [.. Case.Clauses.OfType<IPatternCaseClauseOperation>().Select(p => p.Pattern)];
        IPatternCaseClauseOperation? SingleClause = Case.Clauses.Length == 1 ? Case.Clauses[0] as IPatternCaseClauseOperation : null;
        IPatternOperation? SinglePattern = SingleClause?.Pattern;

        if (Case.Clauses.Length > 1 && PatternList.Any(OperationRules.HasPatternVariables))
            throw UnsupportedException.Create(UnsupportedCode.SwitchSectionVariables, "A switch section with several labels declares pattern variables.", Section.Labels[0].GetLocation());

        if (SinglePattern is not null)
            DeclareSectionVariables(context, SinglePattern);

        string Test = context.CreateTemporary();
        DafnyWriter Condition = new();

        WriteSectionCondition(Condition, Case, value, type, LabelCounterpart);
        Writer.WriteText($"var {Test}: bool := ", LabelCounterpart);
        Writer.Append(Condition);
        Writer.Write(";", LabelCounterpart);
        Writer.WriteLine();

        if (SingleClause is not null)
            WriteSectionBindings(context, SingleClause, Test, value, type, LabelCounterpart);

        Writer.WriteText($"if {Test}", LabelCounterpart);
        Writer.WriteLine();
        WriteBlock(context, Section.Statements, LabelCounterpart, LabelCounterpart);

        if (index + 1 < caseList.Count)
        {
            Writer.Write("else", LabelCounterpart);
            Writer.WriteLine();
            Writer.Write("{", LabelCounterpart);
            Writer.WriteLine();
            Writer.Indent();
            WriteSwitchTests(context, caseList, index + 1, value, type);
            Writer.Unindent();
            Writer.Write("}", LabelCounterpart);
            Writer.WriteLine();
        }
    }

    private void DeclareSectionVariables(BodyContext context, IPatternOperation pattern)
    {
        foreach (IDeclarationPatternOperation Declaration in pattern.DescendantsAndSelf().OfType<IDeclarationPatternOperation>())
            if (Declaration.DeclaredSymbol is ILocalSymbol Local)
                hoister.DeclarePatternVariable(context, Local, Counterpart.Of(Declaration.Syntax));

        foreach (IRecursivePatternOperation Recursive in pattern.DescendantsAndSelf().OfType<IRecursivePatternOperation>())
            if (Recursive.DeclaredSymbol is ILocalSymbol Local)
                hoister.DeclarePatternVariable(context, Local, Counterpart.Of(Recursive.Syntax));
    }

    // if <<test>> { <<bindings>> <<test>> := <<guard>>; }, for a label with pattern variables or a guard.
    private void WriteSectionBindings(BodyContext context, IPatternCaseClauseOperation clause, string test, DafnyWriter value, ITypeSymbol type, Counterpart counterpart)
    {
        if (!OperationRules.HasPatternVariables(clause.Pattern) && clause.Guard is null)
            return;

        DafnyWriter Writer = context.Writer;

        Writer.WriteText($"if {test}", counterpart);
        Writer.WriteLine();
        Writer.Write("{", counterpart);
        Writer.WriteLine();
        Writer.Indent();
        patterns.WritePatternBindings(Writer, clause.Pattern, value, type);

        if (clause.Guard is not null)
        {
            DafnyWriter GuardValue = hoister.TranslateValue(context, clause.Guard);

            Writer.WriteText($"{test} := ", counterpart);
            Writer.Append(GuardValue);
            Writer.Write(";", counterpart);
            Writer.WriteLine();
        }

        Writer.Unindent();
        Writer.Write("}", counterpart);
        Writer.WriteLine();
    }

    private static bool IsDefaultCase(ISwitchCaseOperation switchCase)
        => switchCase.Clauses.Any(p => p.CaseKind == CaseKind.Default);

    // The conditions of the labels of a section, joined with ||.
    private void WriteSectionCondition(DafnyWriter writer, ISwitchCaseOperation switchCase, DafnyWriter value, ITypeSymbol type, Counterpart counterpart)
    {
        bool IsJoined = switchCase.Clauses.Length > 1;

        if (IsJoined)
            writer.Write("(", counterpart);

        for (int i = 0; i < switchCase.Clauses.Length; i++)
        {
            if (i > 0)
                writer.WriteText(" || ", counterpart);

            switch (switchCase.Clauses[i])
            {
                case IPatternCaseClauseOperation Clause:
                    patterns.WritePatternCondition(writer, Clause.Pattern, value, type, counterpart);
                    break;
                case ISingleValueCaseClauseOperation Clause:
                    patterns.WriteConstantCondition(writer, type, value, Clause.Value, counterpart, Clause.Syntax.GetLocation());
                    break;
                default:
                    throw new InvalidOperationException($"The case clause {switchCase.Clauses[i].Syntax} is not supported.");
            }
        }

        if (IsJoined)
            writer.Write(")", counterpart);
    }
}
