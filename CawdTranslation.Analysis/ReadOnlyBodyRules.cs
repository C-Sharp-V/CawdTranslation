namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the first part of the body of a method that can change a collection that the method didn't create (see the Read-Only Methods section of the specification). Every operation that is not known to be harmless is such a part.
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="userCode">Decides whether a member of .NET runs the code of the compilations.</param>
/// <param name="method">The method.</param>
/// <param name="partList">The body of the method.</param>
/// <param name="isAssigningFields">Whether the method can assign fields.</param>
/// <param name="findCalleeCause">Finds the reason why a method called with a sequence parameter is not read-only.</param>
internal sealed class ReadOnlyBodyRules(FrameworkDescription framework,
                                        SourceCompilations sources,
                                        ExcludedCode excluded,
                                        MemberResolver members,
                                        MethodAnalysis analysis,
                                        UserCodeRules userCode,
                                        IMethodSymbol method,
                                        List<IOperation> partList,
                                        bool isAssigningFields,
                                        Func<IOperation, string?> findCalleeCause)
{
    private readonly HashSet<INamedTypeSymbol> CreatedTypeSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Finds the first part of the body that is not known to be harmless.
    /// </summary>
    /// <returns>What the part does, such as <c>calls Log(item)</c>, or <see langword="null"/> if there is none.</returns>
    public string? FindCause()
        => method.MethodKind == MethodKind.Constructor ? FindConstructorCause() ?? FindFirstCause(partList) :
           partList.Count == 0 ? "has no body" :
           FindFirstCause(partList);

    private string? FindFirstCause(IEnumerable<IOperation> operations)
        => operations.Select(FindCause).FirstOrDefault(p => p is not null);

    // A local function that is neither called nor converted to a delegate, which are causes, doesn't run.
    private string? FindCause(IOperation operation)
        => operation is ILocalFunctionOperation or INameOfOperation ? null : FindOwnCause(operation) ?? FindFirstCause(operation.ChildOperations);

    private string? FindOwnCause(IOperation operation)
        => operation switch
        {
            IInvocationOperation Invocation => FindCallCause(Invocation),
            IObjectCreationOperation Creation => FindCreationCause(Creation),
            IPropertyReferenceOperation Property => FindReadCause(Property),
            IAssignmentOperation Assignment => FindAssignmentCause(Assignment),
            IIncrementOrDecrementOperation Increment => FindTargetCause(Increment.Target) ?? FindOperatorCause(Increment, Increment.OperatorMethod),
            IBinaryOperation Binary => FindOperatorCause(Binary, Binary.OperatorMethod) ?? FindTextCause(Binary, Binary.LeftOperand, Binary.RightOperand),
            IUnaryOperation Unary => FindOperatorCause(Unary, Unary.OperatorMethod),
            IConversionOperation Conversion => FindOperatorCause(Conversion, Conversion.OperatorMethod),
            IInterpolationOperation Interpolation => FindTextCause(Interpolation, Interpolation.Expression),
            IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } Argument => FindTargetCause(Argument.Value),
            IForEachLoopOperation Loop => FindLoopCause(Loop),
            _ => FindOtherCause(operation),
        };

    private string? FindOtherCause(IOperation operation)
        => operation switch
        {
            IMethodReferenceOperation Reference => analysis.IsPureMethod(Reference.Method) || members.IsFrameworkFunction(Reference.Method) ? null : $"uses the method {Reference.Syntax}",
            IWithOperation With => With.Type is INamedTypeSymbol { IsRecord: true, DeclaringSyntaxReferences.IsEmpty: false } Record && !excluded.IsExcludedType(Record.OriginalDefinition) ? null : Describe("creates", With),
            IVariableDeclaratorOperation { Symbol.IsRef: true } or IReturnOperation { Kind: not OperationKind.Return } => Describe("contains", operation),
            IRecursivePatternOperation { DeconstructSymbol: IMethodSymbol { IsImplicitlyDeclared: false } } => Describe("calls the Deconstruct method in", operation),
            IImplicitIndexerReferenceOperation Indexer => Indexer.Instance.Type is IArrayTypeSymbol || IsRuntimeType(Indexer.Instance.Type) ? null : Describe("reads", Indexer),
            _ => IsStatement(operation) || IsExpression(operation) ? null : Describe("contains", operation),
        };

    private static bool IsStatement(IOperation operation)
        => operation is IMethodBodyBaseOperation or IBlockOperation or IExpressionStatementOperation or IVariableDeclarationGroupOperation or IVariableDeclarationOperation or IVariableDeclaratorOperation or
                        ISymbolInitializerOperation or IConditionalOperation or ILoopOperation or IBranchOperation or ILabeledOperation or IEmptyOperation or IReturnOperation or IThrowOperation or
                        ISwitchOperation or ISwitchCaseOperation or ICaseClauseOperation or ITryOperation or ICatchClauseOperation;

    private static bool IsExpression(IOperation operation)
        => operation is ILiteralOperation or IDefaultValueOperation or ITypeOfOperation or ISizeOfOperation or ILocalReferenceOperation or IParameterReferenceOperation or IFieldReferenceOperation or
                        IInstanceReferenceOperation or IArrayElementReferenceOperation or IArrayCreationOperation or IArrayInitializerOperation or ICollectionExpressionOperation or ISpreadOperation or
                        ICollectionExpressionElementsPlaceholderOperation or IObjectOrCollectionInitializerOperation or IMemberInitializerOperation or IAnonymousFunctionOperation or IDelegateCreationOperation or
                        IArgumentOperation or IDeclarationExpressionOperation or IDiscardOperation or IOmittedArgumentOperation || IsOperator(operation);

    private static bool IsOperator(IOperation operation)
        => operation is IParenthesizedOperation or ICoalesceOperation or IConditionalAccessOperation or IConditionalAccessInstanceOperation or IIsTypeOperation or IIsPatternOperation or IPatternOperation or
                        IPropertySubpatternOperation or ISwitchExpressionOperation or ISwitchExpressionArmOperation or ITupleOperation or ITupleBinaryOperation or IInterpolatedStringOperation or
                        IInterpolatedStringTextOperation or IRangeOperation;

    // The first line only, since the part can be a statement.
    private static string Describe(string verb, IOperation operation)
        => $"{verb} {operation.Syntax.ToString().Split('\r', '\n')[0]}";

    // A constructor is called by : base() or : this().
    private string? FindCallCause(IInvocationOperation invocation)
        => invocation.TargetMethod.MethodKind == MethodKind.Constructor ? FindCreatedTypeCause(invocation.TargetMethod) :
           IsHarmlessMethod(invocation.TargetMethod) ? null :
           analysis.IsPureMethod(invocation.TargetMethod) ? findCalleeCause(invocation) :
           FindRuntimeCallCause(invocation);

    private string? FindRuntimeCallCause(IInvocationOperation invocation)
    {
        IMethodSymbol Called = invocation.TargetMethod;
        bool IsLinq = LinqRules.IsLinqMethod(Called) || LinqRules.IsFrozenCreation(Called);
        bool IsReading = IsLinq || members.IsFrameworkFunction(Called);

        return !IsRuntimeMember(Called) || !(IsReading || (!Called.IsStatic && IsCreatedCollection(invocation.Instance))) || !invocation.Arguments.All(p => IsHarmlessArgument(p, IsReading))
            ? Describe("calls", invocation)
            : FindUserCodeCause(invocation, Called, invocation.Instance, invocation.Arguments);
    }

    // The methods that have their own translation, and only read their arguments.
    private static bool IsHarmlessMethod(IMethodSymbol called)
        => MemberRules.IsHasFlag(called) || MemberRules.IsEnumIsDefined(called) || MemberRules.IsRecordEqualsCall(called) || MemberRules.IsDebugAssert(called) ||
           GuardRules.IsArgumentGuard(called) || LoopInvariantRules.IsInvariantMethod(called) || (MemberRules.IsNullableMember(called) && called.Name == "GetValueOrDefault");

    private string? FindUserCodeCause(IOperation operation, IMethodSymbol member, IOperation? receiver, IEnumerable<IArgumentOperation> arguments)
        => userCode.FindCalledType(member, receiver, arguments) is ITypeSymbol Type ? $"calls {operation.Syntax}, which can run a method of {Type.ToDisplayString()} such as Equals" : null;

    // A comparer or a delegate is code, unless it is written in the method, where it is examined. An array given to a method that is not a function can change.
    private bool IsHarmlessArgument(IArgumentOperation argument, bool isReading)
    {
        IOperation Value = OperationRules.StripImplicitConversion(argument.Value);
        ITypeSymbol? Parameter = argument.Parameter?.OriginalDefinition.Type;

        return Value.ConstantValue.HasValue || argument.ArgumentKind == ArgumentKind.DefaultValue || argument.Parameter?.RefKind is RefKind.Ref or RefKind.Out || (Parameter is not null && IsHarmlessValue(Value, Parameter, isReading));
    }

    private bool IsHarmlessValue(IOperation value, ITypeSymbol parameter, bool isReading)
        => parameter switch
        {
            { TypeKind: TypeKind.Delegate } => value is IDelegateCreationOperation,
            { Name: "IComparer" or "IEqualityComparer" } => value is IPropertyReferenceOperation { Property: IPropertySymbol Comparer } && IsStringComparer(Comparer),
            { TypeKind: TypeKind.Interface } => IsRuntimeCollection(value),
            _ => isReading || (parameter is not IArrayTypeSymbol && !TypeRules.IsWritableSpan(parameter)) || value is IArrayCreationOperation || IsCreatedCollection(value),
        };

    private bool IsStringComparer(IPropertySymbol property)
        => property is { IsStatic: true, ContainingType.Name: nameof(StringComparer) } && IsRuntimeType(property.ContainingType);

    // A source whose enumerator is that of .NET.
    private bool IsRuntimeCollection(IOperation value)
    {
        IOperation Source = analysis.StripSequenceNullCheck(value);

        return LinqRules.IsLinqChain(Source) || analysis.IsSequenceParameterReference(Source) || Source is ICollectionExpressionOperation || Source.Type is IArrayTypeSymbol || IsRuntimeType(Source.Type);
    }

    private string? FindCreationCause(IObjectCreationOperation creation)
        => creation.Constructor is not IMethodSymbol Constructor ? Describe("creates", creation) :
           !IsRuntimeMember(Constructor) ? members.IsFrameworkFunction(Constructor) ? null : FindCreatedTypeCause(Constructor) :
           creation.Arguments.All(p => IsHarmlessArgument(p, isReading: true)) ? FindUserCodeCause(creation, Constructor, receiver: null, creation.Arguments) :
           Describe("creates", creation);

    private string? FindReadCause(IPropertyReferenceOperation property)
    {
        IPropertySymbol Property = property.Property;

        // The target of an assignment is not read, and is examined with the assignment.
        bool IsHarmless = (property.Parent is ISimpleAssignmentOperation Assignment && Assignment.Target == property) || MemberRules.IsArrayMember(Property) || MemberRules.IsNullableMember(Property) || LoopInvariantRules.IsPositionProperty(Property) || IsStringComparer(Property);

        return IsHarmless ? null :
               Property.GetMethod is not IMethodSymbol Getter ? Describe("reads", property) :
               IsRuntimeMember(Getter) ? (members.IsFrameworkFunction(Getter) || IsCreatedCollection(property.Instance) ? FindUserCodeCause(property, Getter, property.Instance, property.Arguments) : Describe("reads", property)) :
               analysis.IsPureGetterRead(Getter) ? findCalleeCause(property) :
               Describe("reads", property);
    }

    // The operators of .NET only read their operands, and those that C# declares for a record are translated to functions.
    private string? FindOperatorCause(IOperation operation, IMethodSymbol? operatorMethod)
        => operatorMethod is null || operatorMethod.IsImplicitlyDeclared || IsRuntimeMember(operatorMethod) || members.IsFrameworkFunction(operatorMethod) ? null : Describe("uses the operator of", operation);

    // The conversion of a value to a string in a concatenation or an interpolated string.
    private string? FindTextCause(IOperation operation, params IEnumerable<IOperation> values)
    {
        if (operation is not (IInterpolationOperation or IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } or ICompoundAssignmentOperation { Type.SpecialType: SpecialType.System_String }))
            return null;

        foreach (IOperation Value in values)
            if (OperationRules.StripReferenceConversion(Value).Type is ITypeSymbol Type && !userCode.IsKnownType(Type))
                return $"calls the ToString method of {Type.ToDisplayString()} in {operation.Syntax}";

        return null;
    }

    private string? FindAssignmentCause(IAssignmentOperation assignment)
        => FindTargetCause(assignment.Target) ??
           assignment switch
           {
               ICompoundAssignmentOperation Compound => FindOperatorCause(Compound, Compound.OperatorMethod) ?? FindTextCause(Compound, Compound.Value),
               IDeconstructionAssignmentOperation { Syntax: AssignmentExpressionSyntax Syntax } Deconstruction => HasDeclaredMethod(sources.GetSemanticModel(Syntax.SyntaxTree).GetDeconstructionInfo(Syntax)) ? Describe("calls the Deconstruct method in", Deconstruction) : null,
               _ => null,
           };

    private bool HasDeclaredMethod(DeconstructionInfo deconstruction)
        => (deconstruction.Method is IMethodSymbol { IsImplicitlyDeclared: false } Method && !IsRuntimeMember(Method)) || deconstruction.Nested.Any(HasDeclaredMethod);

    private string? FindLoopCause(IForEachLoopOperation loop)
    {
        if (loop.IsAsynchronous || !IsRuntimeCollection(loop.Collection) || loop.Syntax is not CommonForEachStatementSyntax Syntax)
            return Describe("enumerates", loop.Collection);

        SemanticModel Model = sources.GetSemanticModel(Syntax.SyntaxTree);
        bool IsCallingMethod = Model.GetForEachStatementInfo(Syntax).ElementConversion.IsUserDefined || (Syntax is ForEachVariableStatementSyntax Variables && HasDeclaredMethod(Model.GetDeconstructionInfo(Variables)));

        return IsCallingMethod || loop.Locals.Any(p => p.IsRef) ? Describe("converts the elements of", loop.Collection) : null;
    }

    private string? FindTargetCause(IOperation target)
        => IsHarmlessTarget(target) ? null : $"changes {target.Syntax}";

    // A target that is not an element of an array or of a collection, unless the method created it.
    private bool IsHarmlessTarget(IOperation target)
        => target switch
        {
            ILocalReferenceOperation { Local.IsRef: false } or IParameterReferenceOperation or IDiscardOperation or IInstanceReferenceOperation => true,
            IDeclarationExpressionOperation Declaration => IsHarmlessTarget(Declaration.Expression),
            ITupleOperation Tuple => Tuple.Elements.All(IsHarmlessTarget),
            IConversionOperation { IsImplicit: true } Conversion => IsHarmlessTarget(Conversion.Operand),
            IArrayElementReferenceOperation Element => IsCreatedCollection(Element.ArrayReference),
            IFieldReferenceOperation Field => IsHarmlessMemberTarget(Field.Instance, Field.Field.ContainingType),
            IPropertyReferenceOperation Property => IsHarmlessPropertyTarget(Property),
            _ => false,
        };

    // The value of a structure is that of the variable that contains it. Fields of a new object cannot belong to the collection.
    private bool IsHarmlessMemberTarget(IOperation? instance, INamedTypeSymbol type)
        => type.IsValueType && instance is not null
            ? IsHarmlessTarget(instance)
            : isAssigningFields || instance is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ImplicitReceiver } || (method.MethodKind == MethodKind.Constructor && instance is IInstanceReferenceOperation);

    private bool IsHarmlessPropertyTarget(IPropertyReferenceOperation property)
    {
        IPropertySymbol Property = property.Property.OriginalDefinition;

        if (Property.DeclaringSyntaxReferences.IsEmpty)
            return IsRuntimeType(Property.ContainingType) && IsCreatedCollection(property.Instance) && property.Property.SetMethod is IMethodSymbol Setter && userCode.FindCalledType(Setter, property.Instance, property.Arguments) is null;

        bool IsAutoProperty = Property.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).Any(p => p is ParameterSyntax || (p is PropertyDeclarationSyntax Syntax && DeclarationRules.IsAutoProperty(Syntax)));

        return IsAutoProperty && !Property.IsVirtual && !Property.IsOverride && !Property.IsAbstract && !excluded.IsExcludedMember(Property) && IsHarmlessMemberTarget(property.Instance, Property.ContainingType);
    }

    // The object of a collection or object initializer, or a local variable that contains only collections created by the method.
    private bool IsCreatedCollection(IOperation? value)
        => value switch
        {
            IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ImplicitReceiver } Receiver => GetInitializer(Receiver)?.Parent is IObjectCreationOperation Creation && IsRuntimeType(Creation.Type),
            ILocalReferenceOperation { Local: { IsRef: false } Local } => HasCreatedValues(Local),
            _ => false,
        };

    private static IObjectOrCollectionInitializerOperation? GetInitializer(IOperation receiver)
    {
        for (IOperation? Current = receiver.Parent; Current is not null; Current = Current.Parent)
            if (Current is IObjectOrCollectionInitializerOperation Initializer)
                return Initializer;

        return null;
    }

    private bool HasCreatedValues(ILocalSymbol local)
        => local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is VariableDeclaratorSyntax Declarator &&
           (Declarator.Initializer is null || IsCreation(sources.GetOperation<IOperation>(Declarator.Initializer.Value))) &&
           partList.SelectMany(p => p.DescendantsAndSelf())
                   .OfType<ILocalReferenceOperation>()
                   .Where(p => p.Local.Equals(local, SymbolEqualityComparer.Default) && OperationRules.IsWrittenReference(p))
                   .All(p => p.Parent is ISimpleAssignmentOperation Assignment && Assignment.Target == p && IsCreation(Assignment.Value));

    // The creation of an array or of a collection that contains its elements. A wrapper, such as Collection<T>, can be a view of a list.
    private static bool IsCreation(IOperation value)
    {
        IOperation Value = OperationRules.StripImplicitConversion(value);

        return Value is IArrayCreationOperation ||
               (Value is ICollectionExpressionOperation or IObjectCreationOperation && Value.Type is ITypeSymbol Type && TypeRules.IsContainer(Type)) ||
               (Value is IInvocationOperation Invocation && LinqRules.IsLinqMaterialization(Invocation)) ||
               OperationRules.IsNullLiteral(Value);
    }

    // The initializers that run before the body of a constructor, and the constructor of the base class. : base() and : this() are calls in the body.
    private string? FindConstructorCause()
        => method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() switch
        {
            ConstructorDeclarationSyntax { Initializer: ConstructorInitializerSyntax Initializer } => Initializer.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword) ? null : FindInitializerCause(method.ContainingType),
            ConstructorDeclarationSyntax => FindInitializerCause(method.ContainingType) ?? FindImplicitBaseCause(method.ContainingType),
            _ => FindCreatedTypeCause(method),
        };

    // The creation of an object whose constructor has no code: an implicit or a primary constructor, whose initializers are examined.
    private string? FindCreatedTypeCause(IMethodSymbol constructor)
    {
        INamedTypeSymbol Type = constructor.ContainingType;

        if (Type.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType || IsRuntimeType(Type))
            return null;

        INamedTypeSymbol Definition = sources.ToSourceType(Type.OriginalDefinition);

        if (Definition.DeclaringSyntaxReferences.IsEmpty || excluded.IsExcludedType(Definition))
            return $"calls the constructor of {Type.Name}, whose code is not known";

        if (constructor.OriginalDefinition.DeclaringSyntaxReferences.Any(p => p.GetSyntax() is ConstructorDeclarationSyntax))
            return $"calls the constructor of {Type.Name}, which has code";

        if (IsKeepingSequence(Definition))
            return $"calls the constructor of {Type.Name}, which keeps a sequence parameter";

        if (!CreatedTypeSet.Add(Definition))
            return null;

        try
        {
            return FindInitializerCause(Definition) ?? FindPrimaryBaseCause(Definition);
        }
        finally
        {
            _ = CreatedTypeSet.Remove(Definition);
        }
    }

    // Whether a primary constructor has a sequence parameter that other members, or a property of a record, can read later.
    private bool IsKeepingSequence(INamedTypeSymbol type)
        => DeclarationRules.GetInstanceFields(type).Any(p => p.Member is IParameterSymbol Parameter ? analysis.IsSequenceParameter(Parameter) : p.Member.DeclaringSyntaxReferences.Any(q => q.GetSyntax() is ParameterSyntax) && p.Type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);

    private string? FindInitializerCause(INamedTypeSymbol type)
        => FindFirstCause(DeclarationRules.GetInstanceFields(type).Select(p => p.Initializer).OfType<EqualsValueClauseSyntax>().Select(p => sources.GetOperation<IOperation>(p.Value)));

    private string? FindPrimaryBaseCause(INamedTypeSymbol type)
    {
        if (DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type).Select(p => p.BaseList?.Types.FirstOrDefault()).OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault() is not PrimaryConstructorBaseTypeSyntax Base)
            return FindImplicitBaseCause(type);

        SemanticModel Model = sources.GetSemanticModel(Base.SyntaxTree);

        return FindFirstCause(Base.ArgumentList.Arguments.Select(p => sources.GetOperation<IOperation>(p.Expression))) ??
               (Model.GetSymbolInfo(Base).Symbol is IMethodSymbol Constructor ? FindCreatedTypeCause(Constructor) : "calls the constructor of a base class");
    }

    private string? FindImplicitBaseCause(INamedTypeSymbol type)
        => type.BaseType?.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty) is IMethodSymbol Constructor ? FindCreatedTypeCause(Constructor) : null;

    private bool IsRuntimeMember(IMethodSymbol member)
        => IsRuntimeType(member.ContainingType);

    private bool IsRuntimeType(ITypeSymbol? type)
        => type is INamedTypeSymbol { DeclaringSyntaxReferences.IsEmpty: true, ContainingAssembly.Name: string AssemblyName } && framework.IsRuntimeAssembly(AssemblyName);
}
