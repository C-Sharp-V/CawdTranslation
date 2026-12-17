namespace CSharpV.Cawd.Translation;

using System;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates <see langword="throw"/> and <see langword="try"/> statements, throw expressions and exception exits (see the Throw Statement, Try Statement, Throw Expression and Exception Exits sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string ExceptionName = "System.Exception";

    // A throw of an argument exception is translated to assert false;, and its exception is not evaluated. Another exception is evaluated into a temporary
    // variable, followed by an exception exit, and throw; in a catch block is an exception exit with the handled exception.
    private void WriteThrow(BodyContext context, ExpressionSyntax? exception, Counterpart keyword)
    {
        if (exception is null)
        {
            TryRegion Region = context.TryRegionStack.First(p => p.IsCatch);

            WriteExceptionExit(context, $"r_{Region.Number.ToString(CultureInfo.InvariantCulture)}", keyword);
            return;
        }

        IOperation Exception = GetOperation<IOperation>(exception);

        if (TypeRules.IsArgumentException(Exception.Type))
        {
            context.Writer.WriteText("assert false;", keyword);
            context.Writer.WriteLine();
            return;
        }

        INamedTypeSymbol Type = Exception.Type as INamedTypeSymbol ?? throw new InvalidOperationException($"The exception {exception} has no type.");
        DafnyWriter Value = TranslateValue(context, Exception, isDirect: true);
        string Temporary = context.CreateTemporary();

        WriteTemporary(context, Temporary, p => WriteNonNullTypeName(p, Type, keyword, exception.GetLocation()), Value, keyword);
        WriteExceptionExit(context, Temporary, keyword);
    }

    // A throw expression in a branch of a hoisted operator is translated as a throw statement in the block of its branch.
    private void WriteThrowOperation(BodyContext context, IThrowOperation throwOperation)
    {
        Counterpart Keyword = throwOperation.Syntax is ThrowExpressionSyntax Syntax ? Counterpart.Of(Syntax.ThrowKeyword) : Counterpart.Of(throwOperation.Syntax);

        WriteThrow(context, (throwOperation.Syntax as ThrowExpressionSyntax)?.Expression, Keyword);
    }

    /// <summary>
    /// Writes an exception exit: the assignment of the exception and the exit of the block of the innermost <see langword="try"/> statement, <c>return Thrown(&lt;&lt;exception&gt;&gt;);</c> in a method that can throw, and <c>assert false;</c> otherwise.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="exception">The translated exception.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    private static void WriteExceptionExit(BodyContext context, string exception, Counterpart counterpart)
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
    private static void WriteReturnExit(BodyContext context, Counterpart keyword, Counterpart semicolon)
    {
        if (context.TryRegionStack.FirstOrDefault(p => p.HasFinally) is TryRegion Region)
        {
            string Suffix = Region.Number.ToString(CultureInfo.InvariantCulture);

            context.Writer.WriteText($"w_{Suffix} := true; break {(Region.IsCatch ? "d" : "l")}_{Suffix};", keyword);
            context.Writer.WriteLine();
            return;
        }

        context.Writer.Write("return", keyword);
        context.Writer.Write(";", semicolon);
        context.Writer.WriteLine();
    }

    // A break or continue statement must not leave a try statement that has a finally block, since the finally block would not run.
    private static void CheckJumpOutOfFinally(BodyContext context, JumpTarget target, SyntaxNode statement)
    {
        int TargetDepth = context.JumpTargetStack.Count - context.JumpTargetStack.ToList().IndexOf(target);

        if (context.TryRegionStack.Any(p => p.HasFinally && p.JumpDepth >= TargetDepth))
            throw UnsupportedException.Create(UnsupportedCode.JumpOutOfFinally, $"The statement {statement} leaves a try statement that has a finally block.", statement.GetLocation());
    }

    // var e_k: <<#exception>>? := null; label l_k: { <<block>> } label d_k: { <<catchClauses>> } <<finally>> if e_k != null { <<exit>> } if w_k { <<returnExit>> }
    private void WriteTry(BodyContext context, TryStatementSyntax statement)
    {
        Action<string, string>? WriteCatches = statement.Catches.Count > 0 ? (suffix, exceptionTrait) => WriteCatchClauses(context, statement, suffix, exceptionTrait) : null;
        Action? WriteFinally = statement.Finally is FinallyClauseSyntax Finally ? () => WriteStatements(context, Finally.Block.Statements) : null;

        WriteTryStatement(context, Counterpart.Of(statement.TryKeyword), () => WriteStatements(context, statement.Block.Statements), WriteCatches, WriteFinally, statement.GetLocation());
    }

    /// <summary>
    /// Writes the translation of a <see langword="try"/> statement, or of the <see langword="try"/> statement that a <see langword="using"/> or <see langword="lock"/> statement gives.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="writeBlock">Writes the statements of the <see langword="try"/> block.</param>
    /// <param name="writeCatches">Writes the <see langword="catch"/> clauses, with the suffix of the statement and the name of the trait of System.Exception, or <see langword="null"/> if there is none.</param>
    /// <param name="writeFinally">Writes the statements of the <see langword="finally"/> block, or <see langword="null"/> if there is none.</param>
    /// <param name="location">The location reported if System.Exception is not found.</param>
    private void WriteTryStatement(BodyContext context, Counterpart counterpart, Action writeBlock, Action<string, string>? writeCatches, Action? writeFinally, Location location)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart TryCounterpart = counterpart;
        int Number = ++context.TryCount;
        string Suffix = Number.ToString(CultureInfo.InvariantCulture);
        bool HasFinally = writeFinally is not null;
        string ExceptionTrait = GetExceptionTraitName(location);

        Writer.WriteText($"var e_{Suffix}: {ExceptionTrait}? := null;", TryCounterpart);
        Writer.WriteLine();

        if (HasFinally)
        {
            Writer.WriteText($"var w_{Suffix}: bool := false;", TryCounterpart);
            Writer.WriteLine();
        }

        Writer.WriteText($"label l_{Suffix}:", TryCounterpart);
        Writer.WriteLine();
        WriteTryRegion(context, new TryRegion(Number, IsCatch: false, HasFinally, context.JumpTargetStack.Count), () => WriteInBlock(Writer, TryCounterpart, writeBlock));

        if (writeCatches is not null)
        {
            Writer.WriteText($"label d_{Suffix}:", TryCounterpart);
            Writer.WriteLine();
            WriteTryRegion(context, new TryRegion(Number, IsCatch: true, HasFinally, context.JumpTargetStack.Count), () => WriteInBlock(Writer, TryCounterpart, () => writeCatches(Suffix, ExceptionTrait)));
        }

        if (writeFinally is not null)
            WriteInBlock(Writer, TryCounterpart, writeFinally);

        Writer.WriteText($"if e_{Suffix} != null", TryCounterpart);
        Writer.WriteLine();
        Writer.Write("{", TryCounterpart);
        Writer.WriteLine();
        Writer.Indent();
        WriteExceptionExit(context, $"e_{Suffix}", TryCounterpart);
        Writer.Unindent();
        Writer.Write("}", TryCounterpart);
        Writer.WriteLine();

        if (HasFinally)
        {
            Writer.WriteText($"if w_{Suffix}", TryCounterpart);
            Writer.WriteLine();
            Writer.Write("{", TryCounterpart);
            Writer.WriteLine();
            Writer.Indent();
            WriteReturnExit(context, TryCounterpart, TryCounterpart);
            Writer.Unindent();
            Writer.Write("}", TryCounterpart);
            Writer.WriteLine();
        }
    }

    // { <<content>> }
    private static void WriteInBlock(DafnyWriter writer, Counterpart counterpart, Action write)
    {
        writer.Write("{", counterpart);
        writer.WriteLine();
        writer.Indent();
        write();
        writer.Unindent();
        writer.Write("}", counterpart);
        writer.WriteLine();
    }

    private static void WriteTryRegion(BodyContext context, TryRegion region, Action write)
    {
        context.TryRegionStack.Push(region);

        try
        {
            write();
        }
        finally
        {
            _ = context.TryRegionStack.Pop();
        }
    }

    // The name of the trait of System.Exception.
    private string GetExceptionTraitName(Location location)
    {
        INamedTypeSymbol Exception = compilations.Select(p => p.GetTypeByMetadataName(ExceptionName)).FirstOrDefault(p => p is not null)
            ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, "The type System.Exception is not found.", location);

        RequireType(Exception);
        return GetTypeName(Exception, IdentifierKind.Trait, location);
    }

    // The catch clauses, as an else if chain, or as consecutive if statements if a clause has a filter.
    private void WriteCatchClauses(BodyContext context, TryStatementSyntax statement, string suffix, string exceptionTrait)
    {
        bool HasFilter = statement.Catches.Any(p => p.Filter is not null);
        int OpenCount = 0;

        for (int i = 0; i < statement.Catches.Count; i++)
        {
            CatchClauseSyntax Catch = statement.Catches[i];

            if (i > 0 && !HasFilter)
            {
                context.Writer.Write("else", Counterpart.Of(Catch.CatchKeyword));
                context.Writer.WriteLine();
                context.Writer.Write("{", Counterpart.Of(Catch.CatchKeyword));
                context.Writer.WriteLine();
                context.Writer.Indent();
                OpenCount++;
            }

            WriteCatchClause(context, Catch, suffix, exceptionTrait);
        }

        for (int i = 0; i < OpenCount; i++)
        {
            context.Writer.Unindent();
            context.Writer.Write("}", Counterpart.Of(statement.TryKeyword));
            context.Writer.WriteLine();
        }
    }

    // if e_k != null && e_k is <<type>> { var r_k: <<#exception>> := e_k; var <<#name>>: <<type>> := e_k as <<type>>; e_k := null; <<handler>> }, with the test
    // of the filter after the declaration of the variable.
    private void WriteCatchClause(BodyContext context, CatchClauseSyntax clause, string suffix, string exceptionTrait)
    {
        DafnyWriter Writer = context.Writer;
        SemanticModel Model = GetSemanticModel(clause.SyntaxTree);
        Counterpart CatchCounterpart = Counterpart.Of(clause.CatchKeyword);
        INamedTypeSymbol? Type = clause.Declaration is CatchDeclarationSyntax Declaration ? Model.GetTypeInfo(Declaration.Type).Type as INamedTypeSymbol : null;
        bool IsAll = Type is null || AttributeRules.GetFullName(Type) == ExceptionName;
        ILocalSymbol? Local = clause.Declaration is CatchDeclarationSyntax Named && Named.Identifier != default ? Model.GetDeclaredSymbol(Named) as ILocalSymbol : null;
        string TypeName = Type is null || IsAll ? exceptionTrait : GetCatchTypeName(Type, clause);

        Writer.WriteText(IsAll ? $"if e_{suffix} != null" : $"if e_{suffix} != null && e_{suffix} is {TypeName}", CatchCounterpart);
        Writer.WriteLine();
        Writer.Write("{", CatchCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        if (Local is not null && clause.Declaration is CatchDeclarationSyntax WithName)
        {
            Counterpart NameCounterpart = Counterpart.Of(WithName.Identifier);

            Writer.WriteText("var ", NameCounterpart);
            Writer.Write(GetLocalName(Local), NameCounterpart);

            // The variable of an exception class with invariants has its subset type, and the converted value.
            if (!IsAll && Type is not null && HasInvariants(Type))
            {
                DafnyWriter Exception = new();

                Exception.WriteText($"e_{suffix}", NameCounterpart);
                Writer.WriteText(": ", NameCounterpart);
                WriteType(Writer, Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), NameCounterpart, clause.GetLocation());
                Writer.WriteText(" := ", NameCounterpart);
                WriteConvertedValue(Writer, Exception, Type, NameCounterpart, clause.GetLocation());
                Writer.Write(";", NameCounterpart);
            }
            else
            {
                Writer.WriteText(IsAll ? $": {TypeName} := e_{suffix};" : $": {TypeName} := e_{suffix} as {TypeName};", NameCounterpart);
            }

            Writer.WriteLine();
        }

        bool IsFiltered = clause.Filter is not null;

        if (clause.Filter is CatchFilterClauseSyntax Filter)
        {
            IOperation Condition = GetOperation<IOperation>(Filter.FilterExpression);

            if (Condition.DescendantsAndSelf().Any(p => p is IThrowOperation || (p is IInvocationOperation Invocation && !IsFrameworkFunction(Invocation.TargetMethod) && CanThrow(ResolveMember(Invocation.TargetMethod, Invocation.Syntax.GetLocation())))))
                throw UnsupportedException.Create(UnsupportedCode.ExceptionFilter, $"The exception filter {Filter.FilterExpression} calls a method that can throw, or contains a throw expression.", Filter.GetLocation());

            DafnyWriter Value = TranslateValue(context, Condition);

            Writer.Write("if", Counterpart.Of(Filter.WhenKeyword));
            Writer.WriteSpace();
            Writer.Append(Value);
            Writer.WriteLine();
            Writer.Write("{", Counterpart.Of(Filter.WhenKeyword));
            Writer.WriteLine();
            Writer.Indent();
        }

        Writer.WriteText($"var r_{suffix}: {exceptionTrait} := e_{suffix};", CatchCounterpart);
        Writer.WriteLine();
        Writer.WriteText($"e_{suffix} := null;", CatchCounterpart);
        Writer.WriteLine();

        WriteStatements(context, clause.Block.Statements);

        if (IsFiltered)
        {
            Writer.Unindent();
            Writer.Write("}", Counterpart.Of(clause.CatchKeyword));
            Writer.WriteLine();
        }

        Writer.Unindent();
        Writer.Write("}", Counterpart.Of(clause.Block.CloseBraceToken));
        Writer.WriteLine();
    }

    // The name of the trait of the type of a catch clause, which must be System.Exception or a class that derives from it.
    private string GetCatchTypeName(INamedTypeSymbol type, CatchClauseSyntax clause)
    {
        DafnyWriter Name = new();

        WriteNonNullTypeName(Name, type, Counterpart.Of(clause.CatchKeyword), clause.GetLocation());
        return Name.ToFile(string.Empty).Content;
    }

    // left, if it cannot be null; (if left != null then left else right) otherwise, or the hoisted operator if right contains a hoisted part or is a throw expression.
    private void WriteCoalesce(DafnyWriter writer, ICoalesceOperation coalesce)
    {
        Counterpart OperatorCounterpart = coalesce.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(coalesce.Syntax);
        ITypeSymbol LeftType = OperationRules.GetDeclaredType(coalesce.Value);

        if (TypeRules.IsNullableValueType(LeftType))
        {
            WriteNullableCoalesce(writer, coalesce, OperatorCounterpart);
            return;
        }

        if (TryWriteExternalValueCoalesce(writer, coalesce, LeftType, OperatorCounterpart))
            return;

        if (LeftType.TypeKind is not (TypeKind.Class or TypeKind.Interface or TypeKind.Array))
            throw UnsupportedException.Create(UnsupportedCode.NullCoalescingOperand, $"The left operand {coalesce.Value.Syntax} of ?? has a type that is not supported.", coalesce.Syntax.GetLocation());

        if (!TypeRules.CanBeNull(LeftType))
        {
            WriteValue(writer, coalesce.Value);
            return;
        }

        DafnyWriter Left = new();
        WriteValue(Left, coalesce.Value);

        if (IsHoistedOperand(coalesce.WhenNull))
        {
            BodyContext Context = GetCurrentBody(coalesce);
            DafnyWriter Main = Context.Writer;
            ITypeSymbol Type = coalesce.Type ?? LeftType;
            string Temporary = Context.CreateTemporary();

            WriteTemporary(Context, Temporary, p => WriteType(p, Type, OperatorCounterpart, coalesce.Syntax.GetLocation()), value: null, OperatorCounterpart);
            Main.WriteText("if ", OperatorCounterpart);
            Main.Append(Left);
            Main.WriteText(" != null", OperatorCounterpart);
            Main.WriteLine();
            Main.Write("{", OperatorCounterpart);
            Main.WriteLine();
            Main.Indent();
            Main.WriteText($"{Temporary} := ", OperatorCounterpart);
            Main.Append(Left);
            Main.Write(";", OperatorCounterpart);
            Main.WriteLine();
            Main.Unindent();
            Main.Write("}", OperatorCounterpart);
            Main.WriteLine();
            Main.Write("else", OperatorCounterpart);
            Main.WriteLine();
            WriteHoistedAssignmentBlock(Main, Temporary, coalesce.WhenNull, OperatorCounterpart);
            writer.Write(Temporary, OperatorCounterpart);
            return;
        }

        writer.WriteText("(if ", OperatorCounterpart);
        writer.Append(Left);
        writer.WriteText(" != null then ", OperatorCounterpart);
        writer.Append(Left);
        writer.WriteText(" else ", OperatorCounterpart);
        WriteValue(writer, coalesce.WhenNull);
        writer.Write(")", OperatorCounterpart);
    }
}
