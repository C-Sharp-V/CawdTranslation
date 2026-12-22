namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

// These tests give the translated code to Dafny, which verifies it, with a prelude that stands for the declarations of the framework that the code uses.
[TestFixture]
[Category("Features")]
internal class DafnyVerifyTest
{
    [Test]
    public void TestEnumsAndInterfaces()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public enum Color { Red }
                public enum Access : byte { None }
                public interface IShape { }
                public interface IBox<T> where T : class { }
                public interface IRound : IShape, IBox<IShape> { }
                public class Outer<T> { public interface IInner<U> where U : IShape { } }
            }
            """;

        string[] TypeNames = ["My.Color", "My.Access", "My.IRound", "My.Outer`1+IInner`1"];

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestClasses()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface IShape { void Draw(); int Area(); }

                public abstract class Shape : IShape
                {
                    protected readonly int size;
                    private string? name;
                    private readonly string label;

                    protected Shape(int size, string label) { this.size = size; this.label = label; }

                    public abstract void Draw();
                    public abstract int Area();
                    public virtual void Move() { }
                    /// <nothrow/>
                    public virtual void Reset() { }
                    public static void Log() { }
                }

                public class Square : Shape
                {
                    private int count;

                    public Square() : this(4) { }
                    public Square(int side) : base(side, "square") { }

                    public override void Draw() { }
                    public override int Area() => throw new System.NotImplementedException();
                    public override void Move() { }
                }

                public static class Tools
                {
                    public static void Help() { }
                }
            }
            """;

        string[] TypeNames = ["My.Shape", "My.Tools"];
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"trait {String} extends object {{ }}\ntrait {Exception} extends object {{ }}\ndatatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})\nfunction StringLiteral(s: seq<int>): {String}");
    }

    [Test]
    public void TestProperties()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface IShape { int Size { get; set; } string Name { get; } }

                public abstract class Shape : IShape
                {
                    public abstract int Size { get; set; }
                    public string Name { get; init; } = "shape";
                    public virtual int Count { get; set; }
                    public int Area { get; }

                    protected Shape(int area) { Area = area; }
                }

                public class Square : Shape
                {
                    public Square() : base(4) { }
                    public override int Size { get; set; }
                    public override int Count { get; set; }
                }

                public class Cube : Square { }

                public class Counter
                {
                    public const int Limit = 10;
                    private static int count;
                    private static readonly int start = 5;
                    public static int Total { get; set; } = 1;
                    static Counter() { }
                }
            }
            """;

        string[] TypeNames = ["My.Cube", "My.Counter"];
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"trait {String} extends object {{ }}\ntrait {Exception} extends object {{ }}\ndatatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})\nfunction StringLiteral(s: seq<int>): {String}");
    }

    [Test]
    public void TestRecordsAndStructures()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public enum Kind { Point, Line }
                public readonly record struct Point(int X, int Y);
                public readonly struct Size
                {
                    public readonly int Width;
                    public int Height { get; }
                    public Size(int width, int height) { Width = width; Height = height; }
                }
                public record Tag(string Text);
                public record Shape(Point Origin, Tag? Label, (int, bool) Pair, int? Depth, int[] Values, Kind Kind)
                {
                    public int Count { get; set; }
                }
                public class Holder(int start, Size size)
                {
                    private readonly int first = start;
                    private Size current = size;
                }
            }
            """;

        string[] TypeNames = ["My.Shape", "My.Holder"];
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string StringEquality = Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"trait {String} extends object {{ static function {StringEquality}(a: {String}?, b: {String}?): bool {{ a == b }} }}\ntrait {Exception} extends object {{ }}\ndatatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})\ndatatype Nullable<T> = NoValue | HasValue(Value: T)");
    }

    [Test]
    public void TestReferenceParameters()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public abstract class Shape
                {
                    /// <nothrow/>
                    public abstract int Draw(int a, ref int b, out bool c, in int d);
                    public abstract int Size(out bool y);
                    public void Move(ref int x) { }
                    public virtual void Turn(ref int x, in int z) { }
                    /// <nothrow/>
                    public virtual void Push(int a, ref int x) { }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"trait {Exception} extends object {{ }}\ndatatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})");
    }

    [Test]
    public void TestStatements()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public enum Color { Red, Green }
                public class Shape
                {
                    private int count;
                    private Shape? next;

                    public int Loop(bool flag, char c)
                    {
                        int i = 0;
                        long wide = i;
                        while (i < 10)
                        {
                            i++;
                            if (i == 5) break;
                        }

                        int k = 0;
                        do
                        {
                            k += 1;
                            if (k == 3) continue;
                            if (k > 5) break;
                        }
                        while (k < 8);

                        if (flag && c >= 'a')
                            i = -k;
                        else if (!flag)
                        {
                            i = +k;
                        }
                        else
                            return 0;

                        System.Diagnostics.Debug.Assert(k <= 8, "bounded");
                        bool same = next == this || next != null;
                        Color color = Color.Green;
                        bool red = color == Color.Red;
                        string text = "a";
                        bool equal = text == "b" || text != "c";
                        string joined = text + "d";
                        uint half = 10u / 2u;
                        int pick = flag ? k : 0;
                        _ = pick;
                        return i;
                    }

                    public void Check(int x)
                    {
                        if (x < 0)
                            return;
                        this.count = x;
                        Shape other = this;
                        other.count = 2;
                    }

                    public int Twice(bool flag) => flag ? 2 : 1;
                    public void Set(int x) => count = x;
                    public virtual void Swap(ref int x, out bool y) { x = 1; y = x == 1; }
                    public virtual int Get() { int x = count; return x; }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)");
        string Inequality = Names.Get(IdentifierKind.Method, "op_Inequality(System.String,System.String)");
        string Concat = Names.Get(IdentifierKind.Method, "Concat(System.String,System.String)");
        string StringTrait = $"trait {String} extends object {{ static function {Equality}(a: {String}?, b: {String}?): bool {{ a == b }} static function {Inequality}(a: {String}?, b: {String}?): bool {{ a != b }} static function {Concat}(a: {String}?, b: {String}?): {String} }}";

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"{StringTrait}\ntrait {Exception} extends object {{ }}\ndatatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})\nfunction StringLiteral(s: seq<int>): {String}\nnewtype int64 = x: int | -0x8000_0000_0000_0000 <= x < 0x8000_0000_0000_0000\nnewtype uint32 = x: int | 0 <= x < 0x1_0000_0000\nnewtype char16 = x: int | 0 <= x < 0x1_0000");
    }

    [Test]
    public void TestSwitchesAndPatterns()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface IShape { }
                public class Shape : IShape
                {
                    private int count;

                    public int Run(int a, IShape? s, string? t)
                    {
                        int total = 0;
                        for (int i = 0; i < a; i++)
                        {
                            if (i == 3) break;
                            total = i;
                        }

                        switch (a)
                        {
                            case 1:
                            case 2:
                                total = 1;
                                break;
                            case > 10 and < 20:
                                break;
                            case int x when x < 0:
                                total = x;
                                break;
                            default:
                                total = 2;
                                break;
                        }

                        if (s is Shape sh && sh.count > 0)
                            total = sh.count;

                        bool b = s is null || s is not Shape;
                        bool c = t is "a" or null;
                        bool d = a > 0 && s is Square q;
                        int e = a > 0 ? 1 : (s is Shape z ? z.count : 0);
                        bool f = s is Square and var w;
                        bool g = a is > 0 and < 5 || s is not null;
                        return total;
                    }

                    public void Guard(IShape? s, string? t, int a)
                    {
                        if (s is null || t is null || a < 0)
                            return;

                        System.ArgumentNullException.ThrowIfNull(s);
                        System.ArgumentNullException.ThrowIfNull(t);
                        System.ArgumentNullException.ThrowIfNull(this);
                        System.ArgumentOutOfRangeException.ThrowIfNegative(a);
                        System.ArgumentOutOfRangeException.ThrowIfGreaterThan(a, a);
                    }
                }

                public class Square : Shape { }
            }
            """;

        string[] TypeNames = ["My.Shape", "My.Square"];
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)");
        string Inequality = Names.Get(IdentifierKind.Method, "op_Inequality(System.String,System.String)");
        string StringTrait = $"trait {String} extends object {{ static function {Equality}(a: {String}?, b: {String}?): bool {{ a == b }} static function {Inequality}(a: {String}?, b: {String}?): bool {{ a != b }} }}";

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"{StringTrait}\nfunction StringLiteral(s: seq<int>): {String}");
    }

    [Test]
    public void TestCalls()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public readonly struct Size { public readonly int W; public Size(int w) { W = w; } }
                public static class Tools
                {
                    public static int total;
                    /// <nothrow/>
                    public static int Twice(int x) => x;
                    public static int Ext(this Shape s, int k) => k;
                }
                public class Shape
                {
                    protected int count;
                    /// <nothrow/>
                    public int Size { get; set; }

                    /// <nothrow/>
                    public int Get() => 1;
                    /// <nothrow/>
                    public T Id<T>(T x) => x;
                    public virtual int Risky() => 0;
                    /// <nothrow/>
                    public virtual void Paint() { }
                    /// <nothrow/>
                    public bool TryGet(int k, out int value, ref bool flag) { value = k; return flag; }
                    public virtual void Swap(ref int x) { }

                    public int Run(Shape other, string s)
                    {
                        bool fl = false;
                        int v = 0;
                        bool ok = TryGet(1, out v, ref fl);
                        if (TryGet(2, out int w, ref fl) && w > 0)
                            v = w;
                        TryGet(3, out _, ref fl);
                        Swap(ref v);
                        int a = Get();
                        bool b = count > Get();
                        bool c = other.Get() == Tools.Twice(a);
                        Get();
                        int d = Risky();
                        Risky();
                        bool e = Id<int>(3) < Id(a);
                        int f = Size;
                        Size = f;
                        other.Size = Tools.total;
                        Tools.total = a;
                        Shape n = new Shape();
                        Size z = new Size(2);
                        Size y = default;
                        int g = this.Ext(2);
                        return a;
                    }
                }
                public class Square : Shape
                {
                    public override int Risky() => base.Risky();
                    public override void Paint() { base.Paint(); Get(); }
                }
            }
            """;

        string[] TypeNames = ["My.Shape", "My.Square", "My.Tools"];
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"trait {String} extends object {{ }}\ntrait {Exception} extends object {{ }}\ndatatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})");
    }

    [Test]
    public void TestInitializers()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Base { public int Id { get; init; } }
                public class Person : Base
                {
                    public required string Name { get; set; }
                    public int Age { get; init; } = 3;
                    public int Count { get; set; }
                    public int field;
                    public Person() { }
                    [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
                    public Person(string name) { Name = name; }
                }
                public static class Tools
                {
                    /// <nothrow/>
                    public static void Named(int a, int b) { }
                    /// <nothrow/>
                    public static Person Make(string s)
                    {
                        Named(b: 1, a: 2);
                        Person p = new Person { Name = s, Count = 2, Id = 4, field = 5 };
                        Person q = new Person("x") { Age = 1 };
                        return new Person("y");
                    }
                }
            }
            """;

        string[] TypeNames = ["My.Person", "My.Tools"];
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"trait {String} extends object {{ }}\nfunction StringLiteral(s: seq<int>): {String}");
    }

    [Test]
    public void TestExceptions()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class MyException : System.Exception { public MyException(string m) { } }
                public class Shape
                {
                    public virtual int Risky() => 0;

                    public int Run(Shape? s, int a, System.Collections.Generic.List<int> list)
                    {
                        Shape t = s ?? throw new MyException("null");
                        Shape u = s ?? this;
                        int b = a > 0 ? a : throw new System.InvalidOperationException();
                        list.Add(1);
                        System.Collections.Generic.List<int> l2 = new System.Collections.Generic.List<int> { 1, 2 };
                        try
                        {
                            int c = Risky();
                            if (c > 0) return c;
                        }
                        catch (MyException e) when (a > 0)
                        {
                            throw;
                        }
                        catch (System.Exception)
                        {
                            return 2;
                        }
                        finally
                        {
                            b = 3;
                        }
                        throw new MyException("end");
                    }
                }
            }
            """;

        const string ListId = "T:System.Collections.Generic.List`1";
        const string ListAddId = "M:System.Collections.Generic.List`1.Add(`0)";
        const string Frame = "modifies (iset o: object {:nowarn} | true)";

        string[] TypeNames = ["My.Shape", "My.MyException"];
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string Invalid = Names.Get(IdentifierKind.Trait, TestFramework.InvalidOperationId);
        string InvalidClass = Names.Get(IdentifierKind.Class, TestFramework.InvalidOperationId);
        string InvalidConstructor = Names.Get(IdentifierKind.Constructor, "M:System.InvalidOperationException.#ctor");
        string ToString = Names.Get(IdentifierKind.Method, "ToString");
        string Message = Names.Get(IdentifierKind.Method, "get_Message");
        string List = Names.Get(IdentifierKind.Trait, ListId);
        string ListClass = Names.Get(IdentifierKind.Class, ListId);
        string ListConstructor = Names.Get(IdentifierKind.Constructor, "M:System.Collections.Generic.List`1.#ctor");
        string T = Names.Get(IdentifierKind.TypeParameter, $"{ListId}/T");
        string Add = Names.Get(IdentifierKind.Method, "Add(`0)");
        string Item = Names.Get(IdentifierKind.Parameter, $"{ListAddId}/item");
        string ExceptionMembers = $"method {ToString}() returns (result: {String}) {Frame} method {Message}() returns (result: {String}) {Frame}";
        string ExceptionRedeclarations = $"method {{:axiom}} {ToString}() returns (result: {String}) {Frame} method {{:axiom}} {Message}() returns (result: {String}) {Frame}";
        string[] Prelude =
        [
            $"trait {String} extends object {{ }}",
            $"function StringLiteral(s: seq<int>): {String}",
            $"trait {Exception} extends object {{ {ExceptionMembers} }}",
            $"datatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})",
            $"trait {Invalid} extends object, {Exception} {{ }}",
            $"class {InvalidClass} extends {Invalid} {{ constructor {{:axiom}} {InvalidConstructor}() {Frame} {ExceptionRedeclarations} }}",
            $"trait {List}<{T}> extends object {{ method {Add}({Item}: {T}) {Frame} }}",
            $"class {ListClass}<{T}> extends {List}<{T}> {{ constructor {{:axiom}} {ListConstructor}() {Frame} method {{:axiom}} {Add}({Item}: {T}) {Frame} }}",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestResourcesLoopsAndLocalFunctions()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    private int count;

                    public int Run(int[] values, System.Collections.Generic.List<long> list, System.IO.Stream? s, System.IO.Stream t, string text)
                    {
                        int total = 0;
                        foreach (int v in values)
                        {
                            if (v < 0) continue;
                            total = v;
                        }
                        foreach (long w in list) { }
                        foreach (char c in text) { }
                        using (s) { total = 1; }
                        using (System.IO.Stream u = t) { }
                        lock (this) { count = 2; }
                        int k = 3;
                        int Same(int x) => k;
                        static int Twice(int x) => x;
                        int Get() => count;
                        bool b = Same(1) == Twice(2) && Get() > 0;
                        using System.IO.Stream z = t;
                        return total;
                    }
                }
            }
            """;

        const string Frame = "modifies (iset o: object {:nowarn} | true)";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string Stream = Names.Get(IdentifierKind.Trait, TestFramework.StreamId);
        string List = Names.Get(IdentifierKind.Trait, TestFramework.ListId);
        string T = Names.Get(IdentifierKind.TypeParameter, $"{TestFramework.ListId}/T");
        string Monitor = Names.Get(IdentifierKind.Trait, TestFramework.MonitorId);
        string Dispose = Names.Get(IdentifierKind.Method, "Dispose");
        string Enter = Names.Get(IdentifierKind.Method, "Enter(System.Object)");
        string Exit = Names.Get(IdentifierKind.Method, "Exit(System.Object)");
        string[] Prelude =
        [
            "newtype int64 = x: int | -0x8000_0000_0000_0000 <= x < 0x8000_0000_0000_0000",
            "newtype char16 = x: int | 0 <= x < 0x1_0000",
            $"trait {String} extends object {{ function Elements(): seq<char16> reads * }}",
            $"trait {Exception} extends object {{ }}",
            $"trait {Stream} extends object {{ method {Dispose}() {Frame} }}",
            $"trait {List}<{T}> extends object {{ function Elements(): seq<{T}> reads * }}",
            $"trait {Monitor} extends object {{ static method {Enter}(o: object) {Frame} static method {Exit}(o: object) {Frame} }}",
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestArraysAndBitwiseOperators()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                [System.Flags] public enum Access : byte { None = 0, Read = 1, Write = 2 }
                public enum Color { Red, Green }
                public class Shape
                {
                    public int Run(int[] values, Access a0, string s0, System.Collections.Generic.List<int> list)
                    {
                        if (values.Length < 2) return 0;
                        Access access = a0;
                        string s = s0;
                        int n = values.Length;
                        int first = values[0];
                        values[1] = first;
                        int[] made = new int[3];
                        int[] init = new int[] { 1, 2 };
                        int[] coll = [1, 2, 3];
                        int[] empty = [];
                        int[] spread = [.. values, 4, .. list];
                        Access both = access | Access.Write;
                        bool can = access.HasFlag(Access.Read);
                        access &= Access.Read;
                        access = ~access;
                        int shifted = n << 1;
                        int masked = unchecked((byte)n);
                        Color color = (Color)1;
                        long wide = (long)n;
                        s += "x";
                        return n;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Concat = Names.Get(IdentifierKind.Method, "Concat(System.String,System.String)");
        string List = Names.Get(IdentifierKind.Trait, TestFramework.ListId);
        string T = Names.Get(IdentifierKind.TypeParameter, $"{TestFramework.ListId}/T");
        string[] Prelude =
        [
            "newtype int64 = x: int | -0x8000_0000_0000_0000 <= x < 0x8000_0000_0000_0000",
            $"trait {String} extends object {{ static function {Concat}(a: {String}?, b: {String}?): {String} }}",
            $"function StringLiteral(s: seq<int>): {String}",
            $"trait {List}<{T}> extends object {{ function Elements(): seq<{T}> reads * ensures |Elements()| < 0x8000_0000 }}",
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
            "function {:axiom} BitAnd_uint8(x: uint8, y: uint8): uint8",
            "function {:axiom} BitOr_uint8(x: uint8, y: uint8): uint8",
            "function {:axiom} BitNot_uint8(x: uint8): uint8",
            "function {:axiom} ShiftLeft_int32(x: int32, count: int32): int32",
            "function {:axiom} Wrap_uint8(x: int): uint8",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestNullablesTuplesAndSwitchExpressions()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public record Point(int X, int Y);
                public class Shape
                {
                    public int Run(int a, int? n, (int, string?) p, Point pt, (int, int)[] pairs)
                    {
                        int? x = a;
                        int? y = null;
                        bool b1 = n == null;
                        bool b2 = n.HasValue;
                        bool c = n > a;
                        bool f = n == x;
                        int g = n ?? 0;
                        int? h = n ?? x;
                        int i = n.GetValueOrDefault();
                        int j = n.GetValueOrDefault(5);
                        if (n is null) return 0;
                        int k = (int)n;
                        int l = n.Value;
                        bool m = n is 1;
                        (int, string?) t = (1, null);
                        int u0 = t.Item1;
                        var (u, v) = p;
                        (int w, string? z) = t;
                        var (px, py) = pt;
                        bool eq = t == p;
                        bool ne = (a, 1) != (1, a);
                        foreach (var (q1, q2) in pairs) { }
                        int s1 = a switch { 1 => 10, > 5 => 20, _ => 0 };
                        string s2 = n switch { int q when q > 0 => "p", _ => "n" };
                        return a;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)");
        string[] Prelude =
        [
            $"trait {String} extends object {{ static function {Equality}(a: {String}?, b: {String}?): bool {{ a == b }} }}",
            $"function StringLiteral(s: seq<int>): {String}",
            "datatype Nullable<T> = NoValue | HasValue(Value: T)",
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestAccessesPatternsAndWith()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public record Point(int X, int Y) { public int Z { get; init; } }
                public readonly record struct Size(int W, int H);
                public class Shape
                {
                    public int L;
                    public Shape? Next;
                    /// <nothrow/>
                    public int Get() => 1;
                    /// <nothrow/>
                    public void Do() { }

                    public int Run(int[] a, string s, Shape? o, Point pt, Size sz)
                    {
                        if (a.Length < 4) return 0;
                        int x = a[^1];
                        a[^2] = x;
                        int[] r = a[1..^2];
                        if (s.Length < 4) return 0;
                        char c = s[^1];
                        string t = s[2..];
                        string t2 = s[1..3];
                        int? y = o?.L;
                        int? y2 = o?.Get();
                        Shape? w = o?.Next?.Next;
                        o?.Do();
                        string u = $"a{s}b{t}";
                        bool p = o is { L: > 1, Next: null } q;
                        bool p2 = pt is (1, var py);
                        bool p3 = s is { Length: > 2 };
                        Point pt2 = pt with { Y = 3 };
                        Size sz2 = sz with { W = 2 };
                        return x;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)");
        string Concat = Names.Get(IdentifierKind.Method, "Concat(System.String,System.String)");
        string Length = Names.Get(IdentifierKind.Method, "get_Length");
        string Chars = Names.Get(IdentifierKind.Method, "get_Chars(System.Int32)");
        string Substring = Names.Get(IdentifierKind.Method, "Substring(System.Int32)");
        string SubstringRange = Names.Get(IdentifierKind.Method, "Substring(System.Int32,System.Int32)");
        string[] Prelude =
        [
            "newtype char16 = x: int | 0 <= x < 0x1_0000",
            $"trait {String} extends object {{",
            $"  static function {Equality}(a: {String}?, b: {String}?): bool {{ a == b }}",
            $"  static function {Concat}(a: {String}?, b: {String}?): {String}",
            $"  function {Length}(): int32 reads *",
            $"  function {Chars}(index: int32): char16 reads * requires 0 <= index < {Length}()",
            $"  function {Substring}(start: int32): {String} reads * requires 0 <= start <= {Length}()",
            $"  function {SubstringRange}(start: int32, length: int32): {String} reads * requires 0 <= start && 0 <= length && start as int + length as int <= {Length}() as int",
            "}",
            $"function StringLiteral(s: seq<int>): {String}",
            "datatype Nullable<T> = NoValue | HasValue(Value: T)",
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestLambdas()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public record Point(int X, int Y);
                public class Shape
                {
                    public readonly int R;
                    /// <nothrow/>
                    public int Get() => 1;

                    public int Run(int[] a, string s, int k, Point pt, System.Func<int, int> g)
                    {
                        int c = 2;
                        System.Func<int, bool> f = x => x > k && c > R;
                        bool b = f(3);
                        bool b2 = f.Invoke(k);
                        System.Func<int, System.Func<int, bool>> curry = x => y => x < y;
                        bool v = curry(1)(2);
                        System.Func<Point, int> px = p => p.X;
                        System.Func<Point, Point, bool> eq = (p, q) => p == q;
                        bool same = eq(pt, pt);
                        System.Func<int> z = () => s.Length;
                        System.Func<string, string> w = static t => t + "a";
                        foreach (int e in a)
                        {
                            System.Func<int> fe = () => e;
                        }

                        bool r = Get() < g(k);
                        return px(pt);
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Concat = Names.Get(IdentifierKind.Method, "Concat(System.String,System.String)");
        string Length = Names.Get(IdentifierKind.Method, "get_Length");
        string[] Prelude =
        [
            $"trait {String} extends object {{",
            $"  static function {Concat}(a: {String}?, b: {String}?): {String}",
            $"  function {Length}(): int32",
            "}",
            $"function StringLiteral(s: seq<int>): {String}",
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestLinq()
    {
        const string Source = """
            #nullable enable
            using System.Linq;
            namespace My
            {
                public class Shape
                {
                    public int Run(int[] a, int k)
                    {
                        if (a.Length < 2) return 0;
                        bool b = a.Any();
                        bool b2 = a.Any(x => x > k);
                        bool b3 = a.All(x => x > 0);
                        int n = a.Count();
                        int n2 = a.Count(x => x > 1);
                        int f = a.First();
                        int f3 = a.FirstOrDefault();
                        int f4 = a.FirstOrDefault(x => x > 1);
                        bool c = a.Select(x => x > 2).Contains(true);
                        bool e = a.Where(x => x > 0).SequenceEqual(a);
                        bool[] r = a.Where(x => x > 0).Select(x => x < 9).ToArray();
                        int[] r2 = [.. a.Skip(1).Take(2), 5];
                        int[] r3 = a.Reverse().Append(1).Concat(a).ToArray();
                        foreach (int e2 in a.Where(x => x > k))
                        {
                            System.Func<int> g = () => e2;
                        }

                        return n2;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string[] Prelude =
        [
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
            "function LinqWhere<T>(s: seq<T>, p: T -> bool): seq<T>",
            "  ensures |LinqWhere(s, p)| <= |s|",
            "  ensures forall x :: x in LinqWhere(s, p) ==> x in s && p(x)",
            "{ if |s| == 0 then [] else (if p(s[0]) then [s[0]] else []) + LinqWhere(s[1..], p) }",
            "function LinqClamp(n: int32, length: int): int { if n < 0 then 0 else if n as int > length then length else n as int }",
            "function LinqSelect<T, R>(s: seq<T>, f: T -> R): seq<R>",
            "  ensures |LinqSelect(s, f)| == |s| && forall i :: 0 <= i < |s| ==> LinqSelect(s, f)[i] == f(s[i])",
            "{ seq(|s|, i requires 0 <= i < |s| => f(s[i])) }",
            "function LinqReverse<T>(s: seq<T>): seq<T>",
            "  ensures |LinqReverse(s)| == |s| && forall i :: 0 <= i < |s| ==> LinqReverse(s)[i] == s[|s| - 1 - i]",
            "{ seq(|s|, i requires 0 <= i < |s| => s[|s| - 1 - i]) }",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestOperatorsOfFrameworkTypesLiftedOperatorsAndTuples()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                [System.Flags] public enum E { A = 1, B = 2 }
                public class Shape
                {
                    public bool Run(System.Version v1, System.Version v2, int? x, int? y, E? f, E? f2, (int, long) t1, (long, int) t2, (int, int?) t5, (int, int) t4)
                    {
                        bool lt = v1 < v2;
                        System.Func<System.Version, bool> fv = w => w < v1;
                        int? b = x & y;
                        int? s = x << 2;
                        int? nb = ~x;
                        E? e1 = f | f2;
                        E? ne = ~f;
                        bool c = x < y;
                        bool te = t1 == t2;
                        bool te3 = t5 == t4;
                        return lt && fv(v2) && c && te && te3;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Version = Names.Get(IdentifierKind.Trait, TestFramework.VersionId);
        string LessThan = Names.Get(IdentifierKind.Method, "op_LessThan(System.Version,System.Version)");
        string[] Prelude =
        [
            "newtype int64 = x: int | -0x8000_0000_0000_0000 <= x < 0x8000_0000_0000_0000",
            "datatype Nullable<T> = NoValue | HasValue(Value: T)",
            $"trait {Version} extends object {{ static function {LessThan}(a: {Version}, b: {Version}): bool }}",
            "function BitAnd_int32(a: int32, b: int32): int32",
            "function BitOr_int32(a: int32, b: int32): int32",
            "function BitNot_int32(a: int32): int32",
            "function ShiftLeft_int32(a: int32, n: int32): int32",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestCollectionsInitializersAndParams()
    {
        const string Source = """
            #nullable enable
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;
            namespace My
            {
                public readonly struct Size
                {
                    public Size(int w) { W = w; H = 0; }
                    public int W { get; init; }
                    public int H { get; init; }
                }
                public class Shape
                {
                    /// <nothrow/>
                    public int Sum(params int[] values) => values.Length;

                    public int Run(int[] a, int k, ImmutableArray<int> im)
                    {
                        List<int> l = [1, k, .. a, .. a.Where(x => x > 0)];
                        List<int> l2 = a.Where(x => x > 0).ToList();
                        ImmutableArray<int> i = [1, .. a, .. im];
                        ImmutableArray<int> i2 = a.ToImmutableArray();
                        ImmutableArray<int> i3 = [];
                        Size z = new Size { W = 1 };
                        Size z2 = new Size(2) { H = 3 };
                        int n = Sum();
                        return Sum(1, k, 3);
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string ListTrait = Names.Get(IdentifierKind.Trait, TestFramework.ListId);
        string ListClass = Names.Get(IdentifierKind.Class, TestFramework.ListId);
        string ListConstructor = Names.Get(IdentifierKind.Constructor, "M:System.Collections.Generic.List`1.#ctor");
        string Add = Names.Get(IdentifierKind.Method, "Add(`0)");
        string Immutable = Names.Get(IdentifierKind.Datatype, TestFramework.ImmutableArrayId);
        string[] Prelude =
        [
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
            "function LinqWhere<T>(s: seq<T>, p: T -> bool): seq<T> ensures |LinqWhere(s, p)| <= |s| { if |s| == 0 then [] else (if p(s[0]) then [s[0]] else []) + LinqWhere(s[1..], p) }",
            $"trait {ListTrait}<T> extends object {{ method {Add}(item: T) modifies this }}",
            $"class {ListClass}<T> extends {ListTrait}<T> {{ constructor {ListConstructor}() {{ }} method {Add}(item: T) modifies this {{ }} }}",
            $"datatype {Immutable}<T> = Make(Items: seq<T>) {{ static function FromElements(s: seq<T>): {Immutable}<T> {{ Make(s) }} function Elements(): seq<T> {{ Items }} }}",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestGenericLocalFunctionsAndNullableElements()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    public int Run<W>(int[] arr, W g)
                    {
                        T Id<T>(T x) => x;
                        U Outer<U>(U u)
                        {
                            U Inner<V>(V v, U w) => w;
                            return Inner(g, u);
                        }

                        int a = Id(1);
                        W b = Id(g);
                        int c = Outer(2);
                        foreach (int? e in arr)
                        {
                            int? f = e;
                        }

                        return a;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string[] Prelude =
        [
            "datatype Nullable<T> = NoValue | HasValue(Value: T)",
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestAccessorsAndNormalizingInit()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public record Person
                {
                    public Person(int age) { Age = age; }
                    public int Age { get; init => field = value < 0 ? 0 : value; }
                    public int Nick { get; init => field = value < 0 ? 0 : value; } = 5;
                }
                public readonly struct Size
                {
                    public int W { get; init => field = value < 0 ? 0 : value; }
                }
                public class Shape
                {
                    public int L;
                    public readonly int R;
                    public bool A => L > 0;
                    public int B { get { return R; } }
                    public int C { get { int t = L; return t; } }
                    public int D => Get();
                    public int E { get => L; set => L = value; }
                    public int F { get => L; set { if (value > 0) L = value; } }
                    public virtual int G => L;
                    public virtual int H { get { int t = L; return t; } }
                    public int K { get { int t = L; return t; } set { L = value; } }
                    /// <nothrow/>
                    public int Get() => 1;

                    public void Run()
                    {
                        bool x = A;
                        int b = B;
                        int y = C;
                        int d = D;
                        E = 3;
                        F = b;
                        int z = H;
                        int w = G;
                        K = 0;
                        K |= 1;
                        Person p = new Person(1) { Nick = 2 };
                        Person q = p with { Nick = -3 };
                        Size s = new Size { W = 1 };
                        Size s2 = s with { W = -2 };
                    }
                }
                public class Sub : Shape
                {
                    public override int G => R;
                    public override int H { get { return 2; } }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Sub") ?? throw new AssertionException("No type My.Sub.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);
        string[] Prelude =
        [
            "function BitOr_int32(a: int32, b: int32): int32",
            $"trait {Exception} extends object {{ }}",
            $"datatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})",
        ];

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", Prelude));
    }

    [Test]
    public void TestStaticConstructorsAndStaticProperties()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Counter
                {
                    public static int Count;
                    public static readonly int Max;
                    public static int Limit { get; } = 3;

                    static Counter()
                    {
                        Max = 10;
                        Limit = 4;
                        Count = Max;
                    }

                    public static bool Positive => Count > 0;
                    public static int Ten => 10;
                    /// <nothrow/>
                    public static int Next { get { int t = Count; return t; } set { Count = value; } }

                    public bool Run()
                    {
                        bool a = Positive;
                        int b = Next;
                        Next = 3;
                        bool c = Ten < Limit;
                        return a;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Counter") ?? throw new AssertionException("No type My.Counter.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestStructureConstructorBodies()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public readonly struct Size
                {
                    public readonly int D;

                    public Size(int w, int h)
                    {
                        W = w;
                        H = h;
                        D = 3;

                        if (w < 0)
                        {
                            W = 0;
                            return;
                        }

                        int t = D + 1;
                        Check();
                    }

                    public Size(int w) : this(w, w) { }

                    public Size(bool b) : this() { W = b ? 1 : 0; }

                    public int W { get; init; }
                    public int H { get; init; }

                    /// <nothrow/>
                    public bool Valid() => W >= 0;

                    /// <nothrow/>
                    public void Check() { bool v = Valid(); }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Size") ?? throw new AssertionException("No type My.Size.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestFirstPhaseWithCallsAndInitializerArguments()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Item
                {
                    public int N;
                }
                public class Base
                {
                    public Base(int a, int b = 5, params int[] rest) { }
                }
                public class Derived : Base
                {
                    private readonly Item First = new Item();
                    private readonly int Count = Compute();
                    public Derived(int x) : base(b: x, a: Compute()) { }
                    public Derived() : base(1, 2, 3, 4) { }
                    /// <nothrow/>
                    public static int Compute() => 1;
                }
                public class Primary(int y) : Base(y)
                {
                }
                public class Holder
                {
                    public static readonly Item Shared = new Item();
                    public static int Total = Derived.Compute();
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        string[] TypeNames = ["My.Derived", "My.Primary", "My.Holder"];
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    // A captured parameter of a primary constructor is read from its field in the members of the type, and is the parameter itself in initializers.
    [Test]
    public void TestCapturedPrimaryConstructorParameters()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Limit(int bound)
                {
                    public int Bound { get; } = bound;

                    public int Last { get; private set; }

                    /// <nothrow/>
                    public bool Above(int x) => x > bound && x > Bound;

                    /// <nothrow/>
                    public void Keep(int x)
                    {
                        int b = bound;
                        System.Func<int, bool> f = y => y > bound;

                        if (x > b && f(x))
                            Last = x;
                    }
                }

                public readonly struct Range(int low)
                {
                    /// <nothrow/>
                    public bool Contains(int x) => x >= low;
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        string[] TypeNames = ["My.Limit", "My.Range"];
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestPropertyAccessThroughBase()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    public int L;
                    /// <nothrow/>
                    public virtual int P { get { return L; } set { L = value; } }
                    /// <nothrow/>
                    public int Q { get; set; }
                }
                public class Sub : Shape
                {
                    /// <nothrow/>
                    public override int P { get { return 1; } set { base.P = value; } }

                    /// <nothrow/>
                    public void Run()
                    {
                        base.P = 2;
                        base.P |= 1;
                        base.Q = 3;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Sub") ?? throw new AssertionException("No type My.Sub.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Sub")}.dfy").Content;
        string GetP = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Shape.get_P");
        string SetP = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Shape.set_P(System.Int32)");
        string SetQ = Names.Get(IdentifierKind.Method, "set_Q(System.Int32)");

        Assert.That(Content, Does.Contain($"        {SetP}(2);\n        {SetP}(BitOr_int32({GetP}(), 1));\n        {SetQ}(3);\n"), "The accessors of a virtual property accessed through base are its implementation methods.");
        AssertVerifies(Result, "function BitOr_int32(a: int32, b: int32): int32");
    }

    [Test]
    public void TestExtensionBlocks()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Box
                {
                    public int V;
                }
                public static class BoxExtensions
                {
                    extension(Box box)
                    {
                        /// <nothrow/>
                        public bool Check(int x) => box.V > x;
                        public bool IsPositive => box.V > 0;
                        /// <nothrow/>
                        public int Doubled { get { int t = box.V; return t; } set { box.V = value; } }
                    }

                    extension(Box)
                    {
                        /// <nothrow/>
                        public static Box Make() => new Box();
                    }
                }
                public class User
                {
                    public void Run(Box b)
                    {
                        bool c = b.Check(1);
                        bool p = b.IsPositive;
                        int d = b.Doubled;
                        b.Doubled = 3;
                        b.Doubled |= 1;
                        Box m = Box.Make();
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.User") ?? throw new AssertionException("No type My.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, "function BitOr_int32(a: int32, b: int32): int32");
    }

    [Test]
    public void TestDeclaredEquals()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public record Person(int Id, int Age)
                {
                    public virtual bool Equals(Person? other) => other is not null && EqualityContract == other.EqualityContract && Age == other.Age;
                    public override int GetHashCode() => Age;
                }
                public readonly record struct Pair(int A, int B)
                {
                    public bool Equals(Pair other) => A == other.A;
                    public override int GetHashCode() => A;
                }
                public class User
                {
                    public bool Run(Person p, Person q, Pair a, Pair b)
                    {
                        System.Func<Person, bool> f = x => x == p;
                        return p == q && a == b && f(q);
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.User") ?? throw new AssertionException("No type My.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestGenericExtensionBlocks()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Box
                {
                    public int V;
                }
                public static class Ext
                {
                    extension<T>(T[] items)
                    {
                        /// <nothrow/>
                        public int Size() => items.Length;
                        /// <nothrow/>
                        public T Pick<U>(U u, T d) => d;
                    }

                    extension(Box b)
                    {
                        /// <nothrow/>
                        public void Take(out int x) { x = b.V; }
                    }
                }
                public class User
                {
                    public int Run(int[] a, Box b)
                    {
                        int s = a.Size();
                        int f = a.Pick(true, 3);
                        b.Take(out int x);
                        return f;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.User") ?? throw new AssertionException("No type My.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length");
    }

    [Test]
    public void TestNestedPartialAndInterfaceTypes()
    {
        const string First = """
            #nullable enable
            namespace My
            {
                public interface IShape { int Size { get; } }
                public interface ISolid : IShape { bool IsFull(); }
                public class Outer<T>
                {
                    public class Inner<U>
                    {
                        public Inner(T first, U second) { First = first; Second = second; }
                        public readonly T First;
                        public readonly U Second;
                    }
                }
                public partial class Part : ISolid
                {
                    public int A = 1;
                    public int Size { get; set; }
                }
            }
            """;
        const string Second = """
            #nullable enable
            namespace My
            {
                public partial class Part
                {
                    public int B = 2;
                    /// <nothrow/>
                    public bool IsFull() => A < B;
                    public bool Run(ISolid s)
                    {
                        Outer<int>.Inner<bool> i = new Outer<int>.Inner<bool>(1, true);
                        return s.IsFull() && i.Second;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: First).AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(Second));
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Part") ?? throw new AssertionException("No type My.Part.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
        string Exception = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, $"trait {Exception} extends object {{ }}\ndatatype Outcome<T> = Normal(value: T) | Thrown(exception: {Exception})");
    }

    [Test]
    public void TestContracts()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Account
                {
                    public readonly int Id;
                    public int Balance;

                    /// <precondition condition="id &gt; 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="Id == id &amp;&amp; Balance == 0"/>
                    public Account(int id) { Id = id; Balance = 0; }

                    /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Floor { get; init; }

                    /// <precondition condition="amount &gt; 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="result == amount &amp;&amp; Balance == amount"/>
                    /// <nothrow/>
                    public int Deposit(int amount) { Balance = amount; return Balance; }

                    /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    /// <postcondition condition="Balance == value" accessor="set"/>
                    /// <nothrow/>
                    public int Limit { get { int t = Balance; return t; } set { Balance = value; } }

                    /// <precondition condition="items.Length &gt; 0" cref="System.ArgumentException"/>
                    /// <postcondition condition="result == items[0]"/>
                    /// <nothrow/>
                    public static int First(int[] items) => items[0];

                    /// <postcondition condition="result == 3"/>
                    /// <nothrow/>
                    public int Run()
                    {
                        int d = Deposit(2);
                        Limit = 3;
                        return Balance;
                    }

                    /// <postcondition condition="result.Id == 4"/>
                    /// <nothrow/>
                    public static Account Make()
                    {
                        Account a = new Account(4) { Floor = 2 };
                        Size s = new Size(3);
                        int w = s.W;
                        return a;
                    }
                }

                public readonly struct Size
                {
                    public int W { get; }

                    /// <precondition condition="w &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="W == w"/>
                    public Size(int w) { W = w; }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Account") ?? throw new AssertionException("No type My.Account.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length");
    }

    [Test]
    public void TestPureGetterContracts()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface IShape
                {
                    /// <postcondition condition="result &gt;= 0"/>
                    int Area { get; }
                }

                public class Shape : IShape
                {
                    public int L;

                    /// <precondition condition="L &gt; 0 &amp;&amp; L &lt; 1000" cref="System.InvalidOperationException"/>
                    /// <postcondition condition="result == L * 2"/>
                    public int Double => L * 2;

                    /// <postcondition condition="result &gt;= 0"/>
                    public virtual int Area => 0;

                    /// <postcondition condition="result == 3"/>
                    public int Three => 3;
                }

                public class Square : Shape
                {
                    /// <postcondition condition="result &gt;= 1"/>
                    public override int Area => 1;
                }

                public static class User
                {
                    /// <postcondition condition="result == 5"/>
                    /// <nothrow/>
                    public static int Use(Square s)
                    {
                        s.L = 1;
                        int d = s.Double;
                        int a = s.Area;
                        int t = s.Three;
                        return d + t;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.User") ?? throw new AssertionException("No type My.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestBypassedAccessorContracts()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Account
                {
                    /// <precondition condition="floor &gt;= 0 &amp;&amp; limit &lt; 100" cref="System.ArgumentOutOfRangeException"/>
                    public Account(int floor, int limit) { Floor = floor; Limit = Make(limit); }

                    /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Floor { get; init; }

                    /// <precondition condition="value &lt; 100" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Limit { get; set; }

                    /// <postcondition condition="result == x"/>
                    /// <nothrow/>
                    public static int Make(int x) => x;
                }

                public record Person(int Id)
                {
                    /// <precondition condition="value &gt; 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Age { get; init; }
                }

                public readonly struct Size
                {
                    /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int W { get; init; }

                    /// <precondition condition="w &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                    public Size(int w) { W = Account.Make(w); }
                }

                public static class User
                {
                    /// <nothrow/>
                    public static void Use(Person p, Size s)
                    {
                        Account a = new Account(1, 2) { Floor = 3 };
                        Person q = p with { Age = Account.Make(3) };
                        Size t = s with { W = 2 };
                        Size u = new Size(4);
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.User") ?? throw new AssertionException("No type My.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestNullableAttributes()
    {
        const string Source = """
            #nullable enable
            using System.Diagnostics.CodeAnalysis;
            namespace My
            {
                public class Node
                {
                }

                public class Box
                {
                    public Node? Item;
                    public int? Count;

                    /// <nothrow/>
                    public bool TryGet([NotNullWhen(true)] out Node? value) { value = Item; return value != null; }

                    /// <nothrow/>
                    [return: NotNull]
                    public Node? Make() => new Node();

                    /// <nothrow/>
                    [return: NotNullIfNotNull(nameof(n))]
                    public Node? Echo(Node? n) => n;

                    /// <nothrow/>
                    [MemberNotNull(nameof(Item), nameof(Count))]
                    public void Init() { Item = new Node(); Count = 1; }

                    /// <nothrow/>
                    public int Get([DisallowNull] int? n) => n.Value;

                    /// <precondition condition="ok" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public void Require([DoesNotReturnIf(false)] bool ok) { if (!ok) throw new System.ArgumentException(); }

                    /// <nothrow/>
                    public void Use()
                    {
                        Init();
                        Node a = Item;
                        int c = Get(Count);
                        Node b = Make();
                        Node d = Echo(b);
                        if (TryGet(out Node? e))
                        {
                            Node f = e;
                        }

                        Require(c == 1 || c != 1);
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Box") ?? throw new AssertionException("No type My.Box.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, "datatype Nullable<T> = NoValue | HasValue(Value: T)");
    }

    [Test]
    public void TestInvariants()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                /// <invariant condition="Min &lt;= Max"/>
                public class Range
                {
                    public readonly int Min;
                    public readonly int Max;

                    /// <precondition condition="min &lt;= max" cref="System.ArgumentException"/>
                    public Range(int min, int max) { Min = min; Max = max; }

                    /// <nothrow/>
                    public Range Self() => this;

                    /// <postcondition condition="result"/>
                    /// <nothrow/>
                    public static bool Ordered(Range r, Range? s) => r.Min <= r.Max && (s == null || s.Min <= s.Max);
                }

                /// <invariant condition="Count &gt;= 0"/>
                public class Counted : Range
                {
                    public int Count { get; }

                    /// <precondition condition="count &gt;= 0" cref="System.ArgumentException"/>
                    public Counted(int count) : base(0, 1) { Count = count; }

                    /// <nothrow/>
                    public static Counted? Find(Range o) => o as Counted;
                }

                /// <invariant condition="W &gt;= 0"/>
                public readonly struct Size
                {
                    public int W { get; }

                    /// <precondition condition="w &gt;= 0" cref="System.ArgumentException"/>
                    public Size(int w) { W = w; }
                }

                /// <invariant condition="Age &gt;= 0"/>
                /// <precondition condition="Age &gt;= 0" cref="System.ArgumentException"/>
                public record Person(int Age);

                public static class User
                {
                    /// <nothrow/>
                    public static int Use(Range o)
                    {
                        Range r = new Range(1, 2);
                        Size s = new Size(3);
                        Person p = new Person(4);
                        Person q = p with { Age = 5 };
                        if (o is Counted c)
                            return c.Count;
                        return 0;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.User") ?? throw new AssertionException("No type My.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestTypesOfAnotherCompilation()
    {
        const string LibrarySource = """
            #nullable enable
            namespace Lib
            {
                public enum Color { Red, Green }

                public class Account
                {
                    public int Balance;
                    public readonly int Id;
                    public static int Count;
                    public const int Max = 10;

                    public Account(int id) { Id = id; }

                    public int Limit { get; set; }
                    public int Floor { get; init; }

                    /// <precondition condition="Balance &gt;= 0 &amp;&amp; Balance &lt; 1000" cref="System.InvalidOperationException"/>
                    /// <postcondition condition="result == Balance * 2"/>
                    public int Double => Balance * 2;

                    /// <precondition condition="amount &gt;= 0 &amp;&amp; amount &lt; 100 &amp;&amp; Balance &gt;= 0 &amp;&amp; Balance &lt; 100" cref="System.ArgumentException"/>
                    /// <postcondition condition="Balance &gt;= amount &amp;&amp; Balance &lt; 200"/>
                    /// <nothrow/>
                    public void Deposit(int amount) { Balance = Balance + amount; }

                    /// <postcondition condition="result == x"/>
                    /// <nothrow/>
                    public static int Make(int x) => x;
                }

                public record Person(int Id, int Age);

                public readonly struct Size
                {
                    public int W { get; init; }
                    public Size(int w) { W = w; }
                }
            }
            """;
        const string ApplicationSource = """
            #nullable enable
            using Lib;
            namespace App
            {
                public static class User
                {
                    /// <postcondition condition="result &gt;= 4"/>
                    /// <nothrow/>
                    public static int Use()
                    {
                        Account a = new Account(1) { Floor = 2, Limit = 3 };
                        a.Balance = 0;
                        a.Deposit(2);
                        int d = a.Double;
                        Account.Count = Account.Make(Account.Max);
                        Person p = new Person(1, 2);
                        Person q = p with { Age = 3 };
                        Size s = new Size(1);
                        Size t = s with { W = 2 };
                        Color c = Color.Green;
                        return d;
                    }
                }
            }
            """;

        Compilation Library = Sample.CreateCompilation("Sample.Library", LibrarySource);
        Compilation Application = Sample.CreateCompilation("Sample.Application", ApplicationSource).AddReferences(Sample.CreateImageReference(Library));
        ISymbol[] Symbols = [Application.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Library], Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestExternalTypes()
    {
        const string FakeSource = """
            #nullable enable
            [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
            namespace Fake0123456789
            {
                public enum Mode { Off, On }

                public interface ITwo { void Second(); int Count { get; } }

                public class Target
                {
                    public const int Max = 5;
                    public Target(int x) { }
                    public void Run() { }
                    public int Value { get; set; }
                    public static int Make(int x) => x;
                    public Box<int> Wrap() => new Box<int>();
                }

                public class Implementer : Target, ITwo
                {
                    public Implementer() : base(0) { }
                    public void Second() { }
                    public int Count => 1;
                }

                public class Box<T>
                {
                    public T Get() => default!;
                }

                public readonly struct Point
                {
                    public Point(int x) { X = x; }
                    public int X { get; }
                }
            }
            """;
        const string ApplicationSource = """
            #nullable enable
            using Fake0123456789;
            namespace App
            {
                public static class User
                {
                    /// <nothrow/>
                    public static int Use()
                    {
                        Target t = new Target(1);
                        t.Run();
                        t.Value = 2;
                        int v = Target.Make(Target.Max);
                        Implementer i = new Implementer();
                        i.Second();
                        ITwo two = i;
                        int c = two.Count;
                        Box<int> b = t.Wrap();
                        int g = b.Get();
                        Point p = new Point(1);
                        int x = p.X;
                        Mode m = Mode.On;
                        return m == Mode.Off ? 0 : 1;
                    }
                }
            }
            """;

        Compilation Fake = Sample.CreateCompilation("fake0123456789", FakeSource);
        Compilation Application = Sample.CreateCompilation("Sample.Application", ApplicationSource).AddReferences(Sample.CreateImageReference(Fake));
        ISymbol[] Symbols = [Application.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application], Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestExternalGetters()
    {
        const string FakeSource = """
            #nullable enable
            [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
            namespace Fake0123456789
            {
                public class Contract
                {
                    public Contract(int size) { Size = size; }
                    public int Size { get; init; }
                    public int Computed => Size + 1;
                    public int Counter { get; private set; }
                    public static int Limit { get; } = 3;
                    public void Bump() => Counter++;
                }
            }
            """;
        const string ApplicationSource = """
            #nullable enable
            using Fake0123456789;
            namespace App
            {
                public static class User
                {
                    // The getter of an init auto-property reads no mutable state, and can be read in a lambda; the others are functions with reads *, which a
                    // condition can call.
                    /// <precondition condition="contract.Size > 0 &amp;&amp; contract.Computed > contract.Counter" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public static int Check(Contract contract)
                    {
                        System.Func<Contract, bool> f = p => p.Size > 1;
                        bool b = contract.Counter > Contract.Limit;
                        contract.Bump();
                        return f(contract) && b ? 1 : contract.Size;
                    }

                    /// <nothrow/>
                    public static int Caller()
                    {
                        Contract k = new Contract(1);
                        return k.Size > 0 && k.Computed > k.Counter ? Check(k) : 0;
                    }
                }
            }
            """;

        Compilation Fake = Sample.CreateCompilation("fake0123456789", FakeSource);
        Compilation Application = Sample.CreateCompilation("Sample.Application", ApplicationSource).AddReferences(Sample.CreateImageReference(Fake));
        ISymbol[] Symbols = [Application.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application], Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Empty);
    }

    [Test]
    public void TestLoopInvariants()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                using CSharpV.Contracts;

                public class Shape
                {
                    /// <precondition condition="n &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="result == n"/>
                    public int Count(int n)
                    {
                        int sum = 0;
                        for (int i = 0; i < n; i++)
                        {
                            Loop.Invariant(0 <= i && i <= n);
                            Loop.Invariant(sum == i);

                            sum = sum + 1;
                        }

                        return sum;
                    }

                    /// <precondition condition="n &gt;= 0 &amp;&amp; n &lt; 1000" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="result == 2 * n"/>
                    public int Double(int n)
                    {
                        int i = 0;
                        int sum = 0;
                        while (i < n)
                        {
                            Loop.Invariant(0 <= i && i <= n);
                            Loop.Invariant(sum == 2 * i);

                            sum = sum + 2;
                            i = i + 1;
                        }

                        return sum;
                    }

                    /// <postcondition condition="result &gt;= 1"/>
                    public int AtLeastOnce(int n)
                    {
                        int i = 0;
                        do
                        {
                            i = i + 1;

                            Loop.Invariant(1 <= i);
                        }
                        while (i < n);

                        return i;
                    }

                    /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt;= values.Length"/>
                    public int CountPositive(int[] values)
                    {
                        int count = 0;
                        foreach (int x in values)
                        {
                            Loop.Invariant(0 <= count && count <= values.Position);

                            if (x > 0)
                                count = count + 1;
                        }

                        return count;
                    }

                    /// <precondition condition="rows.Length &lt;= 1000 &amp;&amp; columns.Length &lt;= 1000" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="0 &lt;= result &amp;&amp; result &lt;= rows.Length * 1000"/>
                    public int CountCells(int[] rows, int[] columns)
                    {
                        int count = 0;
                        foreach (int row in rows)
                        {
                            Loop.Invariant(0 <= count && count <= rows.Position * 1000);

                            foreach (int column in columns)
                            {
                                Loop.Invariant(0 <= count && count <= rows.Position * 1000 + columns.Position);

                                count = count + 1;
                            }
                        }

                        return count;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source).AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(LoopHelper.Source));
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length");
    }

    [Test]
    public void TestQuantifiedLoopInvariants()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                using System.Linq;
                using CSharpV.Contracts;

                public class Shape
                {
                    public static bool Occurs(int[] values, int count, int value) => values.Take(count).Any(x => x == value);

                    public static bool IsUpperBound(int[] values, int count, int bound) => values.Take(count).All(x => x <= bound);

                    /// <precondition condition="values.Length &gt; 0" cref="System.ArgumentException"/>
                    /// <postcondition condition="Occurs(values, values.Length, result)"/>
                    /// <postcondition condition="IsUpperBound(values, values.Length, result)"/>
                    public static int Max(int[] values)
                    {
                        int max = values[0];
                        for (int i = 1; i < values.Length; i++)
                        {
                            Loop.Invariant(1 <= i && i <= values.Length);
                            Loop.Invariant(Occurs(values, i, max));
                            Loop.Invariant(IsUpperBound(values, i, max));

                            if (values[i] > max)
                                max = values[i];
                        }

                        return max;
                    }

                    /// <precondition condition="values.Length &gt; 0" cref="System.ArgumentException"/>
                    /// <postcondition condition="IsUpperBound(values, values.Length, result)"/>
                    public static int MaxCaptured(int[] values)
                    {
                        int max = values[0];
                        for (int i = 1; i < values.Length; i++)
                        {
                            Loop.Invariant(1 <= i && i <= values.Length);
                            Loop.Invariant(values.Take(i).Any(x => x == max));
                            Loop.Invariant(values.Take(i).All(x => x <= max));

                            if (values[i] > max)
                                max = values[i];
                        }

                        System.Diagnostics.Debug.Assert(values.Any(x => x == max));
                        return max;
                    }

                    /// <postcondition condition="result &gt;= -1 &amp;&amp; result &lt; values.Length"/>
                    /// <postcondition condition="result != -1 || !Occurs(values, values.Length, value)"/>
                    /// <postcondition condition="result == -1 || (values[result] == value &amp;&amp; !Occurs(values, result, value))"/>
                    public static int IndexOf(int[] values, int value)
                    {
                        int i = 0;
                        while (i < values.Length)
                        {
                            Loop.Invariant(0 <= i && i <= values.Length);
                            Loop.Invariant(!Occurs(values, i, value));

                            if (values[i] == value)
                                return i;

                            i = i + 1;
                        }

                        return -1;
                    }

                    /// <precondition condition="values.Length &lt;= 1000 &amp;&amp; values.All(x => 0 &lt;= x &amp;&amp; x &lt;= 1000)" cref="System.ArgumentException"/>
                    /// <postcondition condition="0 &lt;= result &amp;&amp; result &lt;= 1000 * values.Length"/>
                    public static int Sum(int[] values)
                    {
                        int sum = 0;
                        foreach (int value in values)
                        {
                            Loop.Invariant(0 <= sum && sum <= 1000 * values.Position);

                            sum = sum + value;
                        }

                        return sum;
                    }

                    /// <precondition condition="grid.Length &lt;= 1000 &amp;&amp; grid.All(row => row.Length &lt;= 1000)" cref="System.ArgumentException"/>
                    /// <postcondition condition="0 &lt;= result &amp;&amp; result &lt;= 1000 * grid.Length"/>
                    public static int CountCells(int[][] grid)
                    {
                        int count = 0;
                        foreach (int[] row in grid)
                        {
                            Loop.Invariant(0 <= count && count <= 1000 * grid.Position);

                            foreach (int cell in row)
                            {
                                Loop.Invariant(0 <= count && count <= 1000 * grid.Position + row.Position);

                                count = count + 1;
                            }
                        }

                        return count;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true).AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(LoopHelper.Source));
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", [
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
            "function LinqClamp(n: int32, length: int): int { if n < 0 then 0 else if n as int > length then length else n as int }"]));
    }

    [Test]
    public void TestArrayContains()
    {
        // With System imported, C# 14 binds Contains on an array to MemoryExtensions.
        const string Source = """
            #nullable enable
            namespace My
            {
                using System;
                using System.Linq;
                using CSharpV.Contracts;

                public class Shape
                {
                    /// <precondition condition="values.Length &gt; 0" cref="System.ArgumentException"/>
                    /// <postcondition condition="values.Contains(result)"/>
                    /// <postcondition condition="values.All(x => x &lt;= result)"/>
                    public static int Max(int[] values)
                    {
                        int max = values[0];
                        for (int i = 1; i < values.Length; i++)
                        {
                            Loop.Invariant(1 <= i && i <= values.Length);
                            Loop.Invariant(values.Take(i).Contains(max));
                            Loop.Invariant(values.Take(i).All(x => x <= max));

                            if (values[i] > max)
                                max = values[i];
                        }

                        return max;
                    }

                    /// <postcondition condition="result == values.Contains(value)"/>
                    public static bool Find(int[] values, int value)
                    {
                        foreach (int item in values)
                        {
                            Loop.Invariant(!values.Take(values.Position).Contains(value));

                            if (item == value)
                                return true;
                        }

                        return false;
                    }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true).AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(LoopHelper.Source));
        ISymbol[] Symbols = [Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.")];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        AssertVerifies(Result, string.Join("\n", [
            "function {:axiom} ArrayLength<T>(a: array<T>): int32 ensures ArrayLength(a) as int == a.Length",
            "function LinqClamp(n: int32, length: int): int { if n < 0 then 0 else if n as int > length then length else n as int }"]));
    }

    private static void AssertVerifies(TranslationResult result, string prelude)
    {
        string Directory = Path.Combine(Path.GetTempPath(), $"cawd-{Guid.NewGuid():N}");
        _ = System.IO.Directory.CreateDirectory(Directory);

        try
        {
            string PreludePath = Path.Combine(Directory, "prelude.dfy");
            File.WriteAllText(PreludePath, $"newtype int32 = x: int | -0x8000_0000 <= x < 0x8000_0000\nnewtype uint8 = x: int | 0 <= x < 0x100\n{prelude}\n");

            foreach (DafnyFile Item in result.DafnyFiles)
                File.WriteAllText(Path.Combine(Directory, Item.Name), Item.Content);

            string Arguments = $"verify --type-system-refresh \"{PreludePath}\" {string.Join(" ", result.DafnyFiles.Select(p => $"\"{Path.Combine(Directory, p.Name)}\""))}";
            ProcessStartInfo StartInfo = new("dafny", Arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using Process Dafny = Process.Start(StartInfo) ?? throw new AssertionException("Dafny didn't start.");
            string Output = Dafny.StandardOutput.ReadToEnd() + Dafny.StandardError.ReadToEnd();
            Dafny.WaitForExit();

            Assert.That(Dafny.ExitCode, Is.Zero, Output);
        }
        finally
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }
}
