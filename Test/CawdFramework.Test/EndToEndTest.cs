namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate programs with the framework embedded in the translation library, the output of the builder, and verify them with Dafny.
[TestFixture]
internal class EndToEndTest
{
    [Test]
    public void TestReferenceProgram()
    {
        ImmutableArray<SyntaxTree> Trees = EndToEnd.ReadSources(EndToEnd.ReferenceProgramFile);

        AssertVerifies(EndToEnd.CreateNetCompilation("Reference", Trees), Trees);
    }

    [Test]
    public void TestDataModelForNet()
    {
        ImmutableArray<SyntaxTree> Trees = EndToEnd.ReadSources(EndToEnd.DataModelDirectory);

        AssertVerifies(EndToEnd.CreateNetCompilation(EndToEnd.DataModelAssemblyName, Trees), Trees);
    }

    [Test]
    public void TestDataModelForNetStandard()
    {
        ImmutableArray<SyntaxTree> Trees = EndToEnd.ReadSources(EndToEnd.DataModelDirectory);

        AssertVerifies(EndToEnd.CreateNetStandardCompilation(EndToEnd.DataModelAssemblyName, Trees), Trees);
    }

    [Test]
    public void TestElementAssignments()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Tables
            {
                /// <nothrow/>
                public static void Set(Dictionary<string, int> prices, List<int> counts)
                {
                    prices["a"] = 1;

                    if (counts.Count > 0 && counts[0] >= 0 && counts[0] < 1000)
                        counts[0] += 1;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Tables", Trees), Trees);
    }

    [Test]
    public void TestStringRangesInLambdas()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public class Person
            {
                public string Name { get; init => field = value.Length > 20 ? value[..20] : value; } = "unnamed";

                /// <nothrow/>
                public static Func<string, char> Last()
                    => t => t.Length > 0 ? t[^1] : 'a';
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("People", Trees), Trees);
    }

    [Test]
    public void TestFrameworkStructureDefaults()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Immutable;
            using System.Threading;

            public class Batch
            {
                private ImmutableArray<int> Items;

                /// <nothrow/>
                public bool IsEmpty()
                {
                    CancellationToken Token = default;
                    return Items.IsDefault || Items.Length == 0;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Batches", Trees), Trees);
    }

    [Test]
    public void TestDifferentAnnotations()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public interface IFormatter
            {
                /// <nothrow/>
                string? Format(string? text);

                /// <nothrow/>
                int Use(string text);
            }

            public class NameComparer : IEqualityComparer<string?>
            {
                /// <nothrow/>
                public bool Equals(string? x, string? y) => x == y;

                /// <nothrow/>
                public int GetHashCode(string obj) => obj.Length;
            }

            public class Formatter : IFormatter
            {
                public string Format(string? text) => text ?? "none";

                public int Use(string? text) => text is null ? 0 : 1;

                /// <nothrow/>
                public static int UseNull(Formatter formatter) => formatter.Use(null);
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Formatters", Trees), Trees);
    }

    [Test]
    public void TestDifferentAnnotationsOfAccessors()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public interface INamed
            {
                string? Name { get; }

                /// <nothrow/>
                string Label { set; }
            }

            public class Shape : INamed
            {
                private string? LabelValue;

                public string Name => "shape";

                /// <nothrow/>
                public string? Label { set { LabelValue = value; } }

                /// <nothrow/>
                public static int Length(Shape shape) => shape.Name.Length;

                /// <nothrow/>
                public static bool HasName(INamed named) => named.Name != null;

                /// <nothrow/>
                public static void Clear(Shape shape)
                {
                    shape.Label = null;
                }
            }

            public class Base
            {
                /// <nothrow/>
                public virtual string? Describe
                {
                    get
                    {
                        string? Text = null;
                        return Text;
                    }
                }
            }

            public class Derived : Base
            {
                /// <nothrow/>
                public override string Describe
                {
                    get
                    {
                        string Text = "derived";
                        return Text;
                    }
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Shapes", Trees), Trees);
    }

    [Test]
    public void TestWidenedGetter()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public interface INamed
            {
                string Name { get; }
            }

            public class Shape : INamed
            {
                public string? Name => null;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Shapes", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The interface promises a name, which the getter doesn't give: Dafny reports it in the dispatcher function.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("because it might be null"));
    }

    [Test]
    public void TestNarrowedParameterWithoutDisallowNull()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public interface ICounter
            {
                int Count(string? text);
            }

            public class Counter : ICounter
            {
                public int Count(string text) => text.Length;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Counters", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The interface allows null, which the method doesn't accept: Dafny reports it in the dispatcher.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("because it might be null"));
    }

    [Test]
    public void TestDerivedFromDerivableCollection()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            public sealed class MemberDictionary() : Dictionary<string, List<string>>(StringComparer.Ordinal);

            public static class Members
            {
                /// <nothrow/>
                public static bool Fill(MemberDictionary members)
                {
                    members.Add("a", new List<string>());
                    return members.ContainsKey("a") && members.Count >= 0;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Members", Trees), Trees);
    }

    [Test]
    public void TestElementReadWithoutFunction()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Tables
            {
                /// <nothrow/>
                public static void Increment(Dictionary<string, int> prices)
                {
                    prices["a"] += 1;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Tables", Trees), Trees);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD5014: The element of System.Collections.Generic.Dictionary<string, int> is read, but its get accessor is not a framework function."));
    }

    private static void AssertVerifies(CSharpCompilation compilation, ImmutableArray<SyntaxTree> trees)
    {
        Diagnostic[] ErrorList = [.. compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(compilation, trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
