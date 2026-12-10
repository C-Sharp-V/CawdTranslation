namespace CSharpV.Cawd.Translation;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the expressions of nullable value types, with the Nullable datatype of the framework (see the Nullable Value Types section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string HasValueName = "HasValue";
    private const string GetValueOrDefaultName = "GetValueOrDefault";

    private static bool IsNullableValueType(ITypeSymbol? type)
        => type?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    private static ITypeSymbol GetNullableUnderlyingType(ITypeSymbol type)
        => ((INamedTypeSymbol)type).TypeArguments[0];

    private static bool IsNullableMember(ISymbol member)
        => member.ContainingType?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    private static bool IsNullLiteral(IOperation operation)
        => operation.ConstantValue.HasValue && operation.ConstantValue.Value is null;

    // HasValue(<<value>>), for an implicit conversion from the underlying type.
    private void WriteHasValue(DafnyWriter writer, IOperation operand, Counterpart counterpart)
    {
        writer.WriteText("HasValue(", counterpart);
        WriteValue(writer, operand);
        writer.Write(")", counterpart);
    }

    // <<x>>.HasValue? and <<x>>.Value.
    private void WriteNullableProperty(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        Counterpart NameCounterpart = GetCallNameCounterpart(property.Syntax);

        WriteValue(writer, property.Instance ?? throw new InvalidOperationException($"The property {property.Syntax} has no receiver."));
        writer.WriteText(property.Property.Name == HasValueName ? ".HasValue?" : ".Value", NameCounterpart);
    }

    // (if <<x>>.HasValue? then <<x>>.Value else <<default>>), or with the argument of GetValueOrDefault(<<y>>).
    private void WriteGetValueOrDefault(DafnyWriter writer, IInvocationOperation invocation)
    {
        Counterpart NameCounterpart = GetCallNameCounterpart(invocation.Syntax);
        IOperation Instance = invocation.Instance ?? throw new InvalidOperationException($"The call {invocation.Syntax} has no receiver.");
        DafnyWriter Value = new();

        if (invocation.TargetMethod.Name != GetValueOrDefaultName)
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {invocation.TargetMethod.ToDisplayString()} has no source, and is not declared in the CAWD framework.", invocation.Syntax.GetLocation(), invocation.TargetMethod);

        WriteValue(Value, Instance);
        writer.WriteText("(if ", NameCounterpart);
        writer.Append(Value);
        writer.WriteText(".HasValue? then ", NameCounterpart);
        writer.Append(Value);
        writer.WriteText(".Value else ", NameCounterpart);

        if (invocation.Arguments.Length > 0)
            WriteValue(writer, invocation.Arguments[0].Value);
        else
            WriteDefaultValue(writer, GetNullableUnderlyingType(GetDeclaredType(Instance)), invocation);

        writer.Write(")", NameCounterpart);
    }

    // <<x>>.NoValue? for x == null, and <<x>>.HasValue? for x != null.
    private bool TryWriteNullableNullComparison(DafnyWriter writer, IBinaryOperation binary)
    {
        IOperation Left = binary.LeftOperand;
        IOperation Right = binary.RightOperand;
        IOperation? Value = IsNullLiteral(Right) && IsNullableValueType(Left.Type) ? Left :
                            IsNullLiteral(Left) && IsNullableValueType(Right.Type) ? Right :
                            null;

        if (Value is null)
            return false;

        WriteValue(writer, Value);
        writer.WriteText(binary.OperatorKind == BinaryOperatorKind.Equals ? ".NoValue?" : ".HasValue?", GetOperatorCounterpart(binary));
        return true;
    }

    // The operators lifted to nullable value types: the operation on the values if both operands have one, and NoValue otherwise.
    private void WriteLiftedBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        Counterpart OperatorCounterpart = GetOperatorCounterpart(binary);
        Location BinaryLocation = binary.Syntax.GetLocation();
        ITypeSymbol OperandType = GetNullableUnderlyingType(binary.LeftOperand.Type ?? throw new InvalidOperationException($"The operand of {binary.Syntax} has no type."));
        DafnyWriter Left = new();
        DafnyWriter Right = new();

        if (IsFloatType(OperandType))
            throw UnsupportedException.Create(UnsupportedCode.FloatingPoint, $"The operator of {binary.Syntax} on a nullable floating-point type is not supported.", BinaryLocation);

        if (OperandType.SpecialType == SpecialType.System_Boolean && binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or)
            throw UnsupportedException.Create(UnsupportedCode.LiftedBooleanLogic, $"The operator of {binary.Syntax} on bool? is not supported.", BinaryLocation);

        WriteValue(Left, binary.LeftOperand);
        WriteValue(Right, binary.RightOperand);

        if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals)
        {
            if (binary.OperatorKind == BinaryOperatorKind.NotEquals)
                writer.Write("!", OperatorCounterpart);

            WriteEquality(writer, binary.LeftOperand.Type, p => p.Append(Left), p => p.Append(Right), OperatorCounterpart, BinaryLocation);
            return;
        }

        Action<DafnyWriter> Operation = GetLiftedOperation(binary, OperandType, Left, Right, OperatorCounterpart);
        bool IsComparison = ComparisonOperatorTable.ContainsKey(binary.OperatorKind);

        writer.WriteText(IsComparison ? "(" : "(if ", OperatorCounterpart);
        writer.Append(Left);
        writer.WriteText(".HasValue? && ", OperatorCounterpart);
        writer.Append(Right);
        writer.WriteText(IsComparison ? ".HasValue? && " : ".HasValue? then HasValue(", OperatorCounterpart);
        Operation(writer);
        writer.WriteText(IsComparison ? ")" : ") else NoValue)", OperatorCounterpart);
    }

    // (if <<x>>.HasValue? then HasValue(<<operator>><<x>>.Value) else NoValue)
    private void WriteLiftedUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        Counterpart OperatorCounterpart = GetOperatorCounterpart(unary);
        ITypeSymbol OperandType = GetNullableUnderlyingType(unary.Operand.Type ?? throw new InvalidOperationException($"The operand of {unary.Syntax} has no type."));
        DafnyWriter Value = new();

        WriteValue(Value, unary.Operand);

        Action<DafnyWriter> Operation = GetLiftedOperation(unary, OperandType, Value, OperatorCounterpart);

        writer.WriteText("(if ", OperatorCounterpart);
        writer.Append(Value);
        writer.WriteText(".HasValue? then HasValue(", OperatorCounterpart);
        Operation(writer);
        writer.WriteText(") else NoValue)", OperatorCounterpart);
    }

    // (if <<x>>.HasValue? then <<x>>.Value else <<y>>), or <<x>> rather than <<x>>.Value if the result is nullable, hoisted if y contains a hoisted part.
    private void WriteNullableCoalesce(DafnyWriter writer, ICoalesceOperation coalesce, Counterpart counterpart)
    {
        bool IsNullableResult = IsNullableValueType(coalesce.Type) || (IsExternalValueType(coalesce.Type) && IsNullableExternalValue(coalesce.WhenNull));
        DafnyWriter Left = new();

        WriteValue(Left, coalesce.Value);

        DafnyWriter Taken = new();
        Taken.Append(Left);

        if (!IsNullableResult)
            Taken.WriteText(".Value", counterpart);

        if (IsHoistedOperand(coalesce.WhenNull))
        {
            BodyContext Context = GetCurrentBody(coalesce);
            DafnyWriter Main = Context.Writer;
            ITypeSymbol Type = coalesce.Type ?? throw new InvalidOperationException($"The expression {coalesce.Syntax} has no type.");
            string Temporary = Context.CreateTemporary();

            WriteTemporary(Context, Temporary, p => WriteType(p, Type, counterpart, coalesce.Syntax.GetLocation()), value: null, counterpart);
            Main.WriteText("if ", counterpart);
            Main.Append(Left);
            Main.WriteText(".HasValue?", counterpart);
            Main.WriteLine();
            WriteInBlock(Main, counterpart, () =>
            {
                Main.WriteText($"{Temporary} := ", counterpart);
                Main.Append(Taken);
                Main.Write(";", counterpart);
                Main.WriteLine();
            });
            Main.Write("else", counterpart);
            Main.WriteLine();
            WriteHoistedAssignmentBlock(Main, Temporary, coalesce.WhenNull, counterpart);
            writer.Write(Temporary, counterpart);
            return;
        }

        writer.WriteText("(if ", counterpart);
        writer.Append(Left);
        writer.WriteText(".HasValue? then ", counterpart);
        writer.Append(Taken);
        writer.WriteText(" else ", counterpart);
        WriteValue(writer, coalesce.WhenNull);
        writer.Write(")", counterpart);
    }

    // <<x>>.Value, for a cast from a nullable value type to its underlying type.
    private void WriteNullableCast(DafnyWriter writer, IConversionOperation conversion)
    {
        Counterpart CastCounterpart = conversion.Syntax is CastExpressionSyntax Cast ? Counterpart.Of(Cast.Type) : Counterpart.Of(conversion.Syntax);

        WriteValue(writer, conversion.Operand);
        writer.WriteText(".Value", CastCounterpart);
    }
}
