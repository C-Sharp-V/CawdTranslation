namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates asynchronous code (see the Asynchronous Code section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="catalogClauses">Translates the conditions of the catalog.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class TaskWriter(SourceCompilations sources, DafnyNames names, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, CallParts parts, CatalogClauseWriter catalogClauses, IValueWriter valueWriter)
{
    private const string InterleaveStatement = "Interleave();";

    private IOperation? AllowedTaskCall;

    /// <summary>
    /// Checks that a call of a method that returns a task is in one of the positions of a task expression.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The call is in another position.</exception>
    public void CheckTaskCall(IInvocationOperation invocation)
    {
        if (TaskRules.IsTaskMember(invocation.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The member {invocation.TargetMethod.ToDisplayString()} of a task type is not supported here.", invocation.Syntax.GetLocation());

        if (TypeRules.IsTaskType(invocation.TargetMethod.ReturnType) && invocation != AllowedTaskCall)
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task of {invocation.Syntax} is not awaited, returned or stored in a task variable.", invocation.Syntax.GetLocation());
    }

    /// <summary>
    /// Writes an <see langword="await"/> expression: the value of the task, or <c>Interleave();</c> for <c>Task.Delay</c>, after the assertions of its preconditions, and <c>Task.Yield</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="await">The expression.</param>
    /// <exception cref="UnsupportedException">The awaited expression is not supported.</exception>
    public void WriteAwait(DafnyWriter writer, IAwaitOperation await)
    {
        Counterpart AwaitCounterpart = Counterpart.Of(await.Syntax);

        // The call of ConfigureAwait is dropped, as in a task expression.
        IOperation Awaited = TaskRules.StripTaskWrappers(await.Operation);

        if (Awaited is IInvocationOperation Pause && (TaskRules.IsTaskMember(Pause.TargetMethod, nameof(System.Threading.Tasks.Task.Delay)) || TaskRules.IsTaskMember(Pause.TargetMethod, nameof(System.Threading.Tasks.Task.Yield))))
        {
            CheckNotHoisted(Pause.Arguments.Select(p => p.Value), Pause);
            CheckConfigureAwait(await.Operation);
            WritePausePreconditions(hoister.GetCurrentBody(await).Writer, Pause, AwaitCounterpart);
            WriteInterleave(hoister.GetCurrentBody(await), AwaitCounterpart);
            return;
        }

        if (Awaited is IInvocationOperation WhenAll && TaskRules.IsTaskMember(WhenAll.TargetMethod, nameof(System.Threading.Tasks.Task.WhenAll)))
        {
            if (await.Parent is not IExpressionStatementOperation)
                throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The await of {WhenAll.Syntax} is not an expression statement.", await.Syntax.GetLocation());

            CheckConfigureAwait(await.Operation);
            WriteWhenAll(hoister.GetCurrentBody(await), WhenAll, AwaitCounterpart);
            return;
        }

        WriteTaskValue(writer, await.Operation, AwaitCounterpart);
    }

    /// <summary>
    /// Writes the declaration of a task variable, the first step of its task: the call, whose result and exception are stored, followed by <c>Interleave();</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="declarator">The declarator of the variable.</param>
    /// <param name="local">The variable.</param>
    /// <exception cref="UnsupportedException">The variable has no initializer, or its initializer is not the call of a method that returns a task.</exception>
    public void WriteTaskVariable(BodyContext context, VariableDeclaratorSyntax declarator, ILocalSymbol local)
    {
        Counterpart DeclaratorCounterpart = Counterpart.Of(declarator);

        if (declarator.Initializer is not EqualsValueClauseSyntax Initializer || TaskRules.StripTaskWrappers(sources.GetOperation<IVariableInitializerOperation>(Initializer).Value) is not IInvocationOperation Call || TaskRules.IsTaskMember(Call.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task variable {local.Name} is not initialized with the call of a method that returns a task.", declarator.GetLocation());

        IMethodSymbol Method = WriteTaskCreation(context, Call, names.GetLocalName(local), DeclaratorCounterpart);

        context.TaskVariableTable[local] = Method;
    }

    /// <summary>
    /// Translates the value of a return statement. In a method that returns a task and is not <see langword="async"/>, it is a task expression, whose value is returned.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="value">The value.</param>
    /// <returns>The fragment, or <see langword="null"/> if the task has no value.</returns>
    /// <exception cref="UnsupportedException">The value is not supported.</exception>
    public DafnyWriter? TranslateReturnedValue(BodyContext context, IOperation value)
    {
        if (!IsTaskReturn(context))
            return hoister.TranslateValue(context, value, isDirect: !context.IsThrowing);

        DafnyWriter Value = hoister.TranslateValue(context, value, isDirect: !context.IsThrowing, write: p => WriteTaskValue(p, value, Counterpart.Of(value.Syntax)));

        return Value.IsEmpty ? null : Value;
    }

    private void WriteTaskValue(DafnyWriter writer, IOperation task, Counterpart counterpart)
    {
        switch (task)
        {
            case IConversionOperation { IsImplicit: true } Conversion when TypeRules.IsTaskType(Conversion.Type) && TypeRules.IsTaskType(Conversion.Operand.Type):
                WriteConvertedTaskValue(writer, Conversion, counterpart);
                break;
            case IInvocationOperation { Instance: IOperation Instance } Configure when TaskRules.IsTaskMember(Configure.TargetMethod, nameof(System.Threading.Tasks.Task.ConfigureAwait)):
                CheckNotHoisted(Configure.Arguments.Select(p => p.Value), Configure);
                WriteTaskValue(writer, Instance, counterpart);
                break;
            case IInvocationOperation { Arguments: [IArgumentOperation Argument] } FromResult when TaskRules.IsTaskMember(FromResult.TargetMethod, nameof(System.Threading.Tasks.Task.FromResult)):
                valueWriter.WriteValue(writer, Argument.Value);
                break;
            case IPropertyReferenceOperation Completed when TaskRules.IsTaskMember(Completed.Property, nameof(System.Threading.Tasks.Task.CompletedTask)):
                break;
            case ILocalReferenceOperation Local when hoister.GetCurrentBody(task).TaskVariableTable.TryGetValue(Local.Local, out IMethodSymbol? Method):
                WriteTaskAwaitStep(writer, hoister.GetCurrentBody(task), names.GetLocalName(Local.Local), Method, TypeRules.GetTaskResultType(Local.Local.Type) is not null, counterpart);
                break;
            case IInvocationOperation Call when !TaskRules.IsTaskMember(Call.TargetMethod):
                WriteAllowedTaskCall(writer, Call);
                break;
            default:
                throw TaskRules.CreateNotTaskExpression(task);
        }
    }

    // assert <<condition>>; for each precondition that the catalog gives to the method, with the arguments of the call.
    private void WritePausePreconditions(DafnyWriter writer, IInvocationOperation pause, Counterpart counterpart)
    {
        foreach ((string Condition, IParameterSymbol? Parameter) in catalogClauses.GetCallConditions(pause.TargetMethod, p => GetArgumentText(pause, p)))
        {
            Counterpart ConditionCounterpart = Parameter is null ? counterpart : Counterpart.Of(GetArgument(pause, Parameter).Syntax);

            writer.WriteText($"assert {Condition};", ConditionCounterpart);
            writer.WriteLine();
        }
    }

    private static IOperation GetArgument(IInvocationOperation call, IParameterSymbol parameter)
        => call.Arguments.First(p => p.Parameter?.Ordinal == parameter.Ordinal).Value;

    private string GetArgumentText(IInvocationOperation call, IParameterSymbol parameter)
    {
        DafnyWriter Argument = new();

        valueWriter.WriteValue(Argument, GetArgument(call, parameter));
        return Argument.Text;
    }

    // The argument of ConfigureAwait, whose call surrounds an awaited pause or Task.WhenAll, is not translated.
    private void CheckConfigureAwait(IOperation awaited)
    {
        if (OperationRules.StripImplicitConversion(awaited) is IInvocationOperation { TargetMethod.Name: nameof(System.Threading.Tasks.Task.ConfigureAwait) } Configure)
            CheckNotHoisted(Configure.Arguments.Select(p => p.Value), Configure);
    }

    private void CheckNotHoisted(IEnumerable<IOperation> valueList, IOperation operation)
    {
        if (valueList.Any(analysis.NeedsHoisting))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"An argument of {operation.Syntax} contains a call, a creation or a pattern variable.", operation.Syntax.GetLocation());
    }

    // await Task.WhenAll(<<task1>>, ..., <<taskN>>): the calls create their tasks in order, then the tasks are awaited in order.
    private void WriteWhenAll(BodyContext context, IInvocationOperation whenAll, Counterpart counterpart)
    {
        SemanticModel Model = sources.GetSemanticModel(whenAll.Syntax.SyntaxTree);
        List<(string Name, IMethodSymbol Method)> TaskList = [];

        if (whenAll.Syntax is not InvocationExpressionSyntax { ArgumentList.Arguments: SeparatedSyntaxList<ArgumentSyntax> Arguments })
            throw TaskRules.CreateNotTaskExpression(whenAll);

        foreach (ArgumentSyntax Argument in Arguments)
        {
            IOperation Task = Model.GetOperation(Argument.Expression) is IOperation Operation ? TaskRules.StripTaskWrappers(Operation) : throw TaskRules.CreateNotTaskExpression(whenAll);

            if (Task is ILocalReferenceOperation Local && context.TaskVariableTable.TryGetValue(Local.Local, out IMethodSymbol? Method))
            {
                TaskList.Add((names.GetLocalName(Local.Local), Method));
            }
            else if (Task is IInvocationOperation Call && TypeRules.IsTaskType(Call.Type) && !TaskRules.IsTaskMember(Call.TargetMethod))
            {
                string Temporary = context.CreateTemporary();

                TaskList.Add((Temporary, WriteTaskCreation(context, Call, Temporary, counterpart)));
            }
            else
            {
                throw TaskRules.CreateNotTaskExpression(Task);
            }
        }

        foreach ((string Name, IMethodSymbol Method) in TaskList)
            WriteTaskAwaitStep(context.Writer, context, Name, Method, hasValue: false, counterpart);
    }

    // A task of a result type converted to a task without result type: the value is evaluated, and not used.
    private void WriteConvertedTaskValue(DafnyWriter writer, IConversionOperation conversion, Counterpart counterpart)
    {
        DafnyWriter Value = new();

        WriteTaskValue(Value, conversion.Operand, counterpart);

        if (TypeRules.GetTaskResultType(conversion.Type) is not null)
        {
            writer.Append(Value);
        }
        else if (!Value.IsEmpty)
        {
            DafnyWriter Main = hoister.GetCurrentBody(conversion).Writer;

            Main.WriteText("var _ := ", counterpart);
            Main.Append(Value);
            Main.Write(";", counterpart);
            Main.WriteLine();
        }
    }

    private void WriteTaskAwaitStep(DafnyWriter writer, BodyContext context, string name, IMethodSymbol method, bool hasValue, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;
        bool IsThrowing = analysis.CanThrow(method);

        WriteInterleave(context, counterpart);

        if (IsThrowing)
        {
            Main.WriteText($"if {name}.Thrown?", counterpart);
            Main.WriteLine();
            Main.Write("{", counterpart);
            Main.WriteLine();
            Main.Indent();
            BodyText.WriteExceptionExit(context, $"{name}.exception", counterpart);
            Main.Unindent();
            Main.Write("}", counterpart);
            Main.WriteLine();
        }

        if (hasValue && TypeRules.GetResultType(method) is not null)
            writer.WriteText(IsThrowing ? $"{name}.value" : name, counterpart);
    }

    private IMethodSymbol WriteTaskCreation(BodyContext context, IInvocationOperation call, string name, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;
        IOperation? PreviousDeferred = context.DeferredCall;
        IMethodSymbol? PreviousMethod = context.DeferredMethod;
        DafnyWriter Call;
        IMethodSymbol Method;

        context.DeferredCall = call;
        context.DeferredMethod = null;

        try
        {
            Call = hoister.TranslateValue(context, call, isDirect: true, write: p => WriteAllowedTaskCall(p, call));
            Method = context.DeferredMethod ?? throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The call {call.Syntax} that creates a task is not supported.", call.Syntax.GetLocation());
        }
        finally
        {
            context.DeferredCall = PreviousDeferred;
            context.DeferredMethod = PreviousMethod;
        }

        bool IsThrowing = analysis.CanThrow(Method);
        ITypeSymbol? ResultType = TypeRules.GetResultType(Method);

        if (IsThrowing)
        {
            BodyText.WriteTemporary(context, name, p => parts.WriteOutcomeOf(p, ResultType, counterpart), Call, counterpart);
        }
        else if (ResultType is not null)
        {
            BodyText.WriteTemporary(context, name, p => types.WriteType(p, ResultType, counterpart, call.Syntax.GetLocation()), Call, counterpart);
        }
        else
        {
            Main.Append(Call);
            Main.Write(";", counterpart);
            Main.WriteLine();
        }

        WriteInterleave(context, counterpart);
        return Method;
    }

    // The value of a return statement in a method that returns a task and is not async is a task expression.
    private static bool IsTaskReturn(BodyContext context)
        => TypeRules.IsTaskType(context.Method.ReturnType) && !context.Method.IsAsync;

    private static void WriteInterleave(BodyContext context, Counterpart counterpart)
    {
        context.Checks?.WriteCallCheck(counterpart);
        context.Writer.WriteText(InterleaveStatement, counterpart);
        context.Writer.WriteLine();
    }

    private void WriteAllowedTaskCall(DafnyWriter writer, IInvocationOperation call)
    {
        IOperation? Previous = AllowedTaskCall;
        AllowedTaskCall = call;

        try
        {
            valueWriter.WriteValue(writer, call);
        }
        finally
        {
            AllowedTaskCall = Previous;
        }
    }
}
