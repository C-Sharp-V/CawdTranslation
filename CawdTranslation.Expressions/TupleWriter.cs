namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates tuples and deconstructions (see the Tuples and Deconstruction section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class TupleWriter(SourceCompilations sources, DafnyNames names, TypeWriter types, ValueHoister hoister, ConversionWriter conversions, EqualityWriter equalities, IValueWriter valueWriter)
{
    private const string KeyValuePairName = "System.Collections.Generic.KeyValuePair`2";

    private static readonly ImmutableArray<string> KeyValuePairPropertyNameList = ["Key", "Value"];

    /// <summary>
    /// Writes a tuple, <c>(&lt;&lt;element1&gt;&gt;, ..., &lt;&lt;elementN&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="tuple">The tuple.</param>
    /// <exception cref="UnsupportedException">An element is not supported.</exception>
    public void WriteTupleLiteral(DafnyWriter writer, ITupleOperation tuple)
    {
        Counterpart TupleCounterpart = Counterpart.Of(tuple.Syntax);

        if (tuple.Elements.Length is < 2 or > 7)
            throw UnsupportedException.Create(UnsupportedCode.TupleArity, $"The tuple {tuple.Syntax} doesn't have between 2 and 7 elements.", tuple.Syntax.GetLocation());

        writer.Write("(", TupleCounterpart);

        for (int i = 0; i < tuple.Elements.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", TupleCounterpart);

            valueWriter.WriteValue(writer, tuple.Elements[i]);
        }

        writer.Write(")", TupleCounterpart);
    }

    /// <summary>
    /// Writes the access to an element of a tuple, <c>&lt;&lt;tuple&gt;&gt;.&lt;&lt;i - 1&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="field">The access to the field of the element.</param>
    /// <exception cref="UnsupportedException">The tuple is not supported.</exception>
    public void WriteTupleElement(DafnyWriter writer, IFieldReferenceOperation field)
    {
        Counterpart NameCounterpart = field.Syntax is MemberAccessExpressionSyntax Access ? Counterpart.Of(Access.Name) : Counterpart.Of(field.Syntax);

        valueWriter.WriteValue(writer, field.Instance ?? throw new InvalidOperationException($"The tuple element {field.Syntax} has no tuple."));
        writer.WriteText($".{MemberRules.GetTupleIndex(field.Field).ToString(CultureInfo.InvariantCulture)}", NameCounterpart);
    }

    /// <summary>
    /// Writes the comparison of two tuples, with the comparison of the elements one by one, preceded by <c>!</c> for <c>!=</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The comparison.</param>
    /// <exception cref="UnsupportedException">The comparison of an element is not supported.</exception>
    public void WriteTupleBinary(DafnyWriter writer, ITupleBinaryOperation binary)
    {
        Counterpart OperatorCounterpart = binary.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(binary.Syntax);

        // C# converts the operands to a common tuple type, and the translation compares the elements of the operands with their own types.
        IOperation LeftOperand = OperationRules.StripImplicitConversion(binary.LeftOperand);
        IOperation RightOperand = OperationRules.StripImplicitConversion(binary.RightOperand);
        DafnyWriter Left = new();
        DafnyWriter Right = new();

        valueWriter.WriteValue(Left, LeftOperand);
        valueWriter.WriteValue(Right, RightOperand);

        if (binary.OperatorKind == BinaryOperatorKind.NotEquals)
            writer.Write("!", OperatorCounterpart);

        WriteMixedEquality(writer, binary, TupleOperand.Create(LeftOperand, p => p.Append(Left)), TupleOperand.Create(RightOperand, p => p.Append(Right)), OperatorCounterpart);
    }

    /// <summary>
    /// Writes a deconstruction: the declaration of a temporary variable with the value, followed by the assignments of the targets.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="deconstruction">The deconstruction.</param>
    /// <exception cref="UnsupportedException">The value or a target is not supported.</exception>
    public void WriteDeconstruction(BodyContext context, IDeconstructionAssignmentOperation deconstruction)
    {
        ITypeSymbol Type = OperationRules.GetDeclaredType(deconstruction.Value);
        DafnyWriter Value = hoister.WriteValueTemporary(context, hoister.TranslateValue(context, deconstruction.Value, isDirect: true), Type, Counterpart.Of(deconstruction.Value.Syntax), deconstruction.Syntax.GetLocation());

        WriteDeconstructionTargets(context, OperationRules.GetTargetTuple(deconstruction.Target), Value, Type);
    }

    /// <summary>
    /// Writes the assignments of the targets of a deconstruction, from the elements of a tuple or the positional properties of a record.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="targets">The targets.</param>
    /// <param name="value">The translated value, a temporary variable.</param>
    /// <param name="type">The type of the value.</param>
    /// <exception cref="UnsupportedException">The value is not a tuple, a record or a readonly record structure, or a target is not supported.</exception>
    public void WriteDeconstructionTargets(BodyContext context, ITupleOperation targets, DafnyWriter value, ITypeSymbol type)
    {
        List<(DafnyWriter Element, ITypeSymbol Type)> ElementList = GetDeconstructedElements(value, type, targets);

        for (int i = 0; i < targets.Elements.Length; i++)
        {
            IOperation Target = targets.Elements[i];
            Counterpart TargetCounterpart = Counterpart.Of(Target.Syntax);
            (DafnyWriter Element, ITypeSymbol ElementType) = ElementList[i];

            switch (Target)
            {
                case IDiscardOperation or IDeclarationExpressionOperation { Expression: IDiscardOperation }:
                    break;
                case ITupleOperation or IDeclarationExpressionOperation { Expression: ITupleOperation }:
                    WriteDeconstructionTargets(context, OperationRules.GetTargetTuple(Target), hoister.WriteValueTemporary(context, Element, ElementType, TargetCounterpart, Target.Syntax.GetLocation()), ElementType);
                    break;
                case ILocalReferenceOperation Declared when Declared.IsDeclaration:
                    BodyText.WriteTemporary(context, names.GetLocalName(Declared.Local), p => types.WriteType(p, Declared.Local.Type, TargetCounterpart, Target.Syntax.GetLocation()), Element, TargetCounterpart);
                    break;
                case IDeclarationExpressionOperation { Expression: ILocalReferenceOperation Typed }:
                    BodyText.WriteTemporary(context, names.GetLocalName(Typed.Local), p => types.WriteType(p, Typed.Local.Type, TargetCounterpart, Target.Syntax.GetLocation()), Element, TargetCounterpart);
                    break;
                case ILocalReferenceOperation Local:
                    context.Writer.Write(names.GetLocalName(Local.Local), TargetCounterpart);
                    context.Writer.WriteText(" := ", TargetCounterpart);
                    context.Writer.Append(Element);
                    context.Writer.Write(";", TargetCounterpart);
                    context.Writer.WriteLine();
                    break;
                default:
                    throw UnsupportedException.Create(UnsupportedCode.UnsupportedAssignmentTarget, $"The deconstruction target {Target.Syntax} is not supported.", Target.Syntax.GetLocation());
            }
        }
    }

    /// <summary>
    /// Gets the elements of a deconstructed value: those of a tuple, or the positional properties of a record.
    /// </summary>
    /// <param name="value">The translated value.</param>
    /// <param name="type">The type of the value.</param>
    /// <param name="targets">The targets of the deconstruction.</param>
    /// <returns>The elements, with their types.</returns>
    /// <exception cref="UnsupportedException">The value is not a tuple, a record or a readonly record structure.</exception>
    /// <remarks>
    /// &lt;&lt;temporary&gt;&gt;.&lt;&lt;i - 1&gt;&gt; for a tuple, and the read of the positional property of a record or a readonly record structure.
    /// </remarks>
    public List<(DafnyWriter Element, ITypeSymbol Type)> GetDeconstructedElements(DafnyWriter value, ITypeSymbol type, IOperation targets)
    {
        Counterpart TargetsCounterpart = Counterpart.Of(targets.Syntax);

        return type switch
        {
            INamedTypeSymbol { IsTupleType: true } Tuple => GetTupleElements(value, Tuple, TargetsCounterpart),
            INamedTypeSymbol Pair when AttributeRules.GetFullName(Pair.OriginalDefinition) == KeyValuePairName => GetPairElements(value, Pair, TargetsCounterpart),
            INamedTypeSymbol { IsRecord: true, DeclaringSyntaxReferences.IsEmpty: false } Record => GetRecordElements(value, Record, TargetsCounterpart),
            _ => throw UnsupportedException.Create(UnsupportedCode.UnsupportedDeconstruction, $"The deconstruction of {targets.Syntax} calls a Deconstruct method.", targets.Syntax.GetLocation()),
        };
    }

    private static List<(DafnyWriter Element, ITypeSymbol Type)> GetTupleElements(DafnyWriter value, INamedTypeSymbol tuple, Counterpart counterpart)
    {
        List<(DafnyWriter Element, ITypeSymbol Type)> ElementList = [];

        for (int i = 0; i < tuple.TupleElements.Length; i++)
        {
            DafnyWriter Element = new();

            Element.Append(value);
            Element.WriteText($".{i.ToString(CultureInfo.InvariantCulture)}", counterpart);
            ElementList.Add((Element, tuple.TupleElements[i].Type));
        }

        return ElementList;
    }

    // KeyValuePair<TKey, TValue>.Deconstruct gives Key and Value, which are framework functions.
    private List<(DafnyWriter Element, ITypeSymbol Type)> GetPairElements(DafnyWriter value, INamedTypeSymbol pair, Counterpart counterpart)
    {
        List<(DafnyWriter Element, ITypeSymbol Type)> ElementList = [];

        foreach (string PropertyName in KeyValuePairPropertyNameList)
        {
            IPropertySymbol Property = pair.GetMembers(PropertyName).OfType<IPropertySymbol>().First();
            IMethodSymbol Getter = Property.GetMethod ?? throw new InvalidOperationException($"The property {Property.Name} has no get accessor.");

            ElementList.Add((GetGetterCall(value, names.GetFrameworkMemberName(Getter), counterpart), Property.Type));
        }

        return ElementList;
    }

    // The Deconstruct method of a positional record gives the properties of its parameters.
    private List<(DafnyWriter Element, ITypeSymbol Type)> GetRecordElements(DafnyWriter value, INamedTypeSymbol record, Counterpart counterpart)
    {
        List<(DafnyWriter Element, ITypeSymbol Type)> ElementList = [];

        foreach (ParameterSyntax Parameter in DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(record.OriginalDefinition).SelectMany(p => p.ParameterList?.Parameters ?? default))
        {
            IPropertySymbol Property = DeclarationRules.GetPositionalProperty(record.OriginalDefinition, Parameter) ?? throw new InvalidOperationException($"The parameter {Parameter.Identifier} has no property.");
            IMethodSymbol Getter = Property.GetMethod ?? throw new InvalidOperationException($"The property {Property.Name} has no get accessor.");
            string GetterName = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(Getter)), Getter.Name, Location.None);

            ElementList.Add((GetGetterCall(value, GetterName, counterpart), record.GetMembers(Property.Name).OfType<IPropertySymbol>().First().Type));
        }

        return ElementList;
    }

    private static DafnyWriter GetGetterCall(DafnyWriter value, string getterName, Counterpart counterpart)
    {
        DafnyWriter Call = new();

        Call.Append(value);
        Call.Write(".", counterpart);
        Call.Write(getterName, counterpart);
        Call.WriteText("()", counterpart);
        return Call;
    }

    // Compares two values as C# compares two elements: with their type if it is the same, or after the conversion of each value to the nullable value type or
    // to the common integer type. Nullable values and tuples are compared here even if their type is the same, down to values that are neither.
    private void WriteMixedEquality(DafnyWriter writer, ITupleBinaryOperation binary, TupleOperand left, TupleOperand right, Counterpart counterpart)
    {
        if (left.IsNull || right.IsNull)
        {
            WriteNullEquality(writer, binary, left, right, counterpart);
        }
        else if (left.IsNullable || right.IsNullable)
        {
            EqualityWriter.WriteNullableEquality(writer,
                                                 p => left.WriteNullable(p, counterpart),
                                                 p => right.WriteNullable(p, counterpart),
                                                 (p, leftValue, rightValue) => WriteMixedEquality(p, binary, left.GetValue(leftValue), right.GetValue(rightValue), counterpart),
                                                 counterpart);
        }
        else if (left.Length > 0 && left.Length == right.Length)
        {
            WriteElementEqualities(writer, binary, left, right, counterpart);
        }
        else if (left.Type is ITypeSymbol LeftType && right.Type is ITypeSymbol RightType && TypeRules.IsSameIgnoringTupleNames(LeftType, RightType))
        {
            WriteSameTypeEquality(writer, binary, LeftType, left, right, counterpart);
        }
        else
        {
            WriteNumericEquality(writer, binary, left, right, counterpart);
        }
    }

    // <<x>>.NoValue? for null compared with a value of a nullable value type, and true for null compared with null.
    private static void WriteNullEquality(DafnyWriter writer, ITupleBinaryOperation binary, TupleOperand left, TupleOperand right, Counterpart counterpart)
    {
        TupleOperand Other = left.IsNull ? right : left;

        if (Other.IsNull)
        {
            writer.Write("true", counterpart);
            return;
        }

        if (!Other.IsNullable)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The comparison {binary.Syntax} compares a tuple element of type {Other.Type?.ToDisplayString()} with null.", binary.Syntax.GetLocation());

        Other.Write(writer);
        writer.WriteText(".NoValue?", counterpart);
    }

    // (<<equality1>> && ... && <<equalityN>>) for tuples whose element types differ.
    private void WriteElementEqualities(DafnyWriter writer, ITupleBinaryOperation binary, TupleOperand left, TupleOperand right, Counterpart counterpart)
    {
        writer.Write("(", counterpart);

        for (int i = 0; i < left.Length; i++)
        {
            if (i > 0)
                writer.WriteText(" && ", counterpart);

            WriteMixedEquality(writer, binary, left.GetElement(i, counterpart), right.GetElement(i, counterpart), counterpart);
        }

        writer.Write(")", counterpart);
    }

    // The == operator of C# finds that NaN is different from itself, unlike the equality of records, which EqualityWriter writes.
    private void WriteSameTypeEquality(DafnyWriter writer, ITupleBinaryOperation binary, ITypeSymbol type, TupleOperand left, TupleOperand right, Counterpart counterpart)
    {
        if (!TypeRules.IsFloatType(type))
        {
            equalities.WriteEquality(writer, type, left.Write, right.Write, counterpart, binary.Syntax.GetLocation());
            return;
        }

        writer.WriteText($"{OperatorRules.FloatComparisonTable[BinaryOperatorKind.Equals]}(", counterpart);
        left.Write(writer);
        writer.WriteText(", ", counterpart);
        right.Write(writer);
        writer.Write(")", counterpart);
    }

    // Values of different integer types are converted to their common type, as C# does.
    private void WriteNumericEquality(DafnyWriter writer, ITupleBinaryOperation binary, TupleOperand left, TupleOperand right, Counterpart counterpart)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();

        if (left.Type is not ITypeSymbol LeftType || right.Type is not ITypeSymbol RightType || !TypeRules.IsNumericSource(LeftType) || !TypeRules.IsNumericSource(RightType))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The comparison {binary.Syntax} compares tuple elements of types {left.Type?.ToDisplayString()} and {right.Type?.ToDisplayString()}.", BinaryLocation);

        Compilation Compilation = sources.GetSemanticModel(binary.Syntax.SyntaxTree).Compilation;
        ITypeSymbol CommonType = Compilation.ClassifyCommonConversion(LeftType, RightType).IsImplicit ? RightType : LeftType;

        equalities.WriteEquality(writer,
                                 CommonType,
                                 p => conversions.WriteNumericConversion(p, left.Write, LeftType, CommonType, counterpart),
                                 p => conversions.WriteNumericConversion(p, right.Write, RightType, CommonType, counterpart),
                                 counterpart,
                                 BinaryLocation);
    }
}
