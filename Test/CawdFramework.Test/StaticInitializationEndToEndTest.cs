namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests verify with Dafny programs that rely on the values of static readonly fields.
[TestFixture]
[Category("Features")]
internal class StaticInitializationEndToEndTest
{
    [Test]
    public void TestKnownValues()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Immutable;

            public enum Mode { None, Fast }

            public static class Constants
            {
                public const int BusyInterval = 2;
                public static readonly int Scale = 3;
            }

            public static class Settings
            {
                public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(1);
                public static readonly TimeSpan Total = Poll + TimeSpan.FromSeconds(2);
                public static readonly TimeSpan Busy = TimeSpan.FromSeconds(Constants.BusyInterval);
                public static readonly int Count = 5;
                public static readonly long Large = 5;
                public static readonly int? Optional = 5;
                public static readonly int? Missing = null;
                public static readonly string Name = "abc";
                public static readonly string? NoName = null;
                public static readonly char Letter = 'a';
                public static readonly bool IsOn = true;
                public static readonly double Ratio = 1;
                public static readonly Mode Mode = Mode.Fast;
                public static readonly int Scaled = Twice(Count) * Constants.Scale;
                public static readonly ImmutableArray<int> Items = [1, 2];
                public static int Limit { get; } = 7;

                /// <nothrow/>
                /// <precondition condition="x &gt;= 0 &amp;&amp; x &lt;= 100" cref="System.ArgumentOutOfRangeException"/>
                public static int Twice(int x) => x + x;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreDurationsKnown()
                    => Poll > TimeSpan.Zero && Poll.Ticks == 10000 && Total == TimeSpan.FromMilliseconds(2001);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreNumbersKnown()
                    => Count == 5 && Large == 5 && Optional == 5 && Missing is null && Scaled == 30 && Limit == 7 && Letter == 'a' && IsOn && Mode == Mode.Fast;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreReferencesKnown()
                    => Name.Length == 3 && NoName is null && Items.Length == 2;
            }
            """;

        int ExitCode = Verify(Source, "SampleKnownStatic", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [Test]
    public void TestNullableInitializers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public class Options
            {
                private static int? Shared = 5;
                private int? Size = 5;
                private int? NoSize = null;
                public int? Given { get; init; } = null;

                /// <nothrow/>
                public bool IsInitial() => Size == 5 && NoSize is null;

                /// <nothrow/>
                public static int? GetShared() => Shared;

                /// <nothrow/>
                public static Options Make() => new Options() { Given = 3 };
            }
            """;

        int ExitCode = Verify(Source, "SampleNullable", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // Each of these programs is false in C#, or not decided by it, and must not be proved.
    [TestCase("public static readonly int Early = Read(); public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(1); static int Read() => Poll > TimeSpan.Zero ? 1 : 0;", "Early == 1", TestName = "A field read before it is set.")]
    [TestCase("public static readonly int Early = Late; public static readonly int Late = 5;", "Early == 5", TestName = "A later field.")]
    [TestCase("public static readonly int Early = Late; public static readonly int Late = 5;", "Late == 6", TestName = "Another value.")]
    [TestCase("public static readonly TimeSpan Poll = TimeSpan.FromDays(int.MaxValue);", "true", TestName = "A value out of range.")]
    public void TestNotProved(string members, string condition)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;

            public static class Settings
            {
                {{members}}

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Run() => {{condition}};
            }
            """;

        int ExitCode = Verify(Source, "SampleUnknownStatic", out string Output);

        Assert.That(ExitCode, Is.EqualTo(4), Output);
    }

    private const string DateSource = """

        /// <invariant condition="IsValid(Year, Month)"/>
        public sealed class Date
        {
            public const int MinYear = 1;
            public static readonly Date MinValue = new(MinYear, month: 1);
            public static readonly Date MaxValue = new(9999, 12);
            public static Date Middle { get; } = new(2000);

            /// <precondition cref="System.ArgumentOutOfRangeException" condition="IsValid(year, month)"/>
            /// <nothrow/>
            /// <postcondition condition="Year == year &amp;&amp; Month == month"/>
            public Date(int year, int month = 6)
            {
                if (!IsValid(year, month))
                    throw new System.ArgumentOutOfRangeException(nameof(year));

                Year = year;
                Month = month;
            }

            /// <nothrow/>
            public int Year { get; }

            /// <nothrow/>
            public int Month { get; }

            /// <nothrow/>
            public bool IsBefore(Date other) => Year < other.Year || (Year == other.Year && Month < other.Month);

            /// <nothrow/>
            public static bool IsValid(int year, int month) => year >= MinYear && year <= 9999 && month >= 1 && month <= 12;
        }
        """;

    [Test]
    public void TestCreatedObjects()
    {
        const string Source = $$"""
            #nullable enable
            namespace Sample;
            {{DateSource}}

            public readonly struct Percent
            {
                /// <precondition cref="System.ArgumentOutOfRangeException" condition="value &gt;= 0 &amp;&amp; value &lt;= 100"/>
                /// <nothrow/>
                /// <postcondition condition="Value == value"/>
                public Percent(int value)
                {
                    if (value < 0 || value > 100)
                        throw new System.ArgumentOutOfRangeException(nameof(value));

                    Value = value;
                }

                /// <nothrow/>
                public int Value { get; }
            }

            public static class Settings
            {
                private static readonly Percent Half = new(50);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreDatesKnown()
                    => Date.MinValue.Year == 1 && Date.MinValue.Month == 1 && Date.MaxValue.Year == 9999 && Date.MinValue.IsBefore(Date.MaxValue) && Date.Middle.Month == 6;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool IsHalfKnown() => Half.Value == 50;

                /// <nothrow/>
                /// <precondition cref="System.ArgumentOutOfRangeException" condition="date.IsBefore(Date.MaxValue)"/>
                /// <postcondition condition="result.Year == date.Year + 1 || date.Year == 9999"/>
                public static Date NextYear(Date date)
                {
                    if (!date.IsBefore(Date.MaxValue))
                        throw new System.ArgumentOutOfRangeException(nameof(date));

                    return date.Year < 9999 ? new Date(date.Year + 1, date.Month) : date;
                }
            }
            """;

        int ExitCode = Verify(Source, "SampleCreated", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // The conditions of these programs are false in C#, or can become false, and must not be proved.
    [TestCase("public static readonly Item Shared = new(1);", "Shared.Size == 2", 1, TestName = "Another value of a created object.")]
    [TestCase("public static readonly Item Shared = new(1) { Size = 2 };", "Shared.Size == 1", 2, TestName = "An object initializer replaces what the constructor ensures.")]
    [TestCase("public static readonly Item Shared = new(1);", "Shared.Count == 0", 1, TestName = "A mutable property of a created object.")]
    [TestCase("public static readonly int Early = Read(); public static readonly Item Shared = new(1); /// <nothrow/>\nstatic int Read() => Shared.Size;", "Early == 1", 1, TestName = "A created object read before it is set.")]
    [TestCase("public static readonly Item Shared = new(Settings.Count) ; public static int Count = 1;", "Shared.Size == 1", 2, TestName = "An argument that is not known.")]
    [TestCase("public static readonly Item Shared = new(-1);", "Shared.Size == -1", 2, TestName = "A creation that does not meet a precondition.")]
    [TestCase("public static int First = 1; public static readonly Item Shared = new(-1);", "Shared.Size == -1", 2, TestName = "A creation that does not meet a precondition, after a use of the static state.")]
    public void TestCreationNotProved(string members, string condition, int errorCount)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            public class Item
            {
                /// <precondition cref="System.ArgumentOutOfRangeException" condition="size &gt;= 0"/>
                /// <nothrow/>
                /// <postcondition condition="Size == size"/>
                /// <postcondition condition="Count == 0"/>
                public Item(int size)
                {
                    if (size < 0)
                        throw new System.ArgumentOutOfRangeException(nameof(size));

                    Size = size;
                    Count = 0;
                }

                /// <nothrow/>
                public int Size { get; init; }

                public int Count;
            }

            public static class Settings
            {
                {{members}}

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Run() => {{condition}};
            }
            """;

        int ExitCode = Verify(Source, "SampleNotCreated", out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(4), Output);
        Assert.That(Output, Does.Contain($" verified, {errorCount} error"));
    }

    // The error on the constructor must not be hidden by the condition that it ensures.
    [Test]
    public void TestConstructorProvedByItself()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public sealed class Item
            {
                private static int Count;
                public static readonly Item Shared = new();

                /// <nothrow/>
                /// <postcondition condition="Size == 1 &amp;&amp; Size == 2"/>
                public Item()
                {
                    Size = 1;
                    Count = 1;
                }

                /// <nothrow/>
                public int Size { get; }
            }
            """;

        int ExitCode = Verify(Source, "SampleCircular", out string Output);

        Assert.That(ExitCode, Is.EqualTo(4), Output);
    }

    // A condition that uses a static field is not given to the function of the static state, which would depend on itself.
    [Test]
    public void TestConditionWithStaticField()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public sealed class Level
            {
                public static readonly int Limit = 10;
                public static readonly Level Top = new(3);

                /// <precondition cref="System.ArgumentOutOfRangeException" condition="IsAllowed(value)"/>
                /// <nothrow/>
                /// <postcondition condition="Value == value"/>
                public Level(int value)
                {
                    if (!IsAllowed(value))
                        throw new System.ArgumentOutOfRangeException(nameof(value));

                    Value = value;
                }

                /// <nothrow/>
                public int Value { get; }

                /// <nothrow/>
                public static bool IsAllowed(int value) => value <= Limit;

                /// <nothrow/>
                public static int GetTop() => Top.Value;
            }
            """;

        int ExitCode = Verify(Source, "SampleStaticCondition", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    private static int Verify(string source, string assemblyName, out string output)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        return EndToEnd.Verify(Result, out output);
    }
}
