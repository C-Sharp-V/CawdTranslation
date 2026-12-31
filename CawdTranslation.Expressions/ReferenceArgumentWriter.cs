namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the calls of methods with <see langword="out"/> and <see langword="ref"/> arguments (see the Calls With Out and Ref Arguments section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="boxed">The boxed local variables.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="resultFacts">Writes what the result of a call says about the function that names it.</param>
internal sealed class ReferenceArgumentWriter(DafnyNames names, MethodAnalysis analysis, TypeWriter types, BoxedVariables boxed, ValueHoister hoister, CallResultFacts resultFacts)
{
    /// <summary>
    /// Checks that the targets of the <see langword="out"/> and <see langword="ref"/> arguments of a call are distinct variables: local variables, <see langword="out"/> or <see langword="ref"/> parameters, declarations or discards.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <exception cref="UnsupportedException">A target is not supported.</exception>
    public void CheckReferenceArguments(List<IArgumentOperation> arguments)
    {
        HashSet<ISymbol> TargetSet = new(SymbolEqualityComparer.Default);

        foreach (IArgumentOperation Argument in arguments)
        {
            if (!TryGetReferenceTarget(Argument.Value, out ISymbol? Target))
                throw UnsupportedException.Create(UnsupportedCode.RefArgumentTarget, $"The argument {Argument.Value.Syntax} of the parameter {Argument.Parameter?.Name} is not a local variable, a ref or out parameter, a declaration or a discard.", Argument.Value.Syntax.GetLocation());

            if (Target is ILocalSymbol Local && boxed.IsBoxed(Local))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The variable {Local.Name} is captured by a closure and assigned, and is passed as a ref or out argument.", Argument.Value.Syntax.GetLocation());

            if (Target is not null && !TargetSet.Add(Target))
                throw UnsupportedException.Create(UnsupportedCode.DuplicateRefArgument, $"The variable {Target.Name} is passed more than once as a ref or out argument.", Argument.Value.Syntax.GetLocation());
        }
    }

    /// <summary>
    /// Writes the call of a method with <see langword="out"/> or <see langword="ref"/> arguments: the declaration of temporary variables with its results, followed by the assignments of the targets. The results of a method that can throw are the <c>Outcome</c> of a tuple, followed by the test of a thrown exception.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The call.</param>
    /// <param name="method">The called method.</param>
    /// <param name="call">The translated call.</param>
    /// <param name="referenceArguments">The <see langword="out"/> and <see langword="ref"/> arguments.</param>
    /// <exception cref="UnsupportedException">The type of a result is not supported.</exception>
    /// <remarks>
    /// var &lt;&lt;temporary0&gt;&gt;: &lt;&lt;returnType&gt;&gt;, &lt;&lt;temporary1&gt;&gt;: &lt;&lt;type1&gt;&gt;, ... := &lt;&lt;call&gt;&gt;; followed by the assignments of the targets, or, for a method that can
    /// throw, the Outcome of a tuple and the test of a thrown exception.
    /// </remarks>
    public void WriteReferenceCallResult(DafnyWriter writer, IInvocationOperation invocation, IMethodSymbol method, DafnyWriter call, List<IArgumentOperation> referenceArguments)
    {
        BodyContext Context = hoister.GetCurrentBody(invocation);

        Context.Checks?.WriteCallCheck(Counterpart.Of(invocation.Syntax));

        if (analysis.CanThrow(method))
            WriteThrowingCallResult(writer, Context, invocation, call, referenceArguments);
        else
            WriteDirectCallResult(writer, Context, invocation, call, referenceArguments);
    }

    // The call of a method that can throw returns a single outcome, whose value is a tuple.
    private void WriteThrowingCallResult(DafnyWriter writer, BodyContext context, IInvocationOperation invocation, DafnyWriter call, List<IArgumentOperation> referenceArguments)
    {
        Counterpart CallCounterpart = Counterpart.Of(invocation.Syntax);
        ITypeSymbol? ReturnType = TypeRules.GetResultType(invocation.TargetMethod);

        CheckReferenceArgumentsInTry(invocation, referenceArguments);

        string Temporary = context.CreateTemporary();

        BodyText.WriteTemporary(context, Temporary, p => WriteReferenceOutcome(p, ReturnType, referenceArguments, CallCounterpart), call, CallCounterpart);
        context.Writer.WriteText($"if {Temporary}.Thrown?", CallCounterpart);
        context.Writer.WriteLine();
        context.Writer.Write("{", CallCounterpart);
        context.Writer.WriteLine();
        context.Writer.Indent();
        BodyText.WriteExceptionExit(context, $"{Temporary}.exception", CallCounterpart);
        context.Writer.Unindent();
        context.Writer.Write("}", CallCounterpart);
        context.Writer.WriteLine();

        // The targets can be variables that the arguments read.
        resultFacts.WriteFact(context.Writer, invocation, invocation.TargetMethod, call.Text, $"{Temporary}.value.0", CallCounterpart);

        for (int i = 0; i < referenceArguments.Count; i++)
            WriteTargetAssignment(context, referenceArguments[i].Value, $"{Temporary}.value.{(i + 1).ToString(CultureInfo.InvariantCulture)}");

        if (ReturnType is not null)
            writer.WriteText($"{Temporary}.value.0", CallCounterpart);
    }

    // The call of a method that cannot throw returns the result, if any, and the values of the arguments.
    private void WriteDirectCallResult(DafnyWriter writer, BodyContext context, IInvocationOperation invocation, DafnyWriter call, List<IArgumentOperation> referenceArguments)
    {
        Counterpart CallCounterpart = Counterpart.Of(invocation.Syntax);
        ITypeSymbol? ReturnType = TypeRules.GetResultType(invocation.TargetMethod);
        List<(string Name, ITypeSymbol Type)> TemporaryList = [];

        if (ReturnType is not null)
            TemporaryList.Add((context.CreateTemporary(), ReturnType));

        foreach (IArgumentOperation Argument in referenceArguments)
            TemporaryList.Add((context.CreateTemporary(), Argument.Parameter?.Type ?? throw new InvalidOperationException($"The argument {Argument.Syntax} has no parameter.")));

        WriteMultipleTemporaries(context, TemporaryList, call, CallCounterpart, invocation.Syntax.GetLocation());

        resultFacts.WriteFact(context.Writer, invocation, invocation.TargetMethod, call.Text, TemporaryList[0].Name, CallCounterpart);

        int First = ReturnType is null ? 0 : 1;

        for (int i = 0; i < referenceArguments.Count; i++)
            WriteTargetAssignment(context, referenceArguments[i].Value, TemporaryList[First + i].Name);

        if (ReturnType is not null)
            writer.Write(TemporaryList[0].Name, CallCounterpart);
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

    // Outcome<(<<returnType>>, <<type1>>, ..., <<typeN>>)>, with () as the return type of a method that returns void.
    private void WriteReferenceOutcome(DafnyWriter writer, ITypeSymbol? returnType, List<IArgumentOperation> referenceArguments, Counterpart counterpart)
    {
        writer.WriteText("Outcome<(", counterpart);

        if (returnType is null)
            writer.WriteText("()", counterpart);
        else
            types.WriteType(writer, returnType, counterpart, Location.None);

        foreach (IArgumentOperation Argument in referenceArguments)
        {
            writer.WriteText(", ", counterpart);
            types.WriteType(writer, Argument.Parameter?.Type ?? throw new InvalidOperationException($"The argument {Argument.Syntax} has no parameter."), counterpart, Location.None);
        }

        writer.WriteText(")>", counterpart);
    }

    // <<#target>> := <<value>>; for a variable or a declaration, which is declared before the statement, and nothing for a discard.
    private void WriteTargetAssignment(BodyContext context, IOperation target, string value)
    {
        DafnyWriter Main = context.Writer;
        Counterpart TargetCounterpart = Counterpart.Of(target.Syntax);

        if (!TryGetReferenceTarget(target, out ISymbol? Symbol) || Symbol is null)
            return;

        Main.Write(Symbol is ILocalSymbol Local ? names.GetLocalName(Local) : names.GetParameterName((IParameterSymbol)Symbol), TargetCounterpart);
        Main.WriteText($" := {value};", TargetCounterpart);
        Main.WriteLine();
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
                types.WriteType(Main, temporaryList[i].Type, counterpart, location);
            }
        }

        Main.WriteText(" := ", counterpart);
        Main.Append(call);
        Main.Write(";", counterpart);
        Main.WriteLine();
    }

    // The variable of a target, or null for a discard.
    private static bool TryGetReferenceTarget(IOperation value, out ISymbol? target)
    {
        target = value switch
        {
            ILocalReferenceOperation Local => Local.Local,
            IParameterReferenceOperation Parameter when DeclarationRules.IsReferenceParameter(Parameter.Parameter) => Parameter.Parameter,
            IDeclarationExpressionOperation { Expression: ILocalReferenceOperation Local } => Local.Local,
            _ => null,
        };

        return target is not null || value is IDiscardOperation or IDeclarationExpressionOperation { Expression: IDiscardOperation };
    }
}
