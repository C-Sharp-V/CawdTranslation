namespace CSharpV.Cawd.Translation;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates patterns to a condition and the bindings of their pattern variables, and <see langword="is"/> expressions (see the Patterns and Is Pattern Expression sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private static bool HasPatternVariables(IPatternOperation pattern)
        => pattern.DescendantsAndSelf().Any(p => p is IDeclarationPatternOperation { DeclaredSymbol: not null } or IRecursivePatternOperation { DeclaredSymbol: not null });

    // var <<#name>>: <<type>>; for each pattern variable and each out variable of an expression, written before the statement that contains it, since such a
    // variable is in scope in the enclosing block. The pattern variables of switch sections are declared by the switch statement.
    private void DeclarePatternVariables(BodyContext context, IOperation operation)
    {
        foreach (IDeclarationPatternOperation Pattern in operation.DescendantsAndSelf().OfType<IDeclarationPatternOperation>())
            if (Pattern.DeclaredSymbol is ILocalSymbol Local)
                DeclarePatternVariable(context, Local, Counterpart.Of(Pattern.Syntax));

        foreach (IRecursivePatternOperation Pattern in operation.DescendantsAndSelf().OfType<IRecursivePatternOperation>())
            if (Pattern.DeclaredSymbol is ILocalSymbol Local)
                DeclarePatternVariable(context, Local, Counterpart.Of(Pattern.Syntax));

        foreach (IDeclarationExpressionOperation Declaration in operation.DescendantsAndSelf().OfType<IDeclarationExpressionOperation>())
            if (Declaration.Expression is ILocalReferenceOperation Reference && Declaration.Parent is IArgumentOperation)
                DeclarePatternVariable(context, Reference.Local, Counterpart.Of(Declaration.Syntax));
    }

    private void DeclarePatternVariable(BodyContext context, ILocalSymbol local, Counterpart counterpart)
    {
        DafnyWriter Writer = context.Writer;

        if (context.IsReassigning)
            return;

        Writer.Write("var", counterpart);
        Writer.WriteSpace();
        Writer.Write(GetLocalName(local), counterpart);
        Writer.Write(":", counterpart);
        Writer.WriteSpace();
        WriteType(Writer, local.Type, counterpart, GetLocation(local));
        Writer.Write(";", counterpart);
        Writer.WriteLine();
    }

    // The condition of the pattern, in place if the pattern has no variable. Otherwise, the condition is assigned to a temporary variable, followed by the bindings.
    private void WriteIsPattern(DafnyWriter writer, IIsPatternOperation isPattern)
    {
        Counterpart IsCounterpart = isPattern.Syntax is IsPatternExpressionSyntax Syntax ? Counterpart.Of(Syntax.IsKeyword) : Counterpart.Of(isPattern.Syntax);
        ITypeSymbol InputType = GetDeclaredType(isPattern.Value);
        DafnyWriter Value = new();

        WriteValue(Value, isPattern.Value);

        if (!HasPatternVariables(isPattern.Pattern))
        {
            WritePatternCondition(writer, isPattern.Pattern, Value, InputType, IsCounterpart);
            return;
        }

        BodyContext Context = GetCurrentBody(isPattern);
        DafnyWriter Main = Context.Writer;

        if (isPattern.Value is not (ILocalReferenceOperation or IParameterReferenceOperation))
            Value = WriteValueTemporary(Context, Value, InputType, Counterpart.Of(isPattern.Value.Syntax), isPattern.Syntax.GetLocation());

        string Test = Context.CreateTemporary();
        DafnyWriter Condition = new();

        WritePatternCondition(Condition, isPattern.Pattern, Value, InputType, IsCounterpart);
        WriteTemporary(Context, Test, p => p.Write("bool", IsCounterpart), Condition, IsCounterpart);
        Main.WriteText($"if {Test}", IsCounterpart);
        Main.WriteLine();
        Main.Write("{", IsCounterpart);
        Main.WriteLine();
        Main.Indent();
        WritePatternBindings(Main, isPattern.Pattern, Value, InputType);
        Main.Unindent();
        Main.Write("}", IsCounterpart);
        Main.WriteLine();
        writer.Write(Test, IsCounterpart);
    }

    // The type of a value, with the nullable annotation of the variable, parameter or field it reads, which the operation doesn't always give.
    private static ITypeSymbol GetDeclaredType(IOperation operation)
        => operation switch
        {
            IParameterReferenceOperation Parameter => Parameter.Parameter.Type,
            ILocalReferenceOperation Local => Local.Local.Type,
            IFieldReferenceOperation Field => Field.Field.Type,
            _ => operation.Type ?? throw new InvalidOperationException($"The expression {operation.Syntax} has no type."),
        };

    // <<value>> is <<type>>, which C# never negates: <<value>> is not <<type>> is a pattern.
    private void WriteIsType(DafnyWriter writer, IIsTypeOperation isType)
    {
        Counterpart IsCounterpart = isType.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(isType.Syntax);
        DafnyWriter Value = new();

        WriteValue(Value, isType.ValueOperand);
        WriteTypeCondition(writer, GetDeclaredType(isType.ValueOperand), isType.TypeOperand, Value, IsCounterpart, isType.Syntax.GetLocation());
    }

    /// <summary>
    /// Writes the condition of a pattern, tested against a value.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="value">The translated value, which can be written several times.</param>
    /// <param name="inputType">The type of the value.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    private void WritePatternCondition(DafnyWriter writer, IPatternOperation pattern, DafnyWriter value, ITypeSymbol inputType, Counterpart counterpart)
    {
        Location PatternLocation = pattern.Syntax.GetLocation();

        switch (pattern)
        {
            case IDiscardPatternOperation or IDeclarationPatternOperation { MatchesNull: true }:
                writer.Write("true", counterpart);
                break;
            case IDeclarationPatternOperation Declaration:
                WriteTypeCondition(writer, inputType, Declaration.MatchedType ?? inputType, value, counterpart, PatternLocation);
                break;
            case ITypePatternOperation Type:
                WriteTypeCondition(writer, inputType, Type.MatchedType, value, counterpart, PatternLocation);
                break;
            case IConstantPatternOperation Constant:
                WriteConstantCondition(writer, inputType, value, Constant.Value, counterpart, PatternLocation);
                break;
            case IRelationalPatternOperation Relational:
                WriteRelationalCondition(writer, inputType, value, Relational, counterpart);
                break;
            case INegatedPatternOperation Negated:
                writer.Write("!", counterpart);
                writer.Write("(", counterpart);
                WritePatternCondition(writer, Negated.Pattern, value, inputType, counterpart);
                writer.Write(")", counterpart);
                break;
            case IBinaryPatternOperation Binary:
                writer.Write("(", counterpart);
                WritePatternCondition(writer, Binary.LeftPattern, value, inputType, counterpart);
                writer.WriteText(Binary.OperatorKind == BinaryOperatorKind.And ? " && " : " || ", counterpart);

                if (Binary.OperatorKind == BinaryOperatorKind.And)
                    WritePatternCondition(writer, Binary.RightPattern, GetNarrowedValue(Binary.LeftPattern, value, inputType, out ITypeSymbol NarrowedType), NarrowedType, counterpart);
                else
                    WritePatternCondition(writer, Binary.RightPattern, value, inputType, counterpart);

                writer.Write(")", counterpart);
                break;
            case IListPatternOperation:
                throw UnsupportedException.Create(UnsupportedCode.ListPattern, $"The list pattern {pattern.Syntax} is not supported.", PatternLocation);
            case IRecursivePatternOperation Recursive:
                WriteRecursiveCondition(writer, Recursive, value, inputType, counterpart);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The pattern {pattern.Syntax} is not supported.", PatternLocation);
        }
    }

    // <<value>>.HasValue? for the underlying type of a nullable value type, <<value>> != null or true for a type the value converts to, and
    // (<<value>> != null && <<value>> is <<type>>) for a derived type, without the comparison with null if the value cannot be null.
    private void WriteTypeCondition(DafnyWriter writer, ITypeSymbol inputType, ITypeSymbol matchedType, DafnyWriter value, Counterpart counterpart, Location location)
    {
        bool CanValueBeNull = CanBeNull(inputType);

        if (IsExternalValueType(inputType) && SymbolEqualityComparer.Default.Equals(inputType.OriginalDefinition, matchedType.OriginalDefinition))
        {
            if (CanValueBeNull)
            {
                writer.Append(value);
                writer.WriteText(".HasValue?", counterpart);
            }
            else
            {
                writer.Write("true", counterpart);
            }
        }
        else if (IsNullableOf(inputType, matchedType))
        {
            writer.Append(value);
            writer.WriteText(".HasValue?", counterpart);
        }
        else if (matchedType.Equals(inputType, SymbolEqualityComparer.Default) && !CanValueBeNull)
        {
            writer.Write("true", counterpart);
        }
        else if (matchedType is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Matched)
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The type pattern {matchedType.ToDisplayString()} is not supported.", location);
        }
        else if (IsSameOrBase(Matched, inputType))
        {
            CheckFollowedBase(Matched, inputType, $"The type pattern {matchedType.ToDisplayString()}", location);

            if (CanValueBeNull)
            {
                writer.Write("(", counterpart);
                writer.Append(value);
                writer.WriteText(" != null)", counterpart);
            }
            else
            {
                writer.Write("true", counterpart);
            }
        }
        else if (IsSameOrBase(inputType, Matched))
        {
            CheckFollowedBase(inputType, Matched, $"The type pattern {matchedType.ToDisplayString()}", location);
            writer.Write("(", counterpart);

            if (CanValueBeNull)
            {
                writer.Append(value);
                writer.WriteText(" != null && ", counterpart);
            }

            writer.Append(value);
            writer.WriteText(" is ", counterpart);
            WriteNonNullTypeName(writer, Matched, counterpart, location);
            writer.Write(")", counterpart);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The type pattern {matchedType.ToDisplayString()} is not related to the type {inputType.ToDisplayString()}.", location);
        }
    }

    private static bool IsNullableOf(ITypeSymbol inputType, ITypeSymbol underlyingType)
        => inputType is INamedTypeSymbol Nullable && Nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T && Nullable.TypeArguments[0].Equals(underlyingType, SymbolEqualityComparer.Default);

    // <<value>> as <<trait>>, followed by the conversion to the subset type of a class with invariants: l_<<#name>>(<<value>> as <<trait>>).
    private void WriteConvertedValue(DafnyWriter writer, DafnyWriter value, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        void WriteAs(DafnyWriter p)
        {
            p.Append(value);
            p.WriteText(" as ", counterpart);
            WriteNonNullTypeName(p, type, counterpart, location);
        }

        if (HasInvariants(type))
            WriteInvariantConversion(writer, type, counterpart, WriteAs);
        else
            WriteAs(writer);
    }

    // The name of the trait of a class, or of an interface, with its type arguments and without ?.
    private void WriteNonNullTypeName(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        RequireType(type);
        writer.Write(GetTypeName(type, type.TypeKind == TypeKind.Interface ? IdentifierKind.Interface : IdentifierKind.Trait, location), counterpart);
        WriteTypeArguments(writer, type, counterpart, location);
    }

    // The translation of <<value>> == <<constant>>.
    private void WriteConstantCondition(DafnyWriter writer, ITypeSymbol inputType, DafnyWriter value, IOperation constant, Counterpart counterpart, Location location)
    {
        bool IsNull = constant.ConstantValue.HasValue && constant.ConstantValue.Value is null;

        if (IsNullableValueType(inputType))
        {
            WriteNullableConstantCondition(writer, value, constant, IsNull, counterpart);
            return;
        }

        // In a contract condition, the test always fails, as for a comparison with null.
        if (IsNull && Counterpart.IsConditionTree(location.SourceTree) && IsNeverNull(inputType))
        {
            writer.Write("false", counterpart);
        }
        else if (inputType.SpecialType == SpecialType.System_String)
        {
            WriteStringFunction(writer, (INamedTypeSymbol)inputType, EqualityOperatorName, p => p.Append(value), p => WriteValue(p, constant), counterpart, location, constant.Syntax.ToString());
        }
        else if (IsNull && IsExternalValueType(inputType) && CanBeNull(inputType))
        {
            writer.Append(value);
            writer.WriteText(".NoValue?", counterpart);
        }
        else if (IsNull)
        {
            if (!CanBeNull(inputType))
                throw UnsupportedException.Create(UnsupportedCode.NullComparison, $"A value of type {inputType.ToDisplayString()} is compared with null, but its type cannot be null.", location);

            writer.Write("(", counterpart);
            writer.Append(value);
            writer.WriteText(" == null)", counterpart);
        }
        else if (inputType is INamedTypeSymbol Named && IsSimpleEquality(Named))
        {
            writer.Write("(", counterpart);
            writer.Append(value);
            writer.WriteText(" == ", counterpart);
            WriteValue(writer, constant);
            writer.Write(")", counterpart);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The constant pattern {constant.Syntax} on the type {inputType.ToDisplayString()} is not supported.", constant.Syntax.GetLocation());
        }
    }

    // <<value>>.NoValue? for null, and (<<value>>.HasValue? && <<value>>.Value == <<constant>>) for another constant.
    private static void WriteNullableConstantCondition(DafnyWriter writer, DafnyWriter value, IOperation constant, bool isNull, Counterpart counterpart)
    {
        if (isNull)
        {
            writer.Append(value);
            writer.WriteText(".NoValue?", counterpart);
            return;
        }

        writer.Write("(", counterpart);
        writer.Append(value);
        writer.WriteText(".HasValue? && (", counterpart);
        writer.Append(value);
        writer.WriteText(".Value == ", counterpart);
        writer.WriteText(FormatConstant(constant.ConstantValue.Value), counterpart);
        writer.WriteText("))", counterpart);
    }

    // (<<value>> <<operator>> <<constant>>), for an integer type, char or an enum, or the comparison function of the model for float and double.
    private void WriteRelationalCondition(DafnyWriter writer, ITypeSymbol inputType, DafnyWriter value, IRelationalPatternOperation relational, Counterpart counterpart)
    {
        if (IsFloatType(inputType) && FloatComparisonTable.TryGetValue(relational.OperatorKind, out string? Function))
        {
            WriteFloatFunction(writer, relational, Function, p => p.Append(value), p => WriteValue(p, relational.Value));
            return;
        }

        if (!(IsIntegerType(inputType) || inputType.SpecialType == SpecialType.System_Char || inputType.TypeKind == TypeKind.Enum) || !ComparisonOperatorTable.TryGetValue(relational.OperatorKind, out string? Operator))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The pattern {relational.Syntax} is not supported.", relational.Syntax.GetLocation());

        writer.Write("(", counterpart);
        writer.Append(value);
        writer.WriteText($" {Operator} ", counterpart);
        WriteValue(writer, relational.Value);
        writer.Write(")", counterpart);
    }

    // The right pattern of an and pattern is tested against the value converted by the left pattern, when the left pattern is a type pattern of a derived type.
    private DafnyWriter GetNarrowedValue(IPatternOperation left, DafnyWriter value, ITypeSymbol inputType, out ITypeSymbol narrowedType)
    {
        ITypeSymbol? MatchedType = left switch
        {
            ITypePatternOperation Type => Type.MatchedType,
            IDeclarationPatternOperation { MatchesNull: false } Declaration => Declaration.MatchedType,
            _ => null,
        };

        if (MatchedType is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Matched || IsSameOrBase(Matched, inputType))
        {
            narrowedType = inputType;
            return value;
        }

        Counterpart PatternCounterpart = Counterpart.Of(left.Syntax);
        DafnyWriter Narrowed = new();

        Narrowed.Write("(", PatternCounterpart);
        WriteConvertedValue(Narrowed, value, Matched, PatternCounterpart, left.Syntax.GetLocation());
        Narrowed.Write(")", PatternCounterpart);
        narrowedType = Matched.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        return Narrowed;
    }

    /// <summary>
    /// Writes the bindings of the pattern variables of a pattern, which assign the value converted to their type.
    /// </summary>
    /// <param name="main">The writer of the body.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="value">The translated value.</param>
    /// <param name="inputType">The type of the value.</param>
    private void WritePatternBindings(DafnyWriter main, IPatternOperation pattern, DafnyWriter value, ITypeSymbol inputType)
    {
        if (pattern is IBinaryPatternOperation { OperatorKind: BinaryOperatorKind.And } Binary)
        {
            WritePatternBindings(main, Binary.LeftPattern, value, inputType);
            WritePatternBindings(main, Binary.RightPattern, GetNarrowedValue(Binary.LeftPattern, value, inputType, out ITypeSymbol NarrowedType), NarrowedType);
            return;
        }

        if (pattern is IRecursivePatternOperation Recursive)
        {
            WriteRecursiveBindings(main, Recursive, value, inputType);
            return;
        }

        if (pattern is not IDeclarationPatternOperation { DeclaredSymbol: ILocalSymbol Local } Declaration)
            return;

        Counterpart VariableCounterpart = Counterpart.Of(Declaration.Syntax);

        main.Write(GetLocalName(Local), VariableCounterpart);
        main.WriteText(" := ", VariableCounterpart);

        if (IsExternalValueType(inputType) && CanBeNull(inputType) && !CanBeNull(Local.Type))
        {
            main.Append(value);
            main.WriteText(".Value", VariableCounterpart);
        }
        else if (Declaration.MatchesNull || Declaration.MatchedType is not INamedTypeSymbol Matched || Matched.Equals(inputType, SymbolEqualityComparer.Default) || IsSameOrBase(Matched, inputType))
        {
            main.Append(value);
        }
        else if (IsNullableOf(inputType, Matched))
        {
            main.Append(value);
            main.WriteText(".Value", VariableCounterpart);
        }
        else
        {
            main.Write("(", VariableCounterpart);
            WriteConvertedValue(main, value, Matched, VariableCounterpart, Declaration.Syntax.GetLocation());
            main.Write(")", VariableCounterpart);
        }

        main.Write(";", VariableCounterpart);
        main.WriteLine();
    }
}
