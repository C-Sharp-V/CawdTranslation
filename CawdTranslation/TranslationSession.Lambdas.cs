namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates lambdas converted to <c>Func</c> types to Dafny lambdas, and invocations of <c>Func</c> values to function applications (see the Lambda Expression,
/// Function Types and Invocation sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private static bool IsFuncType(ITypeSymbol? type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Delegate } Named && AttributeRules.GetFullName(Named.OriginalDefinition).StartsWith(FuncPrefix, StringComparison.Ordinal);

    private static bool IsFunctionInvoke(IMethodSymbol method)
        => method.MethodKind == MethodKind.DelegateInvoke && IsFuncType(method.ContainingType);

    // A lambda converted to a Func type. A method group, an anonymous method and a conversion to another delegate type are not supported.
    private void WriteDelegateCreation(DafnyWriter writer, IDelegateCreationOperation creation)
    {
        if (IsClosureType(creation.Type))
        {
            WriteClosureCreation(writer, creation);
            return;
        }

        Location CreationLocation = creation.Syntax.GetLocation();

        if (creation.Target is IMethodReferenceOperation Reference && IsFunctionMethodGroup(creation, Reference))
        {
            WriteMethodGroupLambda(writer, creation, Reference);
            return;
        }

        if (creation.Target is IMethodReferenceOperation)
            throw UnsupportedException.Create(UnsupportedCode.MethodGroupConversion, $"The method {creation.Target.Syntax} is converted to {creation.Type?.ToDisplayString()}: only lambdas, and the method groups of framework functions and pure methods that read no mutable state, are converted to delegates.", CreationLocation);

        if (creation.Target is not IAnonymousFunctionOperation { Syntax: LambdaExpressionSyntax } Lambda)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The conversion of {creation.Target.Syntax} to {creation.Type?.ToDisplayString()} is not supported: only lambdas are converted to delegates.", CreationLocation);

        if (!IsFuncType(creation.Type))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The lambda {Lambda.Syntax} is converted to {creation.Type?.ToDisplayString()}, which is not a Func type.", CreationLocation);

        WriteLambda(writer, Lambda, (LambdaExpressionSyntax)Lambda.Syntax);
    }

    // The method group of a framework function that reads no mutable state, not generic, converted to a Func type, whose receiver can be captured by a lambda:
    // it is equivalent to the lambda that calls the function with the parameters of the Func type.
    private bool IsFunctionMethodGroup(IDelegateCreationOperation creation, IMethodReferenceOperation reference)
        => IsFuncType(creation.Type) &&
           !reference.Method.IsGenericMethod &&
           IsStateFreeCall(reference.Method) &&
           (reference.Instance is null || FindStatefulPart(reference.Instance, GetSemanticModel(creation.Syntax.SyntaxTree).GetEnclosingSymbol(creation.Syntax.SpanStart)) is null);

    // ((i_1: <<type1>>, ..., i_N: <<typeN>>) => <<receiver>>.<<#name>>(i_1, ..., i_N)), where the types are those of the parameters of the Func type.
    private void WriteMethodGroupLambda(DafnyWriter writer, IDelegateCreationOperation creation, IMethodReferenceOperation reference)
    {
        Counterpart GroupCounterpart = Counterpart.Of(reference.Syntax);
        Location GroupLocation = reference.Syntax.GetLocation();
        IMethodSymbol Invoke = (creation.Type as INamedTypeSymbol)?.DelegateInvokeMethod ?? throw new InvalidOperationException($"The type {creation.Type} has no Invoke method.");
        List<string> NameList = [.. Invoke.Parameters.Select(_ => CreateBoundVariable())];

        writer.WriteText("((", GroupCounterpart);

        for (int i = 0; i < NameList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", GroupCounterpart);

            writer.WriteText($"{NameList[i]}: ", GroupCounterpart);
            WriteType(writer, Invoke.Parameters[i].Type, GroupCounterpart, GroupLocation);
        }

        writer.WriteText(") => ", GroupCounterpart);

        if (reference.Instance is null)
            WriteStaticPrefix(writer, reference.Method.ContainingType, GroupCounterpart, GroupLocation);
        else
            WriteReceiver(writer, reference.Instance, reference.Method.ContainingType, GroupCounterpart, out _);

        writer.Write(GetFrameworkMemberName(reference.Method), GroupCounterpart);
        writer.WriteText($"({string.Join(", ", NameList)}))", GroupCounterpart);
    }

    // ((<<#parameter1>>: <<type1>>, ..., <<#parameterN>>: <<typeN>>) => <<expression>>)
    private void WriteLambda(DafnyWriter writer, IAnonymousFunctionOperation lambda, LambdaExpressionSyntax syntax)
    {
        Counterpart ArrowCounterpart = Counterpart.Of(syntax.ArrowToken);

        CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], lambda.Symbol);
        CheckAttributes(lambda.Symbol, AttributeTarget.Other);

        foreach (IParameterSymbol Parameter in lambda.Symbol.Parameters)
            CheckLambdaParameter(Parameter);

        IOperation Expression = GetLambdaExpression(lambda);
        CheckComputedExpression(Expression, lambda);

        (Counterpart Open, Counterpart Close) = syntax is ParenthesizedLambdaExpressionSyntax Parenthesized
            ? (Counterpart.Of(Parenthesized.ParameterList.OpenParenToken), Counterpart.Of(Parenthesized.ParameterList.CloseParenToken))
            : (Counterpart.Of(((SimpleLambdaExpressionSyntax)syntax).Parameter.Identifier), Counterpart.Of(((SimpleLambdaExpressionSyntax)syntax).Parameter.Identifier));

        writer.Write("(", ArrowCounterpart);
        writer.Write("(", Open);

        for (int i = 0; i < lambda.Symbol.Parameters.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", Open);

            IParameterSymbol Parameter = lambda.Symbol.Parameters[i];
            WriteParameter(writer, Parameter, Parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as ParameterSyntax, Parameter.Type);
        }

        writer.Write(")", Close);
        writer.WriteSpace();
        writer.Write("=>", ArrowCounterpart);
        writer.WriteSpace();

        // A stateful LINQ call cannot be hoisted out of a Dafny lambda.
        PureLambdaDepth++;

        try
        {
            WriteLambdaExpression(writer, Expression);
        }
        finally
        {
            PureLambdaDepth--;
        }

        writer.Write(")", ArrowCounterpart);
    }

    private static void CheckLambdaParameter(IParameterSymbol parameter)
    {
        CheckAttributes(parameter, AttributeTarget.Parameter);

        if (parameter.RefKind != RefKind.None || parameter.ScopedKind != ScopedKind.None || parameter.IsParams || parameter.HasExplicitDefaultValue || parameter.IsDiscard)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The parameter {parameter.Name} of a lambda has a modifier or a default value, or is a discard.", GetLocation(parameter));
    }

    // The body of a lambda is an expression, or a block that contains only a return statement with a value.
    private static IOperation GetLambdaExpression(IAnonymousFunctionOperation lambda)
        => lambda.Body.Operations is [IReturnOperation { ReturnedValue: IOperation Value }]
            ? Value
            : throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The body of the lambda {lambda.Syntax} is not an expression or a block with only a return statement.", lambda.Syntax.GetLocation());

    // Nothing is hoisted from a lambda: the reads of the expression stay in place, even if the statement that contains the lambda hoists reads.
    private void WriteLambdaExpression(DafnyWriter writer, IOperation expression)
    {
        if (CurrentBody is not BodyContext Context)
        {
            WriteValue(writer, expression);
            return;
        }

        bool WasHoistingReads = Context.IsHoistingReads;
        Context.IsHoistingReads = false;

        try
        {
            WriteValue(writer, expression);
        }
        finally
        {
            Context.IsHoistingReads = WasHoistingReads;
        }
    }

    // The computed expression of a lambda reads no mutable state and has no effect. A nested lambda is checked when it is written.
    private void CheckComputedExpression(IOperation operation, IAnonymousFunctionOperation lambda)
    {
        if (FindStatefulPart(operation, GetContainingMember(lambda.Symbol)) is not IOperation Part)
            return;

        if (Part is IThrowOperation)
            throw UnsupportedException.Create(UnsupportedCode.ThrowExpressionPosition, $"The lambda {lambda.Syntax} contains the throw expression {Part.Syntax}.", Part.Syntax.GetLocation());

        if (Part is ILocalReferenceOperation Local)
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} captures the variable {Local.Local.Name}, which is not initialized in its declaration, or is assigned.", Part.Syntax.GetLocation());

        if (GetImpureCallMessage(Part, isStateFreeRequired: true) is string Message)
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} {Message}.", Part.Syntax.GetLocation());

        throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The lambda {lambda.Syntax} contains {Part.Syntax}, which reads mutable state, has an effect, or is not supported in a lambda.", Part.Syntax.GetLocation());
    }

    /// <summary>
    /// Gets the first part of a computed expression that reads mutable state, has an effect, or is not supported in a lambda.
    /// </summary>
    /// <param name="operation">The expression.</param>
    /// <param name="member">The member whose local variables can be read if they never change, or <see langword="null"/> if no local variable can be read.</param>
    /// <returns>The part, or <see langword="null"/> if the expression reads no mutable state.</returns>
    private IOperation? FindStatefulPart(IOperation operation, ISymbol? member)
    {
        if (operation.ConstantValue.HasValue)
            return null;

        switch (operation)
        {
            // The elements placeholder stands for the elements given to a collection builder, which are checked as the next children of the collection.
            case IParameterReferenceOperation or IInstanceReferenceOperation or IDelegateCreationOperation or ITypeOfOperation or ICollectionExpressionElementsPlaceholderOperation:
                return null;
            case ILocalReferenceOperation Local:
                return member is not null && IsUnchangedLocal(member, Local.Local) ? null : operation;
            case IFieldReferenceOperation Field when Field.Field.IsReadOnly || Field.Field.IsConst || IsTupleElement(Field.Field):
            case IPropertyReferenceOperation Property when IsStateFreeProperty(Property.Property):
            case IInvocationOperation Invocation when IsFunctionInvoke(Invocation.TargetMethod) || IsStateFreeCall(Invocation.TargetMethod):
            case IInvocationOperation Linq when IsLinqMethod(Linq.TargetMethod) && IsStateFreeLinqCall(Linq):
            case ICollectionExpressionOperation { Type.TypeKind: TypeKind.Struct }:
            case ISpreadOperation Spread when IsStateFreeLinqSource(Spread.Operand):
            case IBinaryOperation Binary when IsStateFreeOperator(Binary):
            case IUnaryOperation Unary when IsStateFreeOperatorMethod(Unary.OperatorMethod):
            case IConversionOperation Conversion when IsStateFreeOperatorMethod(Conversion.OperatorMethod):
            case IImplicitIndexerReferenceOperation Implicit when IsStateFreeRange(Implicit):
            case IRangeOperation:
            case IConversionOperation { Type.Name: nameof(Index), Type.ContainingNamespace.Name: nameof(System), Operand.Type.SpecialType: SpecialType.System_Int32 }:
            case IConditionalOperation or ICoalesceOperation or IArgumentOperation:
            case IObjectCreationOperation Creation when IsExternalValueType(Creation.Type) && (IsExternalValueStringCreation(Creation) || (Creation.Constructor is IMethodSymbol Constructor && IsStateFreeCall(Constructor))):
                break;
            default:
                return operation;
        }

        foreach (IOperation Child in operation.ChildOperations.Where(p => !IsIgnoredComparerArgument(p)))
        {
            if (FindStatefulPart(Child, member) is IOperation Part)
                return Part;
        }

        return null;
    }

    // An index from the end or a range on a string, which calls the framework functions get_Length, and get_Chars or Substring, or on a span, which calls
    // get_Length, and get_Item or Slice. get_Item reads the elements of a span, so only a range on a span reads no mutable state.
    private bool IsStateFreeRange(IImplicitIndexerReferenceOperation implicitIndexer)
        => (implicitIndexer.Instance.Type?.SpecialType == SpecialType.System_String || IsSpan(implicitIndexer.Instance.Type)) &&
           implicitIndexer.LengthSymbol is IPropertySymbol Length &&
           IsStateFreeProperty(Length) &&
           implicitIndexer.IndexerSymbol switch
           {
               IMethodSymbol Substring => IsStateFreeCall(Substring),
               IPropertySymbol Indexer => IsStateFreeProperty(Indexer),
               _ => false,
           };

    // The length of an array, the members of a nullable value type, and a property whose get accessor is a state-free pure getter.
    private bool IsStateFreeProperty(IPropertySymbol property)
        => (IsArrayMember(property) && property.Name == LengthName) ||
           IsNullableMember(property) ||
           (property.GetMethod is IMethodSymbol Getter && IsStateFreeGetter(Getter));

    // A framework function that reads no mutable state, a bitwise test of a flag, or a member of a nullable value type.
    private bool IsStateFreeCall(IMethodSymbol method)
        => IsHasFlag(method) || IsEnumIsDefined(method) || IsNullableMember(method) || (IsFrameworkFunction(method) && framework.IsFunction(method.OriginalDefinition, out bool ReadsNoState) && ReadsNoState) || IsStateFreePureMethod(method);

    /// <summary>
    /// Gets whether a get accessor is a state-free pure getter: its own root method, neither virtual, an override nor abstract, and either the get accessor of an
    /// auto-property, or of the property of a positional parameter of a record, that has no set accessor other than an init accessor, or a getter whose expression
    /// and contract conditions read no mutable state. A getter whose expression reads itself, directly or indirectly, is not state-free. The get accessor of a framework type is
    /// state-free if it is a framework function that reads no mutable state.
    /// </summary>
    /// <param name="getter">The get accessor.</param>
    /// <returns><see langword="true"/> if the getter is state-free; otherwise, <see langword="false"/>.</returns>
    private bool IsStateFreeGetter(IMethodSymbol getter)
    {
        IMethodSymbol Resolved = ResolveMember(getter, Location.None).OriginalDefinition;

        if (Resolved.DeclaringSyntaxReferences.IsEmpty)
            return IsStateFreeExternalGetter(Resolved) || (framework.IsFunction(Resolved, out bool ReadsNoState) && ReadsNoState);

        bool IsOwnRoot = GetRootMethod(Resolved).Equals(Resolved, SymbolEqualityComparer.Default);

        if (!IsOwnRoot || Resolved.IsVirtual || Resolved.IsAbstract || Resolved.IsOverride || Resolved.ContainingType.TypeKind == TypeKind.Interface || !IsPureEligible(Resolved))
            return false;

        if (GetPureGetterExpression(Resolved) is not IOperation Expression)
            return Resolved.AssociatedSymbol is IPropertySymbol { SetMethod: null or { IsInitOnly: true } };

        if (!StateFreeGetterInProgressSet.Add(Resolved))
            return false;

        try
        {
            return FindStatefulPart(Expression, member: null) is null && FindStatefulContractPart(Resolved) is null;
        }
        finally
        {
            _ = StateFreeGetterInProgressSet.Remove(Resolved);
        }
    }

    // A LINQ chain or query whose sources read no mutable state: chains, and framework collections whose Elements function reads no mutable state. The sequence
    // of an array reads its elements, which can change, and a materialization to an array or a class is a creation.
    private bool IsStateFreeLinqCall(IInvocationOperation invocation)
    {
        bool HasSecondSource = invocation.TargetMethod.Name is "Concat" or "SequenceEqual";

        return (!MaterializationNames.Contains(invocation.TargetMethod.Name) || invocation.Type?.TypeKind == TypeKind.Struct) &&
               IsStateFreeLinqSource(GetRequiredLinqArgument(invocation, 0)) &&
               (!HasSecondSource || IsStateFreeLinqSource(GetRequiredLinqArgument(invocation, 1)));
    }

    private bool IsStateFreeLinqSource(IOperation source)
    {
        IOperation Source = StripImplicitConversion(source);

        return IsLinqChain(Source) ||
               IsSequenceParameterReference(Source) ||
               (GetDeclaredType(Source) is INamedTypeSymbol Named && framework.TryGetType(Named.OriginalDefinition, out ManifestType? DeclaredType) && DeclaredType.ElementsReadsNoState);
    }

    // A built-in operator, or the operator of a framework type that the framework declares as a framework function that reads no mutable state.
    private bool IsStateFreeOperatorMethod(IMethodSymbol? method)
        => method is null || (IsFrameworkOperator(method) && framework.IsFunction(method.OriginalDefinition, out bool ReadsNoState) && ReadsNoState);

    // String concatenation and comparison need a framework function that reads no mutable state, and == and != on records and structures a state-free
    // equality function.
    private bool IsStateFreeOperator(IBinaryOperation binary)
    {
        ITypeSymbol? Type = binary.OperatorMethod?.Parameters[0].Type ?? StripReferenceConversion(binary.LeftOperand).Type ?? StripReferenceConversion(binary.RightOperand).Type;
        bool IsEquality = binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals;

        if (Type is INamedTypeSymbol { SpecialType: SpecialType.System_String } StringType)
        {
            string FunctionName = !IsEquality
                ? ConcatName
                : binary.OperatorKind == BinaryOperatorKind.Equals ? EqualityOperatorName : InequalityOperatorName;

            return FindStringFunction(StringType, FunctionName) is IMethodSymbol Function && framework.IsFunction(Function, out bool ReadsNoState) && ReadsNoState;
        }

        return IsEquality && Type is not null ? IsStateFreeEquality(Type) : IsStateFreeOperatorMethod(binary.OperatorMethod);
    }

    // <<function>>(<<arguments>>), for f(x) and f.Invoke(x) on a Func value. An invocation has no effect, and is translated in place.
    private void WriteFunctionInvocation(DafnyWriter writer, IInvocationOperation invocation)
    {
        IOperation Function = invocation.Instance ?? throw new InvalidOperationException($"The invocation {invocation.Syntax} has no function.");
        Counterpart ArgumentCounterpart = invocation.Syntax is InvocationExpressionSyntax Syntax ? Counterpart.Of(Syntax.ArgumentList) : Counterpart.Of(invocation.Syntax);

        WriteValue(writer, Function);
        WriteArguments(writer, invocation.Arguments, ArgumentCounterpart);
    }
}
