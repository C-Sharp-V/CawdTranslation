namespace CSharpV.Cawd.Framework.Test;

using NUnit.Framework;

// These tests translate methods that call System.Math and System.MathF, and verify them with Dafny. The contracts themselves are checked by MathContractTest.
[TestFixture]
internal class MathEndToEndTest
{
    private const string Types = """
        public sealed class Vector
        {
            /// <nothrow/>
            public double X { get; init; }

            /// <nothrow/>
            public double Y { get; init; }

            /// <nothrow/>
            public double Length => Math.Sqrt((X * X) + (Y * Y));
        }
        """;

    private const string ProvedCases = """
        public static class CallsInARow
        {
            /// <nothrow/>
            /// <precondition condition="x &gt;= 0" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x)
                => Math.Sqrt(Math.Sqrt(x));
        }

        public static class IsUsedInACondition
        {
            /// <nothrow/>
            /// <postcondition condition="result == Math.Sqrt(x) || double.IsNaN(result)"/>
            public static double Use(double x)
                => Math.Sqrt(x);
        }

        public static class IsUsedInAProperty
        {
            /// <nothrow/>
            /// <postcondition condition="result == v.Length || double.IsNaN(result)"/>
            public static double Use(Vector v)
                => v.Length;
        }

        public static class HasPositiveExponential
        {
            /// <nothrow/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x)
            {
                double Value = Math.Exp(x);

                return double.IsNaN(Value) ? 0 : Math.Sqrt(Value);
            }
        }

        public static class HasSumOfSquares
        {
            /// <nothrow/>
            /// <precondition condition="!double.IsNaN(x) &amp;&amp; !double.IsNaN(y)" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x, double y)
                => Math.Sqrt((x * x) + (y * y));
        }

        public static class HasDifference
        {
            /// <nothrow/>
            /// <precondition condition="double.IsFinite(x)" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x)
                => Math.Sqrt(1 - Math.Sin(x));
        }

        public static class HasQuotient
        {
            /// <nothrow/>
            /// <precondition condition="double.IsFinite(x) &amp;&amp; double.IsFinite(y)" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x, double y)
            {
                double Gap = x - y;

                return Math.Sqrt((Gap * Gap) / 3);
            }
        }

        public static class HasSingles
        {
            /// <nothrow/>
            /// <precondition condition="float.IsFinite(x) &amp;&amp; float.IsFinite(y)" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0"/>
            public static float Use(float x, float y)
                => MathF.Sqrt(((x * x) + (y * y)) / 2) + MathF.Sqrt(1 - MathF.Cos(1));
        }

        public static class HasSignOfAngle
        {
            /// <nothrow/>
            /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt;= Math.PI"/>
            public static double Use(double y, double x)
            {
                if (double.IsNaN(x) || !(y > 0))
                    return 0;

                return Math.Atan2(y, x);
            }
        }

        public static class HasPowers
        {
            /// <nothrow/>
            /// <postcondition condition="result == 2"/>
            public static double Use(double x)
                => Math.Pow(x, 0) + Math.Pow(1, x);
        }

        public static class IsClamped
        {
            /// <nothrow/>
            /// <postcondition condition="double.IsNaN(value) || (result &gt;= 0 &amp;&amp; result &lt;= 1)"/>
            public static double Use(double value)
                => Math.Clamp(value, 0.0, 1.0);
        }

        public static class HasAbsoluteValue
        {
            /// <nothrow/>
            /// <precondition condition="x &gt; int.MinValue" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0 &amp;&amp; (result == x || result == -x)"/>
            public static int Use(int x)
                => Math.Abs(x);
        }

        public static class IsBetween
        {
            /// <nothrow/>
            /// <postcondition condition="result &gt;= 3 &amp;&amp; result &lt;= 9"/>
            /// <postcondition condition="x &lt; 3 || x &gt; 9 || result == x"/>
            public static int Use(int x)
                => Math.Min(Math.Max(x, 3), 9);
        }

        public static class HasClampedInteger
        {
            /// <nothrow/>
            /// <precondition condition="y &gt;= 0" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt;= y"/>
            public static int Use(int x, int y)
                => Math.Clamp(x, 0, y);
        }

        public static class HasRemainder
        {
            /// <nothrow/>
            /// <precondition condition="x &gt;= 0 &amp;&amp; y &gt; 0" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt; y"/>
            public static int Use(int x, int y)
            {
                (int Quotient, int Remainder) = Math.DivRem(x, y);

                System.Diagnostics.Debug.Assert((Quotient * y) + Remainder == x);
                return Remainder;
            }
        }

        public static class HasUnsignedRemainder
        {
            /// <nothrow/>
            /// <postcondition condition="result &lt; 7"/>
            public static uint Use(uint x)
                => Math.DivRem(x, 7u).Remainder;
        }

        public static class HasProduct
        {
            /// <nothrow/>
            /// <postcondition condition="result == 1000L * x"/>
            public static long Use(int x)
                => Math.BigMul(x, 1000);
        }

        public static class HasSign
        {
            /// <nothrow/>
            /// <postcondition condition="(result == 1) == (x &gt; 0)"/>
            public static int Use(short x)
                => Math.Sign(x);
        }
        """;

    // Calls of nearly all the methods, which are proved, so that the same calls are refused below only because of the assertion.
    private const string CallCases = """
        public static class HasDoubles
        {
            /// <nothrow/>
            public static void Use(double x, double y)
            {
                double Trigonometry = Math.Sin(x) + Math.Cos(x) + Math.Tan(x) + Math.Asin(x) + Math.Acos(x) + Math.Atan(x) + Math.Atan2(x, y);
                double Hyperbolic = Math.Sinh(x) + Math.Cosh(x) + Math.Tanh(x) + Math.Asinh(x) + Math.Acosh(x) + Math.Atanh(x);
                double Powers = Math.Sqrt(x) + Math.Cbrt(x) + Math.Exp(x) + Math.Pow(x, y) + Math.Log(x) + Math.Log2(x) + Math.Log10(x) + Math.Log(x, y);
                double Bits = Math.BitIncrement(x) + Math.BitDecrement(x) + Math.CopySign(x, y) + Math.ScaleB(x, 3) + Math.ILogB(x) + Math.ReciprocalEstimate(x) + Math.ReciprocalSqrtEstimate(x);
                double Others = Math.IEEERemainder(x, y) + Math.MaxMagnitude(x, y) + Math.MinMagnitude(x, y) + Math.FusedMultiplyAdd(x, y, x) + Math.Round(x, 2) + Math.Clamp(x, 0, 1);
            }
        }

        public static class HasSingles
        {
            /// <nothrow/>
            public static void Use(float x, float y)
            {
                float Trigonometry = MathF.Sin(x) + MathF.Cos(x) + MathF.Tan(x) + MathF.Asin(x) + MathF.Acos(x) + MathF.Atan(x) + MathF.Atan2(x, y);
                float Hyperbolic = MathF.Sinh(x) + MathF.Cosh(x) + MathF.Tanh(x) + MathF.Asinh(x) + MathF.Acosh(x) + MathF.Atanh(x);
                float Powers = MathF.Sqrt(x) + MathF.Cbrt(x) + MathF.Exp(x) + MathF.Pow(x, y) + MathF.Log(x) + MathF.Log2(x) + MathF.Log10(x) + MathF.Log(x, y);
                float Bits = MathF.BitIncrement(x) + MathF.BitDecrement(x) + MathF.CopySign(x, y) + MathF.ScaleB(x, 3) + MathF.ILogB(x) + MathF.ReciprocalEstimate(x) + MathF.ReciprocalSqrtEstimate(x);
                float Others = MathF.IEEERemainder(x, y) + MathF.MaxMagnitude(x, y) + MathF.MinMagnitude(x, y) + MathF.FusedMultiplyAdd(x, y, x) + MathF.Round(x, 2);
            }
        }

        public static class HasIntegers
        {
            /// <nothrow/>
            public static void Use(int x, long y, uint z, nint n, short s)
            {
                int Integers = Math.Min(Math.Max(x, 3), 4) + Math.Sign(x);
                long Product = Math.BigMul(x, 5) + Math.Clamp(y, -5L, 5L);
                nint Native = Math.Max(n, (nint)3);
                short Small = Math.Min(s, (short)4);
                (int Quotient, int Remainder) = Math.DivRem(x, 7);
                (uint UnsignedQuotient, uint UnsignedRemainder) = Math.DivRem(z, 7u);
                (short SmallQuotient, short SmallRemainder) = Math.DivRem(s, (short)-1);
            }
        }
        """;

    private const string RefusedCases = """
        public static class HasNoPrecondition
        {
            /// <nothrow/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x)
                => Math.Sqrt(x);
        }

        public static class HasInfiniteDifference
        {
            /// <nothrow/>
            /// <precondition condition="x &gt;= y" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x, double y)
                => Math.Sqrt(x - y);
        }

        public static class HasProductOfOthers
        {
            /// <nothrow/>
            /// <precondition condition="double.IsFinite(x) &amp;&amp; double.IsFinite(y)" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0"/>
            public static double Use(double x, double y)
                => Math.Sqrt(x * y);
        }

        public static class HasMinimumValue
        {
            /// <nothrow/>
            public static int Use(int x)
                => Math.Abs(x);
        }

        public static class HasZeroDivisor
        {
            /// <nothrow/>
            /// <precondition condition="x &gt;= 0" cref="System.ArgumentException"/>
            public static int Use(int x, int y)
                => Math.DivRem(x, y).Quotient;
        }

        public static class HasWrongBounds
        {
            /// <nothrow/>
            public static int Use(int x, int y)
                => Math.Clamp(x, 0, y);
        }

        public static class HasEqualAngles
        {
            /// <nothrow/>
            public static void Use(double y, double x)
            {
                double First = Math.Atan2(y, x);
                double Second = Math.Atan2(y, x);

                System.Diagnostics.Debug.Assert(First == Second || double.IsNaN(First));
            }
        }

        public static class HasTooManyDigits
        {
            /// <nothrow/>
            /// <precondition condition="digits &gt;= 0" cref="System.ArgumentException"/>
            public static double Use(double x, int digits)
                => Math.Round(x, digits);
        }
        """;

    // The contracts don't contradict each other: false is not proved after the calls.
    private const string InconsistentCases = """
        public static class HasDoublesAndFalse
        {
            /// <nothrow/>
            public static void Use(double x, double y)
            {
                double Trigonometry = Math.Sin(x) + Math.Cos(x) + Math.Tan(x) + Math.Asin(x) + Math.Acos(x) + Math.Atan(x) + Math.Atan2(x, y);
                double Hyperbolic = Math.Sinh(x) + Math.Cosh(x) + Math.Tanh(x) + Math.Asinh(x) + Math.Acosh(x) + Math.Atanh(x);
                double Powers = Math.Sqrt(x) + Math.Cbrt(x) + Math.Exp(x) + Math.Pow(x, y) + Math.Log(x) + Math.Log2(x) + Math.Log10(x) + Math.Log(x, y);
                double Bits = Math.BitIncrement(x) + Math.BitDecrement(x) + Math.CopySign(x, y) + Math.ScaleB(x, 3) + Math.ILogB(x) + Math.ReciprocalEstimate(x) + Math.ReciprocalSqrtEstimate(x);
                double Others = Math.IEEERemainder(x, y) + Math.MaxMagnitude(x, y) + Math.MinMagnitude(x, y) + Math.FusedMultiplyAdd(x, y, x) + Math.Round(x, 2) + Math.Clamp(x, 0, 1);

                System.Diagnostics.Debug.Assert(false);
            }
        }

        public static class HasSinglesAndFalse
        {
            /// <nothrow/>
            public static void Use(float x, float y)
            {
                float Trigonometry = MathF.Sin(x) + MathF.Cos(x) + MathF.Tan(x) + MathF.Asin(x) + MathF.Acos(x) + MathF.Atan(x) + MathF.Atan2(x, y);
                float Hyperbolic = MathF.Sinh(x) + MathF.Cosh(x) + MathF.Tanh(x) + MathF.Asinh(x) + MathF.Acosh(x) + MathF.Atanh(x);
                float Powers = MathF.Sqrt(x) + MathF.Cbrt(x) + MathF.Exp(x) + MathF.Pow(x, y) + MathF.Log(x) + MathF.Log2(x) + MathF.Log10(x) + MathF.Log(x, y);
                float Bits = MathF.BitIncrement(x) + MathF.BitDecrement(x) + MathF.CopySign(x, y) + MathF.ScaleB(x, 3) + MathF.ILogB(x) + MathF.ReciprocalEstimate(x) + MathF.ReciprocalSqrtEstimate(x);
                float Others = MathF.IEEERemainder(x, y) + MathF.MaxMagnitude(x, y) + MathF.MinMagnitude(x, y) + MathF.FusedMultiplyAdd(x, y, x) + MathF.Round(x, 2);

                System.Diagnostics.Debug.Assert(false);
            }
        }

        public static class HasIntegersAndFalse
        {
            /// <nothrow/>
            public static void Use(int x, long y, uint z, nint n, short s)
            {
                int Integers = Math.Min(Math.Max(x, 3), 4) + Math.Sign(x);
                long Product = Math.BigMul(x, 5) + Math.Clamp(y, -5L, 5L);
                nint Native = Math.Max(n, (nint)3);
                short Small = Math.Min(s, (short)4);
                (int Quotient, int Remainder) = Math.DivRem(x, 7);
                (uint UnsignedQuotient, uint UnsignedRemainder) = Math.DivRem(z, 7u);
                (short SmallQuotient, short SmallRemainder) = Math.DivRem(s, (short)-1);

                System.Diagnostics.Debug.Assert(false);
            }
        }
        """;

    [Test]
    [Category("Features")]
    public void TestProved()
        => HelperCases.CheckProved(Types, ProvedCases);

    [Test]
    [Category("Features")]
    public void TestCalls()
        => HelperCases.CheckProved(Types, CallCases);

    [Test]
    [Category("Features")]
    public void TestRefused()
        => HelperCases.CheckRefused(Types, RefusedCases, count: 8);

    [Test]
    [Category("Features")]
    public void TestInconsistent()
        => HelperCases.CheckRefused(Types, InconsistentCases, count: 3);
}
