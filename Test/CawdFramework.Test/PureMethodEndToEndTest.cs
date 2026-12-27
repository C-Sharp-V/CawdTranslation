namespace CSharpV.Cawd.Framework.Test;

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
}
