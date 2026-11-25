namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates casts, the <see langword="as"/> operator, the bitwise and shift operators, and the operators on enums (see the Cast Expression, As Operator,
/// Bitwise and Shift Operators, Checked and Unchecked Expressions, Enums and Bitwise Operators on Enums sections of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string FlagsAttributeName = "System.FlagsAttribute";
    private const string EnumName = "System.Enum";

    private static bool IsCastType(ITypeSymbol type)
        => IsIntegerType(type) || type.SpecialType == SpecialType.System_Char || type.TypeKind == TypeKind.Enum;

    private static bool IsFlagsEnum(ITypeSymbol type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Enum } Enum && Enum.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == FlagsAttributeName);

    // The Dafny name of an integer type or char, such as int32, used in the names of the functions of the framework.
    private string GetNumericName(ITypeSymbol type)
        => TryGetSpecialTypeName(type, Location.None, out string? Name) ? Name : throw new InvalidOperationException($"The type {type.ToDisplayString()} is not an integer type.");

    private static ITypeSymbol GetUnderlyingType(ITypeSymbol enumType)
        => ((INamedTypeSymbol)enumType).EnumUnderlyingType ?? throw new InvalidOperationException($"The enum {enumType.ToDisplayString()} has no underlying type.");

    // A cast is in an unchecked expression if the innermost checked or unchecked expression that contains it, outside of lambdas, is unchecked.
    private static bool IsUnchecked(SyntaxNode node)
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

    // (<<expression>> as <<type>>), between integer types, char and enums, or Wrap_<<t>>(<<expression>> as int) in an unchecked expression.
    private void WriteCast(DafnyWriter writer, IConversionOperation conversion)
    {
        ITypeSymbol? Source = conversion.Operand.Type;
        ITypeSymbol? Destination = conversion.Type;
        Counterpart WholeCounterpart = Counterpart.Of(conversion.Syntax);
        Counterpart TypeCounterpart = conversion.Syntax is CastExpressionSyntax Cast ? Counterpart.Of(Cast.Type) : WholeCounterpart;
        Location CastLocation = conversion.Syntax.GetLocation();

        if (Source is not null && Destination is not null && IsNullableOf(Source, Destination))
        {
            WriteNullableCast(writer, conversion);
            return;
        }

        if (Source is not null && Destination is not null && TryWriteFloatCast(writer, conversion, Source, Destination))
            return;

        if (Source is null || Destination is null || !IsCastType(Source) || !IsCastType(Destination))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCast, $"The cast {conversion.Syntax} is not between integer types, char and enums.", CastLocation);

        if (IsUnchecked(conversion.Syntax))
        {
            bool IsEnum = Destination.TypeKind == TypeKind.Enum;
            string Target = GetNumericName(IsEnum ? GetUnderlyingType(Destination) : Destination);

            if (IsEnum)
                writer.Write("(", WholeCounterpart);

            writer.WriteText($"Wrap_{Target}(", WholeCounterpart);
            WriteValue(writer, conversion.Operand);
            writer.WriteText(" as int)", WholeCounterpart);

            if (IsEnum)
            {
                writer.WriteText(" as ", WholeCounterpart);
                WriteType(writer, Destination, TypeCounterpart, CastLocation);
                writer.Write(")", WholeCounterpart);
            }

            return;
        }

        if (HasSameDafnyType(Source, Destination))
        {
            WriteValue(writer, conversion.Operand);
            return;
        }

        writer.Write("(", WholeCounterpart);
        WriteValue(writer, conversion.Operand);
        writer.WriteText(" as ", TypeCounterpart);
        WriteType(writer, Destination, TypeCounterpart, CastLocation);
        writer.Write(")", WholeCounterpart);
    }

    // Two types have the same Dafny type if they are the same type, or integer types or char translated to the same name, such as int and nint.
    private bool HasSameDafnyType(ITypeSymbol source, ITypeSymbol destination)
        => source.Equals(destination, SymbolEqualityComparer.Default) ||
           (TryGetSpecialTypeName(source, Location.None, out string? SourceName) && TryGetSpecialTypeName(destination, Location.None, out string? DestinationName) && SourceName == DestinationName);

    // <<expression>> for a type it converts to, and (if <<expression>> != null && <<expression>> is <<type>> then <<expression>> as <<type>> else null) for a derived type.
    private void WriteAs(DafnyWriter writer, IConversionOperation conversion)
    {
        ITypeSymbol Source = GetDeclaredType(conversion.Operand);
        Counterpart AsCounterpart = conversion.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(conversion.Syntax);
        Location AsLocation = conversion.Syntax.GetLocation();

        if (conversion.Type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Destination || Source.TypeKind is not (TypeKind.Class or TypeKind.Interface))
            throw UnsupportedException.Create(UnsupportedCode.AsOperator, $"The as operator in {conversion.Syntax} is not between classes or interfaces.", AsLocation);

        if (IsSameOrBase(Destination, Source))
        {
            CheckFollowedBase(Destination, Source, $"The as operator in {conversion.Syntax}", AsLocation);
            WriteValue(writer, conversion.Operand);
            return;
        }

        if (!IsSameOrBase(Source, Destination))
            throw UnsupportedException.Create(UnsupportedCode.AsOperator, $"The types of the as operator in {conversion.Syntax} are not related.", AsLocation);

        CheckFollowedBase(Source, Destination, $"The as operator in {conversion.Syntax}", AsLocation);

        DafnyWriter Value = new();
        WriteValue(Value, conversion.Operand);

        writer.WriteText("(if ", AsCounterpart);

        if (CanBeNull(Source))
        {
            writer.Append(Value);
            writer.WriteText(" != null && ", AsCounterpart);
        }

        writer.Append(Value);
        writer.WriteText(" is ", AsCounterpart);
        WriteNonNullTypeName(writer, Destination, AsCounterpart, AsLocation);
        writer.WriteText(" then ", AsCounterpart);
        WriteConvertedValue(writer, Value, Destination, AsCounterpart, AsLocation);
        writer.WriteText(" else null)", AsCounterpart);
    }

    // The bitwise and shift operators on integer types and the operators on enums. Returns false for another operator.
    private bool TryWriteBitwiseOrEnum(DafnyWriter writer, IBinaryOperation binary)
    {
        ITypeSymbol? Left = binary.LeftOperand.Type;
        ITypeSymbol? Right = binary.RightOperand.Type;
        Counterpart OperatorCounterpart = GetOperatorCounterpart(binary);
        string? Function = GetBitwiseFunction(binary.OperatorKind);

        if (Left is null || Right is null)
            return false;

        if (Function is not null && IsIntegerType(Left))
        {
            writer.WriteText($"{Function}_{GetNumericName(binary.Type ?? Left)}(", OperatorCounterpart);
            WriteValue(writer, binary.LeftOperand);
            writer.WriteText(", ", OperatorCounterpart);
            WriteValue(writer, binary.RightOperand);
            writer.Write(")", OperatorCounterpart);
            return true;
        }

        if (Left.TypeKind != TypeKind.Enum && Right.TypeKind != TypeKind.Enum)
            return false;

        if (Function is not null && binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
        {
            if (!IsFlagsEnum(Left))
                throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"The operator of {binary.Syntax} is applied to the enum {Left.ToDisplayString()}, which doesn't have the Flags attribute.", binary.Syntax.GetLocation());

            WriteEnumBitwise(writer, Function, Left, p => WriteValue(p, binary.LeftOperand), p => WriteValue(p, binary.RightOperand), OperatorCounterpart);
            return true;
        }

        if (binary.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract))
            return false;

        WriteEnumArithmetic(writer, binary, Left, Right, OperatorCounterpart);
        return true;
    }

    private static string? GetBitwiseFunction(BinaryOperatorKind kind)
        => kind == BinaryOperatorKind.And ? "BitAnd"
            : kind == BinaryOperatorKind.Or ? "BitOr"
            : kind == BinaryOperatorKind.ExclusiveOr ? "BitXor"
            : kind == BinaryOperatorKind.LeftShift ? "ShiftLeft"
            : kind == BinaryOperatorKind.RightShift ? "ShiftRight"
            : kind == BinaryOperatorKind.UnsignedRightShift ? "UnsignedShiftRight"
            : null;

    // (BitAnd_<<u>>(<<x>> as <<u>>, <<y>> as <<u>>) as <<#enum>>), or BitNot_<<u>> with one operand.
    private void WriteEnumBitwise(DafnyWriter writer, string function, ITypeSymbol enumType, Action<DafnyWriter> left, Action<DafnyWriter>? right, Counterpart counterpart)
    {
        string Underlying = GetNumericName(GetUnderlyingType(enumType));

        writer.WriteText($"({function}_{Underlying}(", counterpart);
        left(writer);
        writer.WriteText($" as {Underlying}", counterpart);

        if (right is not null)
        {
            writer.WriteText(", ", counterpart);
            right(writer);
            writer.WriteText($" as {Underlying}", counterpart);
        }

        writer.WriteText(") as ", counterpart);
        WriteType(writer, enumType, counterpart, Location.None);
        writer.Write(")", counterpart);
    }

    // (<<x>> + (<<y>> as <<#enum>>)) for an enum and its underlying type, and ((<<x>> - <<y>>) as <<underlyingType>>) for two operands of the enum type.
    private void WriteEnumArithmetic(DafnyWriter writer, IBinaryOperation binary, ITypeSymbol left, ITypeSymbol right, Counterpart counterpart)
    {
        Counterpart WholeCounterpart = Counterpart.Of(binary.Syntax);
        string Operator = binary.OperatorKind == BinaryOperatorKind.Add ? "+" : "-";

        if (left.TypeKind == TypeKind.Enum && right.TypeKind == TypeKind.Enum)
        {
            writer.Write("(", WholeCounterpart);
            WriteBinaryOperation(writer, binary, p => WriteValue(p, binary.LeftOperand), Operator, p => WriteValue(p, binary.RightOperand));
            writer.WriteText(" as ", counterpart);
            WriteType(writer, GetUnderlyingType(left), counterpart, Location.None);
            writer.Write(")", WholeCounterpart);
            return;
        }

        ITypeSymbol EnumType = left.TypeKind == TypeKind.Enum ? left : right;

        WriteBinaryOperation(writer, binary, p => WriteAsEnum(p, binary.LeftOperand, EnumType, counterpart), Operator, p => WriteAsEnum(p, binary.RightOperand, EnumType, counterpart));
    }

    // An operand of the underlying type is converted to the enum, since Dafny requires both operands of an operator to have the same type.
    private void WriteAsEnum(DafnyWriter writer, IOperation operand, ITypeSymbol enumType, Counterpart counterpart)
    {
        if (operand.Type?.TypeKind == TypeKind.Enum || operand.ConstantValue.HasValue)
        {
            WriteValue(writer, operand);
            return;
        }

        writer.Write("(", counterpart);
        WriteValue(writer, operand);
        writer.WriteText(" as ", counterpart);
        WriteType(writer, enumType, counterpart, Location.None);
        writer.Write(")", counterpart);
    }

    // BitNot_<<t>>(<<x>>) on an integer type, and (BitNot_<<u>>(<<x>> as <<u>>) as <<#enum>>) on an enum with the Flags attribute.
    private void WriteBitNot(DafnyWriter writer, IUnaryOperation unary)
    {
        ITypeSymbol? Type = unary.Operand.Type;
        Counterpart OperatorCounterpart = GetOperatorCounterpart(unary);

        if (Type is not null && IsIntegerType(Type))
        {
            writer.WriteText($"BitNot_{GetNumericName(Type)}(", OperatorCounterpart);
            WriteValue(writer, unary.Operand);
            writer.Write(")", OperatorCounterpart);
            return;
        }

        if (Type is null || !IsFlagsEnum(Type))
            throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"The operator of {unary.Syntax} is applied to a type that is not an integer type or an enum with the Flags attribute.", unary.Syntax.GetLocation());

        WriteEnumBitwise(writer, "BitNot", Type, p => WriteValue(p, unary.Operand), right: null, OperatorCounterpart);
    }

    private static bool IsHasFlag(IMethodSymbol method)
        => method.Name == nameof(Enum.HasFlag) && AttributeRules.GetFullName(method.ContainingType) == EnumName;

    private static bool IsEnumIsDefined(IMethodSymbol method)
        => method.Name == nameof(Enum.IsDefined) && AttributeRules.GetFullName(method.ContainingType) == EnumName;

    // (<<value>> == <<c1>> || ... || <<value>> == <<cN>>), with the distinct values of the members of the enum in increasing order, or false if it has no member.
    private void WriteIsDefined(DafnyWriter writer, IInvocationOperation invocation)
    {
        Counterpart IsDefinedCounterpart = GetCallNameCounterpart(invocation.Syntax);
        IOperation Value = StripImplicitConversion(invocation.Arguments[^1].Value);
        ITypeSymbol? EnumType = invocation.TargetMethod.IsGenericMethod
            ? invocation.TargetMethod.TypeArguments[0]
            : (invocation.Arguments[0].Value as ITypeOfOperation)?.TypeOperand;

        if (EnumType is not INamedTypeSymbol { TypeKind: TypeKind.Enum } DefinedEnum || !DefinedEnum.Equals(Value.Type, SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"Enum.IsDefined in {invocation.Syntax} is not applied to an enum type, with a value of that type.", invocation.Syntax.GetLocation());

        List<object> ValueList = [.. DefinedEnum.GetMembers().OfType<IFieldSymbol>().Where(p => p.HasConstantValue && p.ConstantValue is not null).Select(p => p.ConstantValue ?? 0)
                                         .GroupBy(p => Convert.ToDecimal(p, CultureInfo.InvariantCulture))
                                         .OrderBy(p => p.Key)
                                         .Select(p => p.First())];

        if (ValueList.Count == 0)
        {
            writer.Write("false", IsDefinedCounterpart);
            return;
        }

        DafnyWriter Tested = new();

        WriteValue(Tested, Value);
        writer.Write("(", IsDefinedCounterpart);

        for (int i = 0; i < ValueList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" || ", IsDefinedCounterpart);

            writer.Append(Tested);
            writer.WriteText($" == {FormatConstant(ValueList[i])}", IsDefinedCounterpart);
        }

        writer.Write(")", IsDefinedCounterpart);
    }

    // (BitAnd_<<u>>(<<x>> as <<u>>, <<y>> as <<u>>) == (<<y>> as <<u>>)), where the argument has the type of the enum.
    private void WriteHasFlag(DafnyWriter writer, IInvocationOperation invocation)
    {
        IOperation X = StripImplicitConversion(invocation.Instance ?? throw new InvalidOperationException("HasFlag has no receiver."));
        IOperation Y = StripImplicitConversion(invocation.Arguments[0].Value);
        Counterpart HasFlagCounterpart = GetCallNameCounterpart(invocation.Syntax);

        if (X.Type is not ITypeSymbol EnumType || !IsFlagsEnum(EnumType) || !EnumType.Equals(Y.Type, SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"HasFlag in {invocation.Syntax} is not called on an enum with the Flags attribute, with an argument of the same type.", invocation.Syntax.GetLocation());

        string Underlying = GetNumericName(GetUnderlyingType(EnumType));
        DafnyWriter Flag = new();

        WriteValue(Flag, Y);
        writer.WriteText($"(BitAnd_{Underlying}(", HasFlagCounterpart);
        WriteValue(writer, X);
        writer.WriteText($" as {Underlying}, ", HasFlagCounterpart);
        writer.Append(Flag);
        writer.WriteText($" as {Underlying}) == (", HasFlagCounterpart);
        writer.Append(Flag);
        writer.WriteText($" as {Underlying}))", HasFlagCounterpart);
    }
}
