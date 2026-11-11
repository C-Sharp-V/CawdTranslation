namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class RecoveryTest
{
    [Test]
    public void TestStatements()
    {
        const string Body = """
            if (a > 0)
            {
                switch (a) { case 1: goto case 2; case 2: break; }
                int b = 1;
            }
            else
            {
                switch (a) { case 3: goto case 4; case 4: break; }
            }

            for (int i = 0; i < a; i++) { if (i == 1) continue; }
            """;

        TranslationResult Result = TranslateBody(Body);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(GetMessages(Result), Is.EqualTo(new List<string>
        {
            "CAWD4002: The statement goto case 2; is not supported.",
            "CAWD4002: The statement goto case 4; is not supported.",
            "CAWD4003: A continue statement applies to a for loop.",
        }));
        Assert.That(Result.UnsupportedFeature, Is.SameAs(Result.UnsupportedFeatures[0]));
    }

    [Test]
    public void TestLocalOfAbandonedStatement()
    {
        const string Body = """
            float f = 1;
            int b = a;
            switch (b) { case 1: goto case 2; case 2: break; }
            """;

        TranslationResult Result = TranslateBody(Body);

        Assert.That(GetMessages(Result), Is.EqualTo(new List<string>
        {
            "CAWD3002: The floating point type float is not supported.",
            "CAWD4002: The statement goto case 2; is not supported.",
        }));
    }

    [Test]
    public void TestUnsupportedTypeReportedOnce()
    {
        const string Body = """
            float x = 1;
            float y = 2;
            double z = 3;
            float w = 4;
            """;

        TranslationResult Result = TranslateBody(Body);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetMessages(Result), Is.EqualTo(new List<string>
        {
            "CAWD3002: The floating point type float is not supported.",
            "CAWD3002: The floating point type double is not supported.",
        }));
        Assert.That(GetLine(Result.UnsupportedFeatures[1]), Is.EqualTo(GetLine(Result.UnsupportedFeatures[0]) + 2), "Each type is reported at its first use.");
    }

    [Test]
    public void TestUnsupportedAttributeReportedOnce()
    {
        const string Source = """
            namespace My
            {
                [System.Flags]
                public interface IShape { }

                [System.Flags]
                public interface ICircle { }
            }
            """;

        TranslationResult Result = Translate(Source, "My.IShape", "My.ICircle");

        Assert.That(GetMessages(Result), Is.EqualTo(new List<string> { "CAWD1004: The attribute System.FlagsAttribute is not supported." }));
    }

    [Test]
    public void TestDuplicateRemoved()
    {
        const string Body = "do { switch (a) { case 1: goto case 2; case 2: break; } } while (a > 0);";

        TranslationResult Result = TranslateBody(Body);

        Assert.That(GetMessages(Result), Is.EqualTo(new List<string> { "CAWD4002: The statement goto case 2; is not supported." }));
    }

    [Test]
    public void TestUsingDeclaration()
    {
        const string Body = """
            using System.IO.MemoryStream m = new();
            switch (a) { case 1: goto case 2; case 2: break; }
            """;

        TranslationResult Result = TranslateBody(Body);

        Assert.That(GetMessages(Result), Has.Count.EqualTo(2).And.Contains("CAWD4002: The statement goto case 2; is not supported."));
    }

    [Test]
    public void TestMembers()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    public event System.EventHandler? Changed;

                    public int this[int i] => i;

                    public void Run(int a)
                    {
                        switch (a) { case 1: goto case 2; case 2: break; }
                    }

                    public decimal Price() => 0;

                    public int Count() => 1;
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Shape");

        Assert.That(GetMessages(Result), Is.EqualTo(new List<string>
        {
            "CAWD2020: The event Changed of My.Shape is not supported.",
            "CAWD2009: The indexer of My.Shape is not supported.",
            "CAWD4002: The statement goto case 2; is not supported.",
            "CAWD3003: The type decimal is not supported.",
        }));
    }

    [Test]
    public void TestInterfaceMembers()
    {
        const string Source = """
            namespace My
            {
                public interface IShape
                {
                    static int Zero() => 0;

                    int Count();

                    static int One() => 1;
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.IShape");

        Assert.That(GetMessages(Result), Is.EqualTo(new List<string>
        {
            "CAWD1012: The static member Zero of the interface My.IShape is not supported.",
            "CAWD1012: The static member One of the interface My.IShape is not supported.",
        }));
    }

    [Test]
    public void TestTypes()
    {
        const string Source = """
            namespace My
            {
                public struct Mutable { }

                public class Shape
                {
                    public void Run(int a)
                    {
                        switch (a) { case 1: goto case 2; case 2: break; }
                    }
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Mutable", "My.Shape");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures, Has.Length.EqualTo(2));
        Assert.That(GetMessages(Result)[1], Is.EqualTo("CAWD4002: The statement goto case 2; is not supported."));
    }

    [Test]
    public void TestContractConditions()
    {
        const string Source = """
            namespace My
            {
                public class Account
                {
                    public int Balance { get; set; }

                    /// <precondition condition="Balance &gt;" cref="System.ArgumentException"/>
                    /// <precondition condition="Balance &gt; 0" cref="System.ArgumentException"/>
                    /// <precondition condition="Unknown &gt; 0" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public void Bad() { }
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Account");

        Assert.That(GetMessages(Result), Is.EqualTo(new List<string>
        {
            "CAWD6001: The condition Balance > of the precondition tag of My.Account.Bad() is not valid.",
            "CAWD6001: The condition Unknown > 0 of the precondition tag of My.Account.Bad() is not valid.",
        }));
    }

    [Test]
    public void TestArguments()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    public void Run(int a, uint u)
                    {
                        Take(a % 2, a, a / 3, u % 2u);
                        int b = a;
                    }

                    public void Take(int x, int y, int z, uint w) { }
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Shape");

        Assert.That(GetMessages(Result), Has.Count.EqualTo(2).And.All.StartsWith("CAWD5003: "));
    }

    [Test]
    public void TestOperands()
    {
        TranslationResult Result = TranslateBody("bool b = a % 2 < a / 3;");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetMessages(Result), Has.Count.EqualTo(2).And.All.StartsWith("CAWD5003: "));
        Assert.That(GetLine(Result.UnsupportedFeatures[0]), Is.EqualTo(GetLine(Result.UnsupportedFeatures[1])));
    }

    [Test]
    public void TestInterpolationHoles()
    {
        const string Body = """
            string s = $"{a} and {a,5} and {a:X}";
            """;

        TranslationResult Result = TranslateBody(Body);

        Assert.That(GetMessages(Result), Is.EqualTo(new List<string>
        {
            "CAWD5007: The hole {a} of an interpolated string is not a string, or has an alignment or a format.",
            "CAWD5007: The hole {a,5} of an interpolated string is not a string, or has an alignment or a format.",
            "CAWD5007: The hole {a:X} of an interpolated string is not a string, or has an alignment or a format.",
        }));
    }

    [Test]
    public void TestArrayElements()
    {
        TranslationResult Result = TranslateBody("int[] b = [a % 2, a, a / 3];");

        Assert.That(GetMessages(Result), Has.Count.EqualTo(2).And.All.StartsWith("CAWD5003: "));
    }

    [Test]
    public void TestSwitchArms()
    {
        TranslationResult Result = TranslateBody("int b = a switch { 1 => a % 2, 2 => a, _ => a / 3 };");

        Assert.That(GetMessages(Result), Has.Count.EqualTo(2).And.All.StartsWith("CAWD5003: "));
    }

    [Test]
    public void TestSuccess()
    {
        TranslationResult Result = TranslateBody("int b = a + 1;");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.UnsupportedFeatures, Is.Empty);
        Assert.That(Result.UnsupportedFeature, Is.SameAs(Unsupported.Empty));
    }

    private static List<string> GetMessages(TranslationResult result)
        => [.. result.UnsupportedFeatures.Select(p => p.Message)];

    private static int GetLine(Unsupported feature)
        => feature.Location.GetLineSpan().StartLinePosition.Line;

    private static TranslationResult TranslateBody(string body)
    {
        string Source = $$"""
            namespace My
            {
                public class Shape
                {
                    public void Run(int a)
                    {
                        {{body}}
                    }
                }
            }
            """;

        return Translate(Source, "My.Shape");
    }

    private static TranslationResult Translate(string source, params IEnumerable<string> typeNames)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        ISymbol[] Symbols = [.. typeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"The type {p} is not found."))];

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
    }
}
