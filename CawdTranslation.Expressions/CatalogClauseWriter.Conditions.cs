namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Checks that a condition gives a well-formed clause, and writes it, with exact arithmetic (see the Well-Formed Clauses section of the framework specification).
/// </content>
internal sealed partial class CatalogClauseWriter
{
    private static readonly Dictionary<BinaryOperatorKind, string> ComparisonTable = new()
    {
        [BinaryOperatorKind.LessThan] = "<",
        [BinaryOperatorKind.LessThanOrEqual] = "<=",
        [BinaryOperatorKind.GreaterThan] = ">",
        [BinaryOperatorKind.GreaterThanOrEqual] = ">=",
        [BinaryOperatorKind.Equals] = "==",
        [BinaryOperatorKind.NotEquals] = "!=",
    };

    private static readonly Dictionary<BinaryOperatorKind, string> ArithmeticTable = new()
    {
        [BinaryOperatorKind.Add] = "+",
        [BinaryOperatorKind.Subtract] = "-",
        [BinaryOperatorKind.Multiply] = "*",
    };

    private static IEnumerable<IOperation> GetConjuncts(IOperation operation)
        => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } And ? GetConjuncts(And.LeftOperand).Concat(GetConjuncts(And.RightOperand)) : [operation];

    // The constant true, or a test that a value whose type cannot be null is not null.
    private static bool IsAlwaysTrue(IOperation operation)
    {
        IOperation? Tested = operation switch
        {
            IIsPatternOperation { Pattern: INegatedPatternOperation { Pattern: IConstantPatternOperation Constant } } IsNotPattern when OperationRules.IsNullLiteral(Constant.Value) => IsNotPattern.Value,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.NotEquals } Binary when OperationRules.IsNullLiteral(Binary.RightOperand) => Binary.LeftOperand,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.NotEquals } Binary when OperationRules.IsNullLiteral(Binary.LeftOperand) => Binary.RightOperand,
            _ => null,
        };

        return Tested is null ? operation.ConstantValue is { HasValue: true, Value: true } : IsNeverNull(OperationRules.GetDeclaredType(OperationRules.StripImplicitConversion(Tested)));
    }

    // The value of a type parameter without constraint can be null, if its type argument is nullable.
    private static bool IsNeverNull(ITypeSymbol type)
        => type.NullableAnnotation != NullableAnnotation.Annotated && !TypeRules.IsNullableValueType(type) &&
           (type is not ITypeParameterSymbol TypeParameter || TypeParameter.HasNotNullConstraint || TypeParameter.HasValueTypeConstraint || TypeParameter.HasReferenceTypeConstraint);

    // The reason why a condition cannot give a clause, or an empty string.
    private string FindObstacle(IOperation operation, IMethodSymbol method, IMethodSymbol signature, CatalogCondition condition)
    {
        bool IsFunction = analysis.IsExternalGetterAccessor(method);

        foreach (IOperation Part in GetEvaluatedParts(operation))
        {
            string Reason = FindPartObstacle(Part, signature, condition);

            if (Reason.Length == 0 && GetCalledMethod(Part) is IMethodSymbol Called)
                Reason = FindCallObstacle(Called, method, condition, IsFunction);

            if (Reason.Length > 0)
                return Reason;
        }

        return FindStateObstacle(operation, method, IsFunction);
    }

    private string FindStateObstacle(IOperation operation, IMethodSymbol method, bool isFunction)
        => analysis.FindHoistedPart(operation, isEffectChecked: false) is IOperation Hoisted ? $"{Hoisted.Syntax} calls a method" :
           isFunction && MethodAnalysis.IsStateFreeAccessor(method) && analysis.FindStatefulPart(operation, member: null) is IOperation Stateful ? $"{Stateful.Syntax} reads mutable state" :
           string.Empty;

    private static string FindPartObstacle(IOperation part, IMethodSymbol signature, CatalogCondition condition)
        => part switch
        {
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder } => "a division can fail",
            IArrayElementReferenceOperation or IImplicitIndexerReferenceOperation => "an element access can fail",
            IConversionOperation Conversion when IsNarrowing(Conversion) => "a conversion can overflow",
            IParameterReferenceOperation Parameter when IsNullableOnlyInSignature(Parameter.Parameter, signature, condition) => $"the parameter {Parameter.Parameter.Name} can be null in the method that it overrides or implements",
            _ => string.Empty,
        };

    // Functions whose clauses call each other don't terminate for Dafny, so a function only calls framework functions, and itself in a postcondition.
    private string FindCallObstacle(IMethodSymbol called, IMethodSymbol method, CatalogCondition condition, bool isFunction)
        => framework.HasPrecondition(called.OriginalDefinition) ? $"{called.ToDisplayString()} has a precondition" :
           isFunction && analysis.IsExternalGetterAccessor(called) && !(condition.IsPostcondition && called.OriginalDefinition.Equals(method, SymbolEqualityComparer.Default)) ? $"{called.ToDisplayString()} is another function" :
           string.Empty;

    private static IMethodSymbol? GetCalledMethod(IOperation operation)
        => operation switch
        {
            IInvocationOperation Invocation => Invocation.TargetMethod,
            IPropertyReferenceOperation Property => Property.Property.GetMethod,
            IObjectCreationOperation Creation => Creation.Constructor,
            IBinaryOperation Binary => Binary.OperatorMethod,
            IUnaryOperation Unary => Unary.OperatorMethod,
            IConversionOperation Conversion => Conversion.OperatorMethod,
            _ => null,
        };

    // The parts of an expression, except those of a constant.
    private static IEnumerable<IOperation> GetEvaluatedParts(IOperation operation)
        => operation.ConstantValue.HasValue ? [] : operation.ChildOperations.SelectMany(GetEvaluatedParts).Prepend(operation);

    // A parameter keeps the C# type of the member that states the condition, while the declaration can have a type that allows null.
    private static bool IsNullableOnlyInSignature(IParameterSymbol parameter, IMethodSymbol signature, CatalogCondition condition)
        => condition.Member.Parameters.FirstOrDefault(p => p.Name == parameter.Name) is { Type.IsReferenceType: true, NullableAnnotation: not NullableAnnotation.Annotated } Source &&
           signature.Parameters[Source.Ordinal].NullableAnnotation == NullableAnnotation.Annotated;

    // An explicit conversion that C# would also apply implicitly, as (long)a for an int, keeps the value.
    private static bool IsNarrowing(IConversionOperation conversion)
        => !conversion.IsImplicit && !conversion.Conversion.IsImplicit && conversion.OperatorMethod is null && conversion.Type is ITypeSymbol Type && TypeRules.IsIntegerType(Type);

    // The operators on bool are written here, so that a comparison of exact results is found wherever it is.
    private void WriteBoolean(DafnyWriter writer, IOperation operation)
    {
        if (operation.ConstantValue.HasValue)
        {
            valueWriter.WriteValue(writer, operation);
        }
        else if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr } Logical)
        {
            writer.Write("(", Counterpart.Approximate);
            WriteBoolean(writer, Logical.LeftOperand);
            writer.WriteText(Logical.OperatorKind == BinaryOperatorKind.ConditionalAnd ? " && " : " || ", Counterpart.Approximate);
            WriteBoolean(writer, Logical.RightOperand);
            writer.Write(")", Counterpart.Approximate);
        }
        else if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null } Not)
        {
            writer.WriteText("!(", Counterpart.Approximate);
            WriteBoolean(writer, Not.Operand);
            writer.Write(")", Counterpart.Approximate);
        }
        else if (operation is IBinaryOperation { OperatorMethod: null, IsLifted: false } Comparison && GetEvaluatedParts(operation).Any(IsArithmetic) && ComparisonTable.TryGetValue(Comparison.OperatorKind, out string? Operator))
        {
            WriteExact(writer, Comparison.LeftOperand);
            writer.WriteText($" {Operator} ", Counterpart.Approximate);
            WriteExact(writer, Comparison.RightOperand);
        }
        else
        {
            WriteInexact(writer, operation);
        }
    }

    // An implicit conversion between integer types keeps the value.
    private static IOperation StripValueConversions(IOperation operation)
        => operation is IConversionOperation { IsImplicit: true, OperatorMethod: null, ConstantValue.HasValue: false } Conversion ? StripValueConversions(Conversion.Operand) : operation;

    // The value of an integer expression as a Dafny int.
    private void WriteExact(DafnyWriter writer, IOperation operation)
    {
        IOperation Operation = StripValueConversions(operation);

        if (Operation.Type is not ITypeSymbol Type || !TypeRules.IsNumericSource(Type))
            throw CreateInexactException(operation);

        if (Operation.ConstantValue.HasValue || !IsArithmetic(Operation))
        {
            writer.Write("(", Counterpart.Approximate);
            WriteInexact(writer, Operation);
            writer.WriteText(" as int)", Counterpart.Approximate);
        }
        else if (Operation is IBinaryOperation Binary)
        {
            writer.Write("(", Counterpart.Approximate);
            WriteExact(writer, Binary.LeftOperand);
            writer.WriteText($" {ArithmeticTable[Binary.OperatorKind]} ", Counterpart.Approximate);
            WriteExact(writer, Binary.RightOperand);
            writer.Write(")", Counterpart.Approximate);
        }
        else if (Operation is IUnaryOperation Unary)
        {
            writer.WriteText("(-", Counterpart.Approximate);
            WriteExact(writer, Unary.Operand);
            writer.Write(")", Counterpart.Approximate);
        }
    }

    private void WriteInexact(DafnyWriter writer, IOperation operation)
    {
        if (GetEvaluatedParts(operation).Any(IsArithmetic))
            throw CreateInexactException(operation);

        valueWriter.WriteValue(writer, operation);
    }

    private static UnsupportedException CreateInexactException(IOperation operation)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The arithmetic of {operation.Syntax} can overflow.", Location.None);

    private static bool IsArithmetic(IOperation operation)
        => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply, OperatorMethod: null, Type: ITypeSymbol BinaryType }
            ? TypeRules.IsIntegerType(BinaryType) || TypeRules.IsDecimalType(BinaryType)
            : operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Minus, OperatorMethod: null, Type: ITypeSymbol UnaryType } && TypeRules.IsIntegerType(UnaryType);
}
