namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate instance members that rely on the invariant of their own instance, and verify them with Dafny.
[TestFixture]
[Category("Contracts")]
internal class InvariantThisEndToEndTest
{
    [Test]
    public void TestMembersRelyOnInvariant()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            /// <invariant condition="Divisor &gt; 0">The divisor is positive.</invariant>
            public class Ratio
            {
                /// <precondition cref="ArgumentOutOfRangeException" condition="divisor &gt; 0"><paramref name="divisor"/> is positive.</precondition>
                /// <nothrow/>
                /// <postcondition condition="Divisor == divisor &amp;&amp; Inverse == 1000 / divisor">The ratio is initialized.</postcondition>
                public Ratio(uint divisor)
                {
                    if (divisor == 0)
                        throw new ArgumentOutOfRangeException(nameof(divisor));

                    Divisor = divisor;
                    _ = Divide(1);
                }

                /// <nothrow/>
                public uint Divisor { get; }

                /// <nothrow/>
                public uint Inverse => 1000 / Divisor;

                /// <nothrow/>
                public uint Divide(uint value) => value / Divisor;

                /// <nothrow/>
                public uint Quotient(uint value)
                {
                    return Half(value);

                    uint Half(uint n) => n / Divisor / 2;
                }

                /// <nothrow/>
                public virtual uint Scale(uint value) => value / Divisor;
            }

            /// <invariant condition="Factor &gt; 0">The factor is positive.</invariant>
            public class ScaledRatio : Ratio
            {
                /// <precondition cref="ArgumentOutOfRangeException" condition="divisor &gt; 0"><paramref name="divisor"/> is positive.</precondition>
                /// <precondition cref="ArgumentOutOfRangeException" condition="factor &gt; 0"><paramref name="factor"/> is positive.</precondition>
                /// <nothrow/>
                public ScaledRatio(uint divisor, uint factor)
                    : base(divisor)
                {
                    if (factor == 0)
                        throw new ArgumentOutOfRangeException(nameof(factor));

                    Factor = factor;
                }

                /// <nothrow/>
                public uint Factor { get; }

                /// <nothrow/>
                public override uint Scale(uint value) => value / Divisor;

                /// <nothrow/>
                public uint Reduce(uint value) => value / Factor / Divisor;
            }

            /// <invariant condition="Width &gt; 0">The width is positive.</invariant>
            public readonly struct Size
            {
                /// <precondition cref="ArgumentOutOfRangeException" condition="width &gt; 0"><paramref name="width"/> is positive.</precondition>
                /// <nothrow/>
                public Size(uint width)
                {
                    if (width == 0)
                        throw new ArgumentOutOfRangeException(nameof(width));

                    Width = width;
                }

                /// <nothrow/>
                public uint Width { get; }

                /// <nothrow/>
                public uint Columns(uint total) => total / Width;
            }
            """;

        AssertVerifies(Source, "Ratios");
    }

    [Test]
    public void TestCallBeforeInvariant()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            /// <invariant condition="Divisor &gt; 0">The divisor is positive.</invariant>
            public class Ratio
            {
                /// <nothrow/>
                public Ratio(uint divisor)
                {
                    Divisor = divisor;
                    _ = Divide(1);
                }

                /// <nothrow/>
                public uint Divisor { get; }

                /// <nothrow/>
                public uint Divide(uint value) => value / Divisor;
            }
            """;

        TranslationResult Result = Translate(Source, "Ratios");
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a precondition for this call could not be proved"));
    }

    private static TranslationResult Translate(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");
        return Result;
    }

    private static void AssertVerifies(string source, string assemblyName)
    {
        TranslationResult Result = Translate(source, assemblyName);
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
