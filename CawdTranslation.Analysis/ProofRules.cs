namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Recognizes the contract helpers, the members of the class <c>Proof</c>, in the conditions of contracts (see the Contract Helpers section of the specification).
/// </summary>
internal static class ProofRules
{
    /// <summary>
    /// The name of the assembly of the class, which exists only in the copies of a compilation where conditions are bound.
    /// </summary>
    public const string AssemblyName = "CSharpV.Contracts.Proof";

    /// <summary>
    /// The name of the extension property that gives the elements of a span, an array or a collection.
    /// </summary>
    public const string ContentName = "Content";

    /// <summary>
    /// The name of the helper that gives the parts of a text.
    /// </summary>
    public const string SplitName = "Split";

    /// <summary>
    /// The name of the helper that states a condition on every two elements.
    /// </summary>
    public const string ForAllPairsName = "ForAllPairs";

    /// <summary>
    /// The name of the helper that states a condition on every position of a range.
    /// </summary>
    public const string ForAllName = "ForAll";

    /// <summary>
    /// The name of the helper that states a condition on at least one position of a range.
    /// </summary>
    public const string ExistsName = "Exists";

    /// <summary>
    /// The name of the helper that states that a value, and what can be reached from it, is not modified.
    /// </summary>
    public const string IsUnmodifiedName = "IsUnmodified";

    /// <summary>
    /// The name of the helper that states that only some objects are modified.
    /// </summary>
    public const string ModifiesOnlyName = "ModifiesOnly";

    /// <summary>
    /// The name of the helper that states that an object is created during the call.
    /// </summary>
    public const string IsNewName = "IsNew";

    /// <summary>
    /// The name of the helper that states that two collections have the same elements, in any order.
    /// </summary>
    public const string HasSameElementsName = "HasSameElements";

    /// <summary>
    /// The name of the helper that states that the exact result of a calculation is in the range of its type.
    /// </summary>
    public const string FitsName = "Fits";

    /// <summary>
    /// The name of the helper that names the result of an ordinary method.
    /// </summary>
    public const string SucceedsName = "Succeeds";

    /// <summary>
    /// The name of the helper that states that a call doesn't throw an exception.
    /// </summary>
    public const string IsSafeCallName = "IsSafeCall";

    // The errors reported for a feature that needs a newer version of C#, one for each version, and for a span as a type argument when the target framework
    // doesn't support it.
    private static readonly HashSet<string> IgnoredErrorSet = new(StringComparer.Ordinal)
    {
        "CS8022", "CS8023", "CS8024", "CS8025", "CS8026", "CS8059", "CS8107", "CS8302", "CS8320", "CS8370", "CS8400", "CS8773", "CS8936", "CS9058", "CS9202", "CS9260", "CS9240",
    };

    /// <summary>
    /// Gets whether the text of a condition can use a helper, so that its compilation needs the class.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> if the text contains the name of the class or of its extension property; otherwise, <see langword="false"/>.</returns>
    public static bool IsHelperCandidate(string text)
        => text.Contains(ProofSource.ClassName, StringComparison.Ordinal) || text.Contains(ContentName, StringComparison.Ordinal);

    /// <summary>
    /// Creates the compilation of the class, with the references of a compilation whose conditions use it.
    /// </summary>
    /// <param name="original">The compilation.</param>
    /// <returns>The compilation of the class. It has errors if the target framework has no spans, or doesn't support them as type arguments, but conditions can be bound with it.</returns>
    public static Compilation CreateCompilation(Compilation original)
        => CSharpCompilation.Create(AssemblyName,
                                    [CSharpSyntaxTree.ParseText(ProofSource.Text, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp14))],
                                    original.References,
                                    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    /// <summary>
    /// Creates the syntax tree that makes the class visible in the conditions of a compilation.
    /// </summary>
    /// <param name="options">The options of the other trees of the compilation, which can select a version of C# that doesn't have this directive: it is bound all the same.</param>
    public static SyntaxTree CreateUsingTree(ParseOptions options)
        => CSharpSyntaxTree.ParseText($"global using global::{ProofSource.NamespaceName};", (CSharpParseOptions)options);

    /// <summary>
    /// Gets whether a symbol is a helper.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns><see langword="true"/> if the symbol is a member of the class; otherwise, <see langword="false"/>.</returns>
    public static bool IsHelper(ISymbol? symbol)
        => symbol is IMethodSymbol or IPropertySymbol && symbol.ContainingAssembly?.Name == AssemblyName;

    /// <summary>
    /// Gets whether the code of a condition has an error, other than those of a helper that needs a newer version of C# or of the target framework.
    /// </summary>
    /// <param name="model">The semantic model.</param>
    /// <param name="node">The code.</param>
    /// <returns><see langword="true"/> if the code has an error; otherwise, <see langword="false"/>.</returns>
    public static bool HasError(SemanticModel model, SyntaxNode node)
        => model.GetDiagnostics(node.Span).Any(p => p.Severity == DiagnosticSeverity.Error && !p.IsWarningAsError && !IsIgnoredError(model, p));

    /// <summary>
    /// Gets whether an error is that of a helper that needs a newer version of C# or of the target framework, which doesn't make a condition invalid.
    /// </summary>
    /// <param name="model">The semantic model.</param>
    /// <param name="diagnostic">The error.</param>
    /// <returns><see langword="true"/> if the error is ignored; otherwise, <see langword="false"/>.</returns>
    public static bool IsIgnoredError(SemanticModel model, Diagnostic diagnostic)
        => IgnoredErrorSet.Contains(diagnostic.Id) &&
           IsHelper(model.GetSymbolInfo(model.SyntaxTree.GetRoot().FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)).Symbol);

    /// <summary>
    /// Gets whether a condition has a part with a side effect, or that uses <see langword="base"/>, which are not valid in a condition.
    /// </summary>
    /// <param name="model">The semantic model.</param>
    /// <param name="condition">The condition.</param>
    /// <returns><see langword="true"/> if the condition has such a part; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A discarded <see langword="out"/> argument is valid in the call that is the argument of <c>Succeeds</c>.
    /// </remarks>
    public static bool HasInvalidPart(SemanticModel model, ExpressionSyntax condition)
        => condition.DescendantNodesAndSelf().Any(p => p is BaseExpressionSyntax || (ContractConditions.HasSideEffect(p) && !IsDiscardInSucceeds(model, p)));

    /// <summary>
    /// Gets whether the calls of a helper read no mutable state, if their arguments and the bodies of their lambdas read none.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is such a helper; otherwise, <see langword="false"/>.</returns>
    public static bool IsStateFreeHelper(IMethodSymbol method)
        => IsHelper(method) && method.Name is SplitName or ForAllPairsName or ForAllName or ExistsName or HasSameElementsName or FitsName or SucceedsName or IsSafeCallName;

    /// <summary>
    /// Gets whether an operation is a sequence given by a helper: the elements of a value, the parts of a text, their old value, or a variable that holds one of them.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a sequence; otherwise, <see langword="false"/>.</returns>
    public static bool IsSequence(IOperation operation)
        => ResolveSequence(operation) switch
        {
            IPropertyReferenceOperation Property => IsHelper(Property.Property),
            IInvocationOperation Invocation => IsHelper(Invocation.TargetMethod) && Invocation.TargetMethod.Name == SplitName,
            IUnaryOperation Unary => OperatorRules.IsOld(Unary.OperatorKind) && IsSequence(Unary.Operand),
            _ => false,
        };

    /// <summary>
    /// Removes the implicit conversion of an operation, and replaces a variable that holds a sequence given by a helper with this sequence.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The sequence, or the operation without its implicit conversion.</returns>
    /// <exception cref="UnsupportedException">The variable is declared in an old value, and used outside of it.</exception>
    public static IOperation ResolveSequence(IOperation operation)
    {
        IOperation Source = OperationRules.StripImplicitConversion(operation);

        if (Source is not ILocalReferenceOperation { Local.Type: INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Collections_Generic_IReadOnlyList_T } } Reference ||
            Reference.Local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()?.Parent?.Parent is not IsPatternExpressionSyntax Syntax ||
            Reference.SemanticModel?.GetOperation(Syntax) is not IIsPatternOperation IsPattern ||
            !IsSequenceVariable(IsPattern))
        {
            return Source;
        }

        CheckVariableScope(Reference, Syntax, Reference.SemanticModel);

        return ResolveSequence(IsPattern.Value);
    }

    /// <summary>
    /// Gets whether a pattern declares a variable that holds a sequence given by a helper, as in <c>span.Content is var items</c>.
    /// </summary>
    /// <param name="isPattern">The test of the pattern, which is always <see langword="true"/>.</param>
    /// <returns><see langword="true"/> if the pattern declares such a variable; otherwise, <see langword="false"/>.</returns>
    public static bool IsSequenceVariable(IIsPatternOperation isPattern)
        => isPattern.Pattern is IDeclarationPatternOperation { DeclaredSymbol: ILocalSymbol, Syntax: VarPatternSyntax } && IsSequence(isPattern.Value);

    /// <summary>
    /// Gets whether an operation is the property <c>CultureInfo.InvariantCulture</c>, whose value never changes.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is a read of this property; otherwise, <see langword="false"/>.</returns>
    public static bool IsInvariantCulture(IOperation operation)
        => OperationRules.StripImplicitConversion(operation) is IPropertyReferenceOperation { Property: { Name: "InvariantCulture", ContainingType.Name: "CultureInfo" } };

    // The invariant culture given to a call that a condition names, which is not one of the values that identify the call.
    private static bool IsNamedCallCulture(IOperation operation)
    {
        IOperation Current = operation;

        while (Current.Parent is IConversionOperation { IsImplicit: true })
            Current = Current.Parent;

        return IsInvariantCulture(operation) && Current.Parent is IArgumentOperation { Parent: IOperation Call } && IsNamedCall(Call);
    }

    /// <summary>
    /// Gets whether an operation is a part of the call given to <c>Succeeds</c> or <c>IsSafeCall</c> that is not evaluated: the call itself, or the invariant culture.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a part; otherwise, <see langword="false"/>.</returns>
    public static bool IsNamedCallPart(IOperation operation)
        => IsNamedCall(operation) || IsNamedCallCulture(operation);

    /// <summary>
    /// Gets whether an operation is the call or the creation given to <c>Succeeds</c> or <c>IsSafeCall</c>, which a condition names without making it.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a call; otherwise, <see langword="false"/>.</returns>
    public static bool IsNamedCall(IOperation operation)
    {
        IOperation Current = operation;

        while (Current.Parent is IConversionOperation { IsImplicit: true } or IParenthesizedOperation)
            Current = Current.Parent;

        return operation is IInvocationOperation or IObjectCreationOperation && Current.Parent is IArgumentOperation { Parent: IInvocationOperation Helper } && Helper.TargetMethod.Name is SucceedsName or IsSafeCallName && IsHelper(Helper.TargetMethod);
    }

    /// <summary>
    /// Gets whether a condition uses a helper that states what is not modified.
    /// </summary>
    /// <param name="condition">The bound condition.</param>
    /// <returns><see langword="true"/> if the condition is a postcondition that uses such a helper; otherwise, <see langword="false"/>.</returns>
    public static bool HasFrameHelper(BoundCondition condition)
        => condition.Condition.IsPostcondition && GetFrameHelpers(condition).Any();

    /// <summary>
    /// Gets the calls, in a condition, of the helpers that state what is not modified.
    /// </summary>
    /// <param name="condition">The bound condition.</param>
    /// <returns>The calls.</returns>
    public static IEnumerable<IInvocationOperation> GetFrameHelpers(BoundCondition condition)
        => condition.Operation.DescendantsAndSelf().OfType<IInvocationOperation>().Where(IsFrameHelper);

    /// <summary>
    /// Gets the calls of these helpers that are top-level parts of a condition, joined with <c>&amp;&amp;</c>.
    /// </summary>
    /// <param name="operation">The condition.</param>
    /// <returns>The calls.</returns>
    public static IEnumerable<IInvocationOperation> GetTopLevelFrameHelpers(IOperation operation)
        => OperationRules.StripImplicitConversion(operation) switch
        {
            IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } Binary => [.. GetTopLevelFrameHelpers(Binary.LeftOperand), .. GetTopLevelFrameHelpers(Binary.RightOperand)],
            IInvocationOperation Invocation when IsFrameHelper(Invocation) => [Invocation],
            _ => [],
        };

    private static bool IsFrameHelper(IInvocationOperation invocation)
        => invocation.TargetMethod.Name is IsUnmodifiedName or ModifiesOnlyName && IsHelper(invocation.TargetMethod);

    /// <summary>
    /// Gets whether a property is the count or the indexer of a sequence given by a helper.
    /// </summary>
    /// <param name="property">The read of the property.</param>
    /// <returns><see langword="true"/> if the property is a member of such a sequence; otherwise, <see langword="false"/>.</returns>
    public static bool IsSequenceMember(IPropertyReferenceOperation property)
        => property.Instance is IOperation Instance && IsSequence(Instance);

    /// <summary>
    /// Gets the body of a lambda that is an argument of a helper, whose parameters are the variables of a quantifier, so that it can read mutable state.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="lambda">The lambda, if the operation is one.</param>
    /// <returns><see langword="true"/> if the operation is such a lambda; otherwise, <see langword="false"/>.</returns>
    public static bool IsHelperLambda(IOperation operation, [NotNullWhen(true)] out IAnonymousFunctionOperation? lambda)
    {
        bool IsLambda = operation is IDelegateCreationOperation { Parent: IArgumentOperation { Parent: IInvocationOperation Invocation } } && IsHelper(Invocation.TargetMethod);

        lambda = IsLambda ? (operation as IDelegateCreationOperation)?.Target as IAnonymousFunctionOperation : null;
        return lambda is not null;
    }

    // The value of a variable declared in an old value is that on entry, and is not kept.
    private static void CheckVariableScope(ILocalReferenceOperation reference, IsPatternExpressionSyntax declaration, SemanticModel model)
    {
        if (declaration.Ancestors().OfType<PrefixUnaryExpressionSyntax>().Any(p => !p.Span.Contains(reference.Syntax.Span) && model.GetOperation(p) is IUnaryOperation Unary && OperatorRules.IsOld(Unary.OperatorKind)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The variable {reference.Local.Name} is declared in an old value, and used outside of it.", reference.Syntax.GetLocation());
    }

    // <<out _>> in Proof.Succeeds(<<method>>(..., out _, ...)).
    private static bool IsDiscardInSucceeds(SemanticModel model, SyntaxNode node)
    {
        if (node is not ArgumentSyntax { RefKindKeyword.RawKind: (int)SyntaxKind.OutKeyword, Expression: IdentifierNameSyntax Name, Parent.Parent: InvocationExpressionSyntax Call } || model.GetSymbolInfo(Name).Symbol is not IDiscardSymbol)
            return false;

        SyntaxNode Current = Call;

        while (Current.Parent is ParenthesizedExpressionSyntax Parenthesized)
            Current = Parenthesized;

        return Current.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax Helper } && model.GetSymbolInfo(Helper).Symbol is IMethodSymbol { Name: SucceedsName } Method && IsHelper(Method);
    }
}
