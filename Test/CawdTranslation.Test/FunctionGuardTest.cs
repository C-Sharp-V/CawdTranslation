namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

// These tests check that argument guards don't prevent a member from being translated to a function, and that they are assertions in its body.
[TestFixture]
internal class FunctionGuardTest
{
    private const string ImpureBody = "its body is not an expression or a return statement, which only argument guards can precede";
    private const string RunId = "M:My.Tools.Run(My.Shape,My.Shape,System.Nullable{System.Int32},System.Int32)";

    [TestCase("=> (s ?? throw new System.ArgumentNullException(nameof(s))).Total;", "{s}.{Total}()", TestName = "Coalesce, not nullable")]
    [TestCase("=> (t ?? throw new System.ArgumentNullException(nameof(t))).Total;", "(assert {t} != null; {t}).{Total}()", TestName = "Coalesce, nullable")]
    [TestCase("=> m ?? throw new System.ArgumentNullException(nameof(m));", "(assert {m}.HasValue?; {m}.Value)", TestName = "Coalesce, nullable value")]
    [TestCase("=> n >= 0 ? n : throw new System.ArgumentException(null, nameof(n));", "(assert ({n} >= 0); {n})", TestName = "Conditional, thrown when false")]
    [TestCase("=> n < 0 ? throw new System.ArgumentOutOfRangeException(nameof(n)) : n;", "(assert !(({n} < 0)); {n})", TestName = "Conditional, thrown when true")]
    [TestCase("=> n > 9 ? 9 : n > 0 ? n : throw new System.ArgumentException();", "(if ({n} > 9) then 9 else (assert ({n} > 0); {n}))", TestName = "Conditional in a branch")]
    [TestCase("=> n > 9 ? m ?? throw new System.ArgumentException() : n;", "(if ({n} > 9) then (assert {m}.HasValue?; {m}.Value) else {n})", TestName = "Coalesce in a branch")]
    [TestCase("=> n > 9 && (m ?? throw new System.ArgumentException()) > 0 ? 1 : n;", "(if (({n} > 9) && ((assert {m}.HasValue?; {m}.Value) > 0)) then 1 else {n})", TestName = "Coalesce in an operand")]
    [TestCase("=> m ?? (n > 0 ? n : throw new System.ArgumentException());", "(if {m}.HasValue? then {m}.Value else (assert ({n} > 0); {n}))", TestName = "Conditional in a coalesce")]
    [TestCase("{ if (n > 0 && (m ?? throw new System.ArgumentException()) > 0) throw new System.ArgumentException(); return n; }", "assert !((({n} > 0) && ((assert {m}.HasValue?; {m}.Value) > 0)));\n        {n}", TestName = "Coalesce in a guard")]
    [TestCase("{ System.ArgumentNullException.ThrowIfNull(s); return s.Total; }", "{s}.{Total}()", TestName = "ThrowIfNull, not nullable")]
    [TestCase("{ System.ArgumentNullException.ThrowIfNull(t); return t.Total; }", "assert ({t} != null);\n        {t}.{Total}()", TestName = "ThrowIfNull, nullable")]
    [TestCase("{ System.ArgumentOutOfRangeException.ThrowIfNegative(n); return n; }", "assert ({n} >= 0);\n        {n}", TestName = "ThrowIfNegative")]
    [TestCase("{ System.ArgumentOutOfRangeException.ThrowIfNegative(n); System.ArgumentOutOfRangeException.ThrowIfGreaterThan(n, s.Total); return n; }", "assert ({n} >= 0);\n        assert ({n} <= {s}.{Total}());\n        {n}", TestName = "Two guards")]
    [TestCase("{ if (n < 0) throw new System.ArgumentOutOfRangeException(nameof(n)); return n; }", "assert !(({n} < 0));\n        {n}", TestName = "If statement")]
    [TestCase("{ if (n < 0) { throw new System.ArgumentException(null, nameof(n)); } return n; }", "assert !(({n} < 0));\n        {n}", TestName = "If statement with a block")]
    [TestCase("{ if (s is null) throw new System.ArgumentNullException(nameof(s)); return n; }", "{n}", TestName = "If statement, never null")]
    public void TestGuard(string body, string expected)
        => Assert.That(TranslateContent(body), Does.Contain($"int32\n    {{\n        {Expand(expected)}\n    }}\n"));

    [Test]
    public void TestGetter()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    private int count;

                    public int Count
                    {
                        get
                        {
                            if (count < 0)
                                throw new System.ArgumentException("Bad");

                            return 1;
                        }
                    }
                }
            }
            """;

        string Field = Names.Get(IdentifierKind.Field, "F:My.Shape.count");

        Assert.That(TranslateSource(Source), Does.Contain($"int32\n        reads *\n    {{\n        assert !(({Field} < 0));\n        1\n    }}\n"), "A guard that reads mutable state gives the reads * clause.");
    }

    [Test]
    public void TestStateInGuard()
        => Assert.That(TranslateContent("{ System.ArgumentOutOfRangeException.ThrowIfGreaterThan(n, s.Limit); return n; }"), Does.Contain("int32\n        reads *\n    {\n        assert ("));

    [TestCase("{ if (n < 0) throw new System.InvalidOperationException(); return n; }", ImpureBody)]
    [TestCase("{ if (n < 0) throw new System.ArgumentException(); else return n; }", ImpureBody)]
    [TestCase("{ if (n < 0) return 0; return n; }", ImpureBody)]
    [TestCase("{ System.ArgumentOutOfRangeException.ThrowIfNegative(n); throw new System.ArgumentException(); }", ImpureBody)]
    [TestCase("{ System.ArgumentOutOfRangeException.ThrowIfNegative(Shape.Make()); return n; }", "its expression contains Shape.Make(), and Make is not a pure method: " + ImpureBody)]
    [TestCase("{ if (Shape.Make() < 0) throw new System.ArgumentException(); return n; }", "its expression contains Shape.Make(), and Make is not a pure method: " + ImpureBody)]
    [TestCase("=> throw new System.ArgumentException();", "its expression contains throw new System.ArgumentException()")]
    [TestCase("=> n >= 0 ? n : throw new System.InvalidOperationException();", "its expression contains throw new System.InvalidOperationException()")]
    [TestCase("=> (t ?? throw new System.InvalidOperationException()).Total;", "its expression contains throw new System.InvalidOperationException()")]
    public void TestNotPure(string body, string reason)
    {
        const string Extra = """
            /// <precondition condition="Tools.Run(s, t, m, n) &gt; 0" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public static void Use(Shape s, Shape? t, int? m, int n) { }
            """;

        Assert.That(Translate(CreateSource(body, Extra), "My.Tools").UnsupportedFeature.Message, Is.EqualTo($"CAWD6002: The condition Tools.Run(s, t, m, n) > 0 of My.Tools.Use(My.Shape, My.Shape?, int?, int) calls My.Tools.Run(My.Shape, My.Shape?, int?, int), which is not a pure method: {reason}."));
    }

    // The body of a lambda is not that of a function: only the operand that is never evaluated is ignored.
    [Test]
    public void TestLambda()
    {
        const string Ignored = "{ System.Func<Shape, int> f = x => (x ?? throw new System.ArgumentNullException(nameof(x))).Total; return f(s); }";
        const string Evaluated = "{ System.Func<int, int> f = x => x > 0 ? x : throw new System.ArgumentException(); return f(n); }";
        string X = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(TranslateContent(Ignored), Does.Contain(Expand($"=> {X}.{{Total}}())")));
        Assert.That(Translate(CreateSource(Evaluated, string.Empty), "My.Tools").Status, Is.EqualTo(TranslationStatus.Unsupported));
    }

    private static string Expand(string text)
        => text.Replace("{s}", GetParameter("s"), StringComparison.Ordinal)
               .Replace("{t}", GetParameter("t"), StringComparison.Ordinal)
               .Replace("{m}", GetParameter("m"), StringComparison.Ordinal)
               .Replace("{n}", GetParameter("n"), StringComparison.Ordinal)
               .Replace("{Total}", Names.Get(IdentifierKind.Method, "get_Total"), StringComparison.Ordinal);

    private static string GetParameter(string name)
        => Names.Get(IdentifierKind.Parameter, $"{RunId}/{name}");

    private static string CreateSource(string body, string extra)
        => $$"""
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    public int Total { get; }

                    public int Limit { get; set; }

                    /// <nothrow/>
                    public static int Make() { ; return 1; }
                }

                public static class Tools
                {
                    /// <nothrow/>
                    public static int Run(Shape s, Shape? t, int? m, int n) {{body}}

                    {{extra}}
                }
            }
            """;

    private static string TranslateContent(string body)
        => TranslateSource(CreateSource(body, string.Empty), "My.Tools");

    private static string TranslateSource(string source, string typeName = "My.Shape")
    {
        TranslationResult Result = Translate(source, typeName);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        return Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, $"T:{typeName}")}.dfy").Content;
    }

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }
}
