namespace CSharpV.Cawd.Translation;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Decides which methods are pure methods, and translates them to Dafny functions (see the Pure Methods section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // <<static>> function <<#name>><<typeParameters>>(<<parameters>>): <<returnType>>, with the clauses of the method, reads * unless it is state-free, and its
    // expression as body.
    private void WritePureMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax, string name, Counterpart nameCounterpart)
    {
        BodyText.WriteStaticModifier(writer, method, nameCounterpart);
        writer.Write("function", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        WriteMethodTypeParameters(writer, method, syntax.TypeParameterList, nameCounterpart);
        ParameterLists.WriteParameters(writer, method, syntax.ParameterList);
        writer.WriteText(": ", nameCounterpart);
        WriteFunctionResultType(writer, method.ReturnType, Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), method, nameCounterpart);
        writer.WriteLine();
        Contracts.WriteRequiresClauses(writer, method);
        WriteFunctionTail(writer, method, Analysis.IsStateFreePureMethod(method), nameCounterpart);
        WritePureMethodBody(writer, method, nameCounterpart);
    }

    // reads * unless the function is state-free, followed by its ensures clauses.
    private void WriteFunctionTail(DafnyWriter writer, IMethodSymbol member, bool isStateFree, Counterpart nameCounterpart)
    {
        if (!isStateFree)
        {
            writer.Indent();
            writer.WriteText("reads *", nameCounterpart);
            writer.WriteLine();
            writer.Unindent();
        }

        Contracts.WriteEnsuresClauses(writer, member, isThrowing: false, isFunction: true);
    }

    private void WritePureMethodBody(DafnyWriter writer, IMethodSymbol method, Counterpart nameCounterpart)
    {
        if (Analysis.GetPureGetterExpression(method) is not IOperation Expression)
            throw new InvalidOperationException($"The pure method {method.ToDisplayString()} has no expression.");

        WriteFunctionBody(writer, Expression, nameCounterpart);
    }
}
