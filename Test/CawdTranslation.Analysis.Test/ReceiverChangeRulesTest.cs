namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ReceiverChangeRulesTest
{
    private const string Declarations = """
        using System;
        using System.Collections.Generic;
        public class Log { public static int Count; public int Total; public int Value { get; set; } }
        public class Plain { }
        public class Writer { public Writer() { Log.Count = 1; } }
        public class Number { public static implicit operator Number(int n) { Log.Count = n; return null; } }
        """;

    // A constructor that only assigns its object.
    [TestCase("class Item { }")]
    [TestCase("class Item { public int N; public Item() { N = 1; } }")]
    [TestCase("class Item { public int N; public Item() => N = 1; }")]
    [TestCase("class Item { public int N { get; } public int M { get; set; } = 2; public Item() { N = 1; M += 2; M++; } }")]
    [TestCase("class Item(int n) { public int N { get; } = n; }")]
    [TestCase("class Item { public int N, M; public Item() { int k = 0; k = 1; (N, M) = (k, 2); } }")]
    [TestCase("class Item { public int[] A = new int[3]; public int[] B = [1, 2]; public List<int> C = [1]; public Func<int> F = () => 1; }")]
    [TestCase("class Item { public Plain P = new(); public List<int> L = new(); public object O = new(); }")]
    [TestCase("class Item : Base { public Item() : base(1) { } } class Base { public int N; public Base(int n) { N = n; } }")]
    [TestCase("class Item : Base { } class Base { public int N = 1; }")]
    [TestCase("class Item(int n) : Base(n); class Base(int n) { public int N = n; }")]
    [TestCase("class Item { public int N; public Item() : this(1) { } public Item(int n) { N = n; } }")]
    public void TestSimpleConstructor(string source)
        => Assert.That(ChangesOnlyNewObject(source), Is.True);

    // A constructor that changes another object, or that can run other code.
    [TestCase("class Item { public Item() { Log.Count = 1; } }")]
    [TestCase("class Item { public Item() { Log l = new(); l.Total = 1; } }")]
    [TestCase("class Item { public Item() { Log l = new(); l.Total++; } }")]
    [TestCase("class Item { public Item() { Log l = new(); l.Value = 1; } }")]
    [TestCase("class Item { public Item() { int[] a = [1]; a[0] = 2; } }")]
    [TestCase("class Item { public Item() { int n; (n, Log.Count) = (1, 2); } }")]
    [TestCase("class Item { public Item() { Run(); } static void Run() { Log.Count = 1; } }")]
    [TestCase("class Item { public int N { get => 1; set { Log.Count = value; } } public Item() { N = 1; } }")]
    [TestCase("class Item { public virtual int N { get; set; } public Item() { N = 1; } }")]
    [TestCase("class Item { public int this[int i] { get => 1; set { } } public Item() { this[0] = 1; } }")]
    [TestCase("class Item { public event Action E; public Item() { E += () => { }; } }")]
    [TestCase("class Item { public Item() { foreach (int n in new int[1]) { } } }")]
    [TestCase("class Item { public Item() { using System.IO.MemoryStream s = new(); } }")]
    [TestCase("class Item { public Number N = 1; }")]
    [TestCase("class Item { public Writer W = new(); }")]
    [TestCase("class Item : Writer { }")]
    [TestCase("class Item : Writer { public Item() : base() { } }")]
    [TestCase("class Item : Base { public Item() : base(Log.Count = 1) { } } class Base { public Base(int n) { } }")]
    [TestCase("class Item { public Item Next = new(); }")]
    [TestCase("class Item { public Own O = [1]; } class Own : List<int> { }")]
    public void TestOtherConstructor(string source)
        => Assert.That(ChangesOnlyNewObject(source), Is.False);

    [TestCase("Log", "set_Value", true)]
    [TestCase("System.Collections.Generic.List`1", "Clear", true)]
    [TestCase("System.Text.StringBuilder", "Clear", false)]
    [TestCase("System.Collections.Generic.ICollection`1", "Clear", false)]
    [TestCase("System.Collections.Generic.List`1", "ForEach", false)]
    [TestCase("Virtual", "set_Value", false)]
    [TestCase("Sealed", "set_Value", true)]
    [TestCase("Static", "set_Value", false)]
    [TestCase("Computed", "set_Value", false)]
    [TestCase("Computed", "Run", false)]
    public void TestMethod(string typeName, string methodName, bool expected)
    {
        const string Source = """
            public class Virtual { public virtual int Value { get; set; } }
            public sealed class Sealed : Virtual { public override int Value { get; set; } }
            public class Static { public static int Value { get; set; } }
            public class Computed { public int Value { get => 1; set => Log.Count = value; } public void Run() { } }
            """;

        Compilation Compilation = CreateCompilation(Source);
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Method = GetType(Compilation, typeName).GetMembers(methodName).OfType<IMethodSymbol>().First();

        Assert.That(new ReceiverChangeRules(Services.Sources, Services.Analysis).ChangesOnlyReceiver(Method), Is.EqualTo(expected));
    }

    // The class of all objects does nothing, and a constructor of .NET is not known here since Dafny knows its frame.
    [TestCase("System.Object", true)]
    [TestCase("System.Collections.Generic.List`1", false)]
    public void TestExternalConstructor(string typeName, bool expected)
    {
        Compilation Compilation = CreateCompilation(string.Empty);
        using AnalysisServices Services = new(Compilation);

        Assert.That(new ReceiverChangeRules(Services.Sources, Services.Analysis).ChangesOnlyNewObject(GetType(Compilation, typeName).InstanceConstructors[0]), Is.EqualTo(expected));
    }

    private static bool ChangesOnlyNewObject(string source)
    {
        Compilation Compilation = CreateCompilation(source);
        using AnalysisServices Services = new(Compilation);
        ReceiverChangeRules Rules = new(Services.Sources, Services.Analysis);
        IMethodSymbol Constructor = GetType(Compilation, "Item").InstanceConstructors[0];
        bool IsSimple = Rules.ChangesOnlyNewObject(Constructor);

        Assert.That(Rules.ChangesOnlyNewObject(Constructor), Is.EqualTo(IsSimple), "The answer is remembered.");
        return IsSimple;
    }

    private static Compilation CreateCompilation(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: Declarations + source);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);
        return Compilation;
    }

    private static INamedTypeSymbol GetType(Compilation compilation, string name)
        => compilation.GetTypeByMetadataName(name) ?? throw new AssertionException($"The type {name} is not found.");
}
