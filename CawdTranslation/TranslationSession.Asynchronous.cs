namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates asynchronous code as synchronous code: task results, task expressions, <see langword="await"/> and task variables (see the Asynchronous Code section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string InterleaveStatement = "Interleave();";

    private IOperation? AllowedTaskCall;

    // A call of a method that returns a task is translated only as a task expression, in the positions that the Asynchronous Code section lists.
    private void CheckTaskCall(IInvocationOperation invocation)
    {
        if (TaskRules.IsTaskMember(invocation.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The member {invocation.TargetMethod.ToDisplayString()} of a task type is not supported here.", invocation.Syntax.GetLocation());

        if (TypeRules.IsTaskType(invocation.TargetMethod.ReturnType) && invocation != AllowedTaskCall)
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task of {invocation.Syntax} is not awaited, returned or stored in a task variable.", invocation.Syntax.GetLocation());
    }

    // await <<task>>: the value of the task, or Interleave(); for Task.Delay and Task.Yield.
    private void WriteAwait(DafnyWriter writer, IAwaitOperation await)
    {
        Counterpart AwaitCounterpart = Counterpart.Of(await.Syntax);

        if (await.Operation is IInvocationOperation Pause && (TaskRules.IsTaskMember(Pause.TargetMethod, nameof(System.Threading.Tasks.Task.Delay)) || TaskRules.IsTaskMember(Pause.TargetMethod, nameof(System.Threading.Tasks.Task.Yield))))
        {
            CheckNotHoisted(Pause.Arguments.Select(p => p.Value), Pause);
            WriteInterleave(Hoister.GetCurrentBody(await), AwaitCounterpart);
            return;
        }

        if (await.Operation is IInvocationOperation WhenAll && TaskRules.IsTaskMember(WhenAll.TargetMethod, nameof(System.Threading.Tasks.Task.WhenAll)))
        {
            if (await.Parent is not IExpressionStatementOperation)
                throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The await of {WhenAll.Syntax} is not an expression statement.", await.Syntax.GetLocation());

            WriteWhenAll(Hoister.GetCurrentBody(await), WhenAll, AwaitCounterpart);
            return;
        }

        WriteTaskValue(writer, await.Operation, AwaitCounterpart);
    }

    private void CheckNotHoisted(IEnumerable<IOperation> valueList, IOperation operation)
    {
        if (valueList.Any(Analysis.NeedsHoisting))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"An argument of {operation.Syntax} contains a call, a creation or a pattern variable.", operation.Syntax.GetLocation());
    }

    private static void WriteInterleave(BodyContext context, Counterpart counterpart)
    {
        context.Writer.WriteText(InterleaveStatement, counterpart);
        context.Writer.WriteLine();
    }

    /// <summary>
    /// Writes the value of a task expression, or nothing if its task has no value.
    /// </summary>
    /// <param name="writer">The writer of the value.</param>
    /// <param name="task">The task expression.</param>
    /// <param name="counterpart">The counterpart of the tokens of the await of a task variable.</param>
    /// <exception cref="UnsupportedException">The expression is not a task expression.</exception>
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
                WriteValue(writer, Argument.Value);
                break;
            case IPropertyReferenceOperation Completed when TaskRules.IsTaskMember(Completed.Property, nameof(System.Threading.Tasks.Task.CompletedTask)):
                break;
            case ILocalReferenceOperation Local when Hoister.GetCurrentBody(task).TaskVariableTable.TryGetValue(Local.Local, out IMethodSymbol? Method):
                WriteTaskAwaitStep(writer, Hoister.GetCurrentBody(task), Names.GetLocalName(Local.Local), Method, TypeRules.GetTaskResultType(Local.Local.Type) is not null, counterpart);
                break;
            case IInvocationOperation Call when !TaskRules.IsTaskMember(Call.TargetMethod):
                WriteAllowedTaskCall(writer, Call);
                break;
            default:
                throw TaskRules.CreateNotTaskExpression(task);
        }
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
            DafnyWriter Main = Hoister.GetCurrentBody(conversion).Writer;

            Main.WriteText("var _ := ", counterpart);
            Main.Append(Value);
            Main.Write(";", counterpart);
            Main.WriteLine();
        }
    }

    private void WriteAllowedTaskCall(DafnyWriter writer, IInvocationOperation call)
    {
        IOperation? Previous = AllowedTaskCall;
        AllowedTaskCall = call;

        try
        {
            WriteValue(writer, call);
        }
        finally
        {
            AllowedTaskCall = Previous;
        }
    }

    /// <summary>
    /// Writes the await of a task created earlier: <c>Interleave();</c>, followed by the test of its exception if the method that created it can throw.
    /// </summary>
    /// <param name="writer">The writer of the value.</param>
    /// <param name="context">The context of the body.</param>
    /// <param name="name">The name of the variable that holds the result of the call.</param>
    /// <param name="method">The method whose call created the task.</param>
    /// <param name="hasValue">Whether the awaited task has a value.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    private void WriteTaskAwaitStep(DafnyWriter writer, BodyContext context, string name, IMethodSymbol method, bool hasValue, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;
        bool IsThrowing = Analysis.CanThrow(method);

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

    /// <summary>
    /// Writes the declaration of a task variable, the first step of its task: the call, whose result and exception are stored, followed by <c>Interleave();</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="declarator">The declarator of the variable.</param>
    /// <param name="local">The variable.</param>
    /// <exception cref="UnsupportedException">The variable has no initializer, or its initializer is not the call of a method that returns a task.</exception>
    private void WriteTaskVariable(BodyContext context, VariableDeclaratorSyntax declarator, ILocalSymbol local)
    {
        Counterpart DeclaratorCounterpart = Counterpart.Of(declarator);

        if (declarator.Initializer is not EqualsValueClauseSyntax Initializer || TaskRules.StripTaskWrappers(Sources.GetOperation<IVariableInitializerOperation>(Initializer).Value) is not IInvocationOperation Call || TaskRules.IsTaskMember(Call.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task variable {local.Name} is not initialized with the call of a method that returns a task.", declarator.GetLocation());

        IMethodSymbol Method = WriteTaskCreation(context, Call, Names.GetLocalName(local), DeclaratorCounterpart);

        context.TaskVariableTable[local] = Method;
    }

    /// <summary>
    /// Writes the creation of a task: <c>var &lt;&lt;name&gt;&gt;: &lt;&lt;type&gt;&gt; := &lt;&lt;call&gt;&gt;;</c>, without the test of its exception, followed by <c>Interleave();</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="call">The call of a method that returns a task.</param>
    /// <param name="name">The name of the variable of the result.</param>
    /// <param name="counterpart">The counterpart of the tokens that have no other counterpart.</param>
    /// <returns>The called method.</returns>
    /// <exception cref="UnsupportedException">The call is not supported, such as a call with <see langword="out"/> or <see langword="ref"/> arguments.</exception>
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
            Call = Hoister.TranslateValue(context, call, isDirect: true, write: p => WriteAllowedTaskCall(p, call));
            Method = context.DeferredMethod ?? throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The call {call.Syntax} that creates a task is not supported.", call.Syntax.GetLocation());
        }
        finally
        {
            context.DeferredCall = PreviousDeferred;
            context.DeferredMethod = PreviousMethod;
        }

        bool IsThrowing = Analysis.CanThrow(Method);
        ITypeSymbol? ResultType = TypeRules.GetResultType(Method);

        if (IsThrowing)
        {
            BodyText.WriteTemporary(context, name, p => Parts.WriteOutcomeOf(p, ResultType, counterpart), Call, counterpart);
        }
        else if (ResultType is not null)
        {
            BodyText.WriteTemporary(context, name, p => Types.WriteType(p, ResultType, counterpart, call.Syntax.GetLocation()), Call, counterpart);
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

    // await Task.WhenAll(<<task1>>, ..., <<taskN>>): the calls create their tasks in order, then the tasks are awaited in order.
    private void WriteWhenAll(BodyContext context, IInvocationOperation whenAll, Counterpart counterpart)
    {
        SemanticModel Model = Sources.GetSemanticModel(whenAll.Syntax.SyntaxTree);
        List<(string Name, IMethodSymbol Method)> TaskList = [];

        if (whenAll.Syntax is not InvocationExpressionSyntax { ArgumentList.Arguments: SeparatedSyntaxList<ArgumentSyntax> Arguments })
            throw TaskRules.CreateNotTaskExpression(whenAll);

        foreach (ArgumentSyntax Argument in Arguments)
        {
            IOperation Task = Model.GetOperation(Argument.Expression) is IOperation Operation ? TaskRules.StripTaskWrappers(Operation) : throw TaskRules.CreateNotTaskExpression(whenAll);

            if (Task is ILocalReferenceOperation Local && context.TaskVariableTable.TryGetValue(Local.Local, out IMethodSymbol? Method))
            {
                TaskList.Add((Names.GetLocalName(Local.Local), Method));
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

    // The value of a return statement: a task expression, whose value is returned, in a method that returns a task and is not async.
    private DafnyWriter? TranslateReturnedValue(BodyContext context, IOperation value)
    {
        if (!IsTaskReturn(context))
            return Hoister.TranslateValue(context, value, isDirect: !context.IsThrowing);

        DafnyWriter Value = Hoister.TranslateValue(context, value, isDirect: !context.IsThrowing, write: p => WriteTaskValue(p, value, Counterpart.Of(value.Syntax)));

        return Value.IsEmpty ? null : Value;
    }

    // The value of a return statement in a method that returns a task and is not async is a task expression.
    private static bool IsTaskReturn(BodyContext context)
        => TypeRules.IsTaskType(context.Method.ReturnType) && !context.Method.IsAsync;
}
