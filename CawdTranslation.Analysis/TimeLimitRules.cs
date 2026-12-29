namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the elapsed checks of loops (see the Loops With a Time Limit section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
internal sealed class TimeLimitRules(FrameworkDescription framework, SourceCompilations sources, ExcludedCode excluded, MethodAnalysis analysis)
{
    private const string MaxValueName = "MaxValue";

    /// <summary>
    /// Finds the elapsed checks of a loop that are evaluated in every iteration, if the stopwatch keeps running and the limit doesn't change.
    /// </summary>
    /// <param name="loop">The <see langword="while"/>, <see langword="do"/> or <see langword="for"/> statement.</param>
    /// <param name="condition">The condition of the loop, or <see langword="null"/> if there is none.</param>
    /// <param name="body">The statements of the body.</param>
    /// <returns>The checks.</returns>
    public List<TimeLimitCheck> FindChecks(StatementSyntax loop, ExpressionSyntax? condition, IEnumerable<StatementSyntax> body)
    {
        List<TimeLimitCheck> CheckList = [];

        if (condition is not null)
            AddConditionChecks(CheckList, loop, sources.GetOperation<IOperation>(condition), isNegated: false);

        foreach (StatementSyntax Statement in body)
        {
            if (Statement is IfStatementSyntax If && TryGetCheck(loop, GetFirstOperand(sources.GetOperation<IOperation>(If.Condition)), isInCondition: false, out TimeLimitCheck? Check))
                CheckList.Add(Check);

            // The statements that follow are not reached in every iteration.
            if (HasContinue(Statement, loop))
                break;
        }

        return CheckList;
    }

    /// <summary>
    /// Gets the field <c>MaxValue</c> of the type of a limit, the limit that is never reached, if the framework declares it.
    /// </summary>
    /// <param name="type">The type of the limit.</param>
    /// <returns>The field, or <see langword="null"/> if the framework doesn't declare it.</returns>
    public IFieldSymbol? GetMaxValue(ITypeSymbol? type)
        => type?.GetMembers(MaxValueName).OfType<IFieldSymbol>().FirstOrDefault(framework.IsFieldFunction);

    // The operands of && in the condition, where a check is evaluated unless the loop ends, and that end the loop when the limit is reached.
    private void AddConditionChecks(List<TimeLimitCheck> checkList, StatementSyntax loop, IOperation condition, bool isNegated)
    {
        if (condition is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null } Not)
        {
            AddConditionChecks(checkList, loop, Not.Operand, !isNegated);
        }
        else if (condition is IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd, OperatorMethod: null } And && !isNegated)
        {
            AddConditionChecks(checkList, loop, And.LeftOperand, isNegated);
            AddConditionChecks(checkList, loop, And.RightOperand, isNegated);
        }
        else if (TryGetCheck(loop, condition, isInCondition: true, out TimeLimitCheck? Check) && Check.IsReachedWhenTrue == isNegated)
        {
            checkList.Add(Check);
        }
    }

    // The operand of a condition that is evaluated first, whatever the values of the others.
    private static IOperation GetFirstOperand(IOperation condition)
        => condition switch
        {
            IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null } Not => GetFirstOperand(Not.Operand),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr, OperatorMethod: null } Logical => GetFirstOperand(Logical.LeftOperand),
            _ => condition,
        };

    private static bool HasContinue(StatementSyntax statement, StatementSyntax loop)
        => statement.DescendantNodesAndSelf(p => p is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax)
                    .OfType<ContinueStatementSyntax>()
                    .Any(p => p.Ancestors().First(q => q is WhileStatementSyntax or DoStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax) == loop);

    private bool TryGetCheck(StatementSyntax loop, IOperation operation, bool isInCondition, [NotNullWhen(true)] out TimeLimitCheck? check)
    {
        check = null;

        if ((!TryGetComparison(operation, out IOperation? Watch, out IOperation? Limit, out bool IsReachedWhenTrue) && !TryGetCheckCall(operation, out Watch, out Limit, out IsReachedWhenTrue)) ||
            Watch is not ILocalReferenceOperation { Local: ILocalSymbol Local } ||
            GetMaxValue(Limit.Type) is null ||
            !IsRunning(Local, loop) ||
            !IsUnchanged(Limit, loop))
        {
            return false;
        }

        check = new(operation.Syntax, Limit, IsReachedWhenTrue, isInCondition);
        return true;
    }

    // <<watch>>.Elapsed compared with a limit, on either side.
    private static bool TryGetComparison(IOperation operation, [NotNullWhen(true)] out IOperation? watch, [NotNullWhen(true)] out IOperation? limit, out bool isReachedWhenTrue)
    {
        watch = null;
        limit = null;
        isReachedWhenTrue = false;

        if (operation is not IBinaryOperation { IsLifted: false, OperatorKind: BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual } Comparison)
            return false;

        bool IsGreater = Comparison.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual;

        if (TryGetWatch(Comparison.LeftOperand, out watch))
        {
            limit = Comparison.RightOperand;
            isReachedWhenTrue = IsGreater;
            return true;
        }

        if (TryGetWatch(Comparison.RightOperand, out watch))
        {
            limit = Comparison.LeftOperand;
            isReachedWhenTrue = !IsGreater;
            return true;
        }

        return false;
    }

    // <<watch>>.Elapsed, or (<<watch>> ?? throw <<exception>>).Elapsed.
    private static bool TryGetWatch(IOperation operation, [NotNullWhen(true)] out IOperation? watch)
    {
        watch = null;

        if (operation is not IPropertyReferenceOperation { Property.Name: "Elapsed", Instance: IOperation Instance } Property || !IsStopwatch(Property.Property.ContainingType))
            return false;

        watch = Instance is ICoalesceOperation Coalesce && OperationRules.StripImplicitConversion(Coalesce.WhenNull) is IThrowOperation ? Coalesce.Value : Instance;
        return true;
    }

    // A call of a method that is neither virtual nor abstract, whose body is only a comparison, with its stopwatch and its limit replaced with the arguments.
    private bool TryGetCheckCall(IOperation operation, [NotNullWhen(true)] out IOperation? watch, [NotNullWhen(true)] out IOperation? limit, out bool isReachedWhenTrue)
    {
        watch = null;
        limit = null;
        isReachedWhenTrue = false;

        if (operation is not IInvocationOperation Invocation)
            return false;

        IMethodSymbol Method = sources.ToSourceSymbol(Invocation.TargetMethod.OriginalDefinition);

        if (GetCheckExpression(Method) is not IOperation Expression)
            return false;

        if (!TryGetComparison(StripNegations(Expression, out bool IsNegated), out IOperation? MethodWatch, out IOperation? MethodLimit, out isReachedWhenTrue))
            return false;

        isReachedWhenTrue ^= IsNegated;
        watch = GetArgument(Invocation, Method, MethodWatch);
        limit = GetLimit(Invocation, Method, MethodLimit);
        return watch is not null && limit is not null;
    }

    private IOperation? GetCheckExpression(IMethodSymbol method)
        => IsCheckMethod(method) ? analysis.GetPureGetterExpression(method) : null;

    // The argument given for the limit of the method, or a limit that doesn't depend on the call.
    private IOperation? GetLimit(IInvocationOperation invocation, IMethodSymbol method, IOperation limit)
        => GetArgument(invocation, method, limit) ?? (IsConstantInMethod(limit) ? limit : null);

    private bool IsCheckMethod(IMethodSymbol method)
        => !method.IsVirtual && !method.IsAbstract && !method.IsOverride && sources.IsOwnSource(method) && !excluded.IsExcludedMember(method) && MethodAnalysis.GetFunctionGuards(method).IsEmpty;

    private static IOperation StripNegations(IOperation expression, out bool isNegated)
    {
        IOperation Expression = expression;

        isNegated = false;

        while (Expression is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null } Not)
        {
            Expression = Not.Operand;
            isNegated = !isNegated;
        }

        return Expression;
    }

    // The argument, or the receiver of a member of an extension block, that a parameter of a method receives, or null for another value.
    private static IOperation? GetArgument(IInvocationOperation invocation, IMethodSymbol method, IOperation value)
        => value is not IParameterReferenceOperation { Parameter: { RefKind: RefKind.None } Parameter } ? null :
           Parameter.ContainingSymbol.Equals(method, SymbolEqualityComparer.Default) ? invocation.Arguments.FirstOrDefault(p => p.Parameter?.Ordinal == Parameter.Ordinal)?.Value :
           Parameter.ContainingSymbol.Equals(method.ContainingType, SymbolEqualityComparer.Default) && method.ContainingType.IsExtension ? invocation.Instance :
           null;

    private bool IsConstantInMethod(IOperation limit)
        => !limit.DescendantsAndSelf().Any(p => p is IParameterReferenceOperation or ILocalReferenceOperation or IInstanceReferenceOperation) && IsUnchanged(limit, loop: null);

    private static bool IsStopwatch(INamedTypeSymbol? type)
        => type is { Name: "Stopwatch", ContainingType: null, DeclaringSyntaxReferences.IsEmpty: true } && type.ContainingNamespace.ToDisplayString() == "System.Diagnostics";

    // Whether a local variable contains a stopwatch started before the loop, that nothing stops, restarts or replaces: it is only read, or passed to a check.
    private bool IsRunning(ILocalSymbol watch, StatementSyntax loop)
        => watch.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: ExpressionSyntax Initializer } Declarator &&
           sources.GetOperation<IOperation>(Initializer) is IInvocationOperation { TargetMethod: { Name: "StartNew", IsStatic: true } StartNew } &&
           IsStopwatch(StartNew.ContainingType) &&
           !loop.Span.Contains(Declarator.Span) &&
           GetFunction(Declarator) == GetFunction(loop) &&
           GetReferences(watch, loop).All(p => GetFunction(p.Syntax) == GetFunction(loop) && IsWatchRead(p));

    private bool IsWatchRead(IOperation reference)
        => reference.Parent switch
        {
            IPropertyReferenceOperation Property => Property.Instance == reference && IsStopwatch(Property.Property.ContainingType),
            IInvocationOperation Invocation => IsCheckOf(Invocation, reference),
            IArgumentOperation { Parent: IInvocationOperation Invocation } => IsCheckOf(Invocation, reference),
            _ => false,
        };

    private bool IsCheckOf(IInvocationOperation invocation, IOperation reference)
        => TryGetCheckCall(invocation, out IOperation? Watch, out _, out _) && Watch == reference;

    // Whether a limit has the same value during the whole loop. There is no loop for the limit written in the method of a check.
    private bool IsUnchanged(IOperation limit, StatementSyntax? loop)
        => limit.ConstantValue.HasValue || limit switch
        {
            IDefaultValueOperation => true,
            ILocalReferenceOperation Local => loop is not null && IsUnchangedLocal(Local.Local, loop),
            IParameterReferenceOperation Parameter => loop is not null && IsUnchangedParameter(Parameter.Parameter, loop),
            IFieldReferenceOperation Field => IsUnchangedField(Field, loop),
            IInvocationOperation Invocation => IsUnchangedCall(Invocation, loop),
            _ => IsUnchangedComputation(limit, loop),
        };

    private bool IsUnchangedCall(IInvocationOperation invocation, StatementSyntax? loop)
        => invocation.TargetMethod.DeclaringSyntaxReferences.IsEmpty &&
           analysis.IsStateFreeCall(invocation.TargetMethod) &&
           (invocation.Instance is null || IsUnchanged(invocation.Instance, loop)) &&
           invocation.Arguments.All(p => IsUnchanged(p.Value, loop));

    private bool IsUnchangedComputation(IOperation limit, StatementSyntax? loop)
        => limit switch
        {
            IPropertyReferenceOperation { Instance: IOperation Instance, Property: { IsIndexer: false, GetMethod: { DeclaringSyntaxReferences.IsEmpty: true } Getter } } => analysis.IsStateFreeCall(Getter) && IsUnchanged(Instance, loop),
            IBinaryOperation { IsLifted: false } Binary => analysis.IsStateFreeOperatorMethod(Binary.OperatorMethod) && IsUnchanged(Binary.LeftOperand, loop) && IsUnchanged(Binary.RightOperand, loop),
            IUnaryOperation { IsLifted: false } Unary => analysis.IsStateFreeOperatorMethod(Unary.OperatorMethod) && IsUnchanged(Unary.Operand, loop),
            IConversionOperation { OperatorMethod: null } Conversion => IsUnchanged(Conversion.Operand, loop),
            _ => false,
        };

    private bool IsUnchangedLocal(ILocalSymbol local, StatementSyntax loop)
        => local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is SyntaxNode Declaration &&
           !loop.Span.Contains(Declaration.Span) &&
           GetFunction(Declaration) == GetFunction(loop) &&
           IsUnchangedVariable(local, loop);

    // A parameter of the function that contains the loop. That of a primary constructor is a field when a member uses it.
    private bool IsUnchangedParameter(IParameterSymbol parameter, StatementSyntax loop)
        => parameter.RefKind == RefKind.None &&
           parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is SyntaxNode Declaration &&
           (parameter.ContainingSymbol is INamedTypeSymbol { IsExtension: true } ? GetFunction(loop) == GetMember(loop) : GetFunction(Declaration) == GetFunction(loop)) &&
           IsUnchangedVariable(parameter, loop);

    private bool IsUnchangedVariable(ISymbol variable, StatementSyntax loop)
        => GetReferences(variable, loop).All(p => GetFunction(p.Syntax) == GetFunction(loop) && !(loop.Span.Contains(p.Syntax.Span) && OperationRules.IsWrittenReference(p)));

    // A static readonly field, or a readonly field of this, outside the code that can assign it.
    private bool IsUnchangedField(IFieldReferenceOperation field, StatementSyntax? loop)
        => framework.IsFieldFunction(field.Field) ||
           (field.Field.IsReadOnly &&
            (field.Field.IsStatic || field.Instance is IInstanceReferenceOperation) &&
            (loop is null || (GetMember(loop) is not ConstructorDeclarationSyntax and not FieldDeclarationSyntax && !loop.Ancestors().Any(p => p.IsKind(SyntaxKind.InitAccessorDeclaration)))));

    // The references to a variable in the member that contains the loop.
    private IEnumerable<IOperation> GetReferences(ISymbol variable, StatementSyntax loop)
    {
        SemanticModel Model = sources.GetSemanticModel(loop.SyntaxTree);

        return GetMember(loop).DescendantNodes()
                              .OfType<IdentifierNameSyntax>()
                              .Where(p => p.Identifier.ValueText == variable.Name && variable.Equals(Model.GetSymbolInfo(p).Symbol, SymbolEqualityComparer.Default))
                              .Select(p => Model.GetOperation(p))
                              .OfType<IOperation>();
    }

    private static SyntaxNode GetMember(SyntaxNode node)
        => node.Ancestors().First(p => p is MemberDeclarationSyntax);

    // The innermost lambda, local function or member that contains a node.
    private static SyntaxNode GetFunction(SyntaxNode node)
        => node.Ancestors().First(p => p is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax);
}
