namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates <c>mpq_t</c> and <c>mpz_t</c>, the exact rational and integer types of MpfrDotNet, to the newtypes <c>rational</c> and <c>integer</c> of the
/// framework, and their nullable forms to <c>Nullable&lt;rational&gt;</c> and <c>Nullable&lt;integer&gt;</c> (see the Exact Rationals section of the
/// specification).
/// </content>
internal sealed partial class TranslationSession
{
    // C# has no conversion between mpq_t and mpq_t?, but their Dafny types differ: a value is converted to the form where it is stored, passed or dereferenced,
    // HasValue(<<value>>) where null is allowed, and <<value>>.Value elsewhere, whose precondition Dafny proves, where C# would throw NullReferenceException.
    private bool TryWriteExternalValueForm(DafnyWriter writer, IOperation operation)
    {
        if (!TypeRules.IsExternalValueType(operation.Type) || GetExpectedExternalNullability(operation) is not bool IsNullableExpected || NullableWriter.IsNullableExternalValue(operation) == IsNullableExpected)
            return false;

        Counterpart ValueCounterpart = Counterpart.Of(operation.Syntax);

        if (IsNullableExpected)
        {
            writer.WriteText("HasValue(", ValueCounterpart);
            WriteOperationValue(writer, operation);
            writer.Write(")", ValueCounterpart);
        }
        else
        {
            WriteOperationValue(writer, operation);
            writer.WriteText(".Value", ValueCounterpart);
        }

        return true;
    }

    // Whether the place of a value of mpq_t or mpz_t allows null: true for a variable, a parameter, a field, a property or a return value that can be null, false
    // for one that cannot and for the receiver of a member, or null if the place doesn't constrain the form of the value.
    private static bool? GetExpectedExternalNullability(IOperation operation)
        => operation.Parent switch
        {
            IInvocationOperation Invocation when Invocation.Instance == operation => false,
            IPropertyReferenceOperation Property when Property.Instance == operation => false,
            IBinaryOperation { OperatorMethod: IMethodSymbol Method } Binary => TypeRules.CanBeNull(Method.Parameters[Binary.LeftOperand == operation ? 0 : 1].Type),
            IUnaryOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.Parameters[0].Type),
            IConversionOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.Parameters[0].Type),
            ICompoundAssignmentOperation { OperatorMethod: IMethodSymbol Method } Compound when Compound.Value == operation => TypeRules.CanBeNull(Method.Parameters[1].Type),
            IConditionalOperation Conditional when Conditional.Condition != operation => NullableWriter.IsNullableExternalValue(Conditional),
            _ => OperationRules.GetTargetType(operation) is ITypeSymbol Target && TypeRules.IsExternalValueType(Target) ? TypeRules.CanBeNull(Target) : null,
        };
}
