namespace CSharpV.Cawd.Framework.Test;

using System;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Core;
using NUnit.Framework;

// These tests verify Dafny code written against the model of float and double in the framework library: what the model must let Dafny prove, and what it
// must not, since it is false of IEEE 754 arithmetic or not supported.
[TestFixture]
[Category("FloatingPoint")]
internal class FloatingPointModelTest
{
    private const string Tenth = "Literal64(0.1000000000000000055511151231257827021181583404541015625, 3602879701896397, -55)";
    private const string Fifth = "Literal64(0.200000000000000011102230246251565404236316680908203125, 3602879701896397, -54)";
    private const string ThreeTenths = "Literal64(0.299999999999999988897769753748434595763683319091796875, 5404319552844595, -54)";
    private const string Half = "Literal64(0.5, 1, -1)";

    [Test]
    public void TestProvable()
    {
        string Math = Builder.GetName(IdentifierKind.Trait, "T:System.Math");
        string MathF = Builder.GetName(IdentifierKind.Trait, "T:System.MathF");
        string Round = Builder.GetName(IdentifierKind.Method, "Round(System.Double)");
        string Sign = Builder.GetName(IdentifierKind.Method, "Sign(System.Single)");
        string Max = Builder.GetName(IdentifierKind.Method, "Max(System.Double,System.Double)");
        string IsNaN = Builder.GetName(IdentifierKind.Method, "IsNaN(System.Double)");
        string CompareTo = Builder.GetName(IdentifierKind.Method, "CompareTo(System.Double)");
        string Equals = Builder.GetName(IdentifierKind.Method, "Equals(System.Double)");
        string IsSubnormal = Builder.GetName(IdentifierKind.Method, "IsSubnormal(System.Single)");
        string Source = $$"""
            // A sum of non-negative values is at least each of them, or an infinity.
            method Sum(a: float64, b: float64) returns (r: float64)
                requires a.Finite? && b.Finite? && a.v >= 0.0 && b.v >= 0.0
                ensures r.PosInf? || (r.Finite? && r.v >= a.v && r.v >= b.v)
            {
                r := Add64(a, b);
            }

            // A value tested for NaN, then clamped, is within the bounds.
            method Clamp(x: float64, low: float64, high: float64) returns (r: float64)
                requires FloatLessOrEqual(low, high)
                ensures !FloatValue.{{IsNaN}}(x) ==> FloatLessOrEqual(low, r) && FloatLessOrEqual(r, high)
            {
                if FloatValue.{{IsNaN}}(x) { return x; }
                r := if FloatLess(x, low) then low else if FloatGreater(x, high) then high else x;
            }

            // Literals, from the smallest subnormal to the largest finite value, with their order.
            method Literals()
            {
                var Tenth := {{Tenth}};
                var Smallest := Literal64(0.000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000004940656458412465441765687928682213723650598026143247644255856825006755072702087518652998363616359923797965646954457177309266567103559397963987747960107818781263007131903114045278458171678489821036887186360569987307230500063874091535649843873124733972731696151400317153853980741262385655911710266585566867681870395603106249319452715914924553293054565444011274801297099995419319894090804165633245247571478690147267801593552386115501348035264934720193790268107107491703332226844753335720832431936092382893458368060106011506169809753078342277318329247904982524730776375927247874656084778203734469699533647017972677717585125660551199131504891101451037862738167250955837389733598993664809941164205702637090279242767544565229087538682506419718265533447265625, 1, -1074);
                var Largest := Literal64(179769313486231570814527423731704356798070567525844996598917476803157260780028538760589558632766878171540458953514382464234321326889464182768467546703537516986049910576551282076245490090389328944075868508455133942304583236903222948165808559332123348274797826204144723168738177180919299881250404026184124858368.0, 9007199254740991, 971);
                var Single := Literal32(0.100000001490116119384765625, 13421773, -27);
                assert FloatLess(Smallest, Tenth) && FloatLess(Tenth, Largest);
                assert FloatValue.{{IsSubnormal}}(Literal32(0.00000000000000000000000000000000000000000000140129846432481707092372958328991613128026194187651577175706828388979108268586060148663818836212158203125, 1, -149));
            }

            // Small integers convert exactly, and a float widens to a double exactly.
            method Conversions(f: float32)
            {
                assert IntegerToFloat64(-3) == Finite(-3.0);
                assert IntegerToFloat32(16777216) == Finite(16777216.0);
                assert Float32ToFloat64(f) == f;
                assert Saturate64_int32(PosInf) == 0x7FFF_FFFF && Saturate64_uint8(NegInf) == 0 && Saturate32_int16(NaN) == 0;
                assert FloatTruncate(Literal64(-2.5, -5, -1)) == -2;
            }

            // The members of System.Double and System.Math.
            method Members(x: float64)
            {
                assert {{Math}}.{{Round}}(Literal64(2.5, 5, -1)) == Finite(2.0);
                assert {{Math}}.{{Round}}(Literal64(-2.5, -5, -1)) == Finite(-2.0);
                assert {{Math}}.{{Round}}(Literal64(3.5, 7, -1)) == Finite(4.0);
                assert {{MathF}}.{{Sign}}(Literal32(-0.5, -1, -1)) == -1;
                assert {{Math}}.{{Max}}(x, NaN) == NaN;
                assert NaN.{{Equals}}(NaN) && !FloatEqual(NaN, NaN);
                assert NaN.{{CompareTo}}(NegInf) == -1 && NaN.{{CompareTo}}(NaN) == 0;
                assert Multiply64(PosInf, Literal64(0.0, 0, 0)) == NaN && Divide64({{Half}}, PosInf) == Finite(0.0);
            }
            """;

        int ExitCode = Verify(Source, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("method M(a: float64) requires a.Finite? { var r := Add64(a, IntegerToFloat64(1)); assert r.PosInf? || FloatGreater(r, a); }", "assertion might not hold")]
    [TestCase($"method M(a: float64, b: float64, c: float64) requires a == {Tenth} && b == {Fifth} && c == {ThreeTenths} {{ assert FloatEqual(Add64(a, b), c); }}", "assertion might not hold")]
    [TestCase("method M(x: float64) { assert FloatEqual(x, x); }", "assertion might not hold")]
    [TestCase("method M(x: float64, y: float64) { var r := Divide64(x, y); }", "function precondition could not be proved")]
    [TestCase("method M() { var x := Literal64(0.1, 3602879701896397, -55); }", "function precondition could not be proved")]
    [TestCase("method M() { var x := Literal64(0.5, 1, -1075); }", "function precondition could not be proved")]
    [TestCase("method M() { var x := Literal32(0.1000000000000000055511151231257827021181583404541015625, 3602879701896397, -55); }", "function precondition could not be proved")]
    [TestCase("method M(x: float64) { var i := FloatTruncate(x); }", "function precondition could not be proved")]
    public void TestNotProvable(string source, string error)
    {
        int ExitCode = Verify(source, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain(error));
    }

    [Test]
    public void TestSignOfNaN()
    {
        string Math = Builder.GetName(IdentifierKind.Trait, "T:System.Math");
        string Sign = Builder.GetName(IdentifierKind.Method, "Sign(System.Double)");
        string Source = $"method M(x: float64) {{ var s := {Math}.{Sign}(x); }}";
        int ExitCode = Verify(Source, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("function precondition could not be proved"));
    }

    private static int Verify(string source, out string output)
        => EndToEnd.Verify(new TranslationResult { DafnyFiles = [new DafnyFile { Name = "Probe.dfy", Content = source }] }, out output);
}
