namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

// Whole programs in the namespace My, all of whose types are translated with the test framework.
[TestFixture]
internal class ProgramTest
{
    [TestCase("""
        public static class Numbers
        {
            public static bool? Not(bool? b) => !b;
        }
        """, new[] { "HasValue(!p_" }, TestName = "The lifted logical negation.")]
    [TestCase("""
        public static class Numbers
        {
            public static int? Negate(int? n) => -n;

            public static long? NegateLong(long? n) => -n;

            public static int? Plus(int? n) => +n;
        }
        """, new[] { "HasValue(-p_", ".HasValue? then HasValue(p_" }, TestName = "The lifted negation of an integer.")]
    [TestCase("""
        public enum Color { Red, Green }

        public static class Colors
        {
            public static Color Next(Color c, int k) => k + c;
        }
        """, new[] { " as u_", ") + p_" }, TestName = "An integer added to an enum value.")]
    [TestCase("""
        public enum Color { Red, Green }

        public static class Patterns
        {
            public static bool IsLetter(char c) => c is >= 'a';

            public static bool IsColored(Color c) => c is > Color.Red;
        }
        """, new[] { " >= 97)", " > 0)" }, TestName = "Relational patterns on a character and an enum value.")]
    [TestCase("""
        public enum Color { Red, Green }

        public class Reading
        {
            public int? Level { get; init; }
        }

        public static class Patterns
        {
            public static bool IsLetter(char? c) => c is >= 'a';

            public static bool IsColored(Color? c) => c is > Color.Red;

            public static bool IsHalf(double? d) => d is > 0.5;

            public static bool IsHigh(Reading r) => r is { Level: > 10 };

            public static int Grade(int? n) => n switch { > 10 => 2, > 0 => 1, _ => 0 };
        }
        """, new[] { ".HasValue? && (p_889e97f19ffe0f8e.Value >= 97))", ".HasValue? && (p_84fd3d7db035fdc1.Value > 0))", ".HasValue? && FloatGreater(p_e607f60ef90fc34f.Value, Literal64(0.5, 1, -1)))", "().HasValue? && (p_a21610ee7038bd22.m_0711d0f45e824f52().Value > 10))", "(if (p_73d2176675555534.HasValue? && (p_73d2176675555534.Value > 10)) then 2 else if (p_73d2176675555534.HasValue? && (p_73d2176675555534.Value > 0)) then 1 else 0)" }, TestName = "Relational patterns on nullable value types.")]
    [TestCase("""
        public static class Patterns
        {
            public static bool IsLarge(int n) => n is var v and > 1;
        }
        """, new[] { "(true && (p_" }, TestName = "The right pattern of an and pattern after a var pattern.")]
    [TestCase("""
        public class Shape
        {
            public int X { get; }
        }

        public class Box : Shape
        {
        }

        public static class Patterns
        {
            public static bool IsAtOne(Shape? s) => s is not null and { X: 1 };

            public static bool IsBoxAtOne(Box b) => b is Shape and { X: 1 };
        }
        """, new[] { " == null)) && (p_", "(true && (true && (p_" }, TestName = "The right pattern of an and pattern after a not null pattern and a base type.")]
    [TestCase("""
        public class Settings
        {
            public static readonly int Limit;

            public static int Size { get; }

            public static int Count;

            static Settings()
            {
                Limit = 3;
                Size = 4;
                Count = 5;
            }
        }
        """, new[] { "var _ := 3;", "var _ := 4;" }, TestName = "Assignments of readonly static fields and get-only static auto-properties in the static constructor.")]
    [TestCase("""
        public static class Handles
        {
            public static void Run(System.IDisposable d)
            {
                using (d)
                {
                }
            }
        }
        """, new[] { "var h_1", "h_1.m_" }, TestName = "A using statement on a value of the interface IDisposable.")]
    [TestCase("""
        public class Values
        {
            public float Level = 16777217;

            public double Limit = 2;

            public string Name = "a";

            public bool IsOn = true;

            public string? Label = null;

            public int? Count = null;
        }
        """, new[] { ":= Literal32(16777216.0, 1, 24);", ":= Literal64(2.0, 1, 1);", ":= StringLiteral([97]);", ":= true;", ":= null;", ":= NoValue;" }, TestName = "Constant initializers of fields.")]
    [TestCase("""
        public class Counter
        {
            public static int Count;

            public static bool Call()
            {
                Count++;
                return true;
            }
        }

        public static class Checks
        {
            public static bool EndsWithDigit(string s) => s.Length > 0 && s[^1] != '0' && Counter.Call();

            public static bool StartsWithItem(int[] a) => a.Length > 0 && a[0] != 0 && Counter.Call();
        }
        """, new[] { "            var h_3: char16 := p_", "            var h_3: int32 := p_" }, TestName = "Reads of an implicit indexer and of an array element, hoisted with their condition.")]
    [TestCase("""
        public abstract class Shape
        {
            protected Shape()
            {
                X = 1;
            }

            public abstract int X { get; set; }
        }

        public class Plain
        {
            public Plain()
            {
                Y = 1;
            }

            public virtual int Y { get; set; }
        }

        public class Box : Plain
        {
            public Box()
            {
                Y = 2;
            }

            public override int Y { get; set; }
        }
        """, new[] { "var h_1: Outcome<()> := m_", "(1);", "(2);" }, TestName = "Virtual, abstract and overriding auto-properties assigned through their set accessor in constructors.")]
    [TestCase("""
        using System.Threading.Tasks;

        public static class Work
        {
            public static async Task<int> Run()
            {
                async Task<int> Local()
                {
                    await Task.CompletedTask;
                    return 1;
                }

                return await Local();
            }
        }
        """, new[] { "returns (result: int32)", "result := 1;" }, TestName = "An asynchronous local function.")]
    [TestCase("""
        public static class Numbers
        {
            public static int Count;

            public static long Negate(long n)
            {
                Count++;
                return -n;
            }

            public static nint NegateNative(nint n)
            {
                Count++;
                return -n;
            }
        }
        """, new[] { "result := -p_" }, TestName = "The negation of long and nint values in a method.")]
    public void TestTranslation(string source, string[] fragments)
    {
        TranslationResult Result = Translate(source);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Content = string.Join("\n", Result.DafnyFiles.Select(p => p.Content));

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (string Fragment in fragments)
            Assert.That(Content, Does.Contain(Fragment));
    }

    [TestCase("""
        public static class Numbers
        {
            public static double? Negate(double? d) => -d;
        }
        """, "CAWD5011: The operator of -d is not supported.", TestName = "The lifted negation of a floating-point value.")]
    [TestCase("""
        public static class Numbers
        {
            public static double? Plus(double? d) => +d;
        }
        """, "CAWD5011: The operator of +d is not supported.", TestName = "The lifted identity of a floating-point value.")]
    [TestCase("""
        public enum Color { Red, Green }

        public static class Colors
        {
            public static bool IsGreen(Color c) => c.HasFlag(Color.Green);
        }
        """, "CAWD5004: HasFlag in c.HasFlag(Color.Green) is not called on an enum with the Flags attribute, with an argument of the same type.", TestName = "HasFlag on an enum without the Flags attribute.")]
    [TestCase("""
        [System.Flags]
        public enum Color { Red = 1, Green = 2 }

        [System.Flags]
        public enum Shade { Dark = 1 }

        public static class Colors
        {
            public static bool IsDark(Color c) => c.HasFlag(Shade.Dark);
        }
        """, "CAWD5004: HasFlag in c.HasFlag(Shade.Dark) is not called on an enum with the Flags attribute, with an argument of the same type.", TestName = "HasFlag with a flag of another enum.")]
    [TestCase("""
        public readonly struct Box<T>
            where T : class
        {
        }
        """, "CAWD3016: The type parameter T of the structure My.Box<T> has a constraint other than notnull.", TestName = "A class constraint on the type parameter of a structure.")]
    [TestCase("""
        public readonly struct Box<T>
            where T : struct
        {
        }
        """, "CAWD3016: The type parameter T of the structure My.Box<T> has a constraint other than notnull.", TestName = "A struct constraint on the type parameter of a structure.")]
    [TestCase("""
        public readonly struct Box<T>
            where T : unmanaged
        {
        }
        """, "CAWD3016: The type parameter T of the structure My.Box<T> has a constraint other than notnull.", TestName = "An unmanaged constraint on the type parameter of a structure.")]
    [TestCase("""
        public readonly struct Box<T>
            where T : new()
        {
        }
        """, "CAWD3016: The type parameter T of the structure My.Box<T> has a constraint other than notnull.", TestName = "A new() constraint on the type parameter of a structure.")]
    [TestCase("""
        public interface IShape
        {
        }

        public readonly struct Box<T>
            where T : IShape
        {
        }
        """, "CAWD3016: The type parameter T of the structure My.Box<T> has a constraint other than notnull.", TestName = "A type constraint on the type parameter of a structure.")]
    [TestCase("""
        public readonly struct Handle : System.IDisposable
        {
            public void Dispose()
            {
            }
        }

        public static class Handles
        {
            public static void Run()
            {
                using Handle h = new();
            }
        }
        """, "CAWD1015: The structure My.Handle implements the interface System.IDisposable.", TestName = "A using statement on a structure.")]
    [TestCase("""
        using System.Threading.Tasks;

        public class Work
        {
            public Task<int> Value => Task.FromResult(1);

            public async Task<int> Run() => await Value;
        }
        """, "CAWD6003: The task type System.Threading.Tasks.Task<int> is only supported as the return type of a method, or as the type of a task variable.", TestName = "A task returned by a property.")]
    public void TestUnsupported(string source, string expected)
        => Assert.That(Translate(source).UnsupportedFeature.Message, Is.EqualTo(expected));

    // The program must compile.
    private static TranslationResult Translate(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: $"#nullable enable\nnamespace My;\n\n{source}");
        Diagnostic? Error = Compilation.GetDiagnostics().FirstOrDefault(p => p.Severity == DiagnosticSeverity.Error);

        if (Error is not null)
            throw new AssertionException($"The program doesn't compile: {Error}");

        INamespaceSymbol Namespace = Compilation.GlobalNamespace.GetNamespaceMembers().Single(p => p.Name == "My");
        ImmutableArray<ISymbol> TypeList = [.. Namespace.GetTypeMembers()];

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, TypeList.AsSpan());
    }
}
