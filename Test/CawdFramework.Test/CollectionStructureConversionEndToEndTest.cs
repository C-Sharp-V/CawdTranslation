namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate and verify conversions of ImmutableArray<T> to IReadOnlyList<T> and IReadOnlyCollection<T>.
[TestFixture]
[Category("Features")]
internal class CollectionStructureConversionEndToEndTest
{
    // FirstItem has the two versions of the StrykerTools package.
    private const string Declarations = """
        public sealed record Box(IReadOnlyList<int> Items);

        public static class Extensions
        {
            extension<T>(IReadOnlyCollection<T> items)
            {
                /// <precondition condition="items.Count &gt; 0" cref="System.ArgumentException"/>
                public T FirstItem()
                {
                    if (items.Count == 0)
                        throw new ArgumentException("Empty.", nameof(items));

                    return items.First();
                }
            }

            extension<T>(IEnumerable<T> items)
            {
                /// <precondition condition="items.Any()" cref="System.ArgumentException"/>
                public T FirstItem()
                {
                    if (!items.Any())
                        throw new ArgumentException("Empty.", nameof(items));

                    return items.First();
                }
            }

            /// <postcondition condition="result == items.Count"/>
            /// <nothrow/>
            public static int Size<T>(IReadOnlyCollection<T> items) => items.Count;

            /// <precondition condition="items.Count &gt; 1" cref="System.ArgumentException"/>
            /// <nothrow/>
            public static int Second(IReadOnlyList<int> items)
            {
                if (items.Count <= 1)
                    throw new ArgumentException("Too short.", nameof(items));

                return items[1];
            }
        }
        """;

    [TestCase("return values.FirstItem();", TestName = "The receiver of an extension member")]
    [TestCase("return values.Where(p => p > 1).Count() > 0 ? values.FirstItem() : 0;", TestName = "A conversion in a branch")]
    [TestCase("return values.Skip(1).FirstItem();", TestName = "A chain uses the version for sequences")]
    [TestCase("return Extensions.Second(values);", TestName = "An argument of type IReadOnlyList")]
    [TestCase("IReadOnlyList<int> list = values; return list[2];", TestName = "An initializer")]
    [TestCase("IReadOnlyCollection<int>? list = null; list = values; return list.Count;", TestName = "An assignment to a type that can be null")]
    [TestCase("int first = Extensions.Second(values); int second = Extensions.Second(values); return first > second ? first : second;", TestName = "Two conversions of the same array")]
    [TestCase("return Check(Extensions.Size(values) == 3);", TestName = "The elements of the result")]
    [TestCase("Box box = new(values); return box.Items.Count;", TestName = "A property of a record")]
    [TestCase("int total = 0; foreach (int value in Convert(values)) { if (value > total) total = value; } return total;", TestName = "A return value")]
    public void TestVerified(string body)
    {
        int ExitCode = Verify($"ImmutableArray<int> values = [1, 2, 3]; {body}", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("ImmutableArray<int> values = []; return values.FirstItem();", "a precondition for this call could not be proved", TestName = "An empty array")]
    [TestCase("ImmutableArray<int> values = default; return Extensions.Size(values);", "a precondition for this call could not be proved", TestName = "A default array")]
    [TestCase("ImmutableArray<int> values = [1]; IReadOnlyList<int> x = values; IReadOnlyList<int> y = values; return Check(x != y);", "function precondition could not be proved", TestName = "Two conversions are not known to be different")]
    [TestCase("ImmutableArray<int> values = [1]; IReadOnlyList<int> x = values; IReadOnlyList<int> y = values; return Check(x == y);", "function precondition could not be proved", TestName = "Two conversions are not known to be the same")]
    public void TestNotVerified(string body, string expected)
    {
        int ExitCode = Verify(body, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain(expected));
        Assert.That(Output, Does.Contain(" 1 error"));
    }

    private static int Verify(string body, out string output)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample
            {
                using System;
                using System.Collections.Generic;
                using System.Collections.Immutable;
                using System.Linq;

                {{Declarations}}

                public static class User
                {
                    public static int Use() { {{body}} }

                    /// <precondition condition="condition" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public static int Check(bool condition) => condition ? 1 : 0;

                    /// <precondition condition="values.IsDefault == false" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public static IReadOnlyList<int> Convert(ImmutableArray<int> values) => values;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        return EndToEnd.Verify(Result, out output);
    }
}
