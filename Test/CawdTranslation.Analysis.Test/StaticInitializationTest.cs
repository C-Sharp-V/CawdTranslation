namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class StaticInitializationTest
{
    private const string Other = "public static class Other { ";

    // The value of F is known.
    [TestCase("public static readonly int F = 5;", "", TestName = "A constant.")]
    [TestCase("public static int F { get; } = 5;", "", TestName = "A static auto-property without set accessor.")]
    [TestCase("static readonly int A = 5; public static readonly int F = A + 1;", "", TestName = "An earlier field.")]
    [TestCase("public static readonly int F = Twice(2); static int Twice(int x) => x + x;", "", TestName = "A state-free pure method.")]
    [TestCase("public static readonly int F = Other.G;", Other + "public static readonly int G = 3; }", TestName = "A field of another class.")]
    [TestCase("public static readonly int F = 5; static readonly int A = Read(); static int Read() => F;", "", TestName = "A field read by a later initializer.")]
    [TestCase("static readonly int A; public static readonly int F = 5;", "", TestName = "An earlier field without initializer.")]
    [TestCase("static readonly System.Func<int> A = () => F; public static readonly int F = 5;", "", TestName = "An earlier delegate that is not invoked.")]
    [TestCase("static readonly int[] A = new int[] { 1, 2 }; public static readonly int F = 5;", "", TestName = "An earlier array.")]
    [TestCase("static readonly List<int> A = new() { 1, 2 }; public static readonly int F = 5;", "", TestName = "An earlier list with elements.")]
    [TestCase("static readonly List<int> A = [1, 2]; public static readonly int F = 5;", "", TestName = "An earlier collection expression.")]
    [TestCase("static readonly Item A = new(1) { Size = 2 }; public static readonly int F = 5;", "public sealed class Item(int size) { private readonly int Start = size; public int Size { get; set; } }", TestName = "An earlier object whose constructor is followed.")]
    [TestCase("static readonly Item A = new(1); public static readonly int F = 5;", "public class Item { public Item(int size) { if (size < 0) throw new System.ArgumentOutOfRangeException(nameof(size)); } }", TestName = "An earlier object with an explicit constructor.")]
    [TestCase("static readonly Pair A = new(1); public static readonly int F = A.X;", "public sealed record Pair(int X);", TestName = "A property of an earlier record.")]
    [TestCase("static readonly int A = Loop(3); public static readonly int F = 5; static int Loop(int n) { int Result = 0; for (int i = 0; i < n; i++) Result += i; try { if (Result is > 3 or 1) return -Result; } catch { throw; } return Result; }", "", TestName = "An earlier method with statements.")]
    [TestCase("static readonly string A = \"a\" + int.MaxValue.ToString() + $\"b{1 + int.Parse(\"1\")}\"; public static readonly int F = 5;", "", TestName = "An earlier concatenation of values without a source.")]
    [TestCase("static readonly int A = (int)new Meter(1); public static readonly int F = 5;", "public sealed class Meter(int size) { public int Size { get; } = size; public static explicit operator int(Meter meter) => meter.Size; }", TestName = "An earlier conversion with a source.")]
    [TestCase("static readonly string A = Get() ?? \"a\"; public static readonly int F = 5; static string? Get() => null;", "", TestName = "An earlier value that replaces null.")]
    [TestCase("static readonly System.Func<int> A = new Item().Get; public static readonly int F = 5;", "public class Item { public int Get() => Shape.F; }", TestName = "An earlier delegate of a method of an object.")]
    [TestCase("static readonly Item A = new(); static readonly Item B = new(); public static readonly int F = 5;", "public class Item { public Item() { } }", TestName = "Two earlier objects.")]
    [TestCase("static readonly int A = Down(3); public static readonly int F = 5; static int Down(int n) => n > 0 ? Down(n - 1) : 0;", "", TestName = "An earlier method that calls itself.")]
    [TestCase("static readonly Item A = new(1); public static readonly int F = 5;", "public class Base(int size) { public int Size { get; } = size; } public class Item(int size) : Base(size + 1), System.IDisposable { public void Dispose() { } }", TestName = "An earlier object with the arguments of a base class.")]
    [TestCase("static readonly int A = 3.Twice(); public static readonly int F = 5;", "public static class Numbers { extension(int x) { public int Twice() => x + x; } }", TestName = "An earlier call of a member of an extension block.")]
    [TestCase("static readonly string A = string.Concat(new string[] { \"a\", \"b\" }); public static readonly int F = 5;", "", TestName = "An array of strings is given to a method without a source.")]
    [TestCase("static readonly int[] A = [1, 2]; public static readonly int F = 5;", "", TestName = "An earlier array with a collection expression.")]
    [TestCase("static readonly int A = Text.Length; static string Text => \"a\"; public static readonly int F = 5;", "", TestName = "An earlier property without a source.")]
    [TestCase("static readonly Item A = new(); static readonly int B = A.Get() + A.Size; public static readonly int F = 5;", "public class Base { public virtual int Get() => 1; public virtual int Size => 1; } public sealed class Item : Base { public override int Get() => 2; public override int Size => 2; }", TestName = "An earlier call of an override of a sealed class.")]
    [TestCase("static readonly string A = Build(); public static readonly int F = 5; static string Build() { string Result = \"a\"; Result += 1; return Result; }", "", TestName = "An earlier assignment that adds a value to a string.")]
    [TestCase("static readonly Meter A = new Meter(1) + new Meter(2); public static readonly int F = 5;", "public sealed class Meter(int size) { public int Size { get; } = size; public static Meter operator +(Meter a, Meter b) => new(a.Size + b.Size); }", TestName = "An earlier operator with a source.")]
    [TestCase("static readonly string A = new KeyValuePair<int, string>(1, \"a\").ToString(); public static readonly int F = 5;", "", TestName = "An earlier value of a generic structure without a source.")]
    [TestCase("static readonly Item A = new(); static readonly int B = A.Get(); public static readonly int F = 5;", "public class Item { private const int Start = 1; private readonly int Size = 2; public int Get() => Start + Size; }", TestName = "An earlier method that reads a constant and a field of an object.")]
    [TestCase("static readonly int A = 5; public static readonly int F = (A + 1);", "", TestName = "A value in parentheses.")]
    [TestCase("static readonly List<(int, int)> A = new() { (1, 2) }; public static readonly int F = 5;", "", TestName = "An earlier list of tuples.")]
    [TestCase("static readonly (int Low, string High) A = (1, \"a\"); static readonly string B = $\"{A}{A.Low}\"; public static readonly int F = 5;", "", TestName = "An earlier text of a tuple.")]
    public void TestKnown(string members, string types)
        => Assert.That(IsKnown(members, types), Is.True);

    // The value of F is not known.
    [TestCase("static int F = 5;", "", TestName = "A field that is not readonly.")]
    [TestCase("public static readonly int F;", "", TestName = "A field without initializer.")]
    [TestCase("public static readonly int F = 5; static Shape() { }", "", TestName = "A static constructor.")]
    [TestCase("static readonly int[] F = new int[1];", "", TestName = "The creation of an array.")]
    [TestCase("static int A = 1; public static readonly int F = A;", "", TestName = "A field that is not readonly is read.")]
    [TestCase("static readonly System.Func<int> F = () => 1;", "", TestName = "A delegate.")]
    [TestCase("public static readonly int F = A; static readonly int A = 5;", "", TestName = "A later field.")]
    [TestCase("public static readonly int F = Read(); static readonly int A = 5; static int Read() => A;", "", TestName = "A later field read by a method.")]
    [TestCase("static readonly int A = Read(); public static readonly int F = 5; static int Read() => F;", "", TestName = "An earlier initializer reads the field.")]
    [TestCase("static readonly int A = Get; public static readonly int F = 5; static int Get { get { return F; } }", "", TestName = "An earlier initializer reads the field through a property.")]
    [TestCase("static int A { get; } = Read(); public static int F { get; } = 5; static int Read() => F;", "", TestName = "An earlier initializer reads the property.")]
    [TestCase("static event System.Action A = Make(); public static readonly int F = 5; static System.Action Make() { int Copy = F; return () => { }; }", "", TestName = "The initializer of an earlier event.")]
    [TestCase("public static readonly int F = 5;", "public partial class Shape { static readonly int A = Read(); static int Read() => F; }", TestName = "An initializer of another part.")]
    [TestCase("static readonly int A = Other.G; public static readonly int F = 5;", Other + "public static readonly int G = 1; static readonly int H = Shape.F; }", TestName = "The initializer of another class reads the field.")]
    [TestCase("static readonly int A = Other.G; public static readonly int F = 5;", Other + "public const int C = 1; public static int G; static Other() { G = Shape.F; } }", TestName = "The static constructor of another class reads the field.")]
    [TestCase("public static readonly int F = Other.G;", Other + "public static readonly int H = Shape.F; public static readonly int G = 3; }", TestName = "A field of another class that leads back to the class.")]
    [TestCase("public static readonly int F = Other.G;", Other + "public static readonly int G = 3; public static readonly int H = Shape.F; }", TestName = "A field of a class that reads the field after it.")]
    [TestCase("static readonly Item A = new(); public static readonly int F = 5;", "public class Item { private readonly int Start = Shape.F; }", TestName = "The initializer of an earlier object reads the field.")]
    [TestCase("static readonly Item A = new(); public static readonly int F = 5;", "public class Base { public Base() { int Copy = Shape.F; } } public class Item : Base { }", TestName = "The constructor of a base class reads the field.")]
    [TestCase("static readonly int A = Call(() => F); public static readonly int F = 5; static int Call(System.Func<int> f) => f();", "", TestName = "An earlier delegate is invoked.")]
    [TestCase("static readonly Item A = new(); static readonly int B = A.Get(); public static readonly int F = 5;", "public class Item { public virtual int Get() => 1; }", TestName = "An earlier virtual call.")]
    [TestCase("static readonly Item A = new(); static readonly string B = \"a\" + A; public static readonly int F = 5;", "public class Item { public override string ToString() => string.Empty; }", TestName = "An earlier concatenation of an object.")]
    [TestCase("static readonly Item A = new(); static readonly string B = $\"a{A}\"; public static readonly int F = 5;", "public class Item { public override string ToString() => string.Empty; }", TestName = "An earlier interpolation of an object.")]
    [TestCase("static readonly Item A = new(); static readonly bool B = object.Equals(A, null); public static readonly int F = 5;", "public class Item { }", TestName = "An object is given to a method without source.")]
    [TestCase("static readonly int A = Sum(new int[1]); public static readonly int F = 5; static int Sum(int[] a) { int Result = 0; foreach (int Item in a) Result += Item; return Result; }", "", TestName = "An earlier statement that is not followed.")]
    [TestCase("static readonly int A = Other.Read(); public static readonly int F = 5;", Other + "public static int Read() { return Local(); static int Local() => Shape.F; } }", TestName = "An earlier local function reads the field.")]
    [TestCase("public static readonly int F = Check(5);\n/// <precondition cref=\"System.ArgumentException\" condition=\"x &lt;= F\"/>\n/// <nothrow/>\nstatic int Check(int x) => x;", "", TestName = "The contract of the method reads the field.")]
    [TestCase("static readonly System.Func<int> A = new Item().Get; public static readonly int F = 5;", "public class Item { private readonly int Start = Shape.F; public int Get() => Start; }", TestName = "An earlier delegate of an object that reads the field.")]
    [TestCase("static readonly int A = Get(); public static readonly int F = 5; [System.Runtime.InteropServices.DllImport(\"a\")] static extern int Get();", "", TestName = "An earlier external method.")]
    [TestCase("static readonly Item A = new(); public static readonly int F = 5;", "public class Item : System.Exception { }", TestName = "The base class of an earlier object has no source.")]
    [TestCase("static readonly Item A = new(); public static readonly int F = 5;", "public class Base(int size) { public int Size { get; } = size; } public class Item() : Base(Shape.F) { }", TestName = "The argument of a base class reads the field.")]
    [TestCase("static readonly string A = Text(1); public static readonly int F = 5; static string Text<T>(T value) => $\"{value}\";", "", TestName = "An earlier text of a value of a type parameter.")]
    [TestCase("static readonly Flag A = new Flag() && new Flag(); public static readonly int F = 5;", "public class Flag { public static Flag operator &(Flag x, Flag y) => x; public static bool operator true(Flag x) => Shape.F > 0; public static bool operator false(Flag x) => false; }", TestName = "An earlier logical operator with a source.")]
    [TestCase("static readonly List<Item> A = [new()]; public static readonly int F = 5;", "public class Item { }", TestName = "An earlier collection expression with objects.")]
    [TestCase("static readonly Item A = new(); static readonly int B = A.Size; public static readonly int F = 5;", "public class Item { public virtual int Size => 1; }", TestName = "An earlier virtual property.")]
    [TestCase("static readonly ISized A = new Item(); static readonly int B = A.Size; public static readonly int F = 5;", "public interface ISized { int Size { get; } } public class Item : ISized { public int Size => 1; }", TestName = "An earlier property of an interface.")]
    [TestCase("static readonly string A = Build(); public static readonly int F = 5; static string Build() { string Result = \"a\"; Result += new Item(); return Result; }", "public class Item { }", TestName = "An earlier assignment that adds an object to a string.")]
    [TestCase("static readonly List<Item> A = new(); static readonly int B = A.Count; public static readonly int F = 5;", "public class Item { }", TestName = "An earlier property of a list of objects.")]
    [TestCase("static readonly Flag A = new Flag() || new Flag(); public static readonly int F = 5;", "public class Flag { public static Flag operator |(Flag x, Flag y) => x; public static bool operator true(Flag x) => Shape.F > 0; public static bool operator false(Flag x) => false; }", TestName = "An earlier logical operator, the other one, with a source.")]
    [TestCase("static readonly string A = new KeyValuePair<int, Item>(1, new()).ToString(); public static readonly int F = 5;", "public class Item { }", TestName = "An earlier value of a generic structure that contains an object.")]
    [TestCase("static readonly (int, Item) A = (1, new()); static readonly string B = $\"{A}\"; public static readonly int F = 5;", "public class Item { }", TestName = "An earlier text of a tuple that contains an object.")]
    public void TestUnknown(string members, string types)
        => Assert.That(IsKnown(members, types), Is.False);

    // The conditions of the constructor that are true for the object of F, or none.
    [TestCase("public static readonly Item F = new(1);", "public class Item {\n/// <precondition cref=\"System.ArgumentException\" condition=\"size &gt; 0\"/>\n/// <postcondition condition=\"Size == size\"/>\n/// <postcondition condition=\"Size &gt; 0\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 1, 2, TestName = "All the conditions are constant.")]
    [TestCase("public static readonly Item F = new(1);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <postcondition condition=\"Count == 0\"/>\n/// <postcondition condition=\"Size &gt; 0\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 1, TestName = "The second postcondition reads mutable state.")]
    [TestCase("public static readonly Item F = new(1);", "public class Item {\n/// <postcondition condition=\"Count == 0\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "The only postcondition reads mutable state.")]
    [TestCase("public static readonly Item F = new(1);", "public class Item {\n/// <precondition cref=\"System.ArgumentException\" condition=\"size &gt; Total\"/>\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "The precondition reads mutable state.")]
    [TestCase("public static readonly Item F = new(1);", "public class Item {\n/// <precondition cref=\"System.ArgumentException\" condition=\"size &gt; 0\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "There is no postcondition.")]
    [TestCase("public static readonly Item F = new(Other.G);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; } public static class Other { public static int G = 1; }", 0, 0, TestName = "The argument reads mutable state.")]
    [TestCase("public static readonly Item F = new(Other.G);", "public class Item {\n/// <postcondition condition=\"Size &gt;= 0\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size < 0 ? 0 : size; } public int Size { get; } public int Count { get; set; } public static int Total; } public static class Other { public static int G = 1; }", 0, 1, TestName = "The argument that reads mutable state is not used.")]
    [TestCase("public static readonly Item F = new(ref Other.G);", "public class Item {\n/// <postcondition condition=\"size == 1\"/>\n/// <nothrow/>\npublic Item(ref int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; } public static class Other { public static int G = 1; }", 0, 0, TestName = "The argument is passed by reference.")]
    [TestCase("static readonly int G = 1; public static readonly Item F = new(G);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "The argument is a field of the same class.")]
    [TestCase("public static readonly Item F = new(Other.G);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; } public static class Other { public static readonly int G = 1; }", 0, 0, TestName = "The argument is a field of another class.")]
    [TestCase("static readonly int A = F.Size; public static readonly Item F = new(1);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "The object is read before it is created.")]
    [TestCase("public static readonly Item F = new(1) { Count = 1 };", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "There is an object initializer.")]
    [TestCase("public static readonly Item F = Make(); static Item Make() => new(1);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "A method creates the object.")]
    [TestCase("public static readonly object F = new Item(1);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "The field has another type.")]
    [TestCase("public static Item F = new(1);", "public class Item {\n/// <postcondition condition=\"Size == size\"/>\n/// <nothrow/>\npublic Item(int size) { Size = size; Count = 0; } public int Size { get; } public int Count { get; set; } public static int Total; }", 0, 0, TestName = "The field can be assigned.")]
    public void TestCreationFacts(string members, string types, int preconditionCount, int postconditionCount)
    {
        CreationFacts? Facts = Analyze(members, types, (p, q, r) => p.GetCreationFacts(q, r));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Facts?.Preconditions.Length ?? 0, Is.EqualTo(preconditionCount));
        Assert.That(Facts?.Postconditions.Length ?? 0, Is.EqualTo(postconditionCount));
    }

    private static bool IsKnown(string members, string types)
        => Analyze(members, types, (p, q, r) => p.IsKnownValue(q, r));

    private static T Analyze<T>(string members, string types, Func<StaticInitialization, INamedTypeSymbol, InstanceField, T> getResult)
    {
        string Source = $$"""
            #nullable enable
            namespace My;
            using System.Collections.Generic;
            public partial class Shape { {{members}} }
            {{types}}
            """;

        Compilation Compiled = Sample.CreateCompilation(source: Source);

        Assert.That(Compiled.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        using AnalysisServices Services = new(Compiled);
        StaticInitialization Initialization = new(Services.Sources, new ContractConditions(Services.Sources, Services.Recovery), Services.Analysis);
        INamedTypeSymbol Type = Compiled.GetTypeByMetadataName("My.Shape") ?? throw new InvalidOperationException("The type is not found.");
        List<InstanceField> FieldList = DeclarationRules.GetStaticFields(Type);

        return getResult(Initialization, Type, FieldList.Single(p => p.Member.Name == "F"));
    }
}
