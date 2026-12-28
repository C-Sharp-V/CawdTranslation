namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Writes the comparison of two values according to their type (see the Equality section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class EqualityWriter(FrameworkDescription framework, MethodAnalysis analysis, CallParts parts, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes the comparison of two values with <c>==</c>. Two values of <c>mpq_t</c> or <c>mpz_t</c> with the same form are compared with Dafny's <c>==</c>,
    /// which is the value equality of MpfrDotNet, including for <c>null</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type of both operands.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="right">Writes the right operand.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="location">The location reported if the comparison is not supported.</param>
    /// <exception cref="UnsupportedException">The type is a generated or unverified record or a delegate type, or has an element whose comparison is not supported.</exception>
    public void WriteEquality(DafnyWriter writer, ITypeSymbol type, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location)
    {
        if (type is INamedTypeSymbol { IsTupleType: true } Tuple)
        {
            WriteTupleEquality(writer, Tuple, left, right, counterpart, location);
        }
        else if (type is INamedTypeSymbol Nullable && Nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            WriteNullableEquality(writer, left, right, (p, leftValue, rightValue) => WriteEquality(p, Nullable.TypeArguments[0], leftValue, rightValue, counterpart, location), counterpart);
        }
        else if (type is INamedTypeSymbol Named && !TypeRules.IsExternalValueType(Named) && analysis.GetEqualityFunction(Named) is IMethodSymbol Function)
        {
            if (analysis.IsExcludedMethod(Function))
                throw UnsupportedException.Create(UnsupportedCode.UserDefinedOperator, $"The equality of the record {Named.ToDisplayString()}, which is not translated, is not supported.", location);

            WriteFunctionEquality(writer, Named, Function, left, right, counterpart, location);
        }
        else if (type.TypeKind == TypeKind.Delegate)
        {
            // C# compares the targets and the methods of delegates, not their references.
            throw UnsupportedException.Create(UnsupportedCode.FunctionComparison, $"Values of the delegate type {type.ToDisplayString()} are compared.", location);
        }
        else
        {
            writer.Write("(", counterpart);
            left(writer);
            writer.WriteText(" == ", counterpart);
            right(writer);
            writer.Write(")", counterpart);
        }
    }

    /// <summary>
    /// Gets whether <c>==</c> is supported for a type.
    /// </summary>
    /// <param name="type">The type of both operands.</param>
    /// <returns><see langword="true"/> if <c>==</c> is supported; otherwise, <see langword="false"/>.</returns>
    public bool IsEqualitySupported(ITypeSymbol type)
        => type switch
        {
            ITypeParameterSymbol TypeParameter => TypeParameter.HasReferenceTypeConstraint,
            IArrayTypeSymbol => true,
            INamedTypeSymbol { IsTupleType: true } Tuple => Tuple.TupleElements.All(p => IsEqualitySupported(p.Type)),
            INamedTypeSymbol Named when Named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T => IsEqualitySupported(Named.TypeArguments[0]),
            INamedTypeSymbol Named => TypeRules.IsSimpleEquality(Named) || IsReferenceEquality(Named) || analysis.GetEqualityFunction(Named) is not null,
            _ => false,
        };

    /// <summary>
    /// Gets whether the values of a type are compared by reference: the type is a class or an interface without equality function.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the values are compared by reference; otherwise, <see langword="false"/>.</returns>
    public bool IsReferenceEquality(INamedTypeSymbol type)
        => type.TypeKind is TypeKind.Class or TypeKind.Interface && analysis.GetEqualityFunction(type) is null;

    /// <summary>
    /// Writes the comparison or the concatenation of the operands of an operator, with a framework function of <see cref="string"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The operator.</param>
    /// <param name="functionName">The name of the function, such as <c>op_Equality</c>.</param>
    /// <exception cref="UnsupportedException">An operand is not a string, or the framework doesn't declare the function.</exception>
    /// <exception cref="InvalidOperationException">Both operands are <see langword="null"/>.</exception>
    public void WriteStringFunction(DafnyWriter writer, IBinaryOperation binary, string functionName)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();
        IOperation Left = OperationRules.StripReferenceConversion(binary.LeftOperand);
        IOperation Right = OperationRules.StripReferenceConversion(binary.RightOperand);

        if (!IsStringOperand(Left) || !IsStringOperand(Right))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} has an operand that is not a string.", BinaryLocation);

        INamedTypeSymbol StringType = (INamedTypeSymbol)(Left.Type ?? Right.Type ?? throw new InvalidOperationException("Both operands are null."));

        WriteStringFunction(writer, StringType, functionName, p => valueWriter.WriteValue(p, Left), p => valueWriter.WriteValue(p, Right), OperatorRules.GetOperatorCounterpart(binary), BinaryLocation, binary.Syntax.ToString());
    }

    /// <summary>
    /// Writes <c>&lt;&lt;#string&gt;&gt;.&lt;&lt;#name&gt;&gt;(&lt;&lt;left&gt;&gt;, &lt;&lt;right&gt;&gt;)</c>, a call of a framework function of <c>System.String</c> with two strings.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="stringType">The type <c>System.String</c>.</param>
    /// <param name="functionName">The name of the function, such as <c>op_Equality</c>.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="right">Writes the right operand.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="location">The location reported if the function is not declared in the framework.</param>
    /// <param name="description">The C# expression, for the message reported if the function is not declared.</param>
    /// <exception cref="UnsupportedException">The framework doesn't declare the function.</exception>
    public void WriteStringFunction(DafnyWriter writer, INamedTypeSymbol stringType, string functionName, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location, string description)
    {
        if (MethodAnalysis.FindStringFunction(stringType, functionName) is not IMethodSymbol Function || !framework.IsFunction(Function, out _))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {description} needs the framework function {functionName}(System.String,System.String).", location);

        WriteFunctionEquality(writer, stringType, Function, left, right, counterpart, location);
    }

    /// <summary>
    /// Writes the comparison of two values of nullable value types: they are equal if both have no value, or both have a value and their values are equal.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="right">Writes the right operand.</param>
    /// <param name="writeValueEquality">Writes the comparison of the values, from what writes each of them.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The comparison of the values is not supported.</exception>
    public static void WriteNullableEquality(DafnyWriter writer, Action<DafnyWriter> left, Action<DafnyWriter> right, Action<DafnyWriter, Action<DafnyWriter>, Action<DafnyWriter>> writeValueEquality, Counterpart counterpart)
    {
        writer.Write("(", counterpart);
        left(writer);
        writer.WriteText(".HasValue? == ", counterpart);
        right(writer);
        writer.WriteText(".HasValue? && (", counterpart);
        left(writer);
        writer.WriteText(".NoValue? || ", counterpart);
        writeValueEquality(writer, p => WriteValue(p, left, counterpart), p => WriteValue(p, right, counterpart));
        writer.WriteText("))", counterpart);
    }

    private void WriteTupleEquality(DafnyWriter writer, INamedTypeSymbol tuple, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location)
    {
        writer.Write("(", counterpart);

        for (int i = 0; i < tuple.TupleElements.Length; i++)
        {
            int Index = i;

            if (i > 0)
                writer.WriteText(" && ", counterpart);

            WriteEquality(writer, tuple.TupleElements[i].Type, p => WriteElement(p, left, Index, counterpart), p => WriteElement(p, right, Index, counterpart), counterpart, location);
        }

        writer.Write(")", counterpart);
    }

    private void WriteFunctionEquality(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol function, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location)
        => parts.WriteStaticFunctionCall(writer, type, function, [left, right], counterpart, location);

    private static bool IsStringOperand(IOperation operand)
        => OperationRules.StripReferenceConversion(operand).Type is null or { SpecialType: SpecialType.System_String };

    private static void WriteElement(DafnyWriter writer, Action<DafnyWriter> tuple, int index, Counterpart counterpart)
    {
        tuple(writer);
        writer.WriteText($".{index}", counterpart);
    }

    private static void WriteValue(DafnyWriter writer, Action<DafnyWriter> nullable, Counterpart counterpart)
    {
        nullable(writer);
        writer.WriteText(".Value", counterpart);
    }
}
