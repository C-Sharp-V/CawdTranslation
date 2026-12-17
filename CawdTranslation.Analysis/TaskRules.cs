namespace CSharpV.Cawd.Translation.Analysis;

using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Recognizes the operations on tasks, which are translated as synchronous code.
/// </summary>
internal static class TaskRules
{
    /// <summary>
    /// Gets whether a member is declared by a task type.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is declared by a task type; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A member of a task type, such as ConfigureAwait or Task.FromResult, is translated by the rules of task expressions, not as a call.
    /// </remarks>
    public static bool IsTaskMember(ISymbol member)
        => TypeRules.IsTaskType(member.ContainingType);

    /// <summary>
    /// Gets whether a member is the member of a task type with the given name.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> if the member is declared by a task type and has the name; otherwise, <see langword="false"/>.</returns>
    public static bool IsTaskMember(ISymbol member, string name)
        => member.Name == name && IsTaskMember(member);

    /// <summary>
    /// Removes what surrounds the operation that creates a task: <see langword="await"/>, <c>ConfigureAwait</c> and the conversions between task types.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation that creates the task.</returns>
    /// <remarks>
    /// The direct position of an await or of a returned task is the call of the task, without ConfigureAwait.
    /// </remarks>
    public static IOperation StripTaskWrappers(IOperation operation)
        => operation switch
        {
            IAwaitOperation Await => StripTaskWrappers(Await.Operation),
            IInvocationOperation { Instance: IOperation Instance } Configure when IsTaskMember(Configure.TargetMethod, nameof(System.Threading.Tasks.Task.ConfigureAwait)) => StripTaskWrappers(Instance),
            IConversionOperation { IsImplicit: true } Conversion when TypeRules.IsTaskType(Conversion.Type) && TypeRules.IsTaskType(Conversion.Operand.Type) => StripTaskWrappers(Conversion.Operand),
            _ => operation,
        };

    /// <summary>
    /// Gets whether an <see langword="await"/> expression is translated with a temporary variable.
    /// </summary>
    /// <param name="await">The expression.</param>
    /// <returns><see langword="true"/> if the awaited task is not created by the call of a translated method; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// An await is hoisted, unless it is the await of a call, which is hoisted as the call is.
    /// </remarks>
    public static bool IsHoistedAwait(IAwaitOperation await)
        => StripTaskWrappers(await.Operation) is not IInvocationOperation Call || IsTaskMember(Call.TargetMethod);

    /// <summary>
    /// Gets the text of the type argument of a task type.
    /// </summary>
    /// <param name="returnType">The syntax of the task type.</param>
    /// <returns>The text, or <see langword="null"/> if the type has no type argument.</returns>
    /// <remarks>
    /// The text of the result type of a method whose return type is written Task&lt;&lt;&lt;type&gt;&gt;&gt; or ValueTask&lt;&lt;&lt;type&gt;&gt;&gt;, or null for Task and ValueTask.
    /// </remarks>
    public static string? GetTaskResultText(TypeSyntax returnType)
        => returnType switch
        {
            GenericNameSyntax { TypeArgumentList.Arguments: [TypeSyntax Result] } => Result.ToString(),
            QualifiedNameSyntax { Right: GenericNameSyntax { TypeArgumentList.Arguments: [TypeSyntax Result] } } => Result.ToString(),
            AliasQualifiedNameSyntax { Name: GenericNameSyntax { TypeArgumentList.Arguments: [TypeSyntax Result] } } => Result.ToString(),
            _ => null,
        };

    /// <summary>
    /// Checks that the <see langword="async"/> modifier is supported on a member.
    /// </summary>
    /// <param name="modifier">The modifier.</param>
    /// <param name="member">The member.</param>
    /// <exception cref="UnsupportedException">The member is a lambda, or a method that returns <see langword="void"/>.</exception>
    /// <remarks>
    /// The modifiers async of a method or a local function that returns a value or a task is ignored; on another member, it is not supported.
    /// </remarks>
    public static void CheckAsyncModifier(SyntaxToken modifier, ISymbol member)
    {
        if (member is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction })
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, "An async lambda is not supported.", modifier.GetLocation());

        if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.LocalFunction, ReturnsVoid: false })
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The async method {member.ToDisplayString()} returns void.", modifier.GetLocation());
    }

    /// <summary>
    /// Creates the exception reported for an expression that is not a supported task expression.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The exception.</returns>
    public static UnsupportedException CreateNotTaskExpression(IOperation operation)
        => UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The expression {operation.Syntax} is not a supported task expression.", operation.Syntax.GetLocation());
}
