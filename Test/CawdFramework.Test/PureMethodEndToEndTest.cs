namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests check that pure methods are translated to functions that conditions and lambdas can call, and verify the result with Dafny, which proves the
// preconditions at each call, and the termination of recursive methods whose first parameter is a decreasing counter.
[TestFixture]
[Category("Contracts")]
internal class PureMethodEndToEndTest
{
    [Test]
    public void TestConditionsAndLambdas()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public static class IdentifierHelper
            {
                // The public method checks its argument, then calls the private pure method.
                /// <nothrow/>
                public static bool IsValidIdentifier(string identifier)
                {
                    System.ArgumentNullException.ThrowIfNull(identifier);
                    return IsValid(identifier);
                }

                /// <nothrow/>
                public static bool IsValid(string identifier)
                    => identifier.Length > 0 && IsStart(identifier[0]) && AreParts(identifier.Length - 1, identifier);

                /// <nothrow/>
                public static bool IsStart(char c)
                    => (c >= 'a' && c <= 'z') || c == '_';

                /// <nothrow/>
                public static bool IsPart(char c)
                    => IsStart(c) || (c >= '0' && c <= '9');

                // The first parameter decreases at each call, which proves termination.
                /// <precondition condition="remaining &gt;= 0 &amp;&amp; remaining &lt; identifier.Length" cref="System.ArgumentOutOfRangeException"/>
                /// <nothrow/>
                private static bool AreParts(int remaining, string identifier)
                    => remaining == 0 || (IsPart(identifier[identifier.Length - remaining]) && AreParts(remaining - 1, identifier));
            }

            public static class Limits
            {
                /// <summary>Gets the limit, which can change.</summary>
                public static int Max { get; internal set; } = 64;

                /// <nothrow/>
                public static bool IsWithin(int n) => n >= 0 && n <= Max;

                // The expression reads no mutable state, but the precondition does: the function has the reads * clause, which its requires clause needs.
                /// <precondition condition="Limits.IsWithin(n)" cref="System.ArgumentOutOfRangeException"/>
                /// <nothrow/>
                public static int Previous(int n) => n - 1;

                // The postcondition reads only the return value and the parameter, so the function stays state-free.
                /// <postcondition condition="result == n"/>
                /// <nothrow/>
                public static int Same(int n) => n;
            }

            public sealed class Namer
            {
                private readonly string prefix = "n";
                private int count;

                /// <nothrow/>
                public string Prefix() => prefix;

                /// <nothrow/>
                public int Count() => count;

                /// <precondition condition="IdentifierHelper.IsValid(name)" cref="System.ArgumentException"/>
                /// <nothrow/>
                public string Qualify(string name) => Prefix() + "." + name;

                /// <nothrow/>
                public string QualifyChecked(string name)
                {
                    count = 1;
                    return IdentifierHelper.IsValid(name) ? Qualify(name) : Prefix();
                }

                /// <nothrow/>
                public bool AllValid(string[] names)
                {
                    System.Func<string, bool> check = p => IdentifierHelper.IsValid(p);
                    System.Func<char, bool> start = IdentifierHelper.IsStart;
                    return names.Length == 0 || (check(names[0]) && start('a'));
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("PureMethods", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // The members with an argument guard are functions: the callers know their result, and Dafny proves the guards from the preconditions.
    [Test]
    public void TestGuardedMembers()
    {
        const string Body = """
            extension<T>(IReadOnlyCollection<T> items)
            {
                /// <nothrow/>
                public bool IsEmpty => (items ?? throw new ArgumentNullException(nameof(items))).Count == 0;

                /// <precondition condition="items.Count &gt; 0" cref="ArgumentException"/>
                /// <nothrow/>
                public T FirstItem()
                    => (items ?? throw new ArgumentNullException(nameof(items))).Count > 0 ? items.First() : throw new ArgumentException("Empty", nameof(items));
            }

            /// <nothrow/>
            public static string GetFirstName(IReadOnlyCollection<string> names)
                => names.IsEmpty ? string.Empty : names.FirstItem();

            /// <precondition condition="n &gt;= 0 &amp;&amp; n &lt; 1000" cref="ArgumentOutOfRangeException"/>
            /// <nothrow/>
            public static int Twice(int n)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(n);

                if (n >= 1000)
                    throw new ArgumentOutOfRangeException(nameof(n));

                return n * 2;
            }

            /// <precondition condition="text is not null" cref="ArgumentNullException"/>
            /// <nothrow/>
            public static int GetLength(string? text)
            {
                ArgumentNullException.ThrowIfNull(text);
                return text.Length;
            }

            /// <precondition condition="text is not null" cref="ArgumentNullException"/>
            /// <precondition condition="n &gt;= 0 &amp;&amp; n &lt; 1000 &amp;&amp; Twice(n) &gt; 10" cref="ArgumentException"/>
            /// <postcondition condition="result &gt; 10"/>
            /// <nothrow/>
            public static int Use(string? text, int n)
                => GetLength(text) == text.Length ? Twice(n) : 0;
            """;

        int ExitCode = Verify(Body, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("public static int Run(int n) { ArgumentOutOfRangeException.ThrowIfNegative(n); return n; }")]
    [TestCase("public static int Run(int n) { if (n < 0) throw new ArgumentException(null, nameof(n)); return n; }")]
    [TestCase("public static int Run(int n) => n < 0 ? throw new ArgumentException(null, nameof(n)) : n;")]
    [TestCase("public static int Run(string? s) => (s ?? throw new ArgumentNullException(nameof(s))).Length;")]
    [TestCase("public static int Run(int? n) => n ?? throw new ArgumentNullException(nameof(n));")]
    public void TestMissingPrecondition(string member)
    {
        int ExitCode = Verify($"/// <nothrow/>\n{member}", out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("assertion might not hold"));
        Assert.That(Output, Does.Contain(" 1 error"));
    }

    private static int Verify(string body, out string output)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Linq;

            public static class Guarded
            {
            {{body}}
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Guarded", Trees);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        return EndToEnd.Verify(Result, out output);
    }
}
