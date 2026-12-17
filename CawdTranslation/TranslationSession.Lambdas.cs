namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates lambdas converted to <c>Func</c> types to Dafny lambdas, and invocations of <c>Func</c> values to function applications (see the Lambda Expression,
/// Function Types and Invocation sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // A lambda converted to a Func type. A method group, an anonymous method and a conversion to another delegate type are not supported.
    private void WriteDelegateCreation(DafnyWriter writer, IDelegateCreationOperation creation)
    {
        if (TypeRules.IsClosureType(creation.Type))
        {
            WriteClosureCreation(writer, creation);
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
           Analysis.IsStateFreeCall(reference.Method) &&
           (reference.Instance is null || Analysis.FindStatefulPart(reference.Instance, Sources.GetSemanticModel(creation.Syntax.SyntaxTree).GetEnclosingSymbol(creation.Syntax.SpanStart)) is null);

    // ((i_1: <<type1>>, ..., i_N: <<typeN>>) => <<receiver>>.<<#name>>(i_1, ..., i_N)), where the types are those of the parameters of the Func type.
    private void WriteMethodGroupLambda(DafnyWriter writer, IDelegateCreationOperation creation, IMethodReferenceOperation reference)
    {
        Counterpart GroupCounterpart = Counterpart.Of(reference.Syntax);
        Location GroupLocation = reference.Syntax.GetLocation();
        IMethodSymbol Invoke = (creation.Type as INamedTypeSymbol)?.DelegateInvokeMethod ?? throw new InvalidOperationException($"The type {creation.Type} has no Invoke method.");
        List<string> NameList = [.. Invoke.Parameters.Select(_ => State.CreateBoundVariable())];

        writer.WriteText("((", GroupCounterpart);

        for (int i = 0; i < NameList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", GroupCounterpart);

            writer.WriteText($"{NameList[i]}: ", GroupCounterpart);
            Types.WriteType(writer, Invoke.Parameters[i].Type, GroupCounterpart, GroupLocation);
        }

        writer.WriteText(") => ", GroupCounterpart);

        if (reference.Instance is null)
            Parts.WriteStaticPrefix(writer, reference.Method.ContainingType, GroupCounterpart, GroupLocation);
        else
            WriteReceiver(writer, reference.Instance, reference.Method.ContainingType, GroupCounterpart, out _);

        writer.Write(Names.GetFrameworkMemberName(reference.Method), GroupCounterpart);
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
            ParameterLists.WriteParameter(writer, Parameter, Parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as ParameterSyntax, Parameter.Type);
        }

        writer.Write(")", Close);
        writer.WriteSpace();
        writer.Write("=>", ArrowCounterpart);
        writer.WriteSpace();

        // A stateful LINQ call cannot be hoisted out of a Dafny lambda.
        State.PureLambdaDepth++;

        try
        {
            WriteLambdaExpression(writer, Expression);
        }
        finally
        {
            State.PureLambdaDepth--;
        }

        writer.Write(")", ArrowCounterpart);
    }

    // The body of a lambda is an expression, or a block that contains only a return statement with a value.
    private static IOperation GetLambdaExpression(IAnonymousFunctionOperation lambda)
        => lambda.Body.Operations is [IReturnOperation { ReturnedValue: IOperation Value }]
            ? Value
            : throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The body of the lambda {lambda.Syntax} is not an expression or a block with only a return statement.", lambda.Syntax.GetLocation());

    // Nothing is hoisted from a lambda: the reads of the expression stay in place, even if the statement that contains the lambda hoists reads.
    private void WriteLambdaExpression(DafnyWriter writer, IOperation expression)
    {
        if (State.CurrentBody is not BodyContext Context)
        {
            WriteValue(writer, expression);
            return;
        }

        bool WasHoistingReads = Context.IsHoistingReads;
        Context.IsHoistingReads = false;

        try
        {
            WriteValue(writer, expression);
        }
        finally
        {
            Context.IsHoistingReads = WasHoistingReads;
        }
    }

    // The computed expression of a lambda reads no mutable state and has no effect. A nested lambda is checked when it is written.
    private void CheckComputedExpression(IOperation operation, IAnonymousFunctionOperation lambda)
    {
        if (Analysis.FindStatefulPart(operation, DeclarationRules.GetContainingMember(lambda.Symbol)) is not IOperation Part)
            return;

        if (Part is IThrowOperation)
            throw UnsupportedException.Create(UnsupportedCode.ThrowExpressionPosition, $"The lambda {lambda.Syntax} contains the throw expression {Part.Syntax}.", Part.Syntax.GetLocation());

        if (Part is ILocalReferenceOperation Local)
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} captures the variable {Local.Local.Name}, which is not initialized in its declaration, or is assigned.", Part.Syntax.GetLocation());

        if (Analysis.GetImpureCallMessage(Part, isStateFreeRequired: true) is string Message)
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} {Message}.", Part.Syntax.GetLocation());

        throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} contains {Part.Syntax}, which reads mutable state, has an effect, or is not supported in a lambda.", Part.Syntax.GetLocation());
    }

    // <<function>>(<<arguments>>), for f(x) and f.Invoke(x) on a Func value. An invocation has no effect, and is translated in place.
    private void WriteFunctionInvocation(DafnyWriter writer, IInvocationOperation invocation)
    {
        IOperation Function = invocation.Instance ?? throw new InvalidOperationException($"The invocation {invocation.Syntax} has no function.");
        Counterpart ArgumentCounterpart = invocation.Syntax is InvocationExpressionSyntax Syntax ? Counterpart.Of(Syntax.ArgumentList) : Counterpart.Of(invocation.Syntax);

        WriteValue(writer, Function);
        WriteArguments(writer, invocation.Arguments, ArgumentCounterpart);
    }
}
