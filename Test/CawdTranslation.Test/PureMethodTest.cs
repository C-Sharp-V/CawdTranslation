namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class PureMethodTest
{
    private const string Source = """
        #nullable enable
        namespace My
        {
            public static class Tools
            {
                /// <nothrow/>
                public static int Count(int remaining, int total) => remaining <= 0 ? total : Count(remaining - 1, total + 1);

                /// <nothrow/>
                public static bool IsEven(int n) => n <= 0 || IsOdd(n - 1);

                /// <nothrow/>
                public static bool IsOdd(int n) => n > 0 && IsEven(n - 1);

                /// <nothrow/>
                public static int Twice(int x) => x * 2;
            }

            public class Shape
            {
                private int count;
                private readonly int size;

                /// <nothrow/>
                public int Current() => count;

                /// <nothrow/>
                public int Size() => size;

                /// <precondition condition="Tools.IsEven(n)" cref="System.ArgumentException"/>
                /// <nothrow/>
                public void Run(int n)
                {
                    int a = Current() + Size();
                    System.Func<int, int> f = Tools.Twice;
                    System.Func<int, bool> g = x => Tools.IsOdd(x);
                }
            }
        }
        """;

    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestStaticFunctions()
    {
        string Content = TranslateFile("My.Tools");
        string Tools = Names.Get(IdentifierKind.Trait, "T:My.Tools");
        string Count = Names.Get(IdentifierKind.Method, "Count(System.Int32,System.Int32)");
        string Remaining = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Count(System.Int32,System.Int32)/remaining");
        string Total = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Count(System.Int32,System.Int32)/total");
        string IsEven = Names.Get(IdentifierKind.Method, "IsEven(System.Int32)");
        string IsOdd = Names.Get(IdentifierKind.Method, "IsOdd(System.Int32)");
        string EvenN = Names.Get(IdentifierKind.Parameter, "M:My.Tools.IsEven(System.Int32)/n");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    static function {Count}({Remaining}: int32, {Total}: int32): int32\n    {{\n        (if ({Remaining} <= 0) then {Total} else {Tools}.{Count}(({Remaining} - 1), ({Total} + 1)))\n    }}\n"), "A recursive pure method that reads no mutable state is a static function without reads clause.");
        Assert.That(Content, Does.Contain($"    static function {IsEven}({EvenN}: int32): bool\n    {{\n        (({EvenN} <= 0) || {Tools}.{IsOdd}(({EvenN} - 1)))\n    }}\n"), "Methods that call each other are pure methods.");
        Assert.That(Content, Does.Contain($"    static function {IsOdd}("));
    }

    [Test]
    public void TestInstanceFunctionsAndCalls()
    {
        string Content = TranslateFile("My.Shape");
        string Current = Names.Get(IdentifierKind.Method, "Current");
        string Size = Names.Get(IdentifierKind.Method, "Size");
        string CountField = Names.Get(IdentifierKind.Field, "F:My.Shape.count");
        string SizeField = Names.Get(IdentifierKind.Field, "F:My.Shape.size");
        string Tools = Names.Get(IdentifierKind.Trait, "T:My.Tools");
        string IsEven = Names.Get(IdentifierKind.Method, "IsEven(System.Int32)");
        string IsOdd = Names.Get(IdentifierKind.Method, "IsOdd(System.Int32)");
        string Twice = Names.Get(IdentifierKind.Method, "Twice(System.Int32)");
        string N = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Run(System.Int32)/n");
        string A = Names.Get(IdentifierKind.Variable, "M:My.Shape.Run(System.Int32)/a");
        string X = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Run(System.Int32)/1/x");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    function {Current}(): int32\n        reads *\n    {{\n        {CountField}\n    }}\n"), "A pure method that reads a mutable field has the reads * clause.");
        Assert.That(Content, Does.Contain($"    function {Size}(): int32\n    {{\n        {SizeField}\n    }}\n"), "A pure method that reads only readonly fields is state-free.");
        Assert.That(Content, Does.Contain($"        requires {Tools}.{IsEven}({N})\n        {Frame}\n"), "A condition can call a pure method.");
        Assert.That(Content, Does.Contain($"        var {A}: int32 := ({Current}() + {Size}());\n"), "A call of a pure method is translated in place.");
        Assert.That(Content, Does.Contain($"((i_1: int32) => {Tools}.{Twice}(i_1))"), "The method group of a state-free pure method is the equivalent lambda.");
        Assert.That(Content, Does.Contain($"(({X}: int32) => {Tools}.{IsOdd}({X}))"), "A lambda can call a state-free pure method.");
    }

    [TestCase("public virtual bool Check() => true;", "it is virtual, abstract or an override")]
    [TestCase("public bool Check() => new Shape() != null;", "its expression contains new Shape()")]
    [TestCase("public bool Check() { ; return true; }", "its body is not an expression or a return statement, which only argument guards can precede")]
    [TestCase("/// <unverified>Trusted.</unverified>\npublic bool Check() => true;", "it is generated or unverified")]
    [TestCase("public bool Check() => Inner();\n/// <nothrow/>\npublic bool Inner() { ; return true; }", "its expression contains Inner(), and Inner is not a pure method: its body is not an expression or a return statement, which only argument guards can precede")]
    public void TestNotPureInCondition(string declaration, string reason)
    {
        string Source = $$"""
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    {{declaration}}

                    /// <precondition condition="Check()" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public void Run() { }
                }
            }
            """;

        Assert.That(Translate(Source, "My.Shape").UnsupportedFeature.Message, Is.EqualTo($"CAWD6002: The condition Check() of My.Shape.Run() calls My.Shape.Check(), which is not a pure method: {reason}."));
    }

    [Test]
    public void TestInterfaceImplementation()
    {
        const string Source = """
            namespace My
            {
                public interface IChecked { bool Check(); }

                public class Shape : IChecked
                {
                    /// <nothrow/>
                    public bool Check() => true;

                    /// <precondition condition="Check()" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public void Run() { }
                }
            }
            """;

        Assert.That(Translate(Source, "My.Shape").UnsupportedFeature.Message, Is.EqualTo("CAWD6002: The condition Check() of My.Shape.Run() calls My.Shape.Check(), which is not a pure method: it implements an interface method."));
    }

    [Test]
    public void TestStatefulInLambda()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    private int count;

                    /// <nothrow/>
                    public int Current() => count;

                    /// <nothrow/>
                    public void Run()
                    {
                        System.Func<int, int> f = x => x + Current();
                    }
                }
            }
            """;

        Assert.That(Translate(Source, "My.Shape").UnsupportedFeature.Message, Is.EqualTo("CAWD5021: The lambda x => x + Current() calls My.Shape.Current(), which is not a state-free pure method: it reads mutable state in count."));
    }

    [Test]
    public void TestStatefulContract()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    private int count;

                    /// <nothrow/>
                    public int Current() => count;

                    /// <precondition condition="Current() &gt; 0" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public int Next(int n) => n + 1;

                    /// <postcondition condition="result == n || Current() &gt; 0"/>
                    /// <nothrow/>
                    public int Same(int n) => n;

                    /// <postcondition condition="result == n"/>
                    /// <nothrow/>
                    public int Copy(int n) => n;

                    /// <postcondition condition="result == 0 || Current() &gt; 0"/>
                    public int Zero => 0;
                }
            }
            """;

        string Content = TranslateFile(Source, "My.Shape");
        string Next = Names.Get(IdentifierKind.Method, "Next(System.Int32)");
        string Same = Names.Get(IdentifierKind.Method, "Same(System.Int32)");
        string Copy = Names.Get(IdentifierKind.Method, "Copy(System.Int32)");
        string Zero = Names.Get(IdentifierKind.Method, "get_Zero");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetDeclaration(Content, $"function {Next}("), Does.Contain("reads *"), "A pure method whose precondition reads mutable state has the reads * clause.");
        Assert.That(GetDeclaration(Content, $"function {Same}("), Does.Contain("reads *"), "A pure method whose postcondition reads mutable state has the reads * clause.");
        Assert.That(GetDeclaration(Content, $"function {Copy}("), Does.Not.Contain("reads *"), "The return value of a postcondition reads no mutable state.");
        Assert.That(GetDeclaration(Content, $"function {Zero}("), Does.Contain("reads *"), "A pure getter whose postcondition reads mutable state has the reads * clause.");
    }

    [Test]
    public void TestStatefulContractInLambda()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    private int count;

                    /// <nothrow/>
                    public int Current() => count;

                    /// <precondition condition="Current() &gt; 0" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public int Next(int n) => n + 1;

                    /// <nothrow/>
                    public void Run()
                    {
                        System.Func<int, int> f = x => Next(x);
                    }
                }
            }
            """;

        Assert.That(Translate(Source, "My.Shape").UnsupportedFeature.Message, Is.EqualTo("CAWD5021: The lambda x => Next(x) calls My.Shape.Next(int), which is not a state-free pure method: its contract reads mutable state in Current()."));
    }

    // The declaration of a function, from its header to the start of its body.
    private static string GetDeclaration(string content, string header)
    {
        int Start = content.IndexOf(header, StringComparison.Ordinal);

        Assert.That(Start, Is.Not.Negative, $"No declaration {header}");

        return content[Start..content.IndexOf('{', Start)];
    }

    private static string TranslateFile(string typeName)
        => TranslateFile(Source, typeName);

    private static string TranslateFile(string source, string typeName)
    {
        TranslationResult Result = Translate(source, typeName);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string TypeId = $"T:{typeName}";

        return Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, TypeId)}.dfy").Content;
    }

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }
}
