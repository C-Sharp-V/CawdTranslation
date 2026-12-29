namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the receivers, the type arguments and the arguments of calls (see the Calls section of the specification).
/// </summary>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="sequences">Translates sequences and LINQ calls.</param>
/// <param name="copiedSequences">Translates the elements that a collection copies.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ArgumentWriter(MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, ConversionWriter conversions, ErrorRecovery recovery, TranslationState state, SequenceWriter sequences, CopiedSequenceWriter copiedSequences, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes the receiver of a call, followed by a dot, with the conversion of a receiver of a type parameter type, or nothing for an implicit <c>this</c> and for <see langword="base"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="instance">The receiver, or <see langword="null"/>.</param>
    /// <param name="containingType">The type that declares the member.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="isBase">Whether the receiver is <see langword="base"/>.</param>
    /// <exception cref="UnsupportedException">The receiver is not supported.</exception>
    public void WriteReceiver(DafnyWriter writer, IOperation? instance, INamedTypeSymbol containingType, Counterpart counterpart, out bool isBase)
    {
        isBase = false;

        switch (instance)
        {
            // In the equality function of a record, this is the left parameter.
            case IInstanceReferenceOperation { Syntax: not BaseExpressionSyntax } when state.ThisReplacement is string Replacement:
                writer.WriteText(Replacement, Counterpart.Of(instance.Syntax));
                writer.Write(".", counterpart);
                break;

            // In a constructor of a structure, this is the value built from the local variables of the fields.
            case IInstanceReferenceOperation { Syntax: not BaseExpressionSyntax } when state.CurrentBody?.StructureValue is string StructureValue:
                writer.WriteText(StructureValue, Counterpart.Of(instance.Syntax));
                writer.Write(".", counterpart);
                break;
            case null or IInstanceReferenceOperation { IsImplicit: true }:
                break;
            case IInstanceReferenceOperation { Syntax: BaseExpressionSyntax }:
                isBase = true;
                break;
            case IInstanceReferenceOperation:
                writer.Write("this", Counterpart.Of(instance.Syntax));
                writer.Write(".", counterpart);
                break;
            case IOperation { Type: ITypeParameterSymbol }:
                Counterpart InstanceCounterpart = Counterpart.Of(instance.Syntax);

                writer.Write("(", InstanceCounterpart);
                valueWriter.WriteValue(writer, instance);
                writer.WriteText(" as ", InstanceCounterpart);
                conversions.WriteNonNullTypeName(writer, containingType, InstanceCounterpart, instance.Syntax.GetLocation());
                writer.Write(")", InstanceCounterpart);
                writer.Write(".", counterpart);
                break;

            // A constant of an integer type or of char is a number, which Dafny would read with the following dot as a decimal number, and whose type is
            // inferred: (<<constant>> as <<type>>). is written instead.
            case IOperation { ConstantValue.HasValue: true, Type.SpecialType: not SpecialType.System_Boolean and SpecialType ConstantType } when TypeRules.SpecialTypeNameTable.TryGetValue(ConstantType, out string? ConstantTypeName):
                Counterpart ConstantCounterpart = Counterpart.Of(instance.Syntax);

                writer.Write("(", ConstantCounterpart);
                valueWriter.WriteValue(writer, instance);
                writer.WriteText($" as {ConstantTypeName})", ConstantCounterpart);
                writer.Write(".", counterpart);
                break;
            default:
                valueWriter.WriteValue(writer, instance);
                writer.Write(".", counterpart);
                break;
        }
    }

    /// <summary>
    /// Writes the arguments of a call, in parentheses, in the order of the parameters, with the values of omitted optional arguments.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="extraValues">The values written after the arguments, such as those of the members of an initializer constructor, if any.</param>
    /// <param name="extraNames">The names written after the arguments, such as those of captured variables, if any.</param>
    /// <param name="leadingValue">The value written before the arguments, such as the receiver of an extension member, if any.</param>
    /// <param name="leadingParameter">The parameter that receives the leading value, if any.</param>
    /// <exception cref="UnsupportedException">An argument is not supported.</exception>
    public void WriteArguments(DafnyWriter writer, ImmutableArray<IArgumentOperation> arguments, Counterpart counterpart, List<IOperation>? extraValues = null, List<string>? extraNames = null, IOperation? leadingValue = null, IParameterSymbol? leadingParameter = null)
    {
        Dictionary<IArgumentOperation, DafnyWriter> HoistedTable = HoistArgumentsOutOfOrder(arguments);
        bool IsFirst = true;
        bool IsAbandoned = false;

        writer.Write("(", counterpart);

        // The receiver of an extension member is the first argument of its implementation method, and is evaluated first.
        if (leadingValue is not null)
        {
            recovery.WriteSibling(ref IsAbandoned, () => WriteLeadingValue(writer, leadingValue, leadingParameter));
            IsFirst = false;
        }

        foreach (IArgumentOperation Argument in arguments.OrderBy(p => p.Parameter?.Ordinal ?? 0))
        {
            // An out argument is a return value of the call, and the argument of a ref parameter is its target, a variable.
            if (Argument.Parameter?.RefKind == RefKind.Out)
                continue;

            WriteSeparator(writer, counterpart, ref IsFirst);
            recovery.WriteSibling(ref IsAbandoned, () => WriteArgument(writer, Argument, HoistedTable));
        }

        foreach (IOperation Value in extraValues ?? [])
        {
            WriteSeparator(writer, counterpart, ref IsFirst);
            recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(writer, Value));
        }

        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);

        foreach (string Name in extraNames ?? [])
        {
            WriteSeparator(writer, counterpart, ref IsFirst);
            writer.Write(Name, counterpart);
        }

        writer.Write(")", counterpart);
    }

    private static void WriteSeparator(DafnyWriter writer, Counterpart counterpart, ref bool isFirst)
    {
        if (!isFirst)
            writer.WriteText(", ", counterpart);

        isFirst = false;
    }

    private void WriteLeadingValue(DafnyWriter writer, IOperation value, IParameterSymbol? parameter)
    {
        if (parameter is not null && analysis.IsSequenceParameter(parameter.OriginalDefinition))
            sequences.WriteSequenceArgument(writer, value, parameter);
        else
            valueWriter.WriteValue(writer, value);
    }

    /// <summary>
    /// Writes the type arguments of a call of a method that has no type parameters, such as an accessor: the type arguments of its nullable forms in angle brackets, or nothing.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    public void WriteAccessorTypeArguments(DafnyWriter writer, IMethodSymbol method, Counterpart counterpart, Location location)
    {
        List<NullableForm> FormList = analysis.GetNullableForms(method, location);

        if (FormList.Count == 0)
            return;

        writer.Write("<", counterpart);
        types.WriteNullableTypeArguments(writer, method, FormList, counterpart, location);
        writer.Write(">", counterpart);
    }

    private Dictionary<IArgumentOperation, DafnyWriter> HoistArgumentsOutOfOrder(ImmutableArray<IArgumentOperation> arguments)
    {
        Dictionary<IArgumentOperation, DafnyWriter> HoistedTable = [];
        List<IArgumentOperation> WrittenList = [.. arguments.Where(p => p.ArgumentKind != ArgumentKind.DefaultValue)];
        int FirstOutOfOrder = WrittenList.FindIndex(p => WrittenList.Skip(WrittenList.IndexOf(p) + 1).Any(q => q.Parameter?.Ordinal < p.Parameter?.Ordinal));

        if (FirstOutOfOrder < 0)
            return HoistedTable;

        BodyContext Context = hoister.GetCurrentBody(WrittenList[FirstOutOfOrder]);

        foreach (IArgumentOperation Argument in WrittenList.Skip(FirstOutOfOrder).Where(p => p.Parameter is IParameterSymbol { RefKind: RefKind.None or RefKind.In or RefKind.RefReadOnlyParameter }))
        {
            DafnyWriter Value = new();

            valueWriter.WriteValue(Value, Argument.Value);
            HoistedTable[Argument] = hoister.WriteValueTemporary(Context, Value, Argument.Parameter?.Type ?? Argument.Value.Type ?? throw new InvalidOperationException($"The argument {Argument.Syntax} has no type."), Counterpart.Of(Argument.Syntax), Argument.Syntax.GetLocation());
        }

        return HoistedTable;
    }

    private void WriteArgument(DafnyWriter writer, IArgumentOperation argument, Dictionary<IArgumentOperation, DafnyWriter> hoistedTable)
    {
        // An in or ref readonly parameter receives a copy of the value, which differs from a reference if the variable can change during the call.
        if (argument.Parameter?.RefKind is RefKind.In or RefKind.RefReadOnlyParameter && argument.Value is IFieldReferenceOperation { Field.IsReadOnly: false } or IArrayElementReferenceOperation)
            throw UnsupportedException.Create(UnsupportedCode.InArgumentAliasing, $"The argument {argument.Value.Syntax} of the in or ref readonly parameter {argument.Parameter.Name} is a field that is not readonly, or an array element.", argument.Value.Syntax.GetLocation());

        if (hoistedTable.TryGetValue(argument, out DafnyWriter? Hoisted))
            writer.Append(Hoisted);
        else if (argument.Parameter is IParameterSymbol Parameter && analysis.IsSequenceParameter(Parameter.OriginalDefinition))
            sequences.WriteSequenceArgument(writer, argument.Value, Parameter);
        else if (argument.Parameter is IParameterSymbol Copied && MethodAnalysis.IsCopiedSequenceParameter(Copied))
            copiedSequences.WriteArgument(writer, argument, Copied);
        else if (analysis.IsWidenedArrayArgument(argument.Value, out IArrayTypeSymbol? Destination))
            WriteWidenedArrayArgument(writer, argument, Destination);
        else
            valueWriter.WriteValue(writer, argument.Value);
    }

    // var <<source>>: <<sourceType>> := <<array>>; var <<copy>>: <<type>> := new <<elementType>>[<<source>>.Length](i requires 0 <= i < <<source>>.Length
    // reads <<source>> => <<source>>[i]);, and <<copy>> as the argument.
    private void WriteWidenedArrayArgument(DafnyWriter writer, IArgumentOperation argument, IArrayTypeSymbol destination)
    {
        BodyContext Context = hoister.GetCurrentBody(argument);
        Counterpart ValueCounterpart = Counterpart.Of(argument.Value.Syntax);
        Location ValueLocation = argument.Value.Syntax.GetLocation();
        DafnyWriter Value = new();

        valueWriter.WriteValue(Value, argument.Value);

        DafnyWriter Source = hoister.WriteValueTemporary(Context, Value, argument.Value.Type ?? destination, ValueCounterpart, ValueLocation);
        DafnyWriter Copy = new();

        Copy.WriteText("new ", ValueCounterpart);
        types.WriteType(Copy, destination.ElementType, ValueCounterpart, ValueLocation);
        Copy.WriteText("[", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText(".Length](i requires 0 <= i < ", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText(".Length reads ", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText(" => ", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText("[i])", ValueCounterpart);
        writer.Append(hoister.WriteValueTemporary(Context, Copy, destination, ValueCounterpart, ValueLocation));
    }
}
