namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using NUnit.Framework;

// These tests compare the definitions of the floating-point model with .NET: for each operation whose result the model determines, such as a special value,
// a comparison or a conversion, Dafny must prove that the model gives the result of .NET. Each assertion is verified in its own method.
[TestFixture]
[Category("FloatingPoint")]
internal class FloatingPointDifferentialTest
{
    // The operands of the binary operations: the special values, zero, and finite values whose results are exact or overflow.
    private static readonly double[] TableDoubles =
    [
        double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1, 2.5, 0.1, double.MaxValue, double.Epsilon, Math.ScaleB(1, 970),
    ];

    private static readonly double[] RoundDoubles =
    [
        0.5, 1.5, 2.5, -0.5, -1.5, -2.5, 3.5, 2.4999999999999996, 0.49999999999999994, -7.5, 1e300, 4503599627370495.5, 4503599627370497, -0.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
    ];

    private static readonly double[] ConversionDoubles =
    [
        0, -0.0, 0.9, -0.9, 1.5, -1.5, 127, 127.9, 128, -128.9, -129, 255.9, 256, 32767, 32768, -32769, 65535.5, 65536, 2147483647, 2147483647.9, 2147483648, -2147483648.9, -2147483649,
        4294967295, 4294967296, 9223372036854774784.0, 9223372036854775808.0, -9223372036854775808.0, -9223372036854777856.0, 18446744073709549568.0, 18446744073709551616.0,
        double.MaxValue, -double.MaxValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
    ];

    private static readonly double[] ClassificationDoubles =
    [
        0, double.Epsilon, -double.Epsilon, Math.BitDecrement(Math.ScaleB(1, -1022)), Math.ScaleB(1, -1022), -Math.ScaleB(1, -1022), 1, double.MaxValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
    ];

    private static readonly float[] ClassificationSingles =
    [
        0, float.Epsilon, MathF.BitDecrement(MathF.ScaleB(1, -126)), MathF.ScaleB(1, -126), -MathF.ScaleB(1, -126), 1, float.MaxValue, float.NaN, float.PositiveInfinity, float.NegativeInfinity,
    ];

    // The special values, and the results that the model determines because they are exact.
    [Test]
    public void TestArithmeticTables()
    {
        List<string> AssertionList = [];

        foreach (double X in TableDoubles)
        {
            foreach (double Y in TableDoubles)
            {
                AddArithmetic(AssertionList, "Add64", X, Y, X + Y);
                AddArithmetic(AssertionList, "Subtract64", X, Y, X - Y);
                AddArithmetic(AssertionList, "Multiply64", X, Y, X * Y);

                if (Y != 0)
                    AddArithmetic(AssertionList, "Divide64", X, Y, X / Y);
            }

            AssertionList.Add($"Negate64({Literal(X)}) == {Literal(-X)}");
        }

        foreach (float X in TableDoubles.Select(p => (float)p))
        {
            foreach (float Y in TableDoubles.Select(p => (float)p))
            {
                AddArithmetic(AssertionList, "Add32", X, Y, X + Y, "32");
                AddArithmetic(AssertionList, "Multiply32", X, Y, X * Y, "32");

                if (Y != 0)
                    AddArithmetic(AssertionList, "Divide32", X, Y, X / Y, "32");
            }
        }

        AssertProven(AssertionList);
    }

    // The comparisons and the IEEE 754 equality, false if an operand is NaN, except !=, and Equals and CompareTo, for which NaN is equal to itself.
    [Test]
    public void TestComparisons()
    {
        string Equals = Builder.GetName(IdentifierKind.Method, "Equals(System.Double)");
        string CompareTo = Builder.GetName(IdentifierKind.Method, "CompareTo(System.Double)");
        List<string> AssertionList = [];

        foreach (double X in TableDoubles)
        {
            foreach (double Y in TableDoubles)
            {
                string Left = Literal(X);
                string Right = Literal(Y);

                AssertionList.Add(Holds($"FloatLess({Left}, {Right})", X < Y));
                AssertionList.Add(Holds($"FloatLessOrEqual({Left}, {Right})", X <= Y));
                AssertionList.Add(Holds($"FloatGreater({Left}, {Right})", X > Y));
                AssertionList.Add(Holds($"FloatGreaterOrEqual({Left}, {Right})", X >= Y));
                AssertionList.Add(Holds($"FloatEqual({Left}, {Right})", X == Y));
                AssertionList.Add(Holds($"FloatNotEqual({Left}, {Right})", X != Y));
                AssertionList.Add(Holds($"{Left}.{Equals}({Right})", X.Equals(Y)));
                AssertionList.Add($"{Left}.{CompareTo}({Right}) == {Integer(X.CompareTo(Y))}");
            }
        }

        AssertProven(AssertionList);
    }

    // The conversions to integer types near their limits: the truncated value when .NET converts it in a checked context, and the saturated value of an
    // unchecked conversion of .NET 9 and later.
    [Test]
    public void TestConversions()
    {
        List<string> AssertionList = [];

        foreach (double X in ConversionDoubles)
        {
            string Value = Literal(X);

            AddConversion(AssertionList, Value, "int8", X, () => checked((sbyte)X), unchecked((sbyte)X));
            AddConversion(AssertionList, Value, "uint8", X, () => checked((byte)X), unchecked((byte)X));
            AddConversion(AssertionList, Value, "int16", X, () => checked((short)X), unchecked((short)X));
            AddConversion(AssertionList, Value, "uint16", X, () => checked((ushort)X), unchecked((ushort)X));
            AddConversion(AssertionList, Value, "int32", X, () => checked((int)X), unchecked((int)X));
            AddConversion(AssertionList, Value, "uint32", X, () => checked((uint)X), unchecked((uint)X));
            AddConversion(AssertionList, Value, "int64", X, () => checked((long)X), unchecked((long)X));
            AddConversion(AssertionList, Value, "uint64", X, () => checked((ulong)X), unchecked((ulong)X));
            AddConversion(AssertionList, Value, "char16", X, () => checked((char)X), unchecked((char)X));

            float Single = (float)X;

            AssertionList.Add($"Saturate32_int32({Literal(Single, "32")}) == {Integer(unchecked((int)Single))}");

            if (IsNarrowingDetermined(X, Single))
                AssertionList.Add($"Float64ToFloat32({Value}) == {Literal(Single, "32")}");
        }

        foreach (long N in (long[])[0, 1, -1, 16777216, -16777216, 9007199254740992, -9007199254740992])
            AssertionList.Add($"IntegerToFloat64({Integer(N)}) == {Literal(N)}");

        foreach (int N in (int[])[0, 1, -1, 16777216, -16777216])
            AssertionList.Add($"IntegerToFloat32({Integer(N)}) == {Literal(N, "32")}");

        foreach (float X in ClassificationSingles)
            AssertionList.Add($"Float32ToFloat64({Literal(X, "32")}) == {Literal(X)}");

        AssertProven(AssertionList);
    }

    // The members of System.Double, System.Single, Math and MathF.
    [Test]
    public void TestMembers()
    {
        string Math64 = $"{Builder.GetName(IdentifierKind.Trait, "T:System.Math")}.";
        string MathF32 = $"{Builder.GetName(IdentifierKind.Trait, "T:System.MathF")}.";
        List<string> AssertionList = [];

        foreach (double X in RoundDoubles)
        {
            string Value = Literal(X);

            AssertionList.Add($"{Math64}{Method("Round(System.Double)")}({Value}) == {Literal(Math.Round(X))}");
            AssertionList.Add($"{Math64}{Method("Floor(System.Double)")}({Value}) == {Literal(Math.Floor(X))}");
            AssertionList.Add($"{Math64}{Method("Ceiling(System.Double)")}({Value}) == {Literal(Math.Ceiling(X))}");
            AssertionList.Add($"{Math64}{Method("Truncate(System.Double)")}({Value}) == {Literal(Math.Truncate(X))}");
            AssertionList.Add($"{Math64}{Method("Abs(System.Double)")}({Value}) == {Literal(Math.Abs(X))}");

            if (!double.IsNaN(X))
                AssertionList.Add($"{Math64}{Method("Sign(System.Double)")}({Value}) == {Integer(Math.Sign(X))}");

            float Single = (float)X;
            string SingleValue = Literal(Single, "32");

            AssertionList.Add($"{MathF32}{Method("Round(System.Single)")}({SingleValue}) == {Literal(MathF.Round(Single), "32")}");
            AssertionList.Add($"{MathF32}{Method("Floor(System.Single)")}({SingleValue}) == {Literal(MathF.Floor(Single), "32")}");
        }

        foreach (double X in TableDoubles)
        {
            foreach (double Y in TableDoubles)
            {
                AssertionList.Add($"{Math64}{Method("Min(System.Double,System.Double)")}({Literal(X)}, {Literal(Y)}) == {Literal(Math.Min(X, Y))}");
                AssertionList.Add($"{Math64}{Method("Max(System.Double,System.Double)")}({Literal(X)}, {Literal(Y)}) == {Literal(Math.Max(X, Y))}");
            }
        }

        foreach (double X in ClassificationDoubles)
            AddClassification(AssertionList, Literal(X), "System.Double", double.IsNaN(X), double.IsFinite(X), double.IsInfinity(X), double.IsPositiveInfinity(X), double.IsNegativeInfinity(X), double.IsNormal(X), double.IsSubnormal(X));

        foreach (float X in ClassificationSingles)
            AddClassification(AssertionList, Literal(X, "32"), "System.Single", float.IsNaN(X), float.IsFinite(X), float.IsInfinity(X), float.IsPositiveInfinity(X), float.IsNegativeInfinity(X), float.IsNormal(X), float.IsSubnormal(X));

        AssertProven(AssertionList);
    }

    // A result that is a special value, or the exact result, which the model determines. Another result is a rounding, checked by FloatingPointPropertyTest.
    private static void AddArithmetic(List<string> assertionList, string function, double x, double y, double result, string size = "64")
    {
        bool IsDetermined = !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(result) || IsExact(function, x, y, result);

        if (IsDetermined)
            assertionList.Add($"{function}({Literal(x, size)}, {Literal(y, size)}) == {Literal(result, size)}");
    }

    private static bool IsExact(string function, double x, double y, double result)
    {
        Rational X = Rational.FromDouble(x);
        Rational Y = Rational.FromDouble(y);
        Rational Exact = function[..^2] switch
        {
            "Add" => X + Y,
            "Subtract" => X - Y,
            "Multiply" => X * Y,
            _ => X / Y,
        };

        return Exact == Rational.FromDouble(result);
    }

    // A special value, an overflow to an infinity, or an exact conversion. Another result is a rounding, checked by FloatingPointPropertyTest.
    private static bool IsNarrowingDetermined(double x, float single)
        => !double.IsFinite(x) || !float.IsFinite(single) || single == x;

    private static void AddConversion(List<string> assertionList, string value, string type, double x, Func<object> checkedConversion, object uncheckedConversion)
    {
        string Saturated = Convert.ToString(uncheckedConversion is char Character ? (int)Character : uncheckedConversion, CultureInfo.InvariantCulture) ?? string.Empty;

        assertionList.Add($"Saturate64_{type}({value}) == {Saturated}");

        if (!double.IsFinite(x))
            return;

        try
        {
            object Converted = checkedConversion();

            assertionList.Add($"FloatTruncate({value}) == {Convert.ToString(Converted is char Code ? (int)Code : Converted, CultureInfo.InvariantCulture)}");
        }
        catch (OverflowException)
        {
            // Out of range: the translation of the checked conversion fails to verify, as an overflow.
        }
    }

    private static void AddClassification(List<string> assertionList, string value, string type, bool isNaN, bool isFinite, bool isInfinity, bool isPositiveInfinity, bool isNegativeInfinity, bool isNormal, bool isSubnormal)
    {
        assertionList.Add(Holds($"FloatValue.{Method($"IsNaN({type})")}({value})", isNaN));
        assertionList.Add(Holds($"FloatValue.{Method($"IsFinite({type})")}({value})", isFinite));
        assertionList.Add(Holds($"FloatValue.{Method($"IsInfinity({type})")}({value})", isInfinity));
        assertionList.Add(Holds($"FloatValue.{Method($"IsPositiveInfinity({type})")}({value})", isPositiveInfinity));
        assertionList.Add(Holds($"FloatValue.{Method($"IsNegativeInfinity({type})")}({value})", isNegativeInfinity));
        assertionList.Add(Holds($"FloatValue.{Method($"IsNormal({type})")}({value})", isNormal));
        assertionList.Add(Holds($"FloatValue.{Method($"IsSubnormal({type})")}({value})", isSubnormal));
    }

    private static string Method(string signature)
        => Builder.GetName(IdentifierKind.Method, signature);

    private static string Literal(double value, string size = "64")
        => ValueText.FormatFloat(value, size);

    private static string Integer(long value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static string Holds(string condition, bool value)
        => value ? condition : $"!{condition}";

    // Each assertion is verified in its own method. In a shared method, even with {:isolate_assertions}, the previous assertions are assumed while
    // proving the next one, and the real arithmetic of these facts makes the prover time out on results as simple as 0 + -1.
    private static void AssertProven(List<string> assertionList)
    {
        StringBuilder Builder = new();

        for (int i = 0; i < assertionList.Count; i++)
            _ = Builder.Append(CultureInfo.InvariantCulture, $"method Differential{i}()\n{{\n    assert {assertionList[i]};\n}}\n");

        int ExitCode = EndToEnd.Verify(new TranslationResult { DafnyFiles = [new DafnyFile { Name = "Differential.dfy", Content = Builder.ToString() }] }, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
