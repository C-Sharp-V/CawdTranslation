namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the LINQ calls whose lambdas read mutable state or have effects to loops over the elements of their source (see the LINQ Calls With Effects
/// section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private static readonly string[] StatefulQueryNames = ["Any", "All", "Count", "Contains", "FirstOrDefault", "Sum", "MaxBy", "Aggregate"];

    private int PureLambdaDepth;

    /// <summary>
    /// Gets whether a LINQ call is stateful and translated to a loop: a lambda given to it, or to a chain of its source, is stateful, and the call is in a body,
    /// outside a lambda that is translated to a Dafny lambda.
    /// </summary>
    /// <param name="invocation">The LINQ call.</param>
    /// <returns><see langword="true"/> if the call is translated to a loop; otherwise, <see langword="false"/>.</returns>
    private bool IsStatefulLinqCall(IInvocationOperation invocation)
        => CurrentBody is not null && PureLambdaDepth == 0 && GetLinqLambdas(invocation).Any(IsStatefulLambda);

    // The lambdas given to a LINQ call, to the chains of its source, and to the chains of its arguments.
    private static IEnumerable<IAnonymousFunctionOperation> GetLinqLambdas(IInvocationOperation invocation)
    {
        foreach (IArgumentOperation Argument in invocation.Arguments)
        {
            IOperation Value = OperationRules.StripImplicitConversion(Argument.Value);

            if (Value is IDelegateCreationOperation { Target: IAnonymousFunctionOperation Lambda })
                yield return Lambda;
            else if (Value is IInvocationOperation Chain && IsLinqChain(Chain))
                foreach (IAnonymousFunctionOperation Nested in GetLinqLambdas(Chain))
                    yield return Nested;
        }
    }

    // A lambda whose body is not a single expression that reads no mutable state and has no effect.
    private bool IsStatefulLambda(IAnonymousFunctionOperation lambda)
        => lambda.Body.Operations is not [IReturnOperation { ReturnedValue: IOperation Value }] || FindStatefulPart(Value, DeclarationRules.GetContainingMember(lambda.Symbol)) is not null;

    /// <summary>
    /// Writes the loop of a stateful LINQ call before the statement that contains it, and returns its value: the result of a query, or the sequence of a chain.
    /// </summary>
    /// <param name="call">The query, or the chain whose sequence is materialized or spread.</param>
    /// <returns>The value.</returns>
    /// <exception cref="UnsupportedException">The call is not supported.</exception>
    private DafnyWriter WriteStatefulLinqCall(IInvocationOperation call)
    {
        BodyContext Context = GetCurrentBody(call);
        Counterpart NameCounterpart = GetLinqCounterpart(call);
        bool IsQuery = !IsLinqChain(call);
        List<IInvocationOperation> StageList = GetStatefulStages(call, IsQuery, out IOperation Source);
        ITypeSymbol ElementType = (StageList.Count > 0 ? StageList[0] : call).TargetMethod.TypeArguments[0];

        CheckStatefulPosition(call);

        if (IsQuery && !StatefulQueryNames.Contains(call.TargetMethod.Name))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ query {call.TargetMethod.Name} in {call.Syntax} is not supported with a lambda that reads mutable state or has effects.", call.Syntax.GetLocation());

        CheckMaxByKey(call, IsQuery);
        CheckStatefulAggregate(call, IsQuery);

        DafnyWriter SourceSequence = new();

        if (!TryWriteSequence(SourceSequence, Source, Counterpart.Of(Source.Syntax)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The source {Source.Syntax} of the LINQ call {call.Syntax} is not an array or a framework collection.", Source.Syntax.GetLocation());

        string Sequence = Context.CreateTemporary();

        WriteTemporary(Context, Sequence, p => WriteSequenceType(p, ElementType, NameCounterpart, Location.None), SourceSequence, NameCounterpart);

        // The Func values that are not lambdas are evaluated once, as the arguments of the calls, before the elements.
        Dictionary<IOperation, string> FunctionTable = WriteFunctionArguments(Context, StageList, IsQuery ? call : null, NameCounterpart);
        string? Contained = IsQuery && call.TargetMethod.Name == "Contains" ? WriteContainedValue(Context, call, call.TargetMethod.TypeArguments[0], NameCounterpart) : null;
        string Result = Context.CreateTemporary();
        string Index = Context.CreateTemporary();

        WriteTemporary(Context, Result, p => WriteResultType(p, call, IsQuery, NameCounterpart), WriteResultInitialValue(call, IsQuery, NameCounterpart), NameCounterpart);
        WriteTemporary(Context, Index, p => p.Write("int", NameCounterpart), Text("0", NameCounterpart), NameCounterpart);
        WriteStatefulLoop(Context, call, IsQuery, StageList, FunctionTable, Contained, Sequence, Index, Result, ElementType, NameCounterpart);

        return WriteStatefulValue(call, IsQuery, FunctionTable, Result, NameCounterpart);
    }

    // The key of MaxBy is applied to the collected elements as a function, after the loop, so it must not be stateful.
    private void CheckMaxByKey(IInvocationOperation call, bool isQuery)
    {
        if (isQuery &&
            call.TargetMethod.Name == "MaxBy" &&
            OperationRules.StripImplicitConversion(GetRequiredLinqArgument(call, 1)) is IDelegateCreationOperation { Target: IAnonymousFunctionOperation Key } &&
            IsStatefulLambda(Key))
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The key {Key.Syntax} of {call.Syntax} reads mutable state or has effects.", Key.Syntax.GetLocation());
        }
    }

    // Aggregate needs a seed to initialize the accumulator before the loop, and its result selector is applied after the loop, as a function.
    private void CheckStatefulAggregate(IInvocationOperation call, bool isQuery)
    {
        if (!isQuery || call.TargetMethod.Name != "Aggregate")
            return;

        int ParameterCount = GetAggregateParameterCount(call);

        if (ParameterCount == 2)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ query Aggregate without a seed in {call.Syntax} is not supported with a lambda that reads mutable state or has effects.", call.Syntax.GetLocation());

        if (ParameterCount == 4 &&
            OperationRules.StripImplicitConversion(GetRequiredLinqArgument(call, 3)) is IDelegateCreationOperation { Target: IAnonymousFunctionOperation Selector } &&
            IsStatefulLambda(Selector))
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The result selector {Selector.Syntax} of {call.Syntax} reads mutable state or has effects.", Selector.Syntax.GetLocation());
        }
    }

    // The value of a stateful LINQ call: the result, converted for Count, or the function of Sum or MaxBy applied to the collected elements.
    private DafnyWriter WriteStatefulValue(IInvocationOperation call, bool isQuery, Dictionary<IOperation, string> functionTable, string result, Counterpart counterpart)
    {
        DafnyWriter Value = new();

        switch (isQuery ? call.TargetMethod.Name : null)
        {
            case "Count":
                Value.WriteText($"({result} as int32)", counterpart);
                break;
            case "Sum":
                WriteLinqSum(Value, call, Text(result, counterpart), counterpart);
                break;
            case "Aggregate":
                WriteAggregateResult(Value, call, Text(result, counterpart), counterpart);
                break;
            case "MaxBy":
                {
                    IOperation Key = GetRequiredLinqArgument(call, 1);
                    DafnyWriter KeyValue = functionTable.TryGetValue(Key, out string? Function) ? Text(Function, counterpart) : TranslateLinqArgument(call, 1);

                    WriteLinqMaxBy(Value, call, Text(result, counterpart), KeyValue, counterpart);
                    break;
                }

            default:
                Value.WriteText(result, counterpart);
                break;
        }

        return Value;
    }

    private static DafnyWriter Text(string text, Counterpart counterpart)
    {
        DafnyWriter Writer = new();

        Writer.WriteText(text, counterpart);
        return Writer;
    }

    // The Where and Select calls of the chain, from the source, and the source of the first one, an array or a framework collection.
    private static List<IInvocationOperation> GetStatefulStages(IInvocationOperation call, bool isQuery, out IOperation source)
    {
        List<IInvocationOperation> StageList = [];
        IOperation Current = isQuery ? OperationRules.StripImplicitConversion(GetRequiredLinqArgument(call, 0)) : call;

        while (Current is IInvocationOperation Chain && IsLinqChain(Chain))
        {
            CheckLinqCall(Chain);

            if (Chain.TargetMethod.Name is not ("Where" or "Select"))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {Chain.TargetMethod.Name} in {Chain.Syntax} is not supported with a lambda that reads mutable state or has effects.", Chain.Syntax.GetLocation());

            StageList.Insert(0, Chain);
            Current = OperationRules.StripImplicitConversion(GetRequiredLinqArgument(Chain, 0));
        }

        source = Current;
        return StageList;
    }

    // The hoisted statements of a condition of a loop are written twice, which a loop cannot be.
    private static void CheckStatefulPosition(IInvocationOperation call)
    {
        foreach (SyntaxNode Ancestor in call.Syntax.Ancestors().TakeWhile(p => p is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax)))
        {
            ExpressionSyntax? Condition = Ancestor switch
            {
                WhileStatementSyntax While => While.Condition,
                DoStatementSyntax Do => Do.Condition,
                ForStatementSyntax For => For.Condition,
                _ => null,
            };

            if (Condition is not null && Condition.Span.Contains(call.Syntax.Span))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ call {call.Syntax}, with a lambda that reads mutable state or has effects, is in the condition of a loop.", call.Syntax.GetLocation());
        }
    }

    // var <<temporary>>: <<type>> := <<function>>; for each Func value that is not a lambda.
    private Dictionary<IOperation, string> WriteFunctionArguments(BodyContext context, List<IInvocationOperation> stageList, IInvocationOperation? query, Counterpart counterpart)
    {
        Dictionary<IOperation, string> FunctionTable = [];

        foreach (IInvocationOperation Call in query is null ? stageList : [.. stageList, query])
        {
            if (GetLinqArgument(Call, 1) is not IOperation Argument || !TypeRules.IsFuncType(Argument.Type) || OperationRules.StripImplicitConversion(Argument) is IDelegateCreationOperation { Target: IAnonymousFunctionOperation })
                continue;

            string Temporary = context.CreateTemporary();
            DafnyWriter Value = TranslateValue(context, Argument);

            WriteTemporary(context, Temporary, p => WriteType(p, Argument.Type ?? throw new InvalidOperationException($"The argument {Argument.Syntax} has no type."), counterpart, Location.None), Value, counterpart);
            FunctionTable[Argument] = Temporary;
        }

        return FunctionTable;
    }

    // var <<value>>: <<elementType>> := <<x>>; for Contains.
    private string WriteContainedValue(BodyContext context, IInvocationOperation query, ITypeSymbol elementType, Counterpart counterpart)
    {
        string Temporary = context.CreateTemporary();
        IOperation Argument = GetRequiredLinqArgument(query, 1);

        WriteTemporary(context, Temporary, p => WriteType(p, elementType, counterpart, Location.None), TranslateValue(context, Argument), counterpart);
        return Temporary;
    }

    // bool for Any, All and Contains, int for Count, the type of the result for FirstOrDefault, and seq<<<elementType>>> for a chain.
    private void WriteResultType(DafnyWriter writer, IInvocationOperation call, bool isQuery, Counterpart counterpart)
    {
        switch (isQuery ? call.TargetMethod.Name : null)
        {
            case "Any" or "All" or "Contains":
                writer.Write("bool", counterpart);
                break;
            case "Count":
                writer.Write("int", counterpart);
                break;
            case "FirstOrDefault":
                WriteType(writer, call.Type ?? throw new InvalidOperationException($"The LINQ call {call.Syntax} has no type."), counterpart, Location.None);
                break;
            case "Sum":
                WriteSequenceType(writer, call.TargetMethod.ReturnType, counterpart, Location.None);
                break;
            case "MaxBy":
                WriteSequenceType(writer, call.TargetMethod.TypeArguments[0], counterpart, Location.None);
                break;
            case "Aggregate":
                WriteType(writer, call.TargetMethod.TypeArguments[1], counterpart, Location.None);
                break;
            default:
                WriteSequenceType(writer, call.TargetMethod.TypeArguments[^1], counterpart, Location.None);
                break;
        }
    }

    private DafnyWriter WriteResultInitialValue(IInvocationOperation call, bool isQuery, Counterpart counterpart)
    {
        DafnyWriter Value = new();

        switch (isQuery ? call.TargetMethod.Name : null)
        {
            case "All":
                Value.WriteText("true", counterpart);
                break;
            case "Any" or "Contains":
                Value.WriteText("false", counterpart);
                break;
            case "Count":
                Value.WriteText("0", counterpart);
                break;
            case "FirstOrDefault":
                WriteDefaultValue(Value, call.Type, call);
                break;
            case "Aggregate":
                Value.Append(TranslateLinqArgument(call, 1));
                break;
            default:
                Value.WriteText("[]", counterpart);
                break;
        }

        return Value;
    }

    // while <<index>> < |<<sequence>>| with its invariants, and its body.
    private void WriteStatefulLoop(BodyContext context, IInvocationOperation call, bool isQuery, List<IInvocationOperation> stageList, Dictionary<IOperation, string> functionTable, string? contained, string sequence, string index, string result, ITypeSymbol elementType, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;
        string Element = context.CreateTemporary();
        bool WasReassigning = context.IsReassigning;

        Main.WriteText($"while {index} < |{sequence}|", counterpart);
        Main.WriteLine();
        Main.Indent();
        Main.WriteText($"invariant 0 <= {index} <= |{sequence}|", counterpart);
        Main.WriteLine();

        if (isQuery && call.TargetMethod.Name == "Count")
        {
            Main.WriteText($"invariant 0 <= {result} <= {index}", counterpart);
            Main.WriteLine();
        }
        else if (!isQuery)
        {
            Main.WriteText($"invariant |{result}| <= {index}", counterpart);
            Main.WriteLine();
        }

        Main.Unindent();
        Main.Write("{", counterpart);
        Main.WriteLine();
        Main.Indent();

        // The statements of the body are written once, even in the copy of the statements of a loop condition.
        context.IsReassigning = false;

        try
        {
            Main.WriteText($"var {Element}: ", counterpart);
            WriteType(Main, elementType, counterpart, Location.None);
            Main.WriteText($" := {sequence}[{index}];", counterpart);
            Main.WriteLine();
            Main.WriteText($"{index} := {index} + 1;", counterpart);
            Main.WriteLine();
            WriteStages(context, call, isQuery, stageList, 0, functionTable, contained, Element, elementType, result, counterpart);
        }
        finally
        {
            context.IsReassigning = WasReassigning;
        }

        Main.Unindent();
        Main.Write("}", counterpart);
        Main.WriteLine();
    }

    // The stage at the position, applied to the element, followed by the next stages, or the query once all the stages are applied.
    private void WriteStages(BodyContext context, IInvocationOperation call, bool isQuery, List<IInvocationOperation> stageList, int position, Dictionary<IOperation, string> functionTable, string? contained, string element, ITypeSymbol elementType, string result, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;

        if (position == stageList.Count)
        {
            WriteLastStage(context, call, isQuery, functionTable, contained, element, elementType, result, counterpart);
            return;
        }

        IInvocationOperation Stage = stageList[position];
        Counterpart StageCounterpart = GetLinqCounterpart(Stage);
        DafnyWriter Applied = ApplyLinqFunction(context, Stage, functionTable, element);

        if (Stage.TargetMethod.Name == "Where")
        {
            WriteInLinqBlock(Main, Applied, StageCounterpart, () => WriteStages(context, call, isQuery, stageList, position + 1, functionTable, contained, element, elementType, result, counterpart));
            return;
        }

        string Next = context.CreateTemporary();
        ITypeSymbol NextType = Stage.TargetMethod.TypeArguments[^1];

        WriteTemporary(context, Next, p => WriteType(p, NextType, StageCounterpart, Location.None), Applied, StageCounterpart);
        WriteStages(context, call, isQuery, stageList, position + 1, functionTable, contained, Next, NextType, result, counterpart);
    }

    // if <<condition>> { <<body>> }
    private static void WriteInLinqBlock(DafnyWriter main, DafnyWriter condition, Counterpart counterpart, Action writeBody)
    {
        main.WriteText("if ", counterpart);
        main.Append(condition);
        main.WriteLine();
        main.Write("{", counterpart);
        main.WriteLine();
        main.Indent();
        writeBody();
        main.Unindent();
        main.Write("}", counterpart);
        main.WriteLine();
    }

    // The step of the query on the element, or its addition to the sequence of a chain.
    private void WriteLastStage(BodyContext context, IInvocationOperation call, bool isQuery, Dictionary<IOperation, string> functionTable, string? contained, string element, ITypeSymbol elementType, string result, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;
        bool HasArgument = isQuery && GetLinqArgument(call, 1) is not null;

        if (!isQuery)
        {
            Main.WriteText($"{result} := {result} + [{element}];", counterpart);
            Main.WriteLine();
            return;
        }

        string Name = call.TargetMethod.Name;

        // Aggregate assigns the accumulator the result of the function on the accumulator and the element.
        if (Name == "Aggregate")
        {
            DafnyWriter Folded = ApplyAggregateFunction(context, call, result, element);

            Main.WriteText($"{result} := ", counterpart);
            Main.Append(Folded);
            Main.WriteText(";", counterpart);
            Main.WriteLine();
            return;
        }

        // Sum and MaxBy collect the values, to which their function is applied after the loop.
        if (Name is "Sum" or "MaxBy")
        {
            DafnyWriter Collected = Name == "Sum" && HasArgument ? ApplyLinqFunction(context, call, functionTable, element) : Text(element, counterpart);

            Main.WriteText($"{result} := {result} + [", counterpart);
            Main.Append(Collected);
            Main.WriteText("];", counterpart);
            Main.WriteLine();
            return;
        }

        string Step = Name switch
        {
            "Any" or "Contains" => $"{result} := true;",
            "All" => $"{result} := false;",
            "Count" => $"{result} := {result} + 1;",
            _ => $"{result} := {element};",
        };
        bool IsBreaking = Name != "Count";

        void WriteStep()
        {
            Main.WriteText(Step, counterpart);
            Main.WriteLine();

            if (IsBreaking)
            {
                Main.WriteText("break;", counterpart);
                Main.WriteLine();
            }
        }

        if (Name == "Contains")
        {
            DafnyWriter Equal = new();

            WriteEquality(Equal, elementType, p => p.WriteText(element, counterpart), p => p.WriteText(contained ?? string.Empty, counterpart), counterpart, call.Syntax.GetLocation());
            WriteInLinqBlock(Main, Equal, counterpart, WriteStep);
            return;
        }

        if (!HasArgument)
        {
            WriteStep();
            return;
        }

        DafnyWriter Applied = ApplyLinqFunction(context, call, functionTable, element);
        DafnyWriter Condition = new();

        if (Name == "All")
        {
            Condition.Write("!", counterpart);
            Condition.Write("(", counterpart);
            Condition.Append(Applied);
            Condition.Write(")", counterpart);
        }
        else
        {
            Condition.Append(Applied);
        }

        WriteInLinqBlock(Main, Condition, counterpart, WriteStep);
    }

    // A lambda applied to an element: the declaration of its parameter with the element, the hoisted parts of its expression, and the value of the expression.
    // A Func value is applied as a function.
    private DafnyWriter ApplyLinqFunction(BodyContext context, IInvocationOperation call, Dictionary<IOperation, string> functionTable, string element)
    {
        IOperation Argument = GetRequiredLinqArgument(call, 1);
        Counterpart ArgumentCounterpart = Counterpart.Of(Argument.Syntax);

        if (functionTable.TryGetValue(Argument, out string? Function))
            return Text($"{Function}({element})", ArgumentCounterpart);

        if (OperationRules.StripImplicitConversion(Argument) is not IDelegateCreationOperation { Target: IAnonymousFunctionOperation Lambda })
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The argument {Argument.Syntax} of {call.Syntax} is not a lambda or a Func value.", Argument.Syntax.GetLocation());

        if (Lambda.Body.Operations is not [IReturnOperation { ReturnedValue: IOperation Expression }])
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The body of the lambda {Lambda.Syntax} is not an expression or a block with only a return statement.", Lambda.Syntax.GetLocation());

        WriteLambdaParameter(context, Lambda.Symbol.Parameters[0], element);
        return TranslateValue(context, Expression);
    }

    // The function of Aggregate applied to the accumulator and the element: the declarations of the parameters of the lambda, the hoisted parts of its
    // expression, and the value of the expression, or a Func value applied as a function.
    private DafnyWriter ApplyAggregateFunction(BodyContext context, IInvocationOperation call, string result, string element)
    {
        IOperation Argument = GetRequiredLinqArgument(call, 2);

        if (OperationRules.StripImplicitConversion(Argument) is not IDelegateCreationOperation { Target: IAnonymousFunctionOperation Lambda })
        {
            DafnyWriter Applied = new();

            WriteParts(Applied, Counterpart.Of(Argument.Syntax), "(", TranslateLinqArgument(call, 2), $")({result}, {element})");
            return Applied;
        }

        if (Lambda.Body.Operations is not [IReturnOperation { ReturnedValue: IOperation Expression }])
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The body of the lambda {Lambda.Syntax} is not an expression or a block with only a return statement.", Lambda.Syntax.GetLocation());

        WriteLambdaParameter(context, Lambda.Symbol.Parameters[0], result);
        WriteLambdaParameter(context, Lambda.Symbol.Parameters[1], element);
        return TranslateValue(context, Expression);
    }

    // var <<#parameter>>: <<type>> := <<value>>;
    private void WriteLambdaParameter(BodyContext context, IParameterSymbol parameter, string value)
    {
        Counterpart ParameterCounterpart = CounterpartOf(parameter);

        CheckLambdaParameter(parameter);
        context.Writer.WriteText($"var {GetParameterName(parameter)}: ", ParameterCounterpart);
        WriteType(context.Writer, parameter.Type, ParameterCounterpart, DeclarationRules.GetLocation(parameter));
        context.Writer.WriteText($" := {value};", ParameterCounterpart);
        context.Writer.WriteLine();
    }

    // A lambda given to a LINQ call is translated with the call, and can throw: its body is analyzed with the body that contains it.
    private static bool IsLinqLambda(SyntaxNode node, SemanticModel model)
        => node is AnonymousFunctionExpressionSyntax &&
           model.GetOperation(node) is IAnonymousFunctionOperation { Parent: IDelegateCreationOperation { Parent: IArgumentOperation { Parent: IInvocationOperation Invocation } } } &&
           IsLinqMethod(Invocation.TargetMethod);
}
