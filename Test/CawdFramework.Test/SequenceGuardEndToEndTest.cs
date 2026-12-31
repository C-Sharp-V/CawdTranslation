namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate null checks on sequence parameters, sequence receivers of extension blocks, throw expressions in a branch of a type parameter type, and awaited delays with ConfigureAwait.
[TestFixture]
internal class SequenceGuardEndToEndTest
{
    // The type of a sequence parameter is never null, so that Dafny proves the postcondition of each check.
    private const string NullChecks = """
        public static class Checks
        {
            /// <precondition condition="items is not null" cref="System.ArgumentNullException"/>
            /// <precondition condition="items != null" cref="System.ArgumentNullException"/>
            /// <precondition condition="items.Any()" cref="System.ArgumentException"/>
            /// <postcondition condition="result == items.First()"/>
            /// <nothrow/>
            public static int First(IEnumerable<int> items) => (items ?? throw new ArgumentNullException(nameof(items))).First();

            /// <nothrow/>
            public static int Guarded(IEnumerable<int> items)
            {
                ArgumentNullException.ThrowIfNull(items);

                if (items is null)
                    throw new ArgumentNullException(nameof(items));

                return items.Count();
            }

            /// <nothrow/>
            /// <postcondition condition="result"/>
            public static bool Comparisons(IEnumerable<int> items) => items is not null && items != null && null != items && !(items is null) && !(items == null) && !(null == items);

            /// <nothrow/>
            public static int Loop(IEnumerable<int> items)
            {
                int n = 0;

                foreach (int i in items ?? throw new ArgumentNullException(nameof(items)))
                    n = i;

                return n;
            }

            /// <nothrow/>
            public static int Passed(IEnumerable<int> items) => Loop(items ?? throw new ArgumentNullException(nameof(items))) > Loop((items ?? throw new ArgumentNullException(nameof(items))).Where(p => p > 0)) ? 1 : 0;

            /// <nothrow/>
            /// <postcondition condition="result == 1"/>
            public static int Caller()
            {
                ImmutableArray<int> values = [1, 2, 3];

                return First(values);
            }
        }
        """;

    private const string ExtensionBlock = """
        public static class Extensions
        {
            extension<T>(IEnumerable<T> items)
            {
                /// <precondition condition="items is not null" cref="System.ArgumentNullException"/>
                /// <precondition condition="items.Any()" cref="System.ArgumentException"/>
                /// <nothrow/>
                public T FirstItem()
                    => (items ?? throw new ArgumentNullException(nameof(items))).Any()
                        ? items.First()
                        : throw new ArgumentException("The sequence is empty.", nameof(items));

                /// <nothrow/>
                public bool IsEmpty => !items.Any();

                /// <nothrow/>
                public bool TryFirst(T other, out T value)
                {
                    value = items.Any() ? items.First() : other;
                    return items.Any();
                }
            }

            extension(IEnumerable<int> values)
            {
                /// <nothrow/>
                public int Size() => values.Count();
            }
        }

        public static class User
        {
            /// <nothrow/>
            public static int Caller()
            {
                ImmutableArray<int> values = [1, 2, 3];
                bool b = values.IsEmpty;
                int s = values.Size();
                bool c = values.TryFirst(0, out int first);

                return b || c == (first > 5) || s != 3 ? 0 : values.FirstItem() > Extensions.FirstItem(values.Where(p => p > 0)) ? 1 : 2;
            }
        }
        """;

    private const string ThrowBranches = """
        public static class Branches
        {
            /// <precondition condition="b" cref="System.ArgumentException"/>
            /// <nothrow/>
            public static T WhenTrue<T>(bool b, T value) => b ? value : throw new ArgumentException("Not allowed.", nameof(b));

            /// <precondition condition="!b" cref="System.ArgumentException"/>
            /// <nothrow/>
            public static T WhenFalse<T>(bool b, T value) => b ? throw new ArgumentException("Not allowed.", nameof(b)) : value;

            /// <precondition condition="b || c" cref="System.ArgumentException"/>
            /// <nothrow/>
            public static T Nested<T>(bool b, bool c, T first, T second) => b ? first : c ? second : throw new ArgumentException("Not allowed.", nameof(b));

            /// <nothrow/>
            public static T Called<T>(bool b, T value) => b ? value : Same(value);

            /// <nothrow/>
            public static T Same<T>(T value) => value;

            /// <precondition condition="n == 0 || n == 1" cref="System.ArgumentException"/>
            /// <nothrow/>
            public static T Switched<T>(int n, T first, T second) => n switch { 0 => first, 1 => second, _ => throw new ArgumentException("Not allowed.", nameof(n)) };
        }
        """;

    private const string Delays = """
        public static class Delays
        {
            /// <nothrow/>
            public static async Task Run(bool b)
            {
                await Task.Delay(1).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(b);
                await Task.WhenAll(Other(), Other()).ConfigureAwait(false);
            }

            /// <nothrow/>
            public static async Task Other() => await Task.Yield();
        }
        """;

    [TestCase(NullChecks, TestName = "Null checks on a sequence parameter")]
    [TestCase(ExtensionBlock, TestName = "Sequence receiver of an extension block")]
    [TestCase(ThrowBranches, TestName = "Throw expression in a branch of a type parameter type")]
    [TestCase(Delays, TestName = "ConfigureAwait on Task.Delay and Task.WhenAll")]
    [Category("Contracts")]
    public void TestVerified(string declarations)
    {
        TranslationResult Result = Translate(declarations);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => $"{p.Message} {p.Location.GetLineSpan().StartLinePosition}"), Is.Empty);
        Assert.That(EndToEnd.Verify(Result, out string Output), Is.Zero, Output);
    }

    // No caller can give null to a sequence parameter without a verification error, so that the null checks can be translated as always true.
    [TestCase("FrozenSet<int>? set", "Take(set!)", TestName = "A nullable collection")]
    [TestCase("FrozenSet<int>? set", "Extensions.Size(set!)", TestName = "A nullable receiver")]
    [Category("Contracts")]
    public void TestNullArgumentNotProved(string parameter, string call)
    {
        TranslationResult Result = Translate(CreateCaller(parameter, call));

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("might be null").Or.Contain("may be null").Or.Contain("could be null"));
    }

    [Test]
    public void TestNullLiteral()
        => Assert.That(Translate(CreateCaller(string.Empty, "Take(null!)")).UnsupportedFeatures.Select(p => p.Message), Is.EqualTo(["CAWD5030: The argument null of the sequence parameter items is null."]));

    [TestCase("Take(null!)")]
    [TestCase("Take(default!)")]
    [TestCase("Take((IEnumerable<int>)null!)")]
    [TestCase("Take(((ImmutableList<int>?)null)!)")]
    public void TestNullArgumentUnsupported(string call)
        => Assert.That(Translate(CreateCaller(string.Empty, call)).UnsupportedFeatures, Is.Not.Empty);

    [TestCase("public static class C { public static async Task M() => await Task.Delay(1).ConfigureAwait(B()); public static bool B() { int n = 1; n++; return n > 1; } }", "CAWD6003: An argument of Task.Delay(1).ConfigureAwait(B()) contains a call, a creation or a pattern variable.", TestName = "ConfigureAwait with a call")]
    [TestCase("public static class C { public static T? M<T>(bool b, T value) => b ? value : throw new ArgumentException(\"No.\", nameof(b)); public static T N<T>(bool b, T? value) => b ? value! : throw new ArgumentException(\"No.\", nameof(b)); }", "CAWD3005", TestName = "A nullable type parameter in a branch")]
    public void TestUnsupported(string declarations, string expected)
        => Assert.That(Translate(declarations).UnsupportedFeatures.Select(p => p.Message), Has.Some.StartsWith(expected));

    private static string CreateCaller(string parameter, string call)
        => $$"""
            public static class Extensions
            {
                extension(IEnumerable<int> values)
                {
                    /// <nothrow/>
                    public int Size() => values.Count();
                }
            }

            public static class Caller
            {
                /// <nothrow/>
                public static int Take(IEnumerable<int> items) => items.Count();

                /// <nothrow/>
                public static int Call({{parameter}}) => {{call}};
            }
            """;

    private static TranslationResult Translate(string declarations)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Frozen;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;
            using System.Threading.Tasks;

            {{declarations}}
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return EndToEnd.Translate(Compilation, Trees);
    }
}
