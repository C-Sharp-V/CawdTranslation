namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ExternalTypeTest
{
    // The contract catalog knows versions 1.0.0.0 and 2.0.0.0 of this assembly, and the types below are those of its version 1.0.0.0.
    private const string FakeAssemblyName = "fake0123456789";
    private const string FakeVersion = "1.0.0.0";

    private const string FakeTypes = """
            public enum Mode { Off, On }

            public interface ITwo { void Second(); }

            public class Target
            {
                public const int Max = 5;
                public int Field;
                public Target(int x) { }
                public void Run() { }
                public int Value { get; set; }
                public static int Make(int x) => x;
                public void Untranslatable(object o) { }
                protected void Hidden() { }
            }

            public class Implementer : Target, ITwo
            {
                public Implementer() : base(0) { }
                public void Second() { }
                public static int Add(int a, int b) => a + b;
                public void Spread(params System.ReadOnlySpan<int> items) { }
            }

            public abstract class Shape { public abstract int Area(); }

            public readonly struct Point
            {
                public Point(int x) { X = x; }
                public int X { get; }
            }

            public struct Mutable
            {
                public int X;
                public static int Make() => 1;
                public int Get() => X;
            }

            public record Info(int A);

            public record Tagged(int A) { public int F; }

            public class Contract
            {
                public Contract(int size) { Size = size; }
                public int Size { get; init; }
                public int Computed => Size + 1;
                public int Counter { get; private set; }
                public static int Limit { get; } = 3;
                public void Bump() => Counter++;
            }

            public static class TargetExtensions
            {
                extension(Target target)
                {
                    public int Twice(int x) => x * 2;
                    public bool IsValid => target.Value > 0;
                    public int Size { get => target.Value; set => target.Value = value; }
                }

                extension(Target)
                {
                    public static Target Create() => new Target(0);
                    public static int Limit => 3;
                }

                extension(Mode mode)
                {
                    public void Untranslatable(object o) { }
                }

                extension<T>(Outer<T> outer)
                {
                    public T Pick<U>(T item, U other) => item;
                }
            }

            public class Outer<T>
            {
                public class Inner
                {
                    public int Size() => 0;
                    public T? First() => default;
                }
            }

            public interface IReader { T? Read<T>(string json); }

            public class Box<T>
            {
                public T? Get() => default;
                public T? Or(T fallback) => fallback;
                public T? Value { get; set; }
                public virtual T? Peek() => default;
                public Box(T? initial) { }
                public Box() { }
            }

            public class StringBox : Box<string> { }

            public interface IRead<T> { string? Read(T key); }

            public class GenericReader<T> : IRead<T>
            {
                public virtual string Read(T key) => string.Empty;
            }

            public class InheritingReader : GenericReader<int> { }

            public class OverridingReader : GenericReader<int>
            {
                public override string Read(int key) => string.Empty;
            }

            public static class Serializer
            {
                public static T? Read<T>(string json) => default;
                public static T? ReadWith<T>(string json, Outer<T> outer) => default;
                public static bool TryRead<T>(string json, T? fallback, out T? value) { value = fallback; return true; }
            }
        """;

    [Test]
    public void TestClass()
    {
        TranslationResult Result = Translate("Target t = new Target(1); t.Run(); t.Value = 2; return t.Value + Target.Make(Target.Max);");
        string Trait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Target");
        string Class = Names.Get(IdentifierKind.Class, "T:Fake0123456789.Target");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:Fake0123456789.Target.#ctor(System.Int32)");
        string X = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Target.#ctor(System.Int32)/x");
        string Run = Names.Get(IdentifierKind.Method, "Run");
        string GetValue = Names.Get(IdentifierKind.Method, "get_Value");
        string SetValue = Names.Get(IdentifierKind.Method, "set_Value(System.Int32)");
        string Make = Names.Get(IdentifierKind.Method, "Make(System.Int32)");
        string Value = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Target.set_Value(System.Int32)/value");
        string MakeX = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Target.Make(System.Int32)/x");
        const string Frame = "        modifies (iset o: object {:nowarn} | true)\n";
        const string Reads = "        reads *\n";
        string Expected = $"trait {Trait} extends object\n{{\n" +
                          $"    static method {Make}({MakeX}: int32) returns (result: int32)\n{Frame}" +
                          $"    method {Run}()\n{Frame}" +
                          $"    function {GetValue}(): int32\n{Reads}" +
                          $"    method {SetValue}({Value}: int32)\n{Frame}" +
                          $"}}\n\nclass {Class} extends {Trait}\n{{\n" +
                          $"    constructor {{:axiom}} {Constructor}({X}: int32)\n{Frame}" +
                          $"    method {{:axiom}} {Run}()\n{Frame}" +
                          $"    function {{:axiom}} {GetValue}(): int32\n{Reads}" +
                          $"    method {{:axiom}} {SetValue}({Value}: int32)\n{Frame}" +
                          "}\n";
        DafnyFile File = Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(File.Content, Is.EqualTo(Expected), "The members that are used are declared.");
        Assert.That(File.TokenMap, Is.Empty, "The declaration of an external type has no counterpart.");
        Assert.That(Result.TrustedAssemblies.Select(p => (p.Name, p.Version, p.ContractVersion)), Is.EqualTo([(FakeAssemblyName, new Version(FakeVersion), new Version(FakeVersion))]));
    }

    [Test]
    public void TestUnusedMembers()
    {
        TranslationResult Result = Translate("Target t = new Target(1); return t.Value;");
        string Content = GetContent(Result, IdentifierKind.Class, "T:Fake0123456789.Target");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Regex(Content, Names.Get(IdentifierKind.Method, "get_Value")), Is.EqualTo(2), "The trait and the class declare the accessor that is read.");
        Assert.That(Content, Does.Contain(Names.Get(IdentifierKind.Constructor, "M:Fake0123456789.Target.#ctor(System.Int32)")));
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.Method, "set_Value(System.Int32)")));
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.Method, "Run")));
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.Method, "Make(System.Int32)")));
    }

    // Dafny checks the method of the class against the contract of the interface, even if no code calls it.
    [Test]
    public void TestImplementedMember()
    {
        TranslationResult Result = Translate("return 0; }\npublic class Own : ITwo { public void Second() { }", nestedTypeName: "Own");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(GetContent(Result, IdentifierKind.Interface, "T:Fake0123456789.ITwo"), Does.Contain($"method {Names.Get(IdentifierKind.Method, "Second")}()"));
    }

    // Unused members bring no type: GenericReader<T> is only the base class, and IRead<T> only its interface.
    [Test]
    public void TestUnusedInheritedMembers()
    {
        TranslationResult Result = Translate("InheritingReader r = new InheritingReader(); return 0;");
        string Read = Names.Get(IdentifierKind.Method, "Read(`0)");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles, Has.Length.EqualTo(4));
        Assert.That(Result.DafnyFiles.Select(p => p.Content), Has.None.Contain(Read));
    }

    [Test]
    public void TestListedType()
    {
        Compilation Application = CreateApplication("return 0;", CreateFake(FakeAssemblyName, FakeVersion));
        INamedTypeSymbol Target = Application.GetTypeByMetadataName("Fake0123456789.Target") ?? throw new AssertionException("No type Target.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application], [Target]);
        string Content = GetContent(Result, IdentifierKind.Class, "T:Fake0123456789.Target");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Names.Get(IdentifierKind.Method, "Run")), "All the members of a listed type are declared.");
        Assert.That(Content, Does.Contain(Names.Get(IdentifierKind.Method, "Make(System.Int32)")));
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.Method, "Untranslatable(System.Object)")), "A member whose declaration cannot be generated is not declared.");
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.Method, "Hidden")), "A protected member is not declared.");
    }

    // The declarations only depend on the code to translate, and the order of the uses doesn't matter.
    [Test]
    public void TestSameDeclarations()
    {
        const string ClassId = "T:Fake0123456789.Target";
        TranslationResult First = Translate("Target t = new Target(1); t.Run(); t.Value = 2; return Target.Make(1);");
        TranslationResult Second = Translate("Target t = new Target(1); t.Run(); t.Value = 2; return Target.Make(1);");
        TranslationResult Reordered = Translate("int n = Target.Make(1); Target t = new Target(1); t.Value = 2; t.Run(); return n;");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Second.DafnyFiles.Select(p => (p.Name, p.Content)), Is.EqualTo(First.DafnyFiles.Select(p => (p.Name, p.Content))));
        Assert.That(GetContent(Reordered, IdentifierKind.Class, ClassId), Is.EqualTo(GetContent(First, IdentifierKind.Class, ClassId)));
    }

    [Test]
    public void TestExternalGetters()
    {
        TranslationResult Result = Translate("Contract k = new Contract(1) { Size = 2 }; System.Func<Contract, int> f = p => p.Size; return k.Size + k.Computed + k.Counter + Contract.Limit + f(k);");
        string Class = Names.Get(IdentifierKind.Class, "T:Fake0123456789.Contract");
        string GetSize = Names.Get(IdentifierKind.Method, "get_Size");
        string GetComputed = Names.Get(IdentifierKind.Method, "get_Computed");
        string GetCounter = Names.Get(IdentifierKind.Method, "get_Counter");
        string GetLimit = Names.Get(IdentifierKind.Method, "get_Limit");
        string Trait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Contract");
        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy").Content;
        string User = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;
        const string Reads = "        reads *\n";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Content, Does.Contain($"    function {GetSize}(): int32\n    method"), "The getter of an init auto-property reads no mutable state.");
        Assert.That(Content, Does.Contain($"    function {{:axiom}} {GetSize}(): int32\n    method"), "The class redeclares the function without reads clause.");
        Assert.That(Content, Does.Contain($"    function {GetComputed}(): int32\n{Reads}"), "A computed property may read mutable state.");
        Assert.That(Content, Does.Contain($"    function {GetCounter}(): int32\n{Reads}"), "A property with a private set accessor looks get-only, and may read mutable state.");
        Assert.That(Content, Does.Contain($"    static function {{:axiom}} {GetLimit}(): int32\n{Reads}"), "A get-only auto-property may read mutable state, and a static getter is a static function.");
        Assert.That(User, Does.Contain($".{GetSize}() + ").And.Contain($".{GetComputed}()").And.Contain($"{Trait}.{GetLimit}()"), "The reads of the properties are calls of functions, translated in place.");
        Assert.That(User, Does.Contain($": {Trait}) => {Names.Get(IdentifierKind.Parameter, "M:App.User.Use/1/p")}.{GetSize}())"), "A lambda reads the property of an init auto-property.");
    }

    [TestCase("p => p.Computed")]
    [TestCase("p => p.Counter")]
    public void TestStatefulExternalGetterInLambda(string lambda)
    {
        TranslationResult Result = Translate($"System.Func<Contract, int> f = {lambda}; return 0;");
        string Read = lambda["p => ".Length..];

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"CAWD5021: The lambda {lambda} contains {Read}, which reads mutable state, has an effect, or is not supported in a lambda."));
    }

    [Test]
    public void TestDerivedClass()
    {
        TranslationResult Result = Translate("Implementer i = new Implementer(); i.Second(); i.Run(); i.Spread(1); ITwo two = i; two.Second(); return Implementer.Add(1, 2);");
        string Trait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Implementer");
        string BaseTrait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Target");
        string Interface = Names.Get(IdentifierKind.Interface, "T:Fake0123456789.ITwo");
        string Class = Names.Get(IdentifierKind.Class, "T:Fake0123456789.Implementer");
        string Run = Names.Get(IdentifierKind.Method, "Run");
        string Second = Names.Get(IdentifierKind.Method, "Second");
        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.StartWith($"trait {Trait} extends object, {BaseTrait}, {Interface}\n"), "The trait extends the traits of the base class and of the interfaces.");
        Assert.That(Content, Does.Contain($"    method {{:axiom}} {Run}()\n"), "The class redeclares the methods of the base class.");
        Assert.That(Regex(Content, $@"method \{{:axiom\}} {Second}\(\)"), Is.EqualTo(1), "A method of the type that implements a method of an interface is redeclared once.");
        Assert.That(Result.DafnyFiles.Select(p => p.Name), Has.Member($"{Interface}.dfy"));
        Assert.That(Content, Does.Contain($"({Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Implementer.Add(System.Int32,System.Int32)/a")}: int32, {Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Implementer.Add(System.Int32,System.Int32)/b")}: int32)"));
        Assert.That(Content, Does.Contain(Names.Get(IdentifierKind.Method, "Spread(System.ReadOnlySpan{System.Int32})")), "A params span parameter is supported.");
    }

    [TestCase("InheritingReader", 1)]
    [TestCase("OverridingReader", 2)]
    public void TestImplementationWithOtherAnnotations(string typeName, int expectedCount)
    {
        TranslationResult Result = Translate($"{typeName} r = new {typeName}(); string? s = r.Read(1); GenericReader<int> g = r; s = g.Read(2); return 0;");
        string Class = Names.Get(IdentifierKind.Class, $"T:Fake0123456789.{typeName}");
        string Generic = Names.Get(IdentifierKind.Class, "T:Fake0123456789.GenericReader`1");
        string Read = Names.Get(IdentifierKind.Method, "Read(`0)");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy").Content;
        string GenericContent = Result.DafnyFiles.Single(p => p.Name == $"{Generic}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Regex(Content, $@"{Read}\("), Is.EqualTo(expectedCount), "The class redeclares the method, and the trait declares its override.");
        Assert.That(Regex(Content, $@"{Read}\(\w+: int32\) returns \(result: {String}\?\)"), Is.EqualTo(expectedCount), "Each declaration has the types of the method of the interface.");
        Assert.That(Regex(GenericContent, $@"{Read}\(\w+: \w+\) returns \(result: {String}\?\)"), Is.EqualTo(2));
    }

    [Test]
    public void TestAbstractClass()
    {
        TranslationResult Result = Translate("return 0;\n}\n/// <nothrow/>\npublic static int Measure(Shape s) { return s.Area();");
        string Class = Names.Get(IdentifierKind.Class, "T:Fake0123456789.Shape");
        string Trait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Shape");
        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy").Content;

        Assert.That(Content, Does.Not.Contain("class ").And.StartWith($"trait {Trait} extends object\n"), "An abstract class has no class.");
    }

    [Test]
    public void TestStructures()
    {
        TranslationResult Result = Translate("Point p = new Point(1); return p.X + Mutable.Make();");
        string Point = Names.Get(IdentifierKind.Datatype, "T:Fake0123456789.Point");
        string PointConstructor = Names.Get(IdentifierKind.DatatypeConstructor, "T:Fake0123456789.Point");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:Fake0123456789.Point.#ctor(System.Int32)");
        string X = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Point.#ctor(System.Int32)/x");
        string GetX = Names.Get(IdentifierKind.Method, "get_X");
        string Mutable = Names.Get(IdentifierKind.Datatype, "T:Fake0123456789.Mutable");
        string Get = Names.Get(IdentifierKind.Method, "Get");
        const string Frame = "        modifies (iset o: object {:nowarn} | true)\n";
        string PointContent = Result.DafnyFiles.Single(p => p.Name == $"{Point}.dfy").Content;
        string MutableContent = Result.DafnyFiles.Single(p => p.Name == $"{Mutable}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(PointContent, Is.EqualTo($"datatype {Point} = {PointConstructor}()\n{{\n    static method {Constructor}({X}: int32) returns (result: {Point})\n{Frame}    function {{:axiom}} {GetX}(): int32\n        reads *\n}}\n"), "A readonly structure is a datatype without fields, whose getters are functions.");
        Assert.That(MutableContent, Does.Not.Contain(Get), "Only the static methods of a structure that is not readonly are declared.");
    }

    [Test]
    public void TestEnum()
    {
        TranslationResult Result = Translate("Mode m = Mode.On; return m == Mode.Off ? 0 : 1;");
        string Mode = Names.Get(IdentifierKind.Enum, "T:Fake0123456789.Mode");

        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{Mode}.dfy").Content, Is.EqualTo($"newtype {Mode} = int32\n"));
    }

    [Test]
    public void TestRecord()
    {
        TranslationResult Result = Translate("Info i = new Info(1); Info j = i with { A = 2 }; return j.A;");
        string Class = Names.Get(IdentifierKind.Class, "T:Fake0123456789.Info");
        string User = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;

        string Info = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Info");
        string Clone = Names.Get(IdentifierKind.Method, "{Clone}$");
        string InitA = Names.Get(IdentifierKind.Method, "set_A(System.Int32)");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy").Content, Does.Contain($"    method {{:axiom}} {Clone}() returns (result: {Info})\n"), "The clone method of an external record is declared.");
        Assert.That(User, Does.Contain($"var h_2: {Info} := h_1.{Clone}();\n        h_2.{InitA}(2);\n"), "A with expression is the clone method, then the init accessor of each member.");
    }

    [Test]
    public void TestNestedInGenericType()
    {
        TranslationResult Result = Translate("Outer<int>.Inner i = new Outer<int>.Inner(); return i.Size();");
        string Trait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Outer`1.Inner");
        string Class = Names.Get(IdentifierKind.Class, "T:Fake0123456789.Outer`1.Inner");
        string T = Names.Get(IdentifierKind.TypeParameter, "T:Fake0123456789.Outer`1/T");
        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Content, Does.StartWith($"trait {Trait}<{T}> extends object\n").And.Contain($"\nclass {Class}<{T}> extends {Trait}<{T}>\n"), "A type nested in a generic type has the type parameters of its containing type.");
    }

    [Test]
    public void TestExtensionMembers()
    {
        TranslationResult Result = Translate("Target t = Target.Create(); t.Size = t.Twice(1); bool v = t.IsValid; return t.Size + Target.Limit;");
        string Extensions = Names.Get(IdentifierKind.Class, "T:Fake0123456789.TargetExtensions");
        string Trait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.TargetExtensions");
        string TargetTrait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Target");
        string Create = Names.Get(IdentifierKind.Method, "Create");
        string Twice = Names.Get(IdentifierKind.Method, "Twice(Fake0123456789.Target,System.Int32)");
        string GetIsValid = Names.Get(IdentifierKind.Method, "get_IsValid(Fake0123456789.Target)");
        string GetSize = Names.Get(IdentifierKind.Method, "get_Size(Fake0123456789.Target)");
        string SetSize = Names.Get(IdentifierKind.Method, "set_Size(Fake0123456789.Target,System.Int32)");
        string GetLimit = Names.Get(IdentifierKind.Method, "get_Limit");
        string Receiver = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.TargetExtensions.Twice(Fake0123456789.Target,System.Int32)/target");
        string X = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.TargetExtensions.Twice(Fake0123456789.Target,System.Int32)/x");
        string T = Names.Get(IdentifierKind.Variable, "M:App.User.Use/t");
        string V = Names.Get(IdentifierKind.Variable, "M:App.User.Use/v");
        string Declaration = Result.DafnyFiles.Single(p => p.Name == $"{Extensions}.dfy").Content;
        string User = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;
        string Expected = $"        var {T}: {TargetTrait} := {Trait}.{Create}();\n" +
                          $"        var h_1: int32 := {Trait}.{Twice}({T}, 1);\n" +
                          $"        {Trait}.{SetSize}({T}, h_1);\n" +
                          $"        var {V}: bool := {Trait}.{GetIsValid}({T});\n" +
                          $"        var h_2: int32 := {Trait}.{GetSize}({T});\n" +
                          $"        var h_3: int32 := {Trait}.{GetLimit}();\n";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(User, Does.Contain(Expected), "A use of an extension member is a call of its implementation method, with the receiver as its first argument.");
        Assert.That(Declaration, Does.StartWith($"trait {Trait} extends object\n").And.Not.Contain("class "), "The static class is declared as a trait.");
        Assert.That(Declaration, Does.Contain($"    static method {Twice}({Receiver}: {TargetTrait}, {X}: int32) returns (result: int32)\n"), "The implementation method of an instance member has the receiver as its first parameter.");
        Assert.That(Declaration, Does.Contain($"    static method {GetLimit}() returns (result: int32)\n"), "The implementation method of a static member has no receiver.");
        Assert.That(Result.TrustedAssemblies.Select(p => p.Name), Is.EqualTo([FakeAssemblyName]));
    }

    [Test]
    public void TestGenericExtensionMember()
    {
        TranslationResult Result = Translate("Outer<int> o = new Outer<int>(); return o.Pick(1, true);");
        string Trait = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.TargetExtensions");
        string Pick = Names.Get(IdentifierKind.Method, "Pick``2(Fake0123456789.Outer{``0},``0,``1)");
        string O = Names.Get(IdentifierKind.Variable, "M:App.User.Use/o");
        string User = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(User, Does.Contain($"{Trait}.{Pick}<int32, bool>({O}, 1, true)"), "The type arguments of the block come before those of the member.");
    }

    [Test]
    public void TestUndeclaredExtensionMember()
    {
        TranslationResult Result = Translate("Mode m = Mode.On; m.Untranslatable(m); return 0;");

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD1002: The extension member Fake0123456789.TargetExtensions.extension(Fake0123456789.Mode).Untranslatable(object) of the external type Fake0123456789.TargetExtensions has an implementation method that is not declared."));
    }

    [TestCase("1.5.0.0", "1.0.0.0")]
    [TestCase("2.5.0.0", "2.0.0.0")]
    public void TestNewerVersion(string version, string expectedContractVersion)
    {
        TranslationResult Result = Translate("Target t = new Target(1); return 0;", version: version);

        Assert.That(Result.TrustedAssemblies.Select(p => (p.Name, p.Version, p.ContractVersion)), Is.EqualTo([(FakeAssemblyName, new Version(version), new Version(expectedContractVersion))]), "The contract version is the highest version that is not greater than the version of the assembly.");
    }

    [Test]
    public void TestNoExternalType()
    {
        TranslationResult Result = Translate("return Target.Max;");

        Assert.That(Result.TrustedAssemblies, Is.Empty, "A constant is not a use of its type.");
    }

    [TestCase("Target t = new Target(1); return 0;", "fake0123456789", "0.5.0.0", "CAWD1002: The type Fake0123456789.Target has no source, and is not declared in the CAWD framework.")]
    [TestCase("Target t = new Target(1); return 0;", "unknown0123456789", "1.0.0.0", "CAWD1002: The type Fake0123456789.Target has no source, and is not declared in the CAWD framework.")]
    [TestCase("Target t = new Target(1); return t.Field;", "fake0123456789", "1.0.0.0", "CAWD1002: The field Fake0123456789.Target.Field has no source, and is not declared in the CAWD framework.")]
    [TestCase("Target t = new Target(1); t.Untranslatable(t); return 0;", "fake0123456789", "1.0.0.0", "CAWD1002: The member Fake0123456789.Target.Untranslatable(object) has no source, and is not declared in the CAWD framework.")]
    [TestCase("Tagged t = new Tagged(1); Tagged u = t with { F = 2 }; return u.A;", "fake0123456789", "1.0.0.0", "CAWD5017: The member F of the with expression t with { F = 2 } is not a property of Fake0123456789.Tagged with a declared accessor.")]
    public void TestUnsupported(string body, string assemblyName, string version, string expected)
        => Assert.That(Translate(body, assemblyName, version).UnsupportedFeature.Message, Is.EqualTo(expected));

    [TestCase("Completed", "Run", true)]
    [TestCase("Completing", "AddException", true)]
    [TestCase("Completing", "RemoveExceptions", false)]
    [TestCase("Completing", "ReplacePreconditions", true)]
    [TestCase("Completing", "RemovePreconditions", true)]
    [TestCase("Completing", "AddPostcondition", true)]
    [TestCase("Completed", "get_Value", true)]
    [TestCase("Completed", "set_Value", false)]
    [TestCase("Completing", "get_Value", true)]
    [TestCase("Completing", "set_Value", true)]
    public void TestInheritedContracts(string typeName, string methodName, bool expected)
    {
        Compilation Fake = Sample.CreateCompilation(FakeAssemblyName, $$"""
            [assembly: System.Reflection.AssemblyVersion("{{FakeVersion}}")]
            namespace Fake0123456789
            {
                public class Completed
                {
                    public int Run(string value) => 0;
                    public int Value { get; set; }
                }

                public class Completing
                {
                    public int AddException(string value) => 0;
                    public int RemoveExceptions(string value) => 0;
                    public int ReplacePreconditions(string value) => 0;
                    public int RemovePreconditions(string value) => 0;
                    public int AddPostcondition(string value) => 0;
                    public int Value { get; set; }
                }
            }
            """);
        Compilation Application = CreateApplication("return 0;", Fake);
        INamedTypeSymbol Type = Application.GetTypeByMetadataName($"Fake0123456789.{typeName}") ?? throw new AssertionException($"No type {typeName}.");
        IMethodSymbol Method = Type.GetMembers(methodName).OfType<IMethodSymbol>().Single();
        using TranslationSession Session = new(new TranslatorOptions(), TestFramework.CreateDescription(), [Application]);

        Assert.That(Session.Catalog.FrameworkMethodCanThrow(Method), Is.EqualTo(expected));
    }

    [Test]
    public void TestDerivedFromExternal()
    {
        TranslationResult Result = Translate("Mine m = new Mine(); return 0; }\n}\npublic class Mine : Target\n{\npublic Mine() : base(0) { }\npublic void Nothing() {");

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD1011: The base class Fake0123456789.Target of App.Mine is an external type, which is not derivable."));
    }

    [Test]
    public void TestUnresolvedBaseClass()
    {
        Compilation Unknown = Sample.CreateCompilation("unknown0123456789", "namespace Other { public class Base { } public interface IOther { } }");
        Compilation Fake = Sample.CreateCompilation(FakeAssemblyName, $$"""
            [assembly: System.Reflection.AssemblyVersion("{{FakeVersion}}")]
            namespace Fake0123456789
            {
                public class Derived : Other.Base { }
                public class Implementing : Other.IOther { }
            }
            """).AddReferences(Sample.CreateImageReference(Unknown));
        Compilation Application = CreateApplication("Implementing i = new Implementing(); Derived d = new Derived(); return 0;", Fake);
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application], [GetUser(Application)]);
        string Implementing = Names.Get(IdentifierKind.Class, "T:Fake0123456789.Implementing");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{Implementing}.dfy").Content, Does.StartWith($"trait {Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Implementing")} extends object\n"), "An interface that is not resolved is left out.");
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD1002: The base class Other.Base of the external type Fake0123456789.Derived has no source, and is not declared in the CAWD framework."));
    }

    // Implementer is declared in the framework without its base class Target, which is an external type.
    [TestCase("i.Run();", "CAWD1002: The member Fake0123456789.Target.Run() of the external type Fake0123456789.Target is used through Fake0123456789.Implementer, which doesn't derive from it in the CAWD framework.")]
    [TestCase("i.Value = 1;", "CAWD1002: The member Fake0123456789.Target.Value.set of the external type Fake0123456789.Target is used through Fake0123456789.Implementer, which doesn't derive from it in the CAWD framework.")]
    [TestCase("int v = i.Value;", "CAWD1002: The member Fake0123456789.Target.Value.get of the external type Fake0123456789.Target is used through Fake0123456789.Implementer, which doesn't derive from it in the CAWD framework.")]
    public void TestMemberOfUndeclaredBase(string statement, string expected)
    {
        TranslationResult Result = Translate($"return 0; }}\npublic static void Call(Implementer i, Target t) {{ t.Run(); t.Value = 1; {statement}", framework: CreateImplementerFramework());

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.EqualTo([expected]), "The calls through Target are translated.");
    }

    // Implementer is declared in the framework without its base class Target, which is an external type: Dafny doesn't convert one to the other.
    [TestCase("Target u = i;", "The value i")]
    [TestCase("Target? u = i as Target;", "The as operator in i as Target")]
    [TestCase("Implementer? j = t as Implementer;", "The as operator in t as Implementer")]
    [TestCase("bool b = i is Target;", "The type pattern Fake0123456789.Target")]
    [TestCase("bool b = t is Implementer;", "The type pattern Fake0123456789.Implementer")]
    [TestCase("foreach (Target u in items) u.Run();", "The iteration variable")]
    [TestCase("Target[] all = [.. items];", "The spread element .. items")]
    public void TestConversionToUndeclaredBase(string statement, string subject)
    {
        TranslationResult Result = Translate($"return 0; }}\npublic static void Call(Implementer i, Target t, Implementer[] items) {{ {statement}", framework: CreateImplementerFramework());

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.EqualTo([$"CAWD1002: {subject} relies on the conversion of Fake0123456789.Implementer to Fake0123456789.Target, which Fake0123456789.Implementer doesn't derive from in the CAWD framework."]));
    }

    [Test]
    public void TestConversionToExternalBase()
    {
        TranslationResult Result = Translate("Implementer i = new Implementer(); Target t = i; t.Run(); Target? u = t as Implementer; bool b = t is Implementer; Implementer[] items = [i]; Target[] all = [.. items]; foreach (Target v in items) v.Run(); return 0;");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty, "An external type converts to its external base.");
    }

    [Test]
    public void TestNullableTypeParameter()
    {
        TranslationResult Result = Translate("""string? s = Serializer.Read<string>("a"); ITwo? t = Serializer.Read<ITwo>("b"); Target? u = Serializer.ReadWith<Target>("c", new Outer<Target>()); bool ok = Serializer.TryRead<string>("e", null, out string? v); return Serializer.Read<int>("d");""");
        string Read = Names.Get(IdentifierKind.Method, "Read``1(System.String)");
        string ReadWith = Names.Get(IdentifierKind.Method, "ReadWith``1(System.String,Fake0123456789.Outer{``0})");
        string TryRead = Names.Get(IdentifierKind.Method, "TryRead``1(System.String,``0,``0@)");
        string T = Names.Get(IdentifierKind.TypeParameter, "Read``1(System.String)/T");
        string NullableT = Names.Get(IdentifierKind.TypeParameter, "Read``1(System.String)/T?");
        string TryT = Names.Get(IdentifierKind.TypeParameter, "TryRead``1(System.String,``0,``0@)/T");
        string NullableTryT = Names.Get(IdentifierKind.TypeParameter, "TryRead``1(System.String,``0,``0@)/T?");
        string WithT = Names.Get(IdentifierKind.TypeParameter, "ReadWith``1(System.String,Fake0123456789.Outer{``0})/T");
        string NullableWithT = Names.Get(IdentifierKind.TypeParameter, "ReadWith``1(System.String,Fake0123456789.Outer{``0})/T?");
        string Outer = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Outer`1");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Two = Names.Get(IdentifierKind.Interface, "T:Fake0123456789.ITwo");
        string Target = Names.Get(IdentifierKind.Trait, "T:Fake0123456789.Target");
        string Declarations = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:Fake0123456789.Serializer")}.dfy").Content;
        string Content = Result.DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Declarations, Does.Contain($"static method {Read}<{T}, {NullableT}>("));
        Assert.That(Declarations, Does.Contain($") returns (result: {NullableT})"));
        Assert.That(Declarations, Does.Contain($"static method {ReadWith}<{WithT}, {NullableWithT}>("));
        Assert.That(Declarations, Does.Contain($": {Outer}<{WithT}>) returns (result: {NullableWithT})"), "T without annotation is the type parameter itself.");
        Assert.That(Declarations, Does.Contain($"static method {TryRead}<{TryT}, {NullableTryT}>("));
        Assert.That(Declarations, Does.Contain($": {NullableTryT}) returns (result: bool, "));
        Assert.That(Content, Does.Contain($".{Read}<{String}, {String}?>("), "A class type argument has a nullable form with ?.");
        Assert.That(Content, Does.Contain($".{Read}<{Two}, {Two}?>("), "So does an interface.");
        Assert.That(Content, Does.Contain($".{ReadWith}<{Target}, {Target}?>("));
        Assert.That(Content, Does.Contain($".{TryRead}<{String}, {String}?>("));
        Assert.That(Content, Does.Contain($".{Read}<int32, int32>("), "The nullable form of a value type is the value type.");
    }

    [Test]
    public void TestNullableTypeParameterOfType()
    {
        TranslationResult Result = Translate("""Box<string> b = new Box<string>(); string? s = b.Get(); b.Value = s; string? v = b.Value; Box<int> n = new Box<int>(); StringBox sb = new StringBox(); string? t = sb.Or("x"); string? f = new Outer<string>.Inner().First(); return n.Get();""");
        string Get = Names.Get(IdentifierKind.Method, "Get");
        string Or = Names.Get(IdentifierKind.Method, "Or(`0)");
        string OrForm = Names.Get(IdentifierKind.TypeParameter, "Or(`0)/T:Fake0123456789.Box`1/T?");
        string Fallback = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Box`1.Or(`0)/fallback");
        string First = Names.Get(IdentifierKind.Method, "First");
        string FirstForm = Names.Get(IdentifierKind.TypeParameter, "First/T:Fake0123456789.Outer`1/T?");
        string GetValue = Names.Get(IdentifierKind.Method, "get_Value");
        string SetValue = Names.Get(IdentifierKind.Method, "set_Value(`0)");
        string GetForm = Names.Get(IdentifierKind.TypeParameter, "Get/T:Fake0123456789.Box`1/T?");
        string GetValueForm = Names.Get(IdentifierKind.TypeParameter, "get_Value/T:Fake0123456789.Box`1/T?");
        string SetValueForm = Names.Get(IdentifierKind.TypeParameter, "set_Value(`0)/T:Fake0123456789.Box`1/T?");
        string Value = Names.Get(IdentifierKind.Parameter, "M:Fake0123456789.Box`1.set_Value(`0)/value");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Box = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:Fake0123456789.Box`1")}.dfy").Content;
        string StringBox = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:Fake0123456789.StringBox")}.dfy").Content;
        string Content = Result.DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Box, Does.Contain($"method {Get}<{GetForm}>() returns (result: {GetForm})"), "A method without type parameters gets the nullable form of the type parameter of its type.");
        Assert.That(Box, Does.Contain($"method {GetValue}<{GetValueForm}>() returns (result: {GetValueForm})"));
        Assert.That(Box, Does.Contain($"method {SetValue}<{SetValueForm}>({Value}: {SetValueForm})"));
        Assert.That(StringBox, Does.Contain($"method {{:axiom}} {Get}<{GetForm}>() returns (result: {GetForm})"), "The redeclaration keeps the nullable form when the type argument is not a type parameter.");
        Assert.That(StringBox, Does.Contain($"method {{:axiom}} {Or}<{OrForm}>({Fallback}: {String}) returns (result: {OrForm})"), "T without annotation is its type argument.");
        Assert.That(Content, Does.Contain($".{Or}<{String}?>("));
        Assert.That(Content, Does.Contain($".{First}<{String}?>()"), "The type argument of a type parameter of a containing type comes from the receiver's containing type.");
        Assert.That(Content, Does.Contain($".{Get}<{String}?>()"));
        Assert.That(Content, Does.Contain($".{SetValue}<{String}?>("), "The assignment of a property gives the type argument of the nullable form.");
        Assert.That(Content, Does.Contain($".{GetValue}<{String}?>()"));
        Assert.That(Content, Does.Contain($".{Get}<int32>()"), "The nullable form of a value type is the value type.");
    }

    [TestCase("return 0; }\npublic static int Pick<U>(string json) { U? u = Serializer.Read<U>(json); return 0;", "CAWD3005: The type argument U of Fake0123456789.Serializer.Read<U>(string) is a type parameter, which has no nullable form.", null)]
    [TestCase("return 0; }\npublic sealed class Reader : IReader { public T? Read<T>(string json) => default;", "CAWD3005: The method App.User.Reader.Read<T>(string) overrides or implements Fake0123456789.IReader.Read<T>(string), whose signature uses a nullable type parameter.", "Reader")]
    [TestCase("Box<string> b = new Box<string>(); string? s = b.Peek(); return 0;", "CAWD1002: The member Fake0123456789.Box<string>.Peek() has no source, and is not declared in the CAWD framework.", null)]
    [TestCase("Box<string> b = new Box<string>(null); return 0;", "CAWD1002: The constructor Fake0123456789.Box<string>.Box(string?) has no source, and is not declared in the CAWD framework.", null)]
    [TestCase("return 0; }\npublic static int Open<U>(Box<U> box) { U? u = box.Get(); return 0;", "CAWD3005: The type argument U of Fake0123456789.Box<U>.Get() is a type parameter, which has no nullable form.", null)]
    public void TestNullableTypeParameterUnsupported(string body, string expected, string? nestedTypeName)
        => Assert.That(Translate(body, nestedTypeName: nestedTypeName).UnsupportedFeatures.Select(p => p.Message), Does.Contain(expected));

    // The init accessor of an external type is called after the creation, since the type has no initializer constructor.
    [Test]
    public void TestInitMemberOfExternalType()
    {
        TranslationResult Result = Translate("Contract c = new Contract(1) { Size = 2 }; return c.Size;");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        string Constructor = Names.Get(IdentifierKind.Constructor, "M:Fake0123456789.Contract.#ctor(System.Int32)");
        string SetSize = Names.Get(IdentifierKind.Method, "set_Size(System.Int32)");
        string User = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(User, Does.Contain($".{Constructor}(1);\n"));
        Assert.That(User, Does.Contain($".{SetSize}(2);\n"));
    }

    [Test]
    public void TestInstanceMemberOfExternalMutableStructure()
        => Assert.That(Translate("return new Mutable().Get();").UnsupportedFeatures.Select(p => p.Message), Is.EqualTo([$"{Unsupported.GetIdentifier(UnsupportedCode.MutableStructure)}: The structure Fake0123456789.Mutable is not readonly."]));

    private static FrameworkDescription CreateImplementerFramework()
    {
        FrameworkManifest Manifest = TestFramework.CreateManifest();
        ManifestType Implementer = new("T:Fake0123456789.Implementer", FakeAssemblyName, TestFramework.ObjectReference, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false);

        return new(Manifest with { Types = Manifest.Types.Add(Implementer) });
    }

    private static TranslationResult Translate(string body, string assemblyName = FakeAssemblyName, string version = FakeVersion, FrameworkDescription? framework = null, string? nestedTypeName = null)
    {
        Compilation Application = CreateApplication(body, CreateFake(assemblyName, version));

        INamedTypeSymbol User = GetUser(Application);
        INamedTypeSymbol[] TypeList = nestedTypeName is null ? [User] : [User, User.GetTypeMembers(nestedTypeName).Single()];

        return new Translator(new TranslatorOptions(), framework ?? TestFramework.CreateDescription()).Translate([Application], TypeList);
    }

    private static string GetContent(TranslationResult result, IdentifierKind kind, string typeId)
        => result.DafnyFiles.Single(p => p.Name == $"{Names.Get(kind, typeId)}.dfy").Content;

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateFake(string assemblyName, string version)
        => Sample.CreateCompilation(assemblyName, $$"""
            #nullable enable
            [assembly: System.Reflection.AssemblyVersion("{{version}}")]
            namespace Fake0123456789
            {
                {{FakeTypes}}
            }
            """);

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateApplication(string body, Compilation referenced)
        => Sample.CreateCompilation("Sample.Application", $$"""
            #nullable enable
            using Fake0123456789;
            namespace App
            {
                public static class User
                {
                    /// <nothrow/>
                    public static int Use() { {{body}} }
                }
            }
            """).AddReferences(Sample.CreateImageReference(referenced));

    private static INamedTypeSymbol GetUser(Compilation application)
        => application.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

    private static int Regex(string content, string pattern)
        => System.Text.RegularExpressions.Regex.Count(content, pattern);
}
