namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate sequence parameters that a primary constructor, a closure or a local function captures, and verify them with Dafny.
[TestFixture]
[Category("Collections")]
internal class CapturedSequenceEndToEndTest
{
    [Test]
    public void TestCaptures()
    {
        TranslationResult Result = Translate("""
            public sealed class Keeper(IEnumerable<int> items, int limit)
            {
                /// <nothrow/>
                /// <postcondition condition="result == items.Count()"/>
                public int Count() => items.Count();

                public int Size { get; } = items.Count();

                /// <nothrow/>
                public bool IsBelow() => items.All(p => p < limit);

                /// <nothrow/>
                public int GetTotal()
                {
                    int Total = 0;

                    foreach (int Item in items)
                        if (Item > 0 && Total < 100)
                            Total++;

                    return Total;
                }

                /// <nothrow/>
                public Action GetAction()
                {
                    int Start = 1;
                    return () => Sink.Value = items.Count() > limit ? Start : limit;
                }

                /// <nothrow/>
                public int GetLocal()
                {
                    int Start = 1;
                    return Read(Start);

                    int Read(int value) => items.Any() ? value : limit;
                }

                /// <nothrow/>
                public int GetStatic()
                {
                    return Read(1);

                    int Read(int value) => value;
                }
            }

            public readonly struct Holder(IEnumerable<string> names)
            {
                /// <nothrow/>
                public int Count() => names.Count();
            }

            public static class Sink
            {
                public static int Value { get; set; }
            }

            public static class Program
            {
                /// <nothrow/>
                public static Action Capture(IEnumerable<int> items, int limit) => () => Sink.Value = items.Count() + 0 * limit > 1 ? items.Count() : limit;

                /// <nothrow/>
                public static int Local(IEnumerable<int> items)
                {
                    return Read(0);

                    int Read(int value) => items.Any() ? value : 1;
                }

                /// <nothrow/>
                public static int Run()
                {
                    ImmutableArray<int> Items = [1, 2, 3];
                    ImmutableArray<string> Names = ["a"];
                    Keeper First = new(Items, 5);
                    Holder Second = new(Names);
                    Action Run = First.GetAction();
                    Action Other = Capture(Items.Select(p => p > 1 ? 1 : 0), 1);

                    Run();
                    Other();
                    return First.Count() == 3 ? Second.Count() : Local(Items);
                }
            }
            """);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // A captured parameter of another type is a field of this as well.
    [Test]
    public void TestCapturedValue()
    {
        TranslationResult Result = Translate("""
            public sealed class Counter(int step)
            {
                public int Value { get; set; }

                /// <nothrow/>
                public int GetStep() => step;

                /// <nothrow/>
                public Action GetAction() => () => Value = step;

                /// <nothrow/>
                public Action GetStaticAction() => () => Sink.Value = step;

                /// <nothrow/>
                public int GetLocal()
                {
                    return Read(1);

                    int Read(int value) => value > 0 ? step : 0;
                }
            }

            public static class Sink
            {
                public static int Value { get; set; }
            }
            """);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [Test]
    public void TestNotProved()
    {
        TranslationResult Result = Translate("""
            public sealed class Keeper(IEnumerable<int> items)
            {
                /// <nothrow/>
                /// <postcondition condition="result == 2"/>
                public int Count() => items.Count();
            }
            """);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain(" verified, 1 error"));
    }

    private static TranslationResult Translate(string declarations)
    {
        ImmutableArray<SyntaxTree> Trees =
        [
            CSharpSyntaxTree.ParseText($$"""
                #nullable enable
                namespace Sample;

                using System;
                using System.Collections.Generic;
                using System.Collections.Immutable;
                using System.Linq;

                {{declarations}}
                """),
        ];

        return EndToEnd.Translate(EndToEnd.CreateNetCompilation("CapturedSequences", Trees), Trees);
    }
}
