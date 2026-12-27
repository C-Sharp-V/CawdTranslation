namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates interpolated strings (see the Interpolated Strings section of the specification).
/// </summary>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class InterpolatedStringWriter(EqualityWriter equalities, ErrorRecovery recovery, IValueWriter valueWriter)
{
    private const string StringLiteralName = "StringLiteral";
    private const string IntegerTextName = "IntegerText";

    /// <summary>
    /// Writes an interpolated string, as the concatenation of its parts, where consecutive texts are joined.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="interpolated">The interpolated string.</param>
    /// <exception cref="UnsupportedException">A hole is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;part1&gt;&gt; + &lt;&lt;part2&gt;&gt; + ... + &lt;&lt;partN&gt;&gt;, with the + operator on strings, where consecutive texts are joined, and a single hole is "" + &lt;&lt;hole&gt;&gt;.
    /// </remarks>
    public void WriteInterpolatedString(DafnyWriter writer, IInterpolatedStringOperation interpolated)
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
            if (!TryGetSupportedHole(Part, out IOperation? Hole, out ITypeSymbol? HoleType))
            {
                recovery.WriteSibling(ref IsAbandoned, () => throw UnsupportedException.Create(UnsupportedCode.InterpolatedString, $"The hole {Part.Syntax} of an interpolated string is not a string, a char or an integer, or has an alignment or a format.", Part.Syntax.GetLocation()));
                continue;
            }

            AddTextPart(PartList, ref Text, ref TextOperation);
            PartList.Add(p => recovery.WriteSibling(ref IsAbandoned, () => WriteHole(p, Hole, HoleType)));
        }

        // The supported holes are still written, for their own unsupported features, but the concatenation lacks the unsupported holes.
        if (IsAbandoned)
        {
            foreach (Action<DafnyWriter> WritePart in PartList)
                WritePart(new DafnyWriter());

            ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
        }

        AddTextPart(PartList, ref Text, ref TextOperation);

        if (PartList.Count == 1)
            PartList.Insert(0, WriteTextPart(string.Empty, DollarCounterpart));

        WriteConcatenation(writer, StringType, PartList, PartList.Count, DollarCounterpart, StringLocation);
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
    }

    // A hole of type string, char, or an integer type other than nint and nuint.
    private static bool IsSupportedHoleType(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_String or SpecialType.System_Char || (TypeRules.IsIntegerType(type) && type.SpecialType is not (SpecialType.System_IntPtr or SpecialType.System_UIntPtr));

    private static bool TryGetSupportedHole(IInterpolatedStringContentOperation part, [NotNullWhen(true)] out IOperation? expression, [NotNullWhen(true)] out ITypeSymbol? type)
    {
        expression = (part as IInterpolationOperation)?.Expression;
        type = expression?.Type;

        return part is IInterpolationOperation { Alignment: null, FormatString: null } && expression is not null && type is not null && IsSupportedHoleType(type);
    }

    // Adds the text that precedes a hole or the end of the string, if any.
    private static void AddTextPart(List<Action<DafnyWriter>> partList, ref string text, ref IOperation? textOperation)
    {
        if (textOperation is not null)
            partList.Add(WriteTextPart(text, Counterpart.Of(textOperation.Syntax)));

        text = string.Empty;
        textOperation = null;
    }

    private static Action<DafnyWriter> WriteTextPart(string text, Counterpart counterpart)
        => p => p.WriteText(ValueText.FormatConstant(text), counterpart);

    // <<hole>> for a string, StringLiteral([<<hole>>]) for a char, which is formatted as itself whatever the culture, and IntegerText(<<hole>> as int) for an
    // integer, whose text depends on the current culture for a negative value.
    private void WriteHole(DafnyWriter writer, IOperation expression, ITypeSymbol type)
    {
        Counterpart HoleCounterpart = Counterpart.Of(expression.Syntax);

        if (type.SpecialType == SpecialType.System_String)
        {
            valueWriter.WriteValue(writer, expression);
            return;
        }

        if (type.SpecialType == SpecialType.System_Char)
        {
            writer.WriteText($"{StringLiteralName}([", HoleCounterpart);
            valueWriter.WriteValue(writer, expression);
            writer.WriteText("])", HoleCounterpart);
            return;
        }

        writer.WriteText($"{IntegerTextName}(", HoleCounterpart);
        valueWriter.WriteValue(writer, expression);
        writer.WriteText(" as int)", HoleCounterpart);
    }

    // Concat(Concat(<<part1>>, <<part2>>), <<part3>>), from left to right.
    private void WriteConcatenation(DafnyWriter writer, INamedTypeSymbol stringType, List<Action<DafnyWriter>> partList, int count, Counterpart counterpart, Location location)
    {
        if (count == 1)
        {
            partList[0](writer);
            return;
        }

        equalities.WriteStringFunction(writer, stringType, MethodAnalysis.ConcatName, p => WriteConcatenation(p, stringType, partList, count - 1, counterpart, location), partList[count - 1], counterpart, location, "an interpolated string");
    }
}
