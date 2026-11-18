namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class HeartbeatTest
{
    private const string DependencySource = """
        namespace My
        {
            public class Shape
            {
                public int Area() => new Circle().Radius();
            }

            public class Circle
            {
                public int Radius() => 1;
                public int Diameter() => 2;
                public int Perimeter() => 6;
            }
        }
        """;

    [Test]
    public void TestProgress()
    {
        List<int> ValueList = [];
        TranslationResult Result = Translate(DependencySource, ValueList.Add, "My.Shape");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles, Has.Length.EqualTo(2));
        Assert.That(ValueList[0], Is.Zero);
        Assert.That(ValueList, Is.Ordered, "The progress never decreases, even when a dependency is discovered.");
        Assert.That(ValueList.Count(p => p == 100), Is.EqualTo(1));
        Assert.That(ValueList[^1], Is.EqualTo(100));
        Assert.That(ValueList, Has.Some.InRange(1, 99));
        Assert.That(ValueList, Has.Count.GreaterThan(5), "Each type and each member signals.");
    }

    [Test]
    public void TestLargeTypeWeighsMore()
    {
        const string Source = """
            namespace My
            {
                public class Large
                {
                    public int First() => 1;
                    public int Second() => 2;
                    public int Third() => 3;
                    public int Fourth() => 4;
                    public int Fifth() => 5;
                    public int Sixth() => 6;
                }

                public class Small { }
            }
            """;

        List<int> ValueList = [];
        _ = Translate(Source, ValueList.Add, "My.Large", "My.Small");

        Assert.That(ValueList.Where(p => p < 100).Max(), Is.GreaterThan(50), "The small type starts after most of the work is done.");
    }

    [Test]
    public void TestListedTypeNotTranslated()
    {
        const string Source = """
            namespace Microsoft.CodeAnalysis
            {
                internal sealed class EmbeddedAttribute : System.Attribute { }
            }

            namespace My
            {
                public class Shape { }
            }
            """;

        List<int> ValueList = [];
        TranslationResult Result = Translate(Source, ValueList.Add, "Microsoft.CodeAnalysis.EmbeddedAttribute", "My.Shape");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles, Has.Length.EqualTo(1));
        Assert.That(ValueList, Is.Ordered);
        Assert.That(ValueList[^1], Is.EqualTo(100));
    }

    [Test]
    public void TestNoSymbols()
    {
        List<int> ValueList = [];
        _ = Translate(DependencySource, ValueList.Add);

        Assert.That(ValueList, Is.EqualTo([0, 100]));
    }

    [Test]
    public void TestThrowingHeartbeat()
    {
        const string Message = "The heartbeat failed.";

        Assert.That(() => Translate(DependencySource, _ => throw new InvalidOperationException(Message), "My.Shape"),
                    Throws.InvalidOperationException.With.Message.EqualTo(Message));
    }

    [Test]
    public void TestCanceledHeartbeat()
    {
        const int CancelingCall = 3;

        using CancellationTokenSource Source = new();
        int CallCount = 0;

        void Heartbeat(int _)
        {
            if (++CallCount == CancelingCall)
                Source.Cancel();

            Source.Token.ThrowIfCancellationRequested();
        }

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => Translate(DependencySource, Heartbeat, "My.Shape"), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(CallCount, Is.EqualTo(CancelingCall));
    }

    [Test]
    public void TestSharedTranslator()
    {
        const int TranslationCount = 8;

        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());
        TranslationResult Expected = TranslateWith(Translator, DependencySource);
        TranslationResult[] Results = new TranslationResult[TranslationCount];

        _ = Parallel.For(0, TranslationCount, i => Results[i] = TranslateWith(Translator, DependencySource));

        Assert.That(Results.Select(p => p.DafnyFiles.Select(f => f.Content)), Has.All.EqualTo(Expected.DafnyFiles.Select(f => f.Content)));
    }

    private static TranslationResult Translate(string source, Action<int> heartbeat, params IEnumerable<string> typeNames)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        ISymbol[] Types = [.. typeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"The type {p} is not found."))];

        return new Translator(new TranslatorOptions { Heartbeat = heartbeat }, TestFramework.CreateDescription()).Translate(Compilation, Types);
    }

    private static TranslationResult TranslateWith(Translator translator, string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("The type My.Shape is not found.");

        return translator.Translate(Compilation, [Type]);
    }
}
