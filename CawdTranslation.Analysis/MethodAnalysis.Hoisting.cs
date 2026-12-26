namespace CSharpV.Cawd.Translation.Analysis;

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Analyzes the bodies and the expressions of methods: whether a method can throw, is a pure method, or reads mutable state, and which parts of an expression are hoisted.
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="externals">The external types.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="catalog">The contracts of the methods declared in the framework.</param>
/// <param name="conditions">The contract conditions.</param>
/// <param name="members">Resolves the members that the code uses.</param>
/// <param name="state">The state of the translation of the body being written.</param>
internal sealed partial class MethodAnalysis(FrameworkDescription framework, SourceCompilations sources, ExternalTypes externals, ExcludedCode excluded, DafnyNames names, CatalogContracts catalog, ContractConditions conditions, MemberResolver members, TranslationState state)
{
    /// <summary>
    /// Gets the first part of an expression that is hoisted.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="isEffectChecked">Whether to find also a part that a function cannot contain: an assignment, an increment, a decrement, or a LINQ call with a lambda that reads mutable state or has an effect.</param>
    /// <returns>The part, or <see langword="null"/> if there is none.</returns>
    /// <remarks>
    /// The first part of an expression that is hoisted, or, if isEffectChecked is true, that a function cannot contain either: an assignment, an increment, a
    /// decrement, or a LINQ call with a lambda that reads mutable state or has an effect, which is a loop in a body.
    /// </remarks>
    public IOperation? FindHoistedPart(IOperation operation, bool isEffectChecked)
        => operation.DescendantsAndSelf().FirstOrDefault(p => IsHoistedCall(p) || IsWidenedArrayArgument(p, out _) || OperationRules.IsCollectionStructureConversion(p) || p is IThrowOperation or ISwitchExpressionOperation ||
                                                              (p is IIsPatternOperation IsPattern && OperationRules.HasPatternVariables(IsPattern.Pattern)) ||
                                                              (isEffectChecked && IsFunctionExcludedPart(p)));

    /// <summary>
    /// Gets whether an expression contains a part that is hoisted: a call, a creation, a throw expression, a <see langword="switch"/> expression, or an <see langword="is"/> expression with pattern variables.
    /// </summary>
    /// <param name="operation">The operation of the expression.</param>
    /// <returns><see langword="true"/> if a part of the expression is hoisted; otherwise, <see langword="false"/>.</returns>
    public bool NeedsHoisting(IOperation operation)
        => FindHoistedPart(operation, isEffectChecked: false) is not null;

    /// <summary>
    /// Gets whether a value is an array whose elements are not nullable, passed to a parameter of a framework function whose elements are.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="destination">The type of the parameter.</param>
    /// <returns><see langword="true"/> if the value is such an argument; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// An array whose elements are not nullable passed to a parameter of a framework function whose elements are, such as a string[] to the string?[] of
    /// string.Join: the function cannot store a null in the array, so the conversion is safe, but Dafny arrays are invariant, and the array is copied into a
    /// temporary, which is hoisted.
    /// </remarks>
    public bool IsWidenedArrayArgument(IOperation value, [NotNullWhen(true)] out IArrayTypeSymbol? destination)
    {
        destination = null;

        if (value.Parent is not IArgumentOperation { Parameter: { RefKind: RefKind.None, Type: IArrayTypeSymbol ParameterType, ContainingSymbol: IMethodSymbol Method } } ||
            value.Type is not IArrayTypeSymbol { ElementType: { IsReferenceType: true, NullableAnnotation: not NullableAnnotation.Annotated } SourceElement } ||
            ParameterType.ElementType is not { NullableAnnotation: NullableAnnotation.Annotated } DestinationElement ||
            !SourceElement.WithNullableAnnotation(NullableAnnotation.Annotated).Equals(DestinationElement, SymbolEqualityComparer.IncludeNullability) ||
            !members.IsFrameworkFunction(Method))
        {
            return false;
        }

        destination = ParameterType;
        return true;
    }

    /// <summary>
    /// Gets whether an operation is a call or a creation that is hoisted, unless it is in a direct position.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is hoisted; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A call or a creation that is hoisted, unless it is in a direct position: not a call of a framework function or of a pure method, or a creation whose
    /// constructor is a framework function, nor a read of a pure getter.
    /// </remarks>
    public bool IsHoistedCall(IOperation operation)
        => operation switch
        {
            IInvocationOperation Invocation => LinqRules.IsLinqMethod(Invocation.TargetMethod)
                ? (LinqRules.IsLinqMaterialization(Invocation) && Invocation.Type?.TypeKind != TypeKind.Struct) || IsStatefulLinqCall(Invocation)
                : !TaskRules.IsTaskMember(Invocation.TargetMethod) && !members.IsFrameworkFunction(Invocation.TargetMethod) && !MemberRules.IsFunctionInvoke(Invocation.TargetMethod) && !MemberRules.IsHasFlag(Invocation.TargetMethod) && !MemberRules.IsEnumIsDefined(Invocation.TargetMethod) && !MemberRules.IsNullableMember(Invocation.TargetMethod) && !MemberRules.IsRecordEqualsCall(Invocation.TargetMethod) && !IsPureMethod(Invocation.TargetMethod),
            IAwaitOperation Await => TaskRules.IsHoistedAwait(Await),
            IDelegateCreationOperation Creation => TypeRules.IsClosureType(Creation.Type),
            IObjectCreationOperation Creation => (Creation.Constructor is not IMethodSymbol Constructor || !members.IsFrameworkFunction(Constructor)) && !MemberRules.IsExternalValueStringCreation(Creation),
            IArrayCreationOperation => true,
            ICollectionExpressionOperation Collection => Collection.Type?.TypeKind != TypeKind.Struct || TypeRules.IsWritableSpan(Collection.Type),
            IWithOperation With => With.Type?.TypeKind != TypeKind.Struct || conditions.HasBypassedPreconditions(With),
            IArrayElementReferenceOperation Element => Element.Indices[0] is IRangeOperation,
            IOperation StackAlloc when OperationRules.IsStackAlloc(StackAlloc) => true,
            IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter } Property => !LoopInvariantRules.IsPositionProperty(Property.Property) && !TaskRules.IsTaskMember(Property.Property) && !MemberRules.IsArrayMember(Property.Property) && !MemberRules.IsNullableMember(Property.Property) && !Property.Property.IsIndexer && !IsPureGetterRead(Getter) && !IsAssignmentTarget(Property),
            _ => false,
        };

    private bool IsFunctionExcludedPart(IOperation operation)
        => operation is IAssignmentOperation or IIncrementOrDecrementOperation ||
           (operation is IInvocationOperation Linq && LinqRules.IsLinqMethod(Linq.TargetMethod) && LinqRules.GetLinqLambdas(Linq).Any(IsStatefulLambda));

    private static bool IsAssignmentTarget(IOperation operation)
        => operation.Parent is IAssignmentOperation Assignment && Assignment.Target == operation;
}
