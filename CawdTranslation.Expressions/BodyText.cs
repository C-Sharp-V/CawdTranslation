namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes the parts of the body of a Dafny method that don't depend on the state of the session.
/// </summary>
internal static class BodyText
{
    private const string FrameClause = "modifies (iset o: object {:nowarn} | true)";

    /// <summary>
    /// Writes an empty line before a declaration, except the first one.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="isFirst">Whether the declaration is the first one, <see langword="false"/> after the call.</param>
    public static void WriteSeparator(DafnyWriter writer, ref bool isFirst)
    {
        if (!isFirst)
            writer.WriteLine();

        isFirst = false;
    }

    /// <summary>
    /// Writes the frame clause of a method or a constructor, on its own indented line.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="counterpart">The counterpart of the tokens, the name of the method.</param>
    public static void WriteFrame(DafnyWriter writer, Counterpart counterpart)
    {
        writer.Indent();
        writer.WriteText(FrameClause, counterpart);
        writer.WriteLine();
        writer.Unindent();
    }

    /// <summary>
    /// Ends a statement and its line.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="semicolon">The counterpart of the semicolon.</param>
    public static void EndStatement(DafnyWriter writer, Counterpart semicolon)
    {
        writer.Write(";", semicolon);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes statements in a block. The temporary variables that they need are declared in the block, also when the statements of a loop condition are written again.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="counterpart">The counterpart of the braces.</param>
    /// <param name="write">Writes the statements.</param>
    public static void WriteInBlock(BodyContext context, Counterpart counterpart, Action write)
    {
        DafnyWriter Writer = context.Writer;
        bool WasReassigning = context.IsReassigning;

        Writer.Write("{", counterpart);
        Writer.WriteLine();
        Writer.Indent();
        context.IsReassigning = false;

        try
        {
            write();
        }
        finally
        {
            context.IsReassigning = WasReassigning;
        }

        Writer.Unindent();
        Writer.Write("}", counterpart);
        Writer.WriteLine();
    }

    /// <summary>
    /// Writes the declaration of a temporary variable, with a value or not, or, when the statements of a loop condition are written again at the end of the loop body, its assignment.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="name">The name of the variable.</param>
    /// <param name="writeType">Writes the type of the variable.</param>
    /// <param name="value">The value, or <see langword="null"/> for a declaration without value.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    public static void WriteTemporary(BodyContext context, string name, Action<DafnyWriter> writeType, DafnyWriter? value, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;

        if (context.IsReassigning && value is null)
            return;

        if (!context.IsReassigning)
        {
            Main.Write("var", counterpart);
            Main.WriteSpace();
        }

        Main.Write(name, counterpart);

        if (!context.IsReassigning)
        {
            Main.Write(":", counterpart);
            Main.WriteSpace();
            writeType(Main);
        }

        if (value is not null)
        {
            Main.WriteText(" := ", counterpart);
            Main.Append(value);
        }

        Main.Write(";", counterpart);
        Main.WriteLine();
    }

    /// <summary>
    /// Writes the body of a statement that <see langword="break"/> or <see langword="continue"/> can apply to.
    /// </summary>
    /// <param name="context">The state of the translation of the body.</param>
    /// <param name="target">The statement.</param>
    /// <param name="write">Writes the body.</param>
    public static void WriteJumpTargetBody(BodyContext context, JumpTarget target, Action write)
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

    /// <summary>
    /// Writes an exception exit: the assignment of the exception and the exit of the block of the innermost <see langword="try"/> statement, <c>return Thrown(&lt;&lt;exception&gt;&gt;);</c> in a method that can throw, and <c>assert false;</c> otherwise.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="exception">The translated exception.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    public static void WriteExceptionExit(BodyContext context, string exception, Counterpart counterpart)
    {
        string Text;

        if (context.TryRegionStack.Count > 0)
        {
            TryRegion Region = context.TryRegionStack.Peek();
            string Suffix = Region.Number.ToString(CultureInfo.InvariantCulture);

            Text = $"e_{Suffix} := {exception}; break {(Region.IsCatch ? "d" : "l")}_{Suffix};";
        }
        else
        {
            if (context.IsThrowing)
                context.Checks?.WriteExitCheck();

            Text = context.IsThrowing ? $"return Thrown({exception});" : "assert false;";
        }

        context.Writer.WriteText(Text, counterpart);
        context.Writer.WriteLine();
    }

    /// <summary>
    /// Writes the end of a <see langword="return"/> statement: <c>return;</c>, or, inside a <see langword="try"/> statement that has a <see langword="finally"/> block, the assignment of its pending return and the exit of its block.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="keyword">The counterpart of the added tokens.</param>
    /// <param name="semicolon">The counterpart of the semicolon of <c>return;</c>.</param>
    public static void WriteReturnExit(BodyContext context, Counterpart keyword, Counterpart semicolon)
    {
        if (context.TryRegionStack.FirstOrDefault(p => p.HasFinally) is TryRegion Region)
        {
            string Suffix = Region.Number.ToString(CultureInfo.InvariantCulture);

            context.Writer.WriteText($"w_{Suffix} := true; break {(Region.IsCatch ? "d" : "l")}_{Suffix};", keyword);
            context.Writer.WriteLine();
            return;
        }

        context.Checks?.WriteExitCheck();
        context.Writer.Write("return", keyword);
        context.Writer.Write(";", semicolon);
        context.Writer.WriteLine();
    }

    /// <summary>
    /// Checks that a jump doesn't leave a <see langword="try"/> statement that has a <see langword="finally"/> block.
    /// </summary>
    /// <param name="context">The state of the translation of the body.</param>
    /// <param name="target">The statement that the jump applies to.</param>
    /// <param name="statement">The syntax of the jump.</param>
    /// <exception cref="UnsupportedException">The jump leaves such a statement.</exception>
    /// <remarks>
    /// A break or continue statement must not leave a try statement that has a finally block, since the finally block would not run.
    /// </remarks>
    public static void CheckJumpOutOfFinally(BodyContext context, JumpTarget target, SyntaxNode statement)
    {
        int TargetDepth = context.JumpTargetStack.Count - context.JumpTargetStack.ToList().IndexOf(target);

        if (context.TryRegionStack.Any(p => p.HasFinally && p.JumpDepth >= TargetDepth))
            throw UnsupportedException.Create(UnsupportedCode.JumpOutOfFinally, $"The statement {statement} leaves a try statement that has a finally block.", statement.GetLocation());
    }

    /// <summary>
    /// Writes the <c>static</c> modifier of the translation of an accessor, if the accessor is static.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="accessor">The accessor.</param>
    /// <param name="nameCounterpart">The counterpart of the modifier.</param>
    /// <remarks>
    /// The accessors of a static property are static methods or functions.
    /// </remarks>
    public static void WriteStaticModifier(DafnyWriter writer, IMethodSymbol accessor, Counterpart nameCounterpart)
    {
        if (!accessor.IsStatic)
            return;

        writer.Write("static", nameCounterpart);
        writer.WriteSpace();
    }

    /// <summary>
    /// Writes the names of the parameters that give the nullable forms of type parameters, separated by commas.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="formList">The nullable forms.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="isFirst">Whether nothing is written before them in the list.</param>
    /// <remarks>
    /// &lt;&lt;#nullableForm&gt;&gt; for each nullable form of a method declaration, each preceded by , unless it is the first type parameter.
    /// </remarks>
    public static void WriteNullableForms(DafnyWriter writer, List<NullableForm> formList, Counterpart counterpart, bool isFirst)
    {
        foreach (NullableForm Form in formList)
        {
            if (!isFirst)
            {
                writer.Write(",", counterpart);
                writer.WriteSpace();
            }

            isFirst = false;
            writer.Write(Form.Name, counterpart);
        }
    }
}
