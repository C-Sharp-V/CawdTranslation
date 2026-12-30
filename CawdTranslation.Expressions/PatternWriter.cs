namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Globalization;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates patterns (see the Patterns and Is Pattern Expression sections of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="tuples">Translates tuples.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class PatternWriter(DafnyNames names, MemberResolver members, MethodAnalysis analysis, ValueHoister hoister, ConversionWriter conversions, EqualityWriter equalities, TupleWriter tuples, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes the test of a pattern: its condition, in place if the pattern has no variable. Otherwise, the condition is assigned to a temporary variable, followed by the bindings.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="isPattern">The test.</param>
    /// <exception cref="UnsupportedException">The pattern is not supported.</exception>
    public void WriteIsPattern(DafnyWriter writer, IIsPatternOperation isPattern)
    {
        Counterpart IsCounterpart = isPattern.Syntax is IsPatternExpressionSyntax Syntax ? Counterpart.Of(Syntax.IsKeyword) : Counterpart.Of(isPattern.Syntax);
        ITypeSymbol InputType = OperationRules.GetDeclaredType(isPattern.Value);
        DafnyWriter Value = new();

        valueWriter.WriteValue(Value, isPattern.Value);

        if (!OperationRules.HasPatternVariables(isPattern.Pattern))
        {
            WritePatternCondition(writer, isPattern.Pattern, Value, InputType, IsCounterpart);
            return;
        }

        BodyContext Context = hoister.GetCurrentBody(isPattern);
        DafnyWriter Main = Context.Writer;

        if (isPattern.Value is not (ILocalReferenceOperation or IParameterReferenceOperation))
            Value = hoister.WriteValueTemporary(Context, Value, InputType, Counterpart.Of(isPattern.Value.Syntax), isPattern.Syntax.GetLocation());

        string Test = Context.CreateTemporary();
        DafnyWriter Condition = new();

        WritePatternCondition(Condition, isPattern.Pattern, Value, InputType, IsCounterpart);
        BodyText.WriteTemporary(Context, Test, p => p.Write("bool", IsCounterpart), Condition, IsCounterpart);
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

    /// <summary>
    /// Writes the test of a type, <c>&lt;&lt;value&gt;&gt; is &lt;&lt;type&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="isType">The test.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;value&gt;&gt; is &lt;&lt;type&gt;&gt;, which C# never negates: &lt;&lt;value&gt;&gt; is not &lt;&lt;type&gt;&gt; is a pattern.
    /// </remarks>
    public void WriteIsType(DafnyWriter writer, IIsTypeOperation isType)
    {
        Counterpart IsCounterpart = isType.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(isType.Syntax);
        DafnyWriter Value = new();

        valueWriter.WriteValue(Value, isType.ValueOperand);
        WriteTypeCondition(writer, OperationRules.GetDeclaredType(isType.ValueOperand), isType.TypeOperand, Value, IsCounterpart, isType.Syntax.GetLocation());
    }

    /// <summary>
    /// Writes the condition of a pattern, tested against a value.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="value">The translated value, which can be written several times.</param>
    /// <param name="inputType">The type of the value.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    public void WritePatternCondition(DafnyWriter writer, IPatternOperation pattern, DafnyWriter value, ITypeSymbol inputType, Counterpart counterpart)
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

    /// <summary>
    /// Writes the comparison of a value with a constant.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="inputType">The type of the value.</param>
    /// <param name="value">The translated value.</param>
    /// <param name="constant">The constant.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The comparison is not supported.</exception>
    public void WriteConstantCondition(DafnyWriter writer, ITypeSymbol inputType, DafnyWriter value, IOperation constant, Counterpart counterpart, Location location)
    {
        bool IsNull = constant.ConstantValue.HasValue && constant.ConstantValue.Value is null;

        if (TypeRules.IsNullableValueType(inputType))
        {
            WriteNullableConstantCondition(writer, value, constant, IsNull, counterpart);
            return;
        }

        // In a contract condition, the test always fails, as for a comparison with null.
        if (IsNull && Counterpart.IsConditionTree(location.SourceTree) && TypeRules.IsNeverNull(inputType))
        {
            writer.Write("false", counterpart);
        }
        else if (inputType.SpecialType == SpecialType.System_String)
        {
            equalities.WriteStringFunction(writer, (INamedTypeSymbol)inputType, OperatorRules.EqualityOperatorName, p => p.Append(value), p => valueWriter.WriteValue(p, constant), counterpart, location, constant.Syntax.ToString());
        }
        else if (IsNull && TypeRules.IsExternalValueType(inputType) && TypeRules.CanBeNull(inputType))
        {
            writer.Append(value);
            writer.WriteText(".NoValue?", counterpart);
        }
        else if (IsNull)
        {
            if (!TypeRules.CanBeNull(inputType))
                throw UnsupportedException.Create(UnsupportedCode.NullComparison, $"A value of type {inputType.ToDisplayString()} is compared with null, but its type cannot be null.", location);

            writer.Write("(", counterpart);
            writer.Append(value);
            writer.WriteText(" == null)", counterpart);
        }
        else if (inputType is INamedTypeSymbol Named && TypeRules.IsSimpleEquality(Named))
        {
            writer.Write("(", counterpart);
            writer.Append(value);
            writer.WriteText(" == ", counterpart);
            valueWriter.WriteValue(writer, constant);
            writer.Write(")", counterpart);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The constant pattern {constant.Syntax} on the type {inputType.ToDisplayString()} is not supported.", constant.Syntax.GetLocation());
        }
    }

    /// <summary>
    /// Writes the bindings of the pattern variables of a pattern, which assign the value converted to their type.
    /// </summary>
    /// <param name="main">The writer of the body.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="value">The translated value.</param>
    /// <param name="inputType">The type of the value.</param>
    public void WritePatternBindings(DafnyWriter main, IPatternOperation pattern, DafnyWriter value, ITypeSymbol inputType)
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

        if (pattern is IDeclarationPatternOperation { DeclaredSymbol: ILocalSymbol Local } Declaration)
            WriteDeclarationBinding(main, Declaration, Local, value, inputType);
    }

    private void WriteDeclarationBinding(DafnyWriter main, IDeclarationPatternOperation declaration, ILocalSymbol local, DafnyWriter value, ITypeSymbol inputType)
    {
        Counterpart VariableCounterpart = Counterpart.Of(declaration.Syntax);
        INamedTypeSymbol? Matched = declaration.MatchesNull ? null : declaration.MatchedType as INamedTypeSymbol;
        bool IsNonNullExternal = TypeRules.IsExternalValueType(inputType) && TypeRules.CanBeNull(inputType) && !TypeRules.CanBeNull(local.Type);

        main.Write(names.GetLocalName(local), VariableCounterpart);
        main.WriteText(" := ", VariableCounterpart);

        if (IsNonNullExternal)
        {
            main.Append(value);
            main.WriteText(".Value", VariableCounterpart);
        }
        else if (Matched is null || TypeRules.IsSameOrBase(Matched, inputType))
        {
            main.Append(value);
        }
        else if (TypeRules.IsNullableOf(inputType, Matched))
        {
            main.Append(value);
            main.WriteText(".Value", VariableCounterpart);
        }
        else
        {
            main.Write("(", VariableCounterpart);
            conversions.WriteConvertedValue(main, value, Matched, VariableCounterpart, declaration.Syntax.GetLocation());
            main.Write(")", VariableCounterpart);
        }

        main.Write(";", VariableCounterpart);
        main.WriteLine();
    }

    // (<<value>> <<operator>> <<constant>>), for an integer type, decimal, char or an enum, or the comparison function of the model for float and double.
    // For a nullable value type of these types, (<<value>>.HasValue? && <<comparison of <<value>>.Value>>).
    private void WriteRelationalCondition(DafnyWriter writer, ITypeSymbol inputType, DafnyWriter value, IRelationalPatternOperation relational, Counterpart counterpart)
    {
        if (TypeRules.IsNullableValueType(inputType))
        {
            DafnyWriter Underlying = new();

            Underlying.Append(value);
            Underlying.WriteText(".Value", counterpart);

            writer.Write("(", counterpart);
            writer.Append(value);
            writer.WriteText(".HasValue? && ", counterpart);
            WriteRelationalCondition(writer, TypeRules.GetNullableUnderlyingType(inputType), Underlying, relational, counterpart);
            writer.Write(")", counterpart);
            return;
        }

        if (TypeRules.IsFloatType(inputType) && OperatorRules.FloatComparisonTable.TryGetValue(relational.OperatorKind, out string? Function))
        {
            ValueText.WriteFloatFunction(writer, relational, Function, p => p.Append(value), p => valueWriter.WriteValue(p, relational.Value));
            return;
        }

        if (!(TypeRules.IsIntegerType(inputType) || TypeRules.IsDecimalType(inputType) || inputType.SpecialType == SpecialType.System_Char || inputType.TypeKind == TypeKind.Enum) || !OperatorRules.ComparisonOperatorTable.TryGetValue(relational.OperatorKind, out string? Operator))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The pattern {relational.Syntax} is not supported.", relational.Syntax.GetLocation());

        writer.Write("(", counterpart);
        writer.Append(value);
        writer.WriteText($" {Operator} ", counterpart);
        valueWriter.WriteValue(writer, relational.Value);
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

        if (MatchedType is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Matched || TypeRules.IsSameOrBase(Matched, inputType))
        {
            narrowedType = inputType;
            return value;
        }

        Counterpart PatternCounterpart = Counterpart.Of(left.Syntax);
        DafnyWriter Narrowed = new();

        Narrowed.Write("(", PatternCounterpart);
        conversions.WriteConvertedValue(Narrowed, value, Matched, PatternCounterpart, left.Syntax.GetLocation());
        Narrowed.Write(")", PatternCounterpart);
        narrowedType = Matched.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        return Narrowed;
    }

    // The condition of the type of the pattern, or <<value>> != null, followed by && and the condition of each sub-pattern.
    private void WriteRecursiveCondition(DafnyWriter writer, IRecursivePatternOperation pattern, DafnyWriter value, ITypeSymbol inputType, Counterpart counterpart)
    {
        Location PatternLocation = pattern.Syntax.GetLocation();
        DafnyWriter Converted = GetRecursiveConverted(pattern, value, inputType, counterpart, out ITypeSymbol ConvertedType, out bool HasTypeTest);
        List<Action<DafnyWriter>> PartList = [];

        if (HasTypeTest)
        {
            PartList.Add(p => WriteTypeCondition(p, inputType, pattern.MatchedType ?? inputType, value, counterpart, PatternLocation));
        }
        else if (TypeRules.IsNullableValueType(inputType))
        {
            PartList.Add(p =>
            {
                p.Append(value);
                p.WriteText(".HasValue?", counterpart);
            });
        }
        else if (TypeRules.CanBeNull(inputType))
        {
            PartList.Add(p =>
            {
                p.Append(value);
                p.WriteText(" != null", counterpart);
            });
        }

        foreach ((IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type) in GetSubpatternValues(pattern, Converted, ConvertedType, counterpart))
            PartList.Add(p => WritePatternCondition(p, Pattern, Value, Type, counterpart));

        if (PartList.Count == 0)
        {
            writer.Write("true", counterpart);
            return;
        }

        writer.Write("(", counterpart);

        for (int i = 0; i < PartList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" && ", counterpart);

            PartList[i](writer);
        }

        writer.Write(")", counterpart);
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
        writer.WriteText(ValueText.FormatConstant(constant.ConstantValue.Value), counterpart);
        writer.WriteText("))", counterpart);
    }

    // The bindings of the sub-patterns, and <<#name>> := <<converted>>; if the pattern declares a variable.
    private void WriteRecursiveBindings(DafnyWriter main, IRecursivePatternOperation pattern, DafnyWriter value, ITypeSymbol inputType)
    {
        Counterpart PatternCounterpart = Counterpart.Of(pattern.Syntax);
        DafnyWriter Converted = GetRecursiveConverted(pattern, value, inputType, PatternCounterpart, out ITypeSymbol ConvertedType, out _);

        foreach ((IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type) in GetSubpatternValues(pattern, Converted, ConvertedType, PatternCounterpart))
            WritePatternBindings(main, Pattern, Value, Type);

        if (pattern.DeclaredSymbol is not ILocalSymbol Local)
            return;

        main.Write(names.GetLocalName(Local), PatternCounterpart);
        main.WriteText(" := ", PatternCounterpart);
        main.Append(Converted);
        main.Write(";", PatternCounterpart);
        main.WriteLine();
    }

    // <<value>>.HasValue? for the underlying type of a nullable value type, <<value>> != null or true for a type the value converts to, and
    // (<<value>> != null && <<value>> is <<type>>) for a derived type, without the comparison with null if the value cannot be null.
    private void WriteTypeCondition(DafnyWriter writer, ITypeSymbol inputType, ITypeSymbol matchedType, DafnyWriter value, Counterpart counterpart, Location location)
    {
        bool CanValueBeNull = TypeRules.CanBeNull(inputType);
        bool IsSameExternal = TypeRules.IsExternalValueType(inputType) && SymbolEqualityComparer.Default.Equals(inputType.OriginalDefinition, matchedType.OriginalDefinition);

        if ((IsSameExternal && CanValueBeNull) || TypeRules.IsNullableOf(inputType, matchedType))
        {
            writer.Append(value);
            writer.WriteText(".HasValue?", counterpart);
        }
        else if (IsSameExternal || (matchedType.Equals(inputType, SymbolEqualityComparer.Default) && !CanValueBeNull))
        {
            writer.Write("true", counterpart);
        }
        else if (matchedType is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Matched)
        {
            WriteRelatedTypeCondition(writer, inputType, Matched, value, counterpart, location);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The type pattern {matchedType.ToDisplayString()} is not supported.", location);
        }
    }

    // The condition of a class or an interface, which is a base of the type of the value or derives from it.
    private void WriteRelatedTypeCondition(DafnyWriter writer, ITypeSymbol inputType, INamedTypeSymbol matchedType, DafnyWriter value, Counterpart counterpart, Location location)
    {
        bool CanValueBeNull = TypeRules.CanBeNull(inputType);

        if (TypeRules.IsSameOrBase(matchedType, inputType))
        {
            conversions.CheckFollowedBase(matchedType, inputType, $"The type pattern {matchedType.ToDisplayString()}", location);
            WriteNotNullCondition(writer, value, CanValueBeNull, counterpart);
        }
        else if (TypeRules.IsSameOrBase(inputType, matchedType))
        {
            conversions.CheckFollowedBase(inputType, matchedType, $"The type pattern {matchedType.ToDisplayString()}", location);
            WriteDerivedTypeCondition(writer, value, CanValueBeNull, matchedType, counterpart, location);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The type pattern {matchedType.ToDisplayString()} is not related to the type {inputType.ToDisplayString()}.", location);
        }
    }

    private static void WriteNotNullCondition(DafnyWriter writer, DafnyWriter value, bool canBeNull, Counterpart counterpart)
    {
        if (canBeNull)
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

    // (<<value>> != null && <<value>> is <<type>>)
    private void WriteDerivedTypeCondition(DafnyWriter writer, DafnyWriter value, bool canBeNull, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        writer.Write("(", counterpart);

        if (canBeNull)
        {
            writer.Append(value);
            writer.WriteText(" != null && ", counterpart);
        }

        writer.Append(value);
        writer.WriteText(" is ", counterpart);
        conversions.WriteNonNullTypeName(writer, type, counterpart, location);
        writer.Write(")", counterpart);
    }

    // The value converted to the type of the pattern: (<<value>> as <<type>>) for a derived type, <<value>>.Value for a nullable value type, and the value itself otherwise.
    private DafnyWriter GetRecursiveConverted(IRecursivePatternOperation pattern, DafnyWriter value, ITypeSymbol inputType, Counterpart counterpart, out ITypeSymbol convertedType, out bool hasTypeTest)
    {
        ITypeSymbol Matched = pattern.MatchedType ?? inputType;
        DafnyWriter Converted = new();

        hasTypeTest = !Matched.Equals(inputType, SymbolEqualityComparer.Default) && !TypeRules.IsNullableOf(inputType, Matched);
        convertedType = Matched;
        Converted.Append(value);

        if (TypeRules.IsNullableValueType(inputType))
        {
            Converted.WriteText(".Value", counterpart);
            convertedType = TypeRules.GetNullableUnderlyingType(inputType);
        }
        else if (hasTypeTest && Matched is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Named && !TypeRules.IsSameOrBase(Named, inputType))
        {
            DafnyWriter Narrowed = new();

            Narrowed.Write("(", counterpart);
            conversions.WriteConvertedValue(Narrowed, value, Named, counterpart, pattern.Syntax.GetLocation());
            Narrowed.Write(")", counterpart);
            return Narrowed;
        }

        return Converted;
    }

    // The sub-patterns, with the value of their member or element, and its type.
    private List<(IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type)> GetSubpatternValues(IRecursivePatternOperation pattern, DafnyWriter converted, ITypeSymbol convertedType, Counterpart counterpart)
    {
        List<(IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type)> SubpatternList = [];

        foreach (IPropertySubpatternOperation Subpattern in pattern.PropertySubpatterns)
            SubpatternList.Add((Subpattern.Pattern, GetMemberValue(Subpattern.Member, converted, counterpart), GetMemberType(Subpattern.Member)));

        if (!pattern.DeconstructionSubpatterns.IsEmpty)
        {
            List<(DafnyWriter Element, ITypeSymbol Type)> ElementList = tuples.GetDeconstructedElements(converted, convertedType, pattern);

            for (int i = 0; i < pattern.DeconstructionSubpatterns.Length; i++)
                SubpatternList.Add((pattern.DeconstructionSubpatterns[i], ElementList[i].Element, ElementList[i].Type));
        }

        return SubpatternList;
    }

    // The value of a member of a pattern, or of a chain of members such as Name.Length: a field, the element of a tuple, or a property whose get accessor is a
    // pure getter or a framework function.
    private DafnyWriter GetMemberValue(IOperation member, DafnyWriter converted, Counterpart counterpart)
    {
        Counterpart MemberCounterpart = Counterpart.Of(member.Syntax);
        DafnyWriter Value = new();
        IOperation? Instance = member is IMemberReferenceOperation Reference ? Reference.Instance : null;
        DafnyWriter Inner = Instance is null or IInstanceReferenceOperation ? converted : GetMemberValue(Instance, converted, counterpart);

        switch (member)
        {
            case IFieldReferenceOperation Field when MemberRules.IsTupleElement(Field.Field):
                Value.Append(Inner);
                Value.WriteText($".{MemberRules.GetTupleIndex(Field.Field).ToString(CultureInfo.InvariantCulture)}", MemberCounterpart);
                break;
            case IFieldReferenceOperation { Field.IsStatic: false } Field:
                members.CheckDeclaredField(Field.Field, member.Syntax.GetLocation());
                Value.Append(Inner);
                Value.Write(".", MemberCounterpart);
                Value.Write(names.GetFieldName(Field.Field.OriginalDefinition), MemberCounterpart);
                break;
            case IPropertyReferenceOperation Property when MemberRules.IsArrayMember(Property.Property) && Property.Property.Name == MemberRules.LengthName:
                Value.WriteText("ArrayLength(", MemberCounterpart);
                Value.Append(Inner);
                Value.Write(")", MemberCounterpart);
                break;
            case IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter, Property.IsStatic: false } when members.IsFrameworkFunction(Getter) || analysis.IsPureGetterRead(Getter):
                Value.Append(Inner);
                Value.Write(".", MemberCounterpart);
                Value.Write(names.GetName(IdentifierKind.Method, names.GetMethodSignature(Getter.OriginalDefinition), Getter.Name, member.Syntax.GetLocation()), MemberCounterpart);
                Value.WriteText("()", MemberCounterpart);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The member {member.Syntax} of a pattern is not a field or a property whose get accessor is a pure getter or a framework function.", member.Syntax.GetLocation());
        }

        return Value;
    }

    private static ITypeSymbol GetMemberType(IOperation member)
        => member switch
        {
            IFieldReferenceOperation Field => Field.Field.Type,
            IPropertyReferenceOperation Property => Property.Property.Type,
            _ => member.Type ?? throw new InvalidOperationException($"The member {member.Syntax} has no type."),
        };
}
