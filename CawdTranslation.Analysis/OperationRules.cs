namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Answers the questions of the translation about operations that depend only on the operations themselves.
/// </summary>
internal static class OperationRules
{
    /// <summary>
    /// Removes the implicit conversions around an operation.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The operand of the innermost implicit conversion, or the operation itself if it is not an implicit conversion.</returns>
    public static IOperation StripImplicitConversion(IOperation operation)
        => operation is IConversionOperation { IsImplicit: true } Conversion ? StripImplicitConversion(Conversion.Operand) : operation;

    /// <summary>
    /// Removes the implicit conversions around an operand that don't change its value: reference and identity conversions, and the conversion of <see langword="null"/>.
    /// </summary>
    /// <param name="operand">The operand.</param>
    /// <returns>The operand without these conversions.</returns>
    /// <remarks>
    /// C# compares references as object, so the operands are taken before their conversion to object.
    /// </remarks>
    public static IOperation StripReferenceConversion(IOperation operand)
        => operand is IConversionOperation { IsImplicit: true } Conversion && (Conversion.Conversion.IsReference || Conversion.Conversion.IsIdentity || Conversion.Operand.Type is null)
            ? StripReferenceConversion(Conversion.Operand)
            : operand;

    /// <summary>
    /// Gets whether an operation is the implicit conversion of an immutable array to <c>IReadOnlyList&lt;T&gt;</c> or <c>IReadOnlyCollection&lt;T&gt;</c>, with the
    /// same type argument, which creates an object. The receiver of the <c>Position</c> of a loop invariant is never evaluated, and is not such a conversion.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a conversion; otherwise, <see langword="false"/>.</returns>
    public static bool IsCollectionStructureConversion(IOperation operation)
        => operation is IConversionOperation { IsImplicit: true, OperatorMethod: null, Operand.Type: INamedTypeSymbol { TypeArguments: [ITypeSymbol SourceElement] } Source, Type: INamedTypeSymbol { TypeArguments: [ITypeSymbol DestinationElement] } Destination } &&
           Destination.OriginalDefinition.SpecialType is SpecialType.System_Collections_Generic_IReadOnlyList_T or SpecialType.System_Collections_Generic_IReadOnlyCollection_T &&
           Source.OriginalDefinition.GetDocumentationCommentId() == TypeRules.ImmutableArrayId &&
           SourceElement.Equals(DestinationElement, SymbolEqualityComparer.Default) &&
           !(operation.Parent is IPropertyReferenceOperation Position && LoopInvariantRules.IsPositionProperty(Position.Property));

    /// <summary>
    /// Gets the outermost implicit conversion or delegate creation around an operation, written by the same syntax.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The outermost operation, or the operation itself if it is not converted.</returns>
    public static IOperation GetConvertedOperation(IOperation operation)
        => operation.Parent is IConversionOperation or IDelegateCreationOperation && operation.Parent.IsImplicit && operation.Parent.Syntax == operation.Syntax
            ? GetConvertedOperation(operation.Parent)
            : operation;

    /// <summary>
    /// Gets the type of an expression, with the declared nullability of a parameter, a local variable or a field. For a type parameter, C# computes the annotation of any other expression from its value, which can be the default value of the type parameter: the annotation is removed if the declaration that gives the value has none.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <exception cref="InvalidOperationException">The expression has no type.</exception>
    public static ITypeSymbol GetDeclaredType(IOperation operation)
        => operation switch
        {
            IParameterReferenceOperation Parameter => Parameter.Parameter.Type,
            ILocalReferenceOperation Local => Local.Local.Type,
            IFieldReferenceOperation Field => Field.Field.Type,
            _ => RemoveComputedAnnotation(operation.Type ?? throw new InvalidOperationException($"The expression {operation.Syntax} has no type."), FindDeclaredValueType(operation)),
        };

    /// <summary>
    /// Gets the type of an expression whose value is that of one of its branches. For a type parameter, C# computes the annotation from the values, which can be the default value of the type parameter, while the declared types of the branches have none.
    /// </summary>
    /// <param name="operation">The expression.</param>
    /// <param name="branches">The values of the branches, with the <see langword="throw"/> expressions, which have no value.</param>
    /// <returns>The type.</returns>
    /// <exception cref="InvalidOperationException">The expression has no type.</exception>
    public static ITypeSymbol GetBranchType(IOperation operation, params IEnumerable<IOperation> branches)
    {
        ITypeSymbol Type = operation.Type ?? throw new InvalidOperationException($"The expression {operation.Syntax} has no type.");

        return Type is ITypeParameterSymbol { NullableAnnotation: NullableAnnotation.Annotated } && branches.Where(p => StripImplicitConversion(p) is not IThrowOperation).All(IsDeclaredWithoutAnnotation)
            ? Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated)
            : Type;
    }

    /// <summary>
    /// Gets the type of the place that receives the value of an operation.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The type, or <see langword="null"/> if it is not known from the parent of the operation.</returns>
    public static ITypeSymbol? GetTargetType(IOperation operation)
        => operation.Parent switch
        {
            IReturnOperation Return when Return.ReturnedValue == operation => operation.SemanticModel?.GetEnclosingSymbol(operation.Syntax.SpanStart) is IMethodSymbol Method ? TypeRules.GetReturnValueType(Method) : null,
            IVariableInitializerOperation { Parent: IVariableDeclaratorOperation Declarator } => Declarator.Symbol.Type,
            IArgumentOperation Argument => Argument.Parameter?.Type,
            ISimpleAssignmentOperation Assignment when Assignment.Value == operation => Assignment.Target.Type,
            IFieldInitializerOperation Field => Field.InitializedFields.FirstOrDefault()?.Type,
            IPropertyInitializerOperation Property => Property.InitializedProperties.FirstOrDefault()?.Type,
            _ => null,
        };

    /// <summary>
    /// Gets whether an operation is an index from the end, written with <c>^</c>.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is an index from the end; otherwise, <see langword="false"/>.</returns>
    public static bool IsIndexFromEnd(IOperation operation)
        => operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat };

    /// <summary>
    /// Gets whether an operation is the constant <see langword="null"/>.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is the constant <see langword="null"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsNullLiteral(IOperation operation)
        => operation.ConstantValue.HasValue && operation.ConstantValue.Value is null;

    /// <summary>
    /// Gets whether an operation is the constant <see langword="null"/>, or the default value of a nullable value type, which is <see langword="null"/>.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a value; otherwise, <see langword="false"/>.</returns>
    public static bool IsNullValue(IOperation operation)
        => IsNullLiteral(operation) || ((operation is IDefaultValueOperation || IsConvertedDefaultValue(operation)) && TypeRules.IsNullableValueType(operation.Type));

    /// <summary>
    /// Gets whether an operation is the conversion of a default value that gives the default value of the type of the conversion.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a conversion; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The conversion of default(int) to int? gives 0, not <see langword="null"/>, and an operator method can give any value.
    /// </remarks>
    public static bool IsConvertedDefaultValue(IOperation operation)
        => operation is IConversionOperation { OperatorMethod: null, Type: ITypeSymbol Destination, Operand: IDefaultValueOperation Default } &&
           (Default.Type is not ITypeSymbol { IsValueType: true } Source || TypeRules.IsNullableValueType(Source) || TypeRules.IsSameIgnoringTupleNames(Source, Destination));

    /// <summary>
    /// Gets whether an operation is an operand of a comparison of tuples, or an element, at any depth, of a tuple literal that is such an operand.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such an operand or element; otherwise, <see langword="false"/>.</returns>
    public static bool IsInTupleComparison(IOperation operation)
        => operation.Parent switch
        {
            ITupleBinaryOperation => true,
            ITupleOperation or IConversionOperation { IsImplicit: true } => IsInTupleComparison(operation.Parent),
            _ => false,
        };

    /// <summary>
    /// Gets whether an operation uses the current instance.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation or one of its descendants uses the current instance; otherwise, <see langword="false"/>.</returns>
    public static bool UsesThis(IOperation operation)
        => operation.DescendantsAndSelf().Any(p => p is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance });

    /// <summary>
    /// Gets whether a syntax node is in an <see langword="unchecked"/> expression of the same body.
    /// </summary>
    /// <param name="node">The syntax node.</param>
    /// <returns><see langword="true"/> if the innermost <see langword="checked"/> or <see langword="unchecked"/> expression that contains the node is <see langword="unchecked"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsUnchecked(SyntaxNode node)
    {
        foreach (SyntaxNode Ancestor in node.Ancestors())
        {
            if (Ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax)
                return false;

            if (Ancestor is CheckedExpressionSyntax Checked)
                return Checked.IsKind(SyntaxKind.UncheckedExpression);
        }

        return false;
    }

    /// <summary>
    /// Gets whether a reference to a variable is the target of an assignment, or is passed with <see langword="ref"/> or <see langword="out"/>.
    /// </summary>
    /// <param name="reference">The reference.</param>
    /// <returns><see langword="true"/> if the variable is written; otherwise, <see langword="false"/>.</returns>
    public static bool IsWrittenReference(IOperation reference)
    {
        IOperation Written = reference;

        while (Written.Parent is ITupleOperation Tuple)
            Written = Tuple;

        return Written.Parent switch
        {
            IAssignmentOperation Assignment => Assignment.Target == Written,
            IIncrementOrDecrementOperation => true,
            IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } => true,
            _ => false,
        };
    }

    /// <summary>
    /// Gets whether a pattern declares variables.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns><see langword="true"/> if the pattern declares at least one variable; otherwise, <see langword="false"/>.</returns>
    public static bool HasPatternVariables(IPatternOperation pattern)
        => pattern.DescendantsAndSelf().Any(p => p is IDeclarationPatternOperation { DeclaredSymbol: not null } or IRecursivePatternOperation { DeclaredSymbol: not null });

    /// <summary>
    /// Gets whether a call has <see langword="ref"/> or <see langword="out"/> arguments.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <returns><see langword="true"/> if the call has at least one such argument; otherwise, <see langword="false"/>.</returns>
    public static bool HasReferenceArguments(IInvocationOperation invocation)
        => invocation.Arguments.Any(p => p.Parameter is IParameterSymbol { RefKind: RefKind.Ref or RefKind.Out });

    /// <summary>
    /// Gets whether an operation is a <see langword="stackalloc"/> expression that creates a span.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is a <see langword="stackalloc"/> expression that creates a span; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A stackalloc expression, which C# gives as a writable span. Roslyn has no operation of its own for it.
    /// </remarks>
    public static bool IsStackAlloc(IOperation operation)
        => operation.Kind == OperationKind.None &&
           operation.Syntax is StackAllocArrayCreationExpressionSyntax or ImplicitStackAllocArrayCreationExpressionSyntax &&
           TypeRules.IsWritableSpan(operation.Type);

    /// <summary>
    /// Gets the tuple of the target of a deconstruction.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <exception cref="InvalidOperationException">The target is not a tuple.</exception>
    public static ITupleOperation GetTargetTuple(IOperation target)
        => target switch
        {
            ITupleOperation Tuple => Tuple,
            IDeclarationExpressionOperation { Expression: ITupleOperation Tuple } => Tuple,
            _ => throw new InvalidOperationException($"The deconstruction target {target.Syntax} is not a tuple."),
        };

    // Whether the value of an expression comes from a declaration whose type has no ? annotation.
    private static bool IsDeclaredWithoutAnnotation(IOperation operation)
        => StripImplicitConversion(operation) switch
        {
            IConditionalOperation { WhenFalse: IOperation WhenFalse } Conditional => GetBranchType(Conditional, Conditional.WhenTrue, WhenFalse).NullableAnnotation != NullableAnnotation.Annotated,
            ISwitchExpressionOperation Switch => GetBranchType(Switch, Switch.Arms.Select(p => p.Value)).NullableAnnotation != NullableAnnotation.Annotated,
            _ => GetDeclaredType(StripImplicitConversion(operation)).NullableAnnotation != NullableAnnotation.Annotated,
        };

    private static ITypeSymbol RemoveComputedAnnotation(ITypeSymbol type, ITypeSymbol? declaredType)
        => type is ITypeParameterSymbol { NullableAnnotation: NullableAnnotation.Annotated } && declaredType is ITypeParameterSymbol { NullableAnnotation: not NullableAnnotation.Annotated }
            ? type.WithNullableAnnotation(NullableAnnotation.NotAnnotated)
            : type;

    // The type in the declaration of the member or of the array that gives the value of an expression.
    private static ITypeSymbol? FindDeclaredValueType(IOperation operation)
        => operation switch
        {
            IInvocationOperation Invocation => Invocation.TargetMethod.ReturnType,
            IPropertyReferenceOperation Property => Property.Property.Type,
            IArrayElementReferenceOperation Element => (GetDeclaredType(Element.ArrayReference) as IArrayTypeSymbol)?.ElementType,
            IImplicitIndexerReferenceOperation { IndexerSymbol: IPropertySymbol Indexer } => Indexer.Type,
            IAwaitOperation Await => (GetDeclaredType(Await.Operation) as INamedTypeSymbol)?.TypeArguments.FirstOrDefault(),
            _ => null,
        };
}
