namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates null-conditional operators, indices from the end and ranges, and interpolated strings (see the Null-Conditional Operators, Ranges and Indices
/// From the End, and Interpolated Strings sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string SubstringName = "Substring";
    private const string CharsName = "get_Chars";

    // The receivers of the null-conditional operators being translated, which replace their placeholder in the access.
    private readonly Stack<DafnyWriter> ConditionalReceiverStack = new();

    // The receiver of a null-conditional operator, evaluated once: into a temporary variable if it is not a local variable, a parameter or a constant.
    private DafnyWriter TranslateConditionalReceiver(IConditionalAccessOperation access, out ITypeSymbol receiverType)
    {
        receiverType = OperationRules.GetDeclaredType(access.Operation);

        if (!(receiverType.TypeKind is TypeKind.Class or TypeKind.Interface or TypeKind.Array || TypeRules.IsClosureType(receiverType) || TypeRules.IsNullableValueType(receiverType)))
            throw UnsupportedException.Create(UnsupportedCode.NullConditional, $"The receiver of {access.Syntax} has a type that is not supported.", access.Syntax.GetLocation());

        DafnyWriter Receiver = new();
        WriteValue(Receiver, access.Operation);

        return access.Operation is ILocalReferenceOperation or IParameterReferenceOperation || access.Operation.ConstantValue.HasValue
            ? Receiver
            : Hoister.WriteValueTemporary(Hoister.GetCurrentBody(access), Receiver, receiverType, Counterpart.Of(access.Operation.Syntax), access.Syntax.GetLocation());
    }

    private static Counterpart GetQuestionCounterpart(IConditionalAccessOperation access)
        => access.Syntax is ConditionalAccessExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(access.Syntax);

    // The test of the receiver, and the value to which the access is applied: r != null and r, or r.HasValue? and r.Value. A receiver that cannot be null has no test.
    private static DafnyWriter? GetConditionalTest(DafnyWriter receiver, ITypeSymbol receiverType, Counterpart counterpart, out DafnyWriter target)
    {
        DafnyWriter Test = new();

        target = new();
        target.Append(receiver);

        if (TypeRules.IsNullableValueType(receiverType) || (TypeRules.IsExternalValueType(receiverType) && TypeRules.CanBeNull(receiverType)))
        {
            target.WriteText(".Value", counterpart);
            Test.Append(receiver);
            Test.WriteText(".HasValue?", counterpart);
            return Test;
        }

        if (!TypeRules.CanBeNull(receiverType))
            return null;

        Test.Append(receiver);
        Test.WriteText(" != null", counterpart);
        return Test;
    }

    // (if <<test>> then <<access>> else <<none>>), or the hoisted conditional evaluation if the access contains a hoisted part.
    private void WriteConditionalAccess(DafnyWriter writer, IConditionalAccessOperation access)
    {
        Counterpart Question = GetQuestionCounterpart(access);
        DafnyWriter Receiver = TranslateConditionalReceiver(access, out ITypeSymbol ReceiverType);
        DafnyWriter? Test = GetConditionalTest(Receiver, ReceiverType, Question, out DafnyWriter Target);
        ITypeSymbol Type = access.Type ?? throw new InvalidOperationException($"The expression {access.Syntax} has no type.");
        bool IsExternal = TypeRules.IsExternalValueType(Type);
        bool IsWrapped = (TypeRules.IsNullableValueType(Type) && !TypeRules.IsNullableValueType(access.WhenNotNull.Type)) || (IsExternal && !NullableWriter.IsNullableExternalValue(access.WhenNotNull));

        if (Test is null)
        {
            WriteAccessValue(writer, access, Target, IsWrapped, Question);
            return;
        }

        string None = TypeRules.IsNullableValueType(Type) || IsExternal ? "NoValue" : "null";

        if (NeedsConditionalHoisting(access))
        {
            BodyContext Context = Hoister.GetCurrentBody(access);
            DafnyWriter Main = Context.Writer;
            string Temporary = Context.CreateTemporary();

            BodyText.WriteTemporary(Context, Temporary, p => Types.WriteType(p, Type, Question, access.Syntax.GetLocation()), value: null, Question);
            Main.WriteText("if ", Question);
            Main.Append(Test);
            Main.WriteLine();
            BodyText.WriteInBlock(Main, Question, () =>
            {
                DafnyWriter Value = new();

                WriteAccessValue(Value, access, Target, IsWrapped, Question);
                Main.WriteText($"{Temporary} := ", Question);
                Main.Append(Value);
                Main.Write(";", Question);
                Main.WriteLine();
            });
            Main.Write("else", Question);
            Main.WriteLine();
            BodyText.WriteInBlock(Main, Question, () =>
            {
                Main.WriteText($"{Temporary} := {None};", Question);
                Main.WriteLine();
            });
            writer.Write(Temporary, Question);
            return;
        }

        writer.WriteText("(if ", Question);
        writer.Append(Test);
        writer.WriteText(" then ", Question);
        WriteAccessValue(writer, access, Target, IsWrapped, Question);
        writer.WriteText($" else {None})", Question);
    }

    // The access is hoisted if it contains a hoisted part or a hoisted read, or a nested null-conditional operator whose receiver is evaluated into a temporary
    // variable, which must be evaluated only when the receiver of this operator is not null.
    private bool NeedsConditionalHoisting(IConditionalAccessOperation access)
        => Hoister.IsHoistedOperand(access.WhenNotNull) ||
           access.WhenNotNull.DescendantsAndSelf().OfType<IConditionalAccessOperation>().Any(p => p.Operation is not (ILocalReferenceOperation or IParameterReferenceOperation) && !p.Operation.ConstantValue.HasValue);

    // The access applied to the receiver, converted to the nullable value type of the expression if needed.
    private void WriteAccessValue(DafnyWriter writer, IConditionalAccessOperation access, DafnyWriter target, bool isWrapped, Counterpart counterpart)
    {
        if (isWrapped)
            writer.WriteText("HasValue(", counterpart);

        ConditionalReceiverStack.Push(target);

        try
        {
            WriteValue(writer, access.WhenNotNull);
        }
        finally
        {
            _ = ConditionalReceiverStack.Pop();
        }

        if (isWrapped)
            writer.Write(")", counterpart);
    }

    // if <<test>> { <<access>>; }, for a null-conditional call of a method that returns void.
    private void WriteConditionalStatement(BodyContext context, IConditionalAccessOperation access, Counterpart semicolon)
    {
        Counterpart Question = GetQuestionCounterpart(access);
        DafnyWriter Receiver = TranslateConditionalReceiver(access, out ITypeSymbol ReceiverType);
        DafnyWriter? Test = GetConditionalTest(Receiver, ReceiverType, Question, out DafnyWriter Target);

        void WriteAccess()
        {
            ConditionalReceiverStack.Push(Target);

            try
            {
                WriteExpressionStatement(context, access.WhenNotNull, semicolon);
            }
            finally
            {
                _ = ConditionalReceiverStack.Pop();
            }
        }

        if (Test is null)
        {
            WriteAccess();
            return;
        }

        context.Writer.WriteText("if ", Question);
        context.Writer.Append(Test);
        context.Writer.WriteLine();
        BodyText.WriteInBlock(context.Writer, Question, WriteAccess);
    }

    private void WriteConditionalReceiver(DafnyWriter writer, IConditionalAccessInstanceOperation instance)
    {
        if (ConditionalReceiverStack.Count == 0)
            throw new InvalidOperationException($"The conditional access {instance.Syntax} has no receiver.");

        writer.Append(ConditionalReceiverStack.Peek());
    }

    // The receiver of an index from the end or a range is used several times: it is evaluated into a temporary variable if it is not a local variable, a
    // parameter or a constant.
    private DafnyWriter TranslateIndexedReceiver(IOperation receiver, Location location)
    {
        DafnyWriter Value = new();
        WriteValue(Value, receiver);

        // In a lambda that computes a value, a condition or the expression of a function, nothing is hoisted: the receiver is an expression without effect, and
        // writing it several times is equivalent to evaluating it once.
        bool IsInExpression = !State.IsHoistingPossible;

        return IsInExpression || receiver is ILocalReferenceOperation or IParameterReferenceOperation || receiver.ConstantValue.HasValue
            ? Value
            : Hoister.WriteValueTemporary(Hoister.GetCurrentBody(receiver), Value, OperationRules.GetDeclaredType(receiver), Counterpart.Of(receiver.Syntax), location);
    }

    // ArrayLength(<<receiver>>) for an array, and the call of the framework function get_Length for a string or a span.
    private void WriteLengthOf(DafnyWriter writer, DafnyWriter receiver, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (type is IArrayTypeSymbol)
        {
            writer.WriteText("ArrayLength(", counterpart);
            writer.Append(receiver);
            writer.Write(")", counterpart);
            return;
        }

        writer.Append(receiver);
        writer.Write(".", counterpart);
        writer.Write(GetIndexedFunctionName((INamedTypeSymbol)type, LengthGetterName, 0, location), counterpart);
        writer.WriteText("()", counterpart);
    }

    // The name of a framework function of System.String or of a span with a number of parameters: get_Length, the getter of the indexer, or a method whose
    // parameters are integers.
    private string GetIndexedFunctionName(INamedTypeSymbol type, string name, int parameterCount, Location location)
    {
        IMethodSymbol? Function = name == LengthGetterName
            ? type.GetMembers(MemberRules.LengthName).OfType<IPropertySymbol>().FirstOrDefault()?.GetMethod
            : name is CharsName or ItemGetterName
                ? type.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(p => p.IsIndexer)?.GetMethod
                : type.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(p => p.Parameters.Length == parameterCount && p.Parameters.All(q => q.Type.SpecialType == SpecialType.System_Int32));

        return Function is not null && Framework.IsFunction(Function, out _)
            ? Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(Function.OriginalDefinition)), Function.Name, location)
            : throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index or the range needs the framework function {name} of {type.ContainingNamespace.ToDisplayString()}.{type.Name}.", location);
    }

    // An index: (<<length>> - <<k>>) for ^k, and the value otherwise. A value of type System.Index is not supported.
    private void WriteIndex(DafnyWriter writer, IOperation index, Action<DafnyWriter> length, Counterpart counterpart)
    {
        if (index is IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat } Hat)
        {
            writer.Write("(", counterpart);
            length(writer);
            writer.WriteText(" - ", counterpart);
            WriteValue(writer, Hat.Operand);
            writer.Write(")", counterpart);
            return;
        }

        IOperation Value = OperationRules.StripImplicitConversion(index);

        if (Value.Type is not ITypeSymbol Type || !TypeRules.IsIntegerType(Type))
            throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index {index.Syntax} is a value of type System.Index or System.Range.", index.Syntax.GetLocation());

        WriteValue(writer, Value);
    }

    // <<array>>[(<<length>> - <<k>>)], or the creation of an array from the slice of a range.
    private void WriteArrayIndexOrRange(DafnyWriter writer, IArrayElementReferenceOperation element)
    {
        IOperation Index = element.Indices[0];
        Counterpart IndexCounterpart = Counterpart.Of(Index.Syntax);
        Location ElementLocation = element.Syntax.GetLocation();
        ITypeSymbol ArrayType = OperationRules.GetDeclaredType(element.ArrayReference);
        DafnyWriter Receiver = TranslateIndexedReceiver(element.ArrayReference, ElementLocation);

        void Length(DafnyWriter p)
        {
            WriteLengthOf(p, Receiver, ArrayType, IndexCounterpart, ElementLocation);
        }

        if (Index is not IRangeOperation Range)
        {
            DafnyWriter Value = new();

            WriteIndex(Value, Index, Length, IndexCounterpart);
            WriteArrayElement(writer, element, Receiver, Value);
            return;
        }

        BodyContext Context = Hoister.GetCurrentBody(element);
        ITypeSymbol ElementType = ((IArrayTypeSymbol)ArrayType).ElementType;
        DafnyWriter Slice = new();

        Slice.Append(Receiver);
        Slice.Write("[", IndexCounterpart);
        WriteRangeBound(Slice, Range.LeftOperand, Length, "0", IndexCounterpart);
        Slice.WriteText("..", IndexCounterpart);
        WriteRangeBound(Slice, Range.RightOperand, Length, null, IndexCounterpart);
        Slice.Write("]", IndexCounterpart);

        string Temporary = Context.CreateTemporary();
        DafnyWriter Creation = new();

        BodyText.WriteTemporary(Context, Temporary, p => Types.WriteSequenceType(p, ElementType, IndexCounterpart, ElementLocation), Slice, IndexCounterpart);
        Creation.Write("new", IndexCounterpart);
        Creation.WriteSpace();
        Types.WriteType(Creation, ElementType, IndexCounterpart, ElementLocation);
        Creation.WriteText($"[|{Temporary}|](i requires 0 <= i < |{Temporary}| => {Temporary}[i])", IndexCounterpart);
        WriteCreationResult(writer, element, Creation, ArrayType);
    }

    // A bound of a range: the omitted value, the index, or (<<length>> - <<k>>) for ^k.
    private void WriteRangeBound(DafnyWriter writer, IOperation? bound, Action<DafnyWriter> length, string? omitted, Counterpart counterpart)
    {
        if (bound is not null)
            WriteIndex(writer, bound, length, counterpart);
        else if (omitted is not null)
            writer.Write(omitted, counterpart);
        else
            length(writer);
    }

    // <<string>>.<<#chars>>((<<length>> - <<k>>)) for ^k, and the call of Substring for a range. A span has get_Item and Slice instead.
    private void WriteImplicitIndexer(DafnyWriter writer, IImplicitIndexerReferenceOperation indexer)
    {
        Location IndexerLocation = indexer.Syntax.GetLocation();
        ITypeSymbol Type = OperationRules.GetDeclaredType(indexer.Instance);
        Counterpart IndexCounterpart = Counterpart.Of(indexer.Argument.Syntax);

        if (Type is not INamedTypeSymbol IndexedType || (IndexedType.SpecialType != SpecialType.System_String && !TypeRules.IsSpan(IndexedType)))
            throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index or the range of {indexer.Syntax} is applied to a type other than an array, a string or a span.", IndexerLocation);

        bool IsSpanIndexed = TypeRules.IsSpan(IndexedType);
        string ElementName = IsSpanIndexed ? ItemGetterName : CharsName;
        string RangeName = IsSpanIndexed ? SliceName : SubstringName;

        DafnyWriter Receiver = TranslateIndexedReceiver(indexer.Instance, IndexerLocation);

        void Length(DafnyWriter p)
        {
            WriteLengthOf(p, Receiver, Type, IndexCounterpart, IndexerLocation);
        }

        writer.Append(Receiver);
        writer.Write(".", IndexCounterpart);

        if (indexer.Argument is not IRangeOperation Range)
        {
            writer.Write(GetIndexedFunctionName(IndexedType, ElementName, 1, IndexerLocation), IndexCounterpart);
            writer.Write("(", IndexCounterpart);
            WriteIndex(writer, indexer.Argument, Length, IndexCounterpart);
            writer.Write(")", IndexCounterpart);
            return;
        }

        DafnyWriter Start = new();
        WriteRangeBound(Start, Range.LeftOperand, Length, "0", IndexCounterpart);

        if (Range.RightOperand is null)
        {
            writer.Write(GetIndexedFunctionName(IndexedType, RangeName, 1, IndexerLocation), IndexCounterpart);
            writer.Write("(", IndexCounterpart);
            writer.Append(Start);
            writer.Write(")", IndexCounterpart);
            return;
        }

        writer.Write(GetIndexedFunctionName(IndexedType, RangeName, 2, IndexerLocation), IndexCounterpart);
        writer.Write("(", IndexCounterpart);
        writer.Append(Start);
        writer.WriteText(", (", IndexCounterpart);
        WriteIndex(writer, Range.RightOperand, Length, IndexCounterpart);
        writer.WriteText(" - ", IndexCounterpart);
        writer.Append(Start);
        writer.WriteText("))", IndexCounterpart);
    }

    // <<part1>> + <<part2>> + ... + <<partN>>, with the + operator on strings, where consecutive texts are joined, and a single hole is "" + <<hole>>.
    private void WriteInterpolatedString(DafnyWriter writer, IInterpolatedStringOperation interpolated)
    {
        Counterpart DollarCounterpart = interpolated.Syntax is InterpolatedStringExpressionSyntax Syntax ? Counterpart.Of(Syntax.StringStartToken) : Counterpart.Of(interpolated.Syntax);
        Location StringLocation = interpolated.Syntax.GetLocation();
        INamedTypeSymbol StringType = interpolated.Type as INamedTypeSymbol ?? throw new InvalidOperationException($"The interpolated string {interpolated.Syntax} has no type.");
        List<Action<DafnyWriter>> PartList = [];
        string Text = string.Empty;
        IOperation? TextOperation = null;
        bool IsAbandoned = false;

        foreach (IInterpolatedStringContentOperation Part in interpolated.Parts)
        {
            if (Part is IInterpolatedStringTextOperation { Text.ConstantValue.Value: string PartText })
            {
                Text += PartText;
                TextOperation ??= Part;
                continue;
            }

            // Each hole that is not supported is reported, and the holes are still written.
            if (Part is not IInterpolationOperation { Alignment: null, FormatString: null } Hole || Hole.Expression.Type is not ITypeSymbol HoleType || !IsSupportedHoleType(HoleType))
            {
                Recovery.WriteSibling(ref IsAbandoned, () => throw UnsupportedException.Create(UnsupportedCode.InterpolatedString, $"The hole {Part.Syntax} of an interpolated string is not a string, a char or an integer, or has an alignment or a format.", Part.Syntax.GetLocation()));
                continue;
            }

            if (TextOperation is not null)
                PartList.Add(WriteTextPart(Text, Counterpart.Of(TextOperation.Syntax)));

            Text = string.Empty;
            TextOperation = null;
            PartList.Add(p => Recovery.WriteSibling(ref IsAbandoned, () => WriteHole(p, Hole.Expression, HoleType)));
        }

        // The supported holes are still written, for their own unsupported features, but the concatenation lacks the unsupported holes.
        if (IsAbandoned)
        {
            foreach (Action<DafnyWriter> WritePart in PartList)
                WritePart(new DafnyWriter());

            ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
        }

        if (TextOperation is not null)
            PartList.Add(WriteTextPart(Text, Counterpart.Of(TextOperation.Syntax)));

        if (PartList.Count == 1)
            PartList.Insert(0, WriteTextPart(string.Empty, DollarCounterpart));

        WriteConcatenation(writer, StringType, PartList, PartList.Count, DollarCounterpart, StringLocation);
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
    }

    // A hole of type string, char, or an integer type other than nint and nuint.
    private static bool IsSupportedHoleType(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_String or SpecialType.System_Char || (TypeRules.IsIntegerType(type) && type.SpecialType is not (SpecialType.System_IntPtr or SpecialType.System_UIntPtr));

    // <<hole>> for a string, StringLiteral([<<hole>>]) for a char, which is formatted as itself whatever the culture, and IntegerText(<<hole>> as int) for an
    // integer, whose text depends on the current culture for a negative value.
    private void WriteHole(DafnyWriter writer, IOperation expression, ITypeSymbol type)
    {
        Counterpart HoleCounterpart = Counterpart.Of(expression.Syntax);

        if (type.SpecialType == SpecialType.System_String)
        {
            WriteValue(writer, expression);
            return;
        }

        if (type.SpecialType == SpecialType.System_Char)
        {
            writer.WriteText($"{StringLiteralName}([", HoleCounterpart);
            WriteValue(writer, expression);
            writer.WriteText("])", HoleCounterpart);
            return;
        }

        writer.WriteText($"{IntegerTextName}(", HoleCounterpart);
        WriteValue(writer, expression);
        writer.WriteText(" as int)", HoleCounterpart);
    }

    private static Action<DafnyWriter> WriteTextPart(string text, Counterpart counterpart)
        => p => p.WriteText(ValueText.FormatConstant(text), counterpart);

    // Concat(Concat(<<part1>>, <<part2>>), <<part3>>), from left to right.
    private void WriteConcatenation(DafnyWriter writer, INamedTypeSymbol stringType, List<Action<DafnyWriter>> partList, int count, Counterpart counterpart, Location location)
    {
        if (count == 1)
        {
            partList[0](writer);
            return;
        }

        Equalities.WriteStringFunction(writer, stringType, MethodAnalysis.ConcatName, p => WriteConcatenation(p, stringType, partList, count - 1, counterpart, location), partList[count - 1], counterpart, location, "an interpolated string");
    }
}
