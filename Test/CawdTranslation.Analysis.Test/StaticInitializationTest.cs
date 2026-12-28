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
    public void TestUnknown(string members, string types)
        => Assert.That(IsKnown(members, types), Is.False);

    private static bool IsKnown(string members, string types)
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

        return Initialization.IsKnownValue(Type, FieldList.Single(p => p.Member.Name == "F"));
    }
}
