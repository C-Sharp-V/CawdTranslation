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
    private const string TaskNamespace = "System.Threading.Tasks";
    private const string InterleaveStatement = "Interleave();";

    private IOperation? AllowedTaskCall;

    /// <summary>
    /// Gets whether a type is a task type: <c>Task</c>, <c>Task&lt;TResult&gt;</c>, <c>ValueTask</c> or <c>ValueTask&lt;TResult&gt;</c>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a task type; otherwise, <see langword="false"/>.</returns>
    public static bool IsTaskType(ITypeSymbol? type)
        => type is INamedTypeSymbol { Name: "Task" or "ValueTask", Arity: <= 1 } Named &&
           Named.ContainingType is null &&
           Named.ContainingNamespace.ToDisplayString() == TaskNamespace;

    /// <summary>
    /// Gets the result type of a method: the type argument of <c>Task&lt;TResult&gt;</c> or <c>ValueTask&lt;TResult&gt;</c>, none for <see langword="void"/>, <c>Task</c> and <c>ValueTask</c>, and the return type otherwise. A property accessor of a task type keeps its return type, which is not supported.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The result type, or <see langword="null"/> if the method has none.</returns>
    public static ITypeSymbol? GetResultType(IMethodSymbol method)
        => method.ReturnsVoid ? null : IsTaskType(method.ReturnType) && method.MethodKind is MethodKind.Ordinary or MethodKind.LocalFunction ? GetTaskResultType(method.ReturnType) : method.ReturnType;

    private static ITypeSymbol? GetTaskResultType(ITypeSymbol? taskType)
        => taskType is INamedTypeSymbol { TypeArguments: [ITypeSymbol Result] } ? Result : null;

    // A member of a task type, such as ConfigureAwait or Task.FromResult, is translated by the rules of task expressions, not as a call.
    private static bool IsTaskMember(ISymbol member)
        => IsTaskType(member.ContainingType);

    private static bool IsTaskMember(ISymbol member, string name)
        => member.Name == name && IsTaskMember(member);

    // The modifiers async of a method or a local function that returns a value or a task is ignored; on another member, it is not supported.
    private static void CheckAsyncModifier(SyntaxToken modifier, ISymbol member)
    {
        if (member is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction })
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, "An async lambda is not supported.", modifier.GetLocation());

        if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.LocalFunction, ReturnsVoid: false })
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The async method {member.ToDisplayString()} returns void.", modifier.GetLocation());
    }

    // A call of a method that returns a task is translated only as a task expression, in the positions that the Asynchronous Code section lists.
    private void CheckTaskCall(IInvocationOperation invocation)
    {
        if (IsTaskMember(invocation.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The member {invocation.TargetMethod.ToDisplayString()} of a task type is not supported here.", invocation.Syntax.GetLocation());

        if (IsTaskType(invocation.TargetMethod.ReturnType) && invocation != AllowedTaskCall)
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task of {invocation.Syntax} is not awaited, returned or stored in a task variable.", invocation.Syntax.GetLocation());
    }

    private static UnsupportedException CreateNotTaskExpression(IOperation operation)
        => UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The expression {operation.Syntax} is not a supported task expression.", operation.Syntax.GetLocation());

    // The direct position of an await or of a returned task is the call of the task, without ConfigureAwait.
    private static IOperation StripTaskWrappers(IOperation operation)
        => operation switch
        {
            IAwaitOperation Await => StripTaskWrappers(Await.Operation),
            IInvocationOperation { Instance: IOperation Instance } Configure when IsTaskMember(Configure.TargetMethod, nameof(System.Threading.Tasks.Task.ConfigureAwait)) => StripTaskWrappers(Instance),
            IConversionOperation { IsImplicit: true } Conversion when IsTaskType(Conversion.Type) && IsTaskType(Conversion.Operand.Type) => StripTaskWrappers(Conversion.Operand),
            _ => operation,
        };

    // An await is hoisted, unless it is the await of a call, which is hoisted as the call is.
    private static bool IsHoistedAwait(IAwaitOperation await)
        => StripTaskWrappers(await.Operation) is not IInvocationOperation Call || IsTaskMember(Call.TargetMethod);

    // await <<task>>: the value of the task, or Interleave(); for Task.Delay and Task.Yield.
    private void WriteAwait(DafnyWriter writer, IAwaitOperation await)
    {
        Counterpart AwaitCounterpart = Counterpart.Of(await.Syntax);

        if (await.Operation is IInvocationOperation Pause && (IsTaskMember(Pause.TargetMethod, nameof(System.Threading.Tasks.Task.Delay)) || IsTaskMember(Pause.TargetMethod, nameof(System.Threading.Tasks.Task.Yield))))
        {
            CheckNotHoisted(Pause.Arguments.Select(p => p.Value), Pause);
            WriteInterleave(GetCurrentBody(await), AwaitCounterpart);
            return;
        }

        if (await.Operation is IInvocationOperation WhenAll && IsTaskMember(WhenAll.TargetMethod, nameof(System.Threading.Tasks.Task.WhenAll)))
        {
            if (await.Parent is not IExpressionStatementOperation)
                throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The await of {WhenAll.Syntax} is not an expression statement.", await.Syntax.GetLocation());

            WriteWhenAll(GetCurrentBody(await), WhenAll, AwaitCounterpart);
            return;
        }

        WriteTaskValue(writer, await.Operation, AwaitCounterpart);
    }

    private void CheckNotHoisted(IEnumerable<IOperation> valueList, IOperation operation)
    {
        if (valueList.Any(NeedsHoisting))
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
            case IConversionOperation { IsImplicit: true } Conversion when IsTaskType(Conversion.Type) && IsTaskType(Conversion.Operand.Type):
                WriteConvertedTaskValue(writer, Conversion, counterpart);
                break;
            case IInvocationOperation { Instance: IOperation Instance } Configure when IsTaskMember(Configure.TargetMethod, nameof(System.Threading.Tasks.Task.ConfigureAwait)):
                CheckNotHoisted(Configure.Arguments.Select(p => p.Value), Configure);
                WriteTaskValue(writer, Instance, counterpart);
                break;
            case IInvocationOperation { Arguments: [IArgumentOperation Argument] } FromResult when IsTaskMember(FromResult.TargetMethod, nameof(System.Threading.Tasks.Task.FromResult)):
                WriteValue(writer, Argument.Value);
                break;
            case IPropertyReferenceOperation Completed when IsTaskMember(Completed.Property, nameof(System.Threading.Tasks.Task.CompletedTask)):
                break;
            case ILocalReferenceOperation Local when GetCurrentBody(task).TaskVariableTable.TryGetValue(Local.Local, out IMethodSymbol? Method):
                WriteTaskAwaitStep(writer, GetCurrentBody(task), GetLocalName(Local.Local), Method, GetTaskResultType(Local.Local.Type) is not null, counterpart);
                break;
            case IInvocationOperation Call when !IsTaskMember(Call.TargetMethod):
                WriteAllowedTaskCall(writer, Call);
                break;
            default:
                throw CreateNotTaskExpression(task);
        }
    }

    // A task of a result type converted to a task without result type: the value is evaluated, and not used.
    private void WriteConvertedTaskValue(DafnyWriter writer, IConversionOperation conversion, Counterpart counterpart)
    {
        DafnyWriter Value = new();

        WriteTaskValue(Value, conversion.Operand, counterpart);

        if (GetTaskResultType(conversion.Type) is not null)
        {
            writer.Append(Value);
        }
        else if (!Value.IsEmpty)
        {
            DafnyWriter Main = GetCurrentBody(conversion).Writer;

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
        bool IsThrowing = CanThrow(method);

        WriteInterleave(context, counterpart);

        if (IsThrowing)
        {
            Main.WriteText($"if {name}.Thrown?", counterpart);
            Main.WriteLine();
            Main.Write("{", counterpart);
            Main.WriteLine();
            Main.Indent();
            WriteExceptionExit(context, $"{name}.exception", counterpart);
            Main.Unindent();
            Main.Write("}", counterpart);
            Main.WriteLine();
        }

        if (hasValue && GetResultType(method) is not null)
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

        if (declarator.Initializer is not EqualsValueClauseSyntax Initializer || StripTaskWrappers(GetOperation<IVariableInitializerOperation>(Initializer).Value) is not IInvocationOperation Call || IsTaskMember(Call.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task variable {local.Name} is not initialized with the call of a method that returns a task.", declarator.GetLocation());

        IMethodSymbol Method = WriteTaskCreation(context, Call, GetLocalName(local), DeclaratorCounterpart);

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
            Call = TranslateValue(context, call, isDirect: true, write: p => WriteAllowedTaskCall(p, call));
            Method = context.DeferredMethod ?? throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The call {call.Syntax} that creates a task is not supported.", call.Syntax.GetLocation());
        }
        finally
        {
            context.DeferredCall = PreviousDeferred;
            context.DeferredMethod = PreviousMethod;
        }

        bool IsThrowing = CanThrow(Method);
        ITypeSymbol? ResultType = GetResultType(Method);

        if (IsThrowing)
        {
            WriteTemporary(context, name, p => WriteOutcomeOf(p, ResultType, counterpart), Call, counterpart);
        }
        else if (ResultType is not null)
        {
            WriteTemporary(context, name, p => WriteType(p, ResultType, counterpart, call.Syntax.GetLocation()), Call, counterpart);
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
        SemanticModel Model = GetSemanticModel(whenAll.Syntax.SyntaxTree);
        List<(string Name, IMethodSymbol Method)> TaskList = [];

        if (whenAll.Syntax is not InvocationExpressionSyntax { ArgumentList.Arguments: SeparatedSyntaxList<ArgumentSyntax> Arguments })
            throw CreateNotTaskExpression(whenAll);

        foreach (ArgumentSyntax Argument in Arguments)
        {
            IOperation Task = Model.GetOperation(Argument.Expression) is IOperation Operation ? StripTaskWrappers(Operation) : throw CreateNotTaskExpression(whenAll);

            if (Task is ILocalReferenceOperation Local && context.TaskVariableTable.TryGetValue(Local.Local, out IMethodSymbol? Method))
            {
                TaskList.Add((GetLocalName(Local.Local), Method));
            }
            else if (Task is IInvocationOperation Call && IsTaskType(Call.Type) && !IsTaskMember(Call.TargetMethod))
            {
                string Temporary = context.CreateTemporary();

                TaskList.Add((Temporary, WriteTaskCreation(context, Call, Temporary, counterpart)));
            }
            else
            {
                throw CreateNotTaskExpression(Task);
            }
        }

        foreach ((string Name, IMethodSymbol Method) in TaskList)
            WriteTaskAwaitStep(context.Writer, context, Name, Method, hasValue: false, counterpart);
    }

    // The value of a return statement: a task expression, whose value is returned, in a method that returns a task and is not async.
    private DafnyWriter? TranslateReturnedValue(BodyContext context, IOperation value)
    {
        if (!IsTaskReturn(context))
            return TranslateValue(context, value, isDirect: !context.IsThrowing);

        DafnyWriter Value = TranslateValue(context, value, isDirect: !context.IsThrowing, write: p => WriteTaskValue(p, value, Counterpart.Of(value.Syntax)));

        return Value.IsEmpty ? null : Value;
    }

    // The value of a return statement in a method that returns a task and is not async is a task expression.
    private static bool IsTaskReturn(BodyContext context)
        => IsTaskType(context.Method.ReturnType) && !context.Method.IsAsync;

    // The type of the return value of a method, Task<int> giving int in an async method.
    private static ITypeSymbol? GetReturnValueType(IMethodSymbol method)
        => method.IsAsync ? GetResultType(method) : method.ReturnType;

    // The text of the result type of a method whose return type is written Task<<<type>>> or ValueTask<<<type>>>, or null for Task and ValueTask.
    private static string? GetTaskResultText(TypeSyntax returnType)
        => returnType switch
        {
            GenericNameSyntax { TypeArgumentList.Arguments: [TypeSyntax Result] } => Result.ToString(),
            QualifiedNameSyntax { Right: GenericNameSyntax { TypeArgumentList.Arguments: [TypeSyntax Result] } } => Result.ToString(),
            AliasQualifiedNameSyntax { Name: GenericNameSyntax { TypeArgumentList.Arguments: [TypeSyntax Result] } } => Result.ToString(),
            _ => null,
        };
}
