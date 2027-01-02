namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// C# gives the type T? to most expressions of a type parameter type. These tests save such expressions in temporary variables, whose type is T if the declaration that gives the value has no annotation.
[TestFixture]
internal class DeclaredTypeParameterEndToEndTest
{
    private const string NullableTypeParameter = "CAWD3005: The nullable type parameter T? is not supported.";

    private const string Verified = """
        /// <precondition condition="items.Length > 0" cref="ArgumentException"/>
        /// <postcondition condition="n > 0"/>
        public static T FromArray<T>(int n, T[] items) => n > 0 ? items[0] : throw new InvalidOperationException();

        /// <postcondition condition="n > 0"/>
        public static T FromProperty<T>(int n, Holder<T> holder) => n > 0 ? holder.Content : throw new InvalidOperationException();

        /// <postcondition condition="n > 0"/>
        public static T BeforeCall<T>(int n, Holder<T> holder) => First(holder.Content, Checked(n));

        /// <postcondition condition="n == 1 || n == 2"/>
        public static T Switched<T>(int n, Holder<T> holder, T value) => n switch { 1 => holder.Content, 2 => Same(value), _ => throw new InvalidOperationException() };

        /// <postcondition condition="n > 0"/>
        public static (T, int) InTuple<T>(int n, T value) => n > 0 ? (Same(value), 1) : throw new InvalidOperationException();

        /// <postcondition condition="n > 0"/>
        public static async Task<T> Awaited<T>(int n, T value) => n > 0 ? await GetAsync(value) : throw new InvalidOperationException();

        public static string? WithNullableArgument(Holder<string?> holder) => FromProperty(1, holder);
        """;

    [TestCase("n > 0 ? Same(value) : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? holder.Content : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? holder.Get() : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? items[0] : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? items[^1] : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? nested[0][0] : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? list[0] : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? span[0] : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? span[^1] : throw new InvalidOperationException()")]
    [TestCase("n > 0 ? (n > 1 ? Same(value) : holder.Content) : throw new InvalidOperationException()")]
    [TestCase("n switch { 1 => Same(value), 2 => holder.Content, _ => throw new InvalidOperationException() }")]
    [TestCase("n > 0 ? holder.Content : First(value, Checked(n))")]
    [TestCase("First(holder.Content, Checked(n))")]
    [TestCase("First(holder.Field, Checked(n))")]
    [TestCase("First(items[0], Checked(n))")]
    [TestCase("First(value, Checked(n))")]
    public void TestSupported(string expression)
        => Assert.That(GetMessages(CreateMethod(expression)), Is.Empty);

    [TestCase("await GetAsync(value)")]
    [TestCase("await GetAsync(value).ConfigureAwait(false)")]
    public void TestAwaitSupported(string expression)
        => Assert.That(GetMessages($"public static async Task<T> Run<T>(int n, T value) => n > 0 ? {expression} : throw new InvalidOperationException();"), Is.Empty);

    // The annotation is not removed from a value whose declaration has one.
    [TestCase("Same<T?>(value)!")]
    [TestCase("new Holder<T?>(value).Content!")]
    public void TestNullableDeclaration(string expression)
        => Assert.That(GetMessages(CreateMethod($"n > 0 ? {expression} : throw new InvalidOperationException()")), Is.Not.Empty.And.All.EqualTo(NullableTypeParameter));

    [TestCase("holder.Content")]
    [TestCase("holder.Get()")]
    [TestCase("items[0]")]
    public void TestNullComparison(string expression)
        => Assert.That(GetMessages($"public static bool Run<T>(Holder<T> holder, T[] items) => {expression} is null;"), Is.EqualTo(["CAWD5012: A value of type T is compared with null, but its type cannot be null."]));

    [Test]
    [Category("Contracts")]
    public void TestVerified()
    {
        TranslationResult Result = Translate(Verified);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(EndToEnd.Verify(Result, out string Output), Is.Zero, Output);
    }

    [TestCase("""
        /// <postcondition condition="n > 1"/>
        public static T Run<T>(int n, Holder<T> holder) => n > 0 ? holder.Content : throw new InvalidOperationException();
        """, "a postcondition could not be proved", TestName = "A false postcondition")]
    [TestCase("""
        public static T Pick<T>(int n, Holder<T> holder) => n > 0 ? holder.Content : throw new InvalidOperationException();

        public static int Run(int n, Holder<string?> holder) => Pick(n, holder)!.Length;
        """, "null", TestName = "A null value of a nullable type argument")]
    [Category("Contracts")]
    public void TestNotProved(string declarations, string expected)
    {
        TranslationResult Result = Translate(declarations);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain(expected));
    }

    private static string CreateMethod(string expression)
        => $"public static T Run<T>(int n, Holder<T> holder, T value, T[] items, T[][] nested, List<T> list, ReadOnlySpan<T> span) => {expression};";

    private static string[] GetMessages(string declarations)
        => [.. Translate(declarations).UnsupportedFeatures.Select(p => p.Message)];

    private static TranslationResult Translate(string declarations)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;

            public sealed class Holder<T>(T content)
            {
                public readonly T Field = content;

                /// <nothrow/>
                public T Content { get; } = content;

                /// <nothrow/>
                public T Get() => Content;
            }

            public static class Values
            {
                /// <nothrow/>
                public static T Same<T>(T value) => value;

                /// <nothrow/>
                public static T First<T>(T value, int other) => value;

                /// <postcondition condition="n > 0"/>
                public static int Checked(int n) => n > 0 ? n : throw new InvalidOperationException();

                /// <nothrow/>
                public static async Task<T> GetAsync<T>(T value)
                {
                    await Task.Yield();
                    return value;
                }

                {{declarations}}
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return EndToEnd.Translate(Compilation, Trees);
    }
}
