namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates tuple literals, tuple elements, the comparison of tuples, and deconstructions (see the Tuples and Deconstruction sections of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string ItemPrefix = "Item";
    private const string KeyValuePairName = "System.Collections.Generic.KeyValuePair`2";

    private static readonly ImmutableArray<string> KeyValuePairPropertyNameList = ["Key", "Value"];

    // (<<element1>>, ..., <<elementN>>)
    private void WriteTupleLiteral(DafnyWriter writer, ITupleOperation tuple)
    {
        Counterpart TupleCounterpart = Counterpart.Of(tuple.Syntax);

        if (tuple.Elements.Length is < 2 or > 7)
            throw UnsupportedException.Create(UnsupportedCode.TupleArity, $"The tuple {tuple.Syntax} doesn't have between 2 and 7 elements.", tuple.Syntax.GetLocation());

        writer.Write("(", TupleCounterpart);

        for (int i = 0; i < tuple.Elements.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", TupleCounterpart);

            WriteValue(writer, tuple.Elements[i]);
        }

        writer.Write(")", TupleCounterpart);
    }

    private static bool IsTupleElement(IFieldSymbol field)
        => field.ContainingType.IsTupleType;

    // The position of an element in its tuple, from 0, given by the name ItemN of the field that corresponds to it.
    private static int GetTupleIndex(IFieldSymbol field)
    {
        IFieldSymbol Item = field.CorrespondingTupleField ?? field;

        return int.Parse(Item.Name[ItemPrefix.Length..], CultureInfo.InvariantCulture) - 1;
    }

    // <<tuple>>.<<i - 1>>
    private void WriteTupleElement(DafnyWriter writer, IFieldReferenceOperation field)
    {
        Counterpart NameCounterpart = field.Syntax is MemberAccessExpressionSyntax Access ? Counterpart.Of(Access.Name) : Counterpart.Of(field.Syntax);

        WriteValue(writer, field.Instance ?? throw new InvalidOperationException($"The tuple element {field.Syntax} has no tuple."));
        writer.WriteText($".{GetTupleIndex(field.Field).ToString(CultureInfo.InvariantCulture)}", NameCounterpart);
    }

    // The comparison of the elements one by one, preceded by ! for !=.
    private void WriteTupleBinary(DafnyWriter writer, ITupleBinaryOperation binary)
    {
        Counterpart OperatorCounterpart = binary.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(binary.Syntax);

        // C# converts the operands to a common tuple type, and the translation compares the elements of the operands with their own types.
        IOperation LeftOperand = StripImplicitConversion(binary.LeftOperand);
        IOperation RightOperand = StripImplicitConversion(binary.RightOperand);
        ITypeSymbol Type = GetDeclaredType(LeftOperand);
        ITypeSymbol RightType = GetDeclaredType(RightOperand);
        DafnyWriter Left = new();
        DafnyWriter Right = new();

        WriteValue(Left, LeftOperand);
        WriteValue(Right, RightOperand);

        if (binary.OperatorKind == BinaryOperatorKind.NotEquals)
            writer.Write("!", OperatorCounterpart);

        if (GetTupleUnderlyingType(Type).Equals(GetTupleUnderlyingType(RightType), SymbolEqualityComparer.Default))
            WriteEquality(writer, Type, p => p.Append(Left), p => p.Append(Right), OperatorCounterpart, binary.Syntax.GetLocation());
        else
            WriteMixedTupleEquality(writer, binary, (INamedTypeSymbol)Type, (INamedTypeSymbol)RightType, Left, Right, OperatorCounterpart);
    }

    // (<<equality1>> && ... && <<equalityN>>) for tuples whose element types differ, where elements of different integer types are converted to their common
    // type, as C# does.
    private void WriteMixedTupleEquality(DafnyWriter writer, ITupleBinaryOperation binary, INamedTypeSymbol leftType, INamedTypeSymbol rightType, DafnyWriter left, DafnyWriter right, Counterpart counterpart)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();
        Compilation Compilation = GetSemanticModel(binary.Syntax.SyntaxTree).Compilation;

        writer.Write("(", counterpart);

        for (int i = 0; i < leftType.TupleElements.Length; i++)
        {
            ITypeSymbol LeftElementType = leftType.TupleElements[i].Type;
            ITypeSymbol RightElementType = rightType.TupleElements[i].Type;
            string Index = $".{i.ToString(CultureInfo.InvariantCulture)}";

            if (i > 0)
                writer.WriteText(" && ", counterpart);

            if (LeftElementType.Equals(RightElementType, SymbolEqualityComparer.Default))
            {
                WriteEquality(writer, LeftElementType, p => WriteTupleElement(p, left, Index, counterpart), p => WriteTupleElement(p, right, Index, counterpart), counterpart, BinaryLocation);
                continue;
            }

            if (IsNullableOf(LeftElementType, RightElementType) || IsNullableOf(RightElementType, LeftElementType))
            {
                bool IsLeftNullable = IsNullableOf(LeftElementType, RightElementType);

                WriteEquality(writer,
                              IsLeftNullable ? LeftElementType : RightElementType,
                              p => WriteTupleElement(p, left, Index, isWrapped: !IsLeftNullable, counterpart),
                              p => WriteTupleElement(p, right, Index, isWrapped: IsLeftNullable, counterpart),
                              counterpart,
                              BinaryLocation);
                continue;
            }

            if (!IsNumericSource(LeftElementType) || !IsNumericSource(RightElementType))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The comparison {binary.Syntax} compares tuple elements of types {LeftElementType.ToDisplayString()} and {RightElementType.ToDisplayString()}.", BinaryLocation);

            ITypeSymbol CommonType = Compilation.ClassifyCommonConversion(LeftElementType, RightElementType).IsImplicit ? RightElementType : LeftElementType;

            WriteEquality(writer,
                          CommonType,
                          p => WriteNumericConversion(p, q => WriteTupleElement(q, left, Index, counterpart), LeftElementType, CommonType, counterpart),
                          p => WriteNumericConversion(p, q => WriteTupleElement(q, right, Index, counterpart), RightElementType, CommonType, counterpart),
                          counterpart,
                          BinaryLocation);
        }

        writer.Write(")", counterpart);
    }

    private static void WriteTupleElement(DafnyWriter writer, DafnyWriter tuple, string index, Counterpart counterpart)
    {
        writer.Append(tuple);
        writer.WriteText(index, counterpart);
    }

    // The element, or HasValue(<<element>>) for an element compared with an element of the nullable value type.
    private static void WriteTupleElement(DafnyWriter writer, DafnyWriter tuple, string index, bool isWrapped, Counterpart counterpart)
    {
        if (!isWrapped)
        {
            WriteTupleElement(writer, tuple, index, counterpart);
            return;
        }

        writer.WriteText("HasValue(", counterpart);
        WriteTupleElement(writer, tuple, index, counterpart);
        writer.Write(")", counterpart);
    }

    // The element names of a tuple type are not part of its translation.
    private static ITypeSymbol GetTupleUnderlyingType(ITypeSymbol type)
        => type is INamedTypeSymbol { TupleUnderlyingType: INamedTypeSymbol Underlying } ? Underlying : type;

    // var <<temporary>>: <<type>> := <<value>>; followed by the assignments of the targets.
    private void WriteDeconstruction(BodyContext context, IDeconstructionAssignmentOperation deconstruction)
    {
        ITypeSymbol Type = GetDeclaredType(deconstruction.Value);
        DafnyWriter Value = WriteValueTemporary(context, TranslateValue(context, deconstruction.Value, isDirect: true), Type, Counterpart.Of(deconstruction.Value.Syntax), deconstruction.Syntax.GetLocation());

        WriteDeconstructionTargets(context, GetTargetTuple(deconstruction.Target), Value, Type);
    }

    private static ITupleOperation GetTargetTuple(IOperation target)
        => target switch
        {
            ITupleOperation Tuple => Tuple,
            IDeclarationExpressionOperation { Expression: ITupleOperation Tuple } => Tuple,
            _ => throw new InvalidOperationException($"The deconstruction target {target.Syntax} is not a tuple."),
        };

    /// <summary>
    /// Writes the assignments of the targets of a deconstruction, from the elements of a tuple or the positional properties of a record.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="targets">The targets.</param>
    /// <param name="value">The translated value, a temporary variable.</param>
    /// <param name="type">The type of the value.</param>
    /// <exception cref="UnsupportedException">The value is not a tuple, a record or a readonly record structure, or a target is not supported.</exception>
    private void WriteDeconstructionTargets(BodyContext context, ITupleOperation targets, DafnyWriter value, ITypeSymbol type)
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
                    WriteDeconstructionTargets(context, GetTargetTuple(Target), WriteValueTemporary(context, Element, ElementType, TargetCounterpart, Target.Syntax.GetLocation()), ElementType);
                    break;
                case ILocalReferenceOperation Declared when Declared.IsDeclaration:
                    WriteTemporary(context, GetLocalName(Declared.Local), p => WriteType(p, Declared.Local.Type, TargetCounterpart, Target.Syntax.GetLocation()), Element, TargetCounterpart);
                    break;
                case IDeclarationExpressionOperation { Expression: ILocalReferenceOperation Typed }:
                    WriteTemporary(context, GetLocalName(Typed.Local), p => WriteType(p, Typed.Local.Type, TargetCounterpart, Target.Syntax.GetLocation()), Element, TargetCounterpart);
                    break;
                case ILocalReferenceOperation Local:
                    context.Writer.Write(GetLocalName(Local.Local), TargetCounterpart);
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

    // <<temporary>>.<<i - 1>> for a tuple, and the read of the positional property of a record or a readonly record structure.
    private List<(DafnyWriter Element, ITypeSymbol Type)> GetDeconstructedElements(DafnyWriter value, ITypeSymbol type, IOperation targets)
    {
        Counterpart TargetsCounterpart = Counterpart.Of(targets.Syntax);
        List<(DafnyWriter Element, ITypeSymbol Type)> ElementList = [];

        if (type is INamedTypeSymbol { IsTupleType: true } Tuple)
        {
            for (int i = 0; i < Tuple.TupleElements.Length; i++)
            {
                DafnyWriter Element = new();

                Element.Append(value);
                Element.WriteText($".{i.ToString(CultureInfo.InvariantCulture)}", TargetsCounterpart);
                ElementList.Add((Element, Tuple.TupleElements[i].Type));
            }

            return ElementList;
        }

        // KeyValuePair<TKey, TValue>.Deconstruct gives Key and Value, which are framework functions.
        if (type is INamedTypeSymbol Pair && AttributeRules.GetFullName(Pair.OriginalDefinition) == KeyValuePairName)
        {
            foreach (string PropertyName in KeyValuePairPropertyNameList)
            {
                IPropertySymbol Property = Pair.GetMembers(PropertyName).OfType<IPropertySymbol>().First();
                IMethodSymbol Getter = Property.GetMethod ?? throw new InvalidOperationException($"The property {Property.Name} has no get accessor.");
                DafnyWriter Element = new();

                Element.Append(value);
                Element.Write(".", TargetsCounterpart);
                Element.Write(GetFrameworkMemberName(Getter), TargetsCounterpart);
                Element.WriteText("()", TargetsCounterpart);
                ElementList.Add((Element, Property.Type));
            }

            return ElementList;
        }

        if (type is not INamedTypeSymbol { IsRecord: true } Record || Record.DeclaringSyntaxReferences.IsEmpty)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDeconstruction, $"The deconstruction of {targets.Syntax} calls a Deconstruct method.", targets.Syntax.GetLocation());

        foreach (ParameterSyntax Parameter in GetDeclarations<TypeDeclarationSyntax>(Record.OriginalDefinition).SelectMany(p => p.ParameterList?.Parameters ?? default))
        {
            IPropertySymbol Property = GetPositionalProperty(Record.OriginalDefinition, Parameter) ?? throw new InvalidOperationException($"The parameter {Parameter.Identifier} has no property.");
            IMethodSymbol Getter = Property.GetMethod ?? throw new InvalidOperationException($"The property {Property.Name} has no get accessor.");
            DafnyWriter Element = new();

            Element.Append(value);
            Element.Write(".", TargetsCounterpart);
            Element.Write(GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(Getter)), Getter.Name, Location.None), TargetsCounterpart);
            Element.WriteText("()", TargetsCounterpart);
            ElementList.Add((Element, Record.GetMembers(Property.Name).OfType<IPropertySymbol>().First().Type));
        }

        return ElementList;
    }
}
