namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the lambdas and the method groups converted to <c>Func</c> types (see the Lambdas section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="argumentLists">Translates the arguments of calls.</param>
/// <param name="closures">Translates the lambdas and the method groups converted to closure types to classes.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class LambdaWriter(SourceCompilations sources, DafnyNames names, MethodAnalysis analysis, TypeWriter types, CallParts parts, TranslationState state, ParameterWriter parameterLists, ArgumentWriter argumentLists, ClosureWriter closures, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes a lambda or a method group converted to a delegate type.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The conversion.</param>
    /// <exception cref="UnsupportedException">The conversion is not supported.</exception>
    public void WriteDelegateCreation(DafnyWriter writer, IDelegateCreationOperation creation)
    {
        if (TypeRules.IsClosureType(creation.Type))
        {
            closures.WriteClosureCreation(writer, creation);
            return;
        }

        Location CreationLocation = creation.Syntax.GetLocation();

        if (creation.Target is IMethodReferenceOperation Reference && IsFunctionMethodGroup(creation, Reference))
        {
            WriteMethodGroupLambda(writer, creation, Reference);
            return;
        }

        if (creation.Target is IMethodReferenceOperation)
            throw UnsupportedException.Create(UnsupportedCode.MethodGroupConversion, $"The method {creation.Target.Syntax} is converted to {creation.Type?.ToDisplayString()}: only lambdas, and the method groups of framework functions and pure methods that read no mutable state, are converted to delegates.", CreationLocation);

        if (creation.Target is not IAnonymousFunctionOperation { Syntax: LambdaExpressionSyntax } Lambda)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The conversion of {creation.Target.Syntax} to {creation.Type?.ToDisplayString()} is not supported: only lambdas are converted to delegates.", CreationLocation);

        if (!TypeRules.IsFuncType(creation.Type))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The lambda {Lambda.Syntax} is converted to {creation.Type?.ToDisplayString()}, which is not a Func type.", CreationLocation);

        WriteLambda(writer, Lambda, (LambdaExpressionSyntax)Lambda.Syntax);
    }

    // The method group of a framework function that reads no mutable state, not generic, converted to a Func type, whose receiver can be captured by a lambda:
    // it is equivalent to the lambda that calls the function with the parameters of the Func type.
    private bool IsFunctionMethodGroup(IDelegateCreationOperation creation, IMethodReferenceOperation reference)
        => TypeRules.IsFuncType(creation.Type) &&
           !reference.Method.IsGenericMethod &&
           analysis.IsStateFreeCall(reference.Method) &&
           (reference.Instance is null || analysis.FindStatefulPart(reference.Instance, sources.GetSemanticModel(creation.Syntax.SyntaxTree).GetEnclosingSymbol(creation.Syntax.SpanStart)) is null);

    // ((i_1: <<type1>>, ..., i_N: <<typeN>>) => <<receiver>>.<<#name>>(i_1, ..., i_N)), where the types are those of the parameters of the Func type.
    private void WriteMethodGroupLambda(DafnyWriter writer, IDelegateCreationOperation creation, IMethodReferenceOperation reference)
    {
        Counterpart GroupCounterpart = Counterpart.Of(reference.Syntax);
        Location GroupLocation = reference.Syntax.GetLocation();
        IMethodSymbol Invoke = (creation.Type as INamedTypeSymbol)?.DelegateInvokeMethod ?? throw new InvalidOperationException($"The type {creation.Type} has no Invoke method.");
        List<string> NameList = [.. Invoke.Parameters.Select(_ => state.CreateBoundVariable())];

        writer.WriteText("((", GroupCounterpart);

        for (int i = 0; i < NameList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", GroupCounterpart);

            writer.WriteText($"{NameList[i]}: ", GroupCounterpart);
            types.WriteType(writer, Invoke.Parameters[i].Type, GroupCounterpart, GroupLocation);
        }

        writer.WriteText(") => ", GroupCounterpart);

        if (reference.Instance is null)
            parts.WriteStaticPrefix(writer, reference.Method.ContainingType, GroupCounterpart, GroupLocation);
        else
            argumentLists.WriteReceiver(writer, reference.Instance, reference.Method.ContainingType, GroupCounterpart, out _);

        writer.Write(names.GetFrameworkMemberName(reference.Method), GroupCounterpart);
        writer.WriteText($"({string.Join(", ", NameList)}))", GroupCounterpart);
    }

    // ((<<#parameter1>>: <<type1>>, ..., <<#parameterN>>: <<typeN>>) => <<expression>>)
    private void WriteLambda(DafnyWriter writer, IAnonymousFunctionOperation lambda, LambdaExpressionSyntax syntax)
    {
        Counterpart ArrowCounterpart = Counterpart.Of(syntax.ArrowToken);

        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], lambda.Symbol);
        SupportRules.CheckAttributes(lambda.Symbol, AttributeTarget.Other);

        foreach (IParameterSymbol Parameter in lambda.Symbol.Parameters)
            SupportRules.CheckLambdaParameter(Parameter);

        IOperation Expression = GetLambdaExpression(lambda);
        CheckComputedExpression(Expression, lambda);

        (Counterpart Open, Counterpart Close) = syntax is ParenthesizedLambdaExpressionSyntax Parenthesized
            ? (Counterpart.Of(Parenthesized.ParameterList.OpenParenToken), Counterpart.Of(Parenthesized.ParameterList.CloseParenToken))
            : (Counterpart.Of(((SimpleLambdaExpressionSyntax)syntax).Parameter.Identifier), Counterpart.Of(((SimpleLambdaExpressionSyntax)syntax).Parameter.Identifier));

        writer.Write("(", ArrowCounterpart);
        writer.Write("(", Open);

        for (int i = 0; i < lambda.Symbol.Parameters.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", Open);

            IParameterSymbol Parameter = lambda.Symbol.Parameters[i];
            parameterLists.WriteParameter(writer, Parameter, Parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as ParameterSyntax, Parameter.Type);
        }

        writer.Write(")", Close);
        writer.WriteSpace();
        writer.Write("=>", ArrowCounterpart);
        writer.WriteSpace();

        // A stateful LINQ call cannot be hoisted out of a Dafny lambda.
        state.PureLambdaDepth++;

        try
        {
            WriteLambdaExpression(writer, Expression);
        }
        finally
        {
            state.PureLambdaDepth--;
        }

        writer.Write(")", ArrowCounterpart);
    }

    // The body of a lambda is an expression, or a block that contains only a return statement with a value.
    private static IOperation GetLambdaExpression(IAnonymousFunctionOperation lambda)
        => lambda.Body.Operations is [IReturnOperation { ReturnedValue: IOperation Value }]
            ? Value
            : throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The body of the lambda {lambda.Syntax} is not an expression or a block with only a return statement.", lambda.Syntax.GetLocation());

    // The computed expression of a lambda reads no mutable state and has no effect. A nested lambda is checked when it is written.
    private void CheckComputedExpression(IOperation operation, IAnonymousFunctionOperation lambda)
    {
        if (analysis.FindStatefulPart(operation, DeclarationRules.GetContainingMember(lambda.Symbol)) is not IOperation Part)
            return;

        if (Part is IThrowOperation)
            throw UnsupportedException.Create(UnsupportedCode.ThrowExpressionPosition, $"The lambda {lambda.Syntax} contains the throw expression {Part.Syntax}.", Part.Syntax.GetLocation());

        if (Part is ILocalReferenceOperation Local)
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} captures the variable {Local.Local.Name}, which is not initialized in its declaration, or is assigned.", Part.Syntax.GetLocation());

        if (analysis.GetImpureCallMessage(Part, isStateFreeRequired: true) is string Message)
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} {Message}.", Part.Syntax.GetLocation());

        throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} contains {Part.Syntax}, which reads mutable state, has an effect, or is not supported in a lambda.", Part.Syntax.GetLocation());
    }

    // Nothing is hoisted from a lambda: the reads of the expression stay in place, even if the statement that contains the lambda hoists reads.
    private void WriteLambdaExpression(DafnyWriter writer, IOperation expression)
    {
        if (state.CurrentBody is not BodyContext Context)
        {
            valueWriter.WriteValue(writer, expression);
            return;
        }

        bool WasHoistingReads = Context.IsHoistingReads;
        Context.IsHoistingReads = false;

        try
        {
            valueWriter.WriteValue(writer, expression);
        }
        finally
        {
            Context.IsHoistingReads = WasHoistingReads;
        }
    }
}
