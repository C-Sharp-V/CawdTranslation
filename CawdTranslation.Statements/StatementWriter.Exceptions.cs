namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates <see langword="try"/> statements (see the Exceptions section of the specification).
/// </content>
internal sealed partial class StatementWriter
{
    private const string ExceptionName = "System.Exception";

    // var e_k: <<#exception>>? := null; label l_k: { <<block>> } label d_k: { <<catchClauses>> } <<finally>> if e_k != null { <<exit>> } if w_k { <<returnExit>> }
    private void WriteTry(BodyContext context, TryStatementSyntax statement)
    {
        Action<string, string>? WriteCatches = statement.Catches.Count > 0 ? (suffix, exceptionTrait) => WriteCatchClauses(context, statement, suffix, exceptionTrait) : null;
        Action? WriteFinally = statement.Finally is FinallyClauseSyntax Finally ? () => WriteStatements(context, Finally.Block.Statements) : null;

        WriteTryStatement(context, Counterpart.Of(statement.TryKeyword), () => WriteStatements(context, statement.Block.Statements), WriteCatches, WriteFinally, statement.GetLocation());
    }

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
        WriteTryRegion(context, new TryRegion(Number, IsCatch: false, HasFinally, context.JumpTargetStack.Count), () => BodyText.WriteInBlock(context, TryCounterpart, writeBlock));

        if (writeCatches is not null)
        {
            Writer.WriteText($"label d_{Suffix}:", TryCounterpart);
            Writer.WriteLine();
            WriteTryRegion(context, new TryRegion(Number, IsCatch: true, HasFinally, context.JumpTargetStack.Count), () => BodyText.WriteInBlock(context, TryCounterpart, () => writeCatches(Suffix, ExceptionTrait)));
        }

        if (writeFinally is not null)
            BodyText.WriteInBlock(context, TryCounterpart, writeFinally);

        Writer.WriteText($"if e_{Suffix} != null", TryCounterpart);
        Writer.WriteLine();
        Writer.Write("{", TryCounterpart);
        Writer.WriteLine();
        Writer.Indent();
        BodyText.WriteExceptionExit(context, $"e_{Suffix}", TryCounterpart);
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
            BodyText.WriteReturnExit(context, TryCounterpart, TryCounterpart);
            Writer.Unindent();
            Writer.Write("}", TryCounterpart);
            Writer.WriteLine();
        }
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
        Counterpart CatchCounterpart = Counterpart.Of(clause.CatchKeyword);
        INamedTypeSymbol? Type = GetCatchType(clause);
        string TypeName = Type is null ? exceptionTrait : GetCatchTypeName(Type, clause);

        Writer.WriteText(Type is null ? $"if e_{suffix} != null" : $"if e_{suffix} != null && e_{suffix} is {TypeName}", CatchCounterpart);
        Writer.WriteLine();
        Writer.Write("{", CatchCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        if (clause.Declaration is not null)
            WriteCatchVariable(context, clause.Declaration, Type, TypeName, suffix);

        if (clause.Filter is not null)
            WriteFilterStart(context, clause.Filter);

        Writer.WriteText($"var r_{suffix}: {exceptionTrait} := e_{suffix};", CatchCounterpart);
        Writer.WriteLine();
        Writer.WriteText($"e_{suffix} := null;", CatchCounterpart);
        Writer.WriteLine();

        WriteStatements(context, clause.Block.Statements);

        if (clause.Filter is not null)
        {
            Writer.Unindent();
            Writer.Write("}", Counterpart.Of(clause.CatchKeyword));
            Writer.WriteLine();
        }

        Writer.Unindent();
        Writer.Write("}", Counterpart.Of(clause.Block.CloseBraceToken));
        Writer.WriteLine();
    }

    // The type of the exceptions that a clause catches, or null if it catches any exception.
    private INamedTypeSymbol? GetCatchType(CatchClauseSyntax clause)
        => clause.Declaration is CatchDeclarationSyntax Declaration &&
           sources.GetSemanticModel(clause.SyntaxTree).GetTypeInfo(Declaration.Type).Type is INamedTypeSymbol Type &&
           AttributeRules.GetFullName(Type) != ExceptionName
            ? Type
            : null;

    // var <<#name>>: <<type>> := e_k as <<type>>;, if the declaration has a name. The type is null if the clause catches any exception.
    private void WriteCatchVariable(BodyContext context, CatchDeclarationSyntax declaration, INamedTypeSymbol? type, string typeName, string suffix)
    {
        if (declaration.Identifier == default || sources.GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(declaration) is not ILocalSymbol Local)
            return;

        DafnyWriter Writer = context.Writer;
        Counterpart NameCounterpart = Counterpart.Of(declaration.Identifier);

        Writer.WriteText("var ", NameCounterpart);
        Writer.Write(names.GetLocalName(Local), NameCounterpart);

        // The variable of an exception class with invariants has its subset type, and the converted value.
        if (type is not null && invariants.HasInvariants(type))
        {
            DafnyWriter Exception = new();
            Location ClauseLocation = (declaration.Parent ?? declaration).GetLocation();

            Exception.WriteText($"e_{suffix}", NameCounterpart);
            Writer.WriteText(": ", NameCounterpart);
            types.WriteType(Writer, type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), NameCounterpart, ClauseLocation);
            Writer.WriteText(" := ", NameCounterpart);
            conversions.WriteConvertedValue(Writer, Exception, type, NameCounterpart, ClauseLocation);
            Writer.Write(";", NameCounterpart);
        }
        else
        {
            Writer.WriteText(type is null ? $": {typeName} := e_{suffix};" : $": {typeName} := e_{suffix} as {typeName};", NameCounterpart);
        }

        Writer.WriteLine();
    }

    // if <<filter>> {
    private void WriteFilterStart(BodyContext context, CatchFilterClauseSyntax filter)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart WhenCounterpart = Counterpart.Of(filter.WhenKeyword);
        IOperation Condition = sources.GetOperation<IOperation>(filter.FilterExpression);

        if (Condition.DescendantsAndSelf().Any(CanFilterPartThrow))
            throw UnsupportedException.Create(UnsupportedCode.ExceptionFilter, $"The exception filter {filter.FilterExpression} calls a method that can throw, or contains a throw expression.", filter.GetLocation());

        DafnyWriter Value = hoister.TranslateValue(context, Condition);

        Writer.Write("if", WhenCounterpart);
        Writer.WriteSpace();
        Writer.Append(Value);
        Writer.WriteLine();
        Writer.Write("{", WhenCounterpart);
        Writer.WriteLine();
        Writer.Indent();
    }

    private bool CanFilterPartThrow(IOperation operation)
        => operation is IThrowOperation ||
           (operation is IInvocationOperation Invocation && !members.IsFrameworkFunction(Invocation.TargetMethod) && analysis.CanThrow(members.ResolveMember(Invocation.TargetMethod, Invocation.Syntax.GetLocation())));

    // The name of the trait of System.Exception.
    private string GetExceptionTraitName(Location location)
    {
        INamedTypeSymbol Exception = sources.FindType(ExceptionName)
            ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, "The type System.Exception is not found.", location);

        dependencies.RequireType(Exception);
        return names.GetTypeName(Exception, IdentifierKind.Trait, location);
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

    // The name of the trait of the type of a catch clause, which must be System.Exception or a class that derives from it.
    private string GetCatchTypeName(INamedTypeSymbol type, CatchClauseSyntax clause)
    {
        DafnyWriter Name = new();

        conversions.WriteNonNullTypeName(Name, type, Counterpart.Of(clause.CatchKeyword), clause.GetLocation());
        return Name.ToFile(string.Empty).Content;
    }
}
