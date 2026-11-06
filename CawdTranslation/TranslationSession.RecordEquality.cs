namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the Equals method that a record or a readonly record structure declares, whose expression replaces the comparison of the fields in its equality
/// function (see the Record Equality section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string EqualityContractName = "EqualityContract";

    // The value that replaces this while the expression of the Equals method of a record is written in its equality function.
    private string? ThisReplacement;

    // The Equals(<<record>>) method declared by a record, or null.
    private static IMethodSymbol? GetDeclaredEquals(INamedTypeSymbol type)
        => type.GetMembers(nameof(Equals)).OfType<IMethodSymbol>().FirstOrDefault(p => !p.IsImplicitlyDeclared && p.Parameters.Length == 1 && p.Parameters[0].Type.Equals(type, SymbolEqualityComparer.Default));

    // The Equals(<<record>>) and GetHashCode() methods declared by a record are not translated as methods: the first replaces the comparison of the fields, and the
    // second is accepted and not translated.
    private static bool IsRecordEqualityMember(INamedTypeSymbol type, IMethodSymbol method)
        => type.IsRecord && (method.Equals(GetDeclaredEquals(type), SymbolEqualityComparer.Default) || (method.Name == nameof(GetHashCode) && method.Parameters.IsEmpty));

    /// <summary>
    /// Gets the operands of the equality of the Equals method declared by a record: the operands of <c>&amp;&amp;</c> that follow the test of the parameter against
    /// <see langword="null"/>, or all of them for a structure. Each operand must read no mutable state.
    /// </summary>
    /// <param name="type">The record or the structure.</param>
    /// <param name="method">The Equals method.</param>
    /// <returns>The operands.</returns>
    /// <exception cref="UnsupportedException">The method doesn't have one of the supported forms, or its equality reads mutable state.</exception>
    private List<IOperation> GetCustomEquality(INamedTypeSymbol type, IMethodSymbol method)
    {
        Location MethodLocation = GetLocation(method);
        IParameterSymbol Other = method.Parameters[0];
        List<IOperation> OperandList = [];

        if (GetPureGetterExpression(method) is IOperation Expression)
            CollectConditionalAnd(Expression, OperandList);

        bool IsStructure = type.TypeKind == TypeKind.Struct;

        if (OperandList.Count == 0 || (!IsStructure && (OperandList.Count < 2 || !IsNotNullTest(OperandList[0], Other))))
            throw UnsupportedException.Create(UnsupportedCode.RecordCustomEquality, $"The Equals method of {type.ToDisplayString()} doesn't have the form {Other.Name} is not null && <<equality>>.", MethodLocation);

        List<IOperation> EqualityList = [.. OperandList.Skip(IsStructure ? 0 : 1)];

        foreach (IOperation Operand in EqualityList.Where(p => !IsEqualityContractComparison(p)))
            if (FindStatefulPart(Operand, member: null) is IOperation Part)
                throw UnsupportedException.Create(UnsupportedCode.RecordCustomEquality, $"The Equals method of {type.ToDisplayString()} contains {Part.Syntax}, which reads mutable state, has an effect, or is not supported in a lambda.", Part.Syntax.GetLocation());

        return EqualityList;
    }

    private static void CollectConditionalAnd(IOperation operation, List<IOperation> operandList)
    {
        if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } And)
        {
            CollectConditionalAnd(And.LeftOperand, operandList);
            CollectConditionalAnd(And.RightOperand, operandList);
        }
        else
        {
            operandList.Add(operation);
        }
    }

    // <<other>> is not null, or <<other>> != null.
    private static bool IsNotNullTest(IOperation operation, IParameterSymbol other)
        => operation switch
        {
            IIsPatternOperation { Value: IParameterReferenceOperation Value, Pattern: INegatedPatternOperation { Pattern: IConstantPatternOperation Constant } } =>
                Value.Parameter.Equals(other, SymbolEqualityComparer.Default) && IsNullLiteral(Constant.Value),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.NotEquals } Binary =>
                StripImplicitConversion(Binary.LeftOperand) is IParameterReferenceOperation Value && Value.Parameter.Equals(other, SymbolEqualityComparer.Default) && IsNullLiteral(StripImplicitConversion(Binary.RightOperand)),
            _ => false,
        };

    // EqualityContract == <<other>>.EqualityContract, always true since a record cannot derive from another record.
    private static bool IsEqualityContractComparison(IOperation operation)
        => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary &&
           StripImplicitConversion(Binary.LeftOperand) is IPropertyReferenceOperation { Property.Name: EqualityContractName } &&
           StripImplicitConversion(Binary.RightOperand) is IPropertyReferenceOperation { Property.Name: EqualityContractName };

    // The operands of the equality, separated by &&, where this is the left parameter of the function and the parameter of Equals is the right one.
    private void WriteCustomEquality(DafnyWriter writer, IMethodSymbol method, List<IOperation> equalityList, string left, string right, Counterpart counterpart)
    {
        DafnyWriter Right = new();

        Right.WriteText(right, counterpart);
        ParameterSubstitutionTable[method.Parameters[0]] = Right;
        ThisReplacement = left;

        try
        {
            for (int i = 0; i < equalityList.Count; i++)
            {
                if (i > 0)
                    writer.WriteText(" && ", counterpart);

                if (IsEqualityContractComparison(equalityList[i]))
                    writer.Write("true", Counterpart.Of(equalityList[i].Syntax));
                else
                    WriteValue(writer, equalityList[i]);
            }
        }
        finally
        {
            ThisReplacement = null;
            _ = ParameterSubstitutionTable.Remove(method.Parameters[0]);
        }
    }
}
