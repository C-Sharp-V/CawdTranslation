namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class CallTest
{
    private const string RunId = "M:My.Shape.Run(My.Shape,System.String,System.Collections.Generic.List{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestDirectAndHoistedCalls()
    {
        const string Body = "int a = Get(); int b = count + Get(); bool c = other.Get() == Tools.Twice(a); Get(); Paint(); int e = Id<int>(3) + Id(a); int g = this.Ext(2);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {a}: int32 := {Get}();",
            "var h_1: int32 := {count};",
            "var h_2: int32 := {Get}();",
            "var {b}: int32 := (h_1 + h_2);",
            "var h_3: int32 := {other}.{Get}();",
            "var h_4: int32 := {Tools}.{Twice}({a});",
            "var {c}: bool := (h_3 == h_4);",
            "var _ := {Get}();",
            "{Paint}();",
            "var h_5: int32 := {Id}<int32>(3);",
            "var h_6: int32 := {Id}<int32>({a});",
            "var {e}: int32 := (h_5 + h_6);",
            "var {g}: int32 := {Tools}.{Ext}(this, 2);")));
    }

    [Test]
    public void TestThrowingCalls()
    {
        const string Body = "int d = Risky() + 1; Risky(); Stop();";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: Outcome<int32> := {Risky}();",
            "if h_1.Thrown?",
            "{",
            "    assert false;",
            "}",
            "var {d}: int32 := (h_1.value + 1);",
            "var h_2: Outcome<int32> := {Risky}();",
            "if h_2.Thrown?",
            "{",
            "    assert false;",
            "}",
            "var _ := h_2.value;",
            "var h_3: Outcome<()> := {Stop}();",
            "if h_3.Thrown?",
            "{",
            "    assert false;",
            "}")));
    }

    [Test]
    public void TestExceptionExitOfMethodThatCanThrow()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    public virtual int Risky() => 0;
                    public int Run() => Risky();
                }
            }
            """;

        string Risky = Names.Get(IdentifierKind.Method, "Risky");

        Assert.That(Translate(Source).DafnyFiles[0].Content, Does.Contain($"var h_1: Outcome<int32> := {Risky}();\n        if h_1.Thrown?\n        {{\n            return Thrown(h_1.exception);\n        }}\n        result := Normal(h_1.value);"));
    }

    [Test]
    public void TestBaseCalls()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public virtual void Paint() { }
                    /// <nothrow/>
                    public void Fill() { }
                }
                public class Square : Shape
                {
                    public override void Paint() { base.Paint(); base.Fill(); }
                }
            }
            """;

        string Implementation = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Shape.Paint");
        string Fill = Names.Get(IdentifierKind.Method, "Fill");

        Assert.That(string.Join("\n", Translate(Source, "My.Square").DafnyFiles.Select(p => p.Content)), Does.Contain($"{Implementation}();\n        {Fill}();"));
    }

    [Test]
    public void TestCreations()
    {
        const string Body = "Shape n = new Shape(); Size z = new Size(2); Size y = default; Size w = new(); bool same = new Shape() == n;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {n}: {ShapeTrait} := new {ShapeClass}.{ShapeConstructor}();",
            "var {z}: {Size} := {Size}.{SizeConstructor}(2);",
            "var {y}: {Size} := {SizeValue}(0);",
            "var {w}: {Size} := {SizeValue}(0);",
            "var h_1: {ShapeTrait} := new {ShapeClass}.{ShapeConstructor}();",
            "var {same}: bool := (h_1 == {n});")));
    }

    [Test]
    public void TestPropertiesAndStaticFields()
    {
        const string Body = "int f = Size; Size = f; Size += 2; other.Size++; Tools.total = Tools.total + 1; Next().count = 3; string t = s.Substring(1); int i = list[0];";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {f}: int32 := {GetSize}();",
            "{SetSize}({f});",
            "{SetSize}({GetSize}() + (2));",
            "{other}.{SetSize}({other}.{GetSize}() + 1);",
            "{State}().{total} := ({State}().{total} + 1);",
            "var h_1: {ShapeTrait} := {Next}();",
            "h_1.{count} := 3;",
            "var {t}: {String} := {s}.{Substring}(1);",
            "var {i}: int32 := {list}.{GetItem}(0);")));
    }

    [Test]
    public void TestReceiversSettersAndOptionalArguments()
    {
        const string Body = "int a = this.Get(); Tools.Level = a; Next().Size = 1; Depth = 2; Opt(); Opt(3);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {a}: int32 := this.{Get}();",
            "{Tools}.{SetLevel}({a});",
            "var h_1: {ShapeTrait} := {Next}();",
            "h_1.{SetSize}(1);",
            "var h_2: Outcome<()> := {SetDepth}(2);",
            "if h_2.Thrown?",
            "{",
            "    assert false;",
            "}",
            "{Opt}(1, {SizeValue}(0));",
            "{Opt}(3, {SizeValue}(0));")));
    }

    [Test]
    public void TestFrameworkCallsAndCollectionInitializer()
    {
        const string Body = "list.Add(1); System.Collections.Generic.List<int> l = new System.Collections.Generic.List<int> { 2, 3 };";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "{list}.{Add}(1);",
            "var h_1: {List}<int32> := new {ListClass}<int32>.{ListConstructor}();",
            "h_1.{Add}(2);",
            "h_1.{Add}(3);",
            "var {l}: {List}<int32> := h_1;")
            .Replace("{Add}", Names.Get(IdentifierKind.Method, "Add(`0)"), StringComparison.Ordinal)
            .Replace("{List}", Names.Get(IdentifierKind.Trait, "T:System.Collections.Generic.List`1"), StringComparison.Ordinal)
            .Replace("{ListClass}", Names.Get(IdentifierKind.Class, "T:System.Collections.Generic.List`1"), StringComparison.Ordinal)
            .Replace("{ListConstructor}", Names.Get(IdentifierKind.Constructor, "M:System.Collections.Generic.List`1.#ctor"), StringComparison.Ordinal)
            .Replace("{l}", Names.Get(IdentifierKind.Variable, $"{RunId}/l"), StringComparison.Ordinal)));
    }

    [Test]
    public void TestTypeParameterReceiver()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public int Get() { ; return 1; }
                    /// <nothrow/>
                    public int Run<T>(T x) where T : Shape => x.Get();
                }
            }
            """;

        string X = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Run``1(``0)/x");
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Get = Names.Get(IdentifierKind.Method, "Get");

        Assert.That(Translate(Source).DafnyFiles[0].Content, Does.Contain($"result := ({X} as {Shape}).{Get}();"));
    }

    [Test]
    public void TestGetOnlyPropertyAssignedAfterFirstPhase()
    {
        const string Source = "namespace My { public class Shape { public int Fixed { get; } /// <nothrow/>\n public int Get() { ; return 1; } public Shape() { Fixed = Get(); } } }";

        Assert.That(Translate(Source).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.ReadonlyFieldAssignment)}: The property Fixed is assigned outside the first phase of a constructor."));
    }

    [Test]
    public void TestIndexerThatIsNotFrameworkFunction()
    {
        const string Source = "namespace My { public interface IBag { int this[int i] { get; } } public class Shape { /// <nothrow/>\n public int Run(IBag bag) => bag[0]; } }";

        Assert.That(Translate(Source).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedElementAccess)}: The element access bag[0] is not supported."));
    }

    [Test]
    public void TestLoopConditionWithCall()
    {
        const string Body = "while (Get() > count) { count++; } for (int k = 0; k < Get(); k++) { }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: int32 := {Get}();",
            "var h_2: int32 := {count};",
            "while (h_1 > h_2)",
            "{",
            "    {count} := {count} + 1;",
            "    h_1 := {Get}();",
            "    h_2 := {count};",
            "}",
            "{",
            "    var {k}: int32 := 0;",
            "    var h_3: int32 := {Get}();",
            "    while ({k} < h_3)",
            "    {",
            "        {k} := {k} + 1;",
            "        h_3 := {Get}();",
            "    }",
            "}")));
    }

    [Test]
    public void TestReferenceArguments()
    {
        const string Body = "bool f = false; int v = 0; bool ok = TryGet(1, out v, ref f); TryGet(2, out int w, ref f); TryGet(3, out _, ref f); Swap(ref v);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {f}: bool := false;",
            "var {v}: int32 := 0;",
            "var h_1: bool, h_2: int32, h_3: bool := {TryGet}(1, {f});",
            "{v} := h_2;",
            "{f} := h_3;",
            "var {ok}: bool := h_1;",
            "var {w}: int32;",
            "var h_4: bool, h_5: int32, h_6: bool := {TryGet}(2, {f});",
            "{w} := h_5;",
            "{f} := h_6;",
            "var _ := h_4;",
            "var h_7: bool, h_8: int32, h_9: bool := {TryGet}(3, {f});",
            "{f} := h_9;",
            "var _ := h_7;",
            "var h_10: Outcome<((), int32)> := {Swap}({v});",
            "if h_10.Thrown?",
            "{",
            "    assert false;",
            "}",
            "{v} := h_10.value.1;")));
    }

    [TestCase("bool f = false; TryGet(1, out count, ref f);", UnsupportedCode.RefArgumentTarget, "The argument count of the parameter value is not a local variable, a ref or out parameter, a declaration or a discard.")]
    [TestCase("int q = 0; Swap2(ref q, ref q);", UnsupportedCode.DuplicateRefArgument, "The variable q is passed more than once as a ref or out argument.")]
    [TestCase("while (Get() > count) { continue; }", UnsupportedCode.ContinueWithHoistedCondition, "A continue statement applies to a loop whose condition contains a hoisted expression.")]
    public void TestUnsupportedCalls(string body, UnsupportedCode code, string detail)
        => Assert.That(TranslateResult(body).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{Get}"] = Names.Get(IdentifierKind.Method, "Get"),
            ["{Paint}"] = Names.Get(IdentifierKind.Method, "Paint"),
            ["{Risky}"] = Names.Get(IdentifierKind.Method, "Risky"),
            ["{Stop}"] = Names.Get(IdentifierKind.Method, "Stop"),
            ["{Next}"] = Names.Get(IdentifierKind.Method, "Next"),
            ["{Id}"] = Names.Get(IdentifierKind.Method, "Id``1(``0)"),
            ["{TryGet}"] = Names.Get(IdentifierKind.Method, "TryGet(System.Int32,System.Int32@,System.Boolean@)"),
            ["{Swap}"] = Names.Get(IdentifierKind.Method, "Swap(System.Int32@)"),
            ["{GetSize}"] = Names.Get(IdentifierKind.Method, "get_Size"),
            ["{SetSize}"] = Names.Get(IdentifierKind.Method, "set_Size(System.Int32)"),
            ["{SetLevel}"] = Names.Get(IdentifierKind.Method, "set_Level(System.Int32)"),
            ["{SetDepth}"] = Names.Get(IdentifierKind.Method, "set_Depth(System.Int32)"),
            ["{Opt}"] = Names.Get(IdentifierKind.Method, "Opt(System.Int32,My.Size)"),
            ["{count}"] = Names.Get(IdentifierKind.Field, "F:My.Shape.count"),
            ["{total}"] = Names.Get(IdentifierKind.Field, "F:My.Tools.total"),
            ["{Tools}"] = Names.Get(IdentifierKind.Trait, "T:My.Tools"),
            ["{State}"] = Names.Get(IdentifierKind.StaticStateFunction, "T:My.Tools"),
            ["{Twice}"] = Names.Get(IdentifierKind.Method, "Twice(System.Int32)"),
            ["{Ext}"] = Names.Get(IdentifierKind.Method, "Ext(My.Shape,System.Int32)"),
            ["{ShapeTrait}"] = Names.Get(IdentifierKind.Trait, "T:My.Shape"),
            ["{ShapeClass}"] = Names.Get(IdentifierKind.Class, "T:My.Shape"),
            ["{ShapeConstructor}"] = Names.Get(IdentifierKind.Constructor, "M:My.Shape.#ctor"),
            ["{Size}"] = Names.Get(IdentifierKind.Datatype, "T:My.Size"),
            ["{SizeValue}"] = Names.Get(IdentifierKind.DatatypeConstructor, "T:My.Size"),
            ["{SizeConstructor}"] = Names.Get(IdentifierKind.Constructor, "M:My.Size.#ctor(System.Int32)"),
            ["{String}"] = Names.Get(IdentifierKind.Trait, TestFramework.StringId),
            ["{Substring}"] = Names.Get(IdentifierKind.Method, "Substring(System.Int32)"),
            ["{GetItem}"] = Names.Get(IdentifierKind.Method, "get_Item(System.Int32)"),
            ["{other}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/other"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
            ["{list}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/list"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "a", "b", "c", "d", "e", "f", "g", "i", "k", "n", "t", "v", "w", "y", "z", "ok", "same" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
    {
        TranslationResult Result = TranslateResult(body);

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static TranslationResult TranslateResult(string body)
        => Translate($$"""
            #nullable enable
            namespace My
            {
                public readonly struct Size { public readonly int W; public Size(int w) { W = w; } }
                public static class Tools
                {
                    public static int total;
                    /// <nothrow/>
                    public static int Level { get; set; }
                    /// <nothrow/>
                    public static int Twice(int x) { ; return x; }
                    /// <nothrow/>
                    public static int Ext(this Shape s, int k) { ; return k; }
                }
                public class Shape
                {
                    protected int count;
                    /// <nothrow/>
                    public int Size { get; set; }

                    /// <nothrow/>
                    public int Get() { ; return 1; }
                    /// <nothrow/>
                    public Shape Next() { ; return this; }
                    /// <nothrow/>
                    public void Paint() { }
                    /// <nothrow/>
                    public T Id<T>(T x) { ; return x; }
                    public virtual int Risky() => 0;
                    public virtual void Stop() { }
                    /// <nothrow/>
                    public bool TryGet(int k, out int value, ref bool flag) { value = k; return flag; }
                    public virtual void Swap(ref int x) { }
                    /// <nothrow/>
                    public void Swap2(ref int a, ref int b) { }
                    /// <nothrow/>
                    public void Many(params int[] values) { }
                    /// <nothrow/>
                    public void Named(int a, int b) { }
                    /// <nothrow/>
                    public void Opt(int a = 1, Size s = default) { }
                    public virtual int Depth { get; set; }

                    /// <nothrow/>
                    public void Run(Shape other, string s, System.Collections.Generic.List<int> list)
                    {
                        {{body}}
                    }
                }
            }
            """, "My.Shape", "My.Tools");

    private static TranslationResult Translate(string source, params IEnumerable<string> typeNames)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        List<string> NameList = [.. typeNames];

        if (NameList.Count == 0)
            NameList.Add("My.Shape");

        ISymbol[] Symbols = [.. NameList.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
    }
}
