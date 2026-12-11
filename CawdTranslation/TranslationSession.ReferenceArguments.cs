namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates calls with <see langword="out"/> and <see langword="ref"/> arguments, whose values are returned by the call and assigned to their targets (see the Calls With Out and Ref Arguments section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private static bool HasReferenceArguments(IInvocationOperation invocation)
        => invocation.Arguments.Any(p => p.Parameter is IParameterSymbol { RefKind: RefKind.Ref or RefKind.Out });

    // The targets of out and ref arguments are local variables, out or ref parameters, declarations or discards, and are distinct variables.
    private void CheckReferenceArguments(List<IArgumentOperation> arguments)
    {
        HashSet<ISymbol> TargetSet = new(SymbolEqualityComparer.Default);

        foreach (IArgumentOperation Argument in arguments)
        {
            if (!TryGetReferenceTarget(Argument.Value, out ISymbol? Target))
                throw UnsupportedException.Create(UnsupportedCode.RefArgumentTarget, $"The argument {Argument.Value.Syntax} of the parameter {Argument.Parameter?.Name} is not a local variable, a ref or out parameter, a declaration or a discard.", Argument.Value.Syntax.GetLocation());

            if (Target is ILocalSymbol Local && IsBoxed(Local))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The variable {Local.Name} is captured by a closure and assigned, and is passed as a ref or out argument.", Argument.Value.Syntax.GetLocation());

            if (Target is not null && !TargetSet.Add(Target))
                throw UnsupportedException.Create(UnsupportedCode.DuplicateRefArgument, $"The variable {Target.Name} is passed more than once as a ref or out argument.", Argument.Value.Syntax.GetLocation());
        }
    }

    // When a method throws, its ref and out arguments keep their values in the translation, while C# can have assigned them: in a try block, where the code
    // that handles the exception can read them, they must be variables declared in that block.
    private static void CheckReferenceArgumentsInTry(IInvocationOperation invocation, List<IArgumentOperation> arguments)
    {
        IEnumerable<BlockSyntax> TryBlocks = invocation.Syntax.Ancestors()
                                                              .TakeWhile(p => p is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax))
                                                              .OfType<TryStatementSyntax>()
                                                              .Select(p => p.Block)
                                                              .Where(p => p.Span.Contains(invocation.Syntax.Span));

        foreach (BlockSyntax Block in TryBlocks)
            foreach (IArgumentOperation Argument in arguments)
                if (TryGetReferenceTarget(Argument.Value, out ISymbol? Target) && Target is not null && !Target.DeclaringSyntaxReferences.Any(p => p.SyntaxTree == Block.SyntaxTree && Block.Span.Contains(p.Span)))
                    throw UnsupportedException.Create(UnsupportedCode.RefArgumentInTry, $"The variable {Target.Name} is passed as a ref or out argument of a method that can throw, in a try block, but is declared outside that block.", Argument.Value.Syntax.GetLocation());
    }

    // The variable of a target, or null for a discard.
    private static bool TryGetReferenceTarget(IOperation value, out ISymbol? target)
    {
        target = value switch
        {
            ILocalReferenceOperation Local => Local.Local,
            IParameterReferenceOperation Parameter when IsReferenceParameter(Parameter.Parameter) => Parameter.Parameter,
            IDeclarationExpressionOperation { Expression: ILocalReferenceOperation Local } => Local.Local,
            _ => null,
        };

        return target is not null || value is IDiscardOperation or IDeclarationExpressionOperation { Expression: IDiscardOperation };
    }

    // var <<temporary0>>: <<returnType>>, <<temporary1>>: <<type1>>, ... := <<call>>; followed by the assignments of the targets, or, for a method that can
    // throw, the Outcome of a tuple and the test of a thrown exception.
    private void WriteReferenceCallResult(DafnyWriter writer, IInvocationOperation invocation, IMethodSymbol method, DafnyWriter call, List<IArgumentOperation> referenceArguments)
    {
        BodyContext Context = GetCurrentBody(invocation);
        Counterpart CallCounterpart = Counterpart.Of(invocation.Syntax);
        ITypeSymbol? ReturnType = GetResultType(invocation.TargetMethod);
        DafnyWriter Result = new();

        if (CanThrow(method))
        {
            CheckReferenceArgumentsInTry(invocation, referenceArguments);

            string Temporary = Context.CreateTemporary();

            WriteTemporary(Context, Temporary, p => WriteReferenceOutcome(p, ReturnType, referenceArguments, CallCounterpart), call, CallCounterpart);
            Context.Writer.WriteText($"if {Temporary}.Thrown?", CallCounterpart);
            Context.Writer.WriteLine();
            Context.Writer.Write("{", CallCounterpart);
            Context.Writer.WriteLine();
            Context.Writer.Indent();
            WriteExceptionExit(Context, $"{Temporary}.exception", CallCounterpart);
            Context.Writer.Unindent();
            Context.Writer.Write("}", CallCounterpart);
            Context.Writer.WriteLine();

            for (int i = 0; i < referenceArguments.Count; i++)
                WriteTargetAssignment(Context, referenceArguments[i].Value, $"{Temporary}.value.{(i + 1).ToString(CultureInfo.InvariantCulture)}");

            if (ReturnType is not null)
                Result.WriteText($"{Temporary}.value.0", CallCounterpart);
        }
        else
        {
            List<(string Name, ITypeSymbol Type)> TemporaryList = [];

            if (ReturnType is not null)
                TemporaryList.Add((Context.CreateTemporary(), ReturnType));

            foreach (IArgumentOperation Argument in referenceArguments)
                TemporaryList.Add((Context.CreateTemporary(), Argument.Parameter?.Type ?? throw new InvalidOperationException($"The argument {Argument.Syntax} has no parameter.")));

            WriteMultipleTemporaries(Context, TemporaryList, call, CallCounterpart, invocation.Syntax.GetLocation());

            int First = ReturnType is null ? 0 : 1;

            for (int i = 0; i < referenceArguments.Count; i++)
                WriteTargetAssignment(Context, referenceArguments[i].Value, TemporaryList[First + i].Name);

            if (ReturnType is not null)
                Result.Write(TemporaryList[0].Name, CallCounterpart);
        }

        writer.Append(Result);
    }

    // Outcome<(<<returnType>>, <<type1>>, ..., <<typeN>>)>, with () as the return type of a method that returns void.
    private void WriteReferenceOutcome(DafnyWriter writer, ITypeSymbol? returnType, List<IArgumentOperation> referenceArguments, Counterpart counterpart)
    {
        writer.WriteText("Outcome<(", counterpart);

        if (returnType is null)
            writer.WriteText("()", counterpart);
        else
            WriteType(writer, returnType, counterpart, Location.None);

        foreach (IArgumentOperation Argument in referenceArguments)
        {
            writer.WriteText(", ", counterpart);
            WriteType(writer, Argument.Parameter?.Type ?? throw new InvalidOperationException($"The argument {Argument.Syntax} has no parameter."), counterpart, Location.None);
        }

        writer.WriteText(")>", counterpart);
    }

    // var <<temporary0>>: <<type0>>, ..., <<temporaryN>>: <<typeN>> := <<call>>;, or the assignment of the temporary variables at the end of a loop body.
    private void WriteMultipleTemporaries(BodyContext context, List<(string Name, ITypeSymbol Type)> temporaryList, DafnyWriter call, Counterpart counterpart, Location location)
    {
        DafnyWriter Main = context.Writer;

        if (!context.IsReassigning)
        {
            Main.Write("var", counterpart);
            Main.WriteSpace();
        }

        for (int i = 0; i < temporaryList.Count; i++)
        {
            if (i > 0)
                Main.WriteText(", ", counterpart);

            Main.Write(temporaryList[i].Name, counterpart);

            if (!context.IsReassigning)
            {
                Main.WriteText(": ", counterpart);
                WriteType(Main, temporaryList[i].Type, counterpart, location);
            }
        }

        Main.WriteText(" := ", counterpart);
        Main.Append(call);
        Main.Write(";", counterpart);
        Main.WriteLine();
    }

    // <<#target>> := <<value>>; for a variable or a declaration, which is declared before the statement, and nothing for a discard.
    private void WriteTargetAssignment(BodyContext context, IOperation target, string value)
    {
        DafnyWriter Main = context.Writer;
        Counterpart TargetCounterpart = Counterpart.Of(target.Syntax);

        if (!TryGetReferenceTarget(target, out ISymbol? Symbol) || Symbol is null)
            return;

        Main.Write(Symbol is ILocalSymbol Local ? GetLocalName(Local) : GetParameterName((IParameterSymbol)Symbol), TargetCounterpart);
        Main.WriteText($" := {value};", TargetCounterpart);
        Main.WriteLine();
    }
}
