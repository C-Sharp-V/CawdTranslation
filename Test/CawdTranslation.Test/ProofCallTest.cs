namespace CSharpV.Cawd.Translation.Test;

using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// Tests which calls the contract helpers Succeeds and IsSafeCall can name.
[TestFixture]
internal class ProofCallTest
{
    // The method Check reads or calls something whose result can depend on more than the text.
    [TestCase("static int State; static int Reset() { State = 1; return 1; } static bool Check(string text) { int n = State; return n > 0; }", "State is changed in line 8")]
    [TestCase("static readonly int[] Table = [1]; static bool Check(string text) { int n = Table.Length; return n > 0; }", "Table can change")]
    [TestCase("static int State { get; set; } static int Reset() { State = 1; return 1; } static bool Check(string text) { int n = State; return n > 0; }", "State is changed in line 8")]
    [TestCase("static int State; static int Read() { State = 1; return 1; } static bool Check(string text) { int n = Read(); return n > 0; }", "State is changed in line 8")]
    [TestCase("class Item { public virtual int Read() { int n = 1; return n; } } static bool Check(string text) { Item i = new(); int n = i.Read(); return n > 0; }", "Read can be overridden")]
    [TestCase("static int State; class Item { public int N { get { return 1; } set { State = value; } } } static bool Check(string text) { Item i = new(); i.N = 2; return true; }", "State is changed in line 8")]
    [TestCase("static int State; static int Reset() { State = 1; return 1; } class Item { public int N = State; } static bool Check(string text) { Item i = new(); return i.N > 0; }", "State is changed in line 8")]
    [TestCase("static int State; static int Reset() { State = 1; return 1; } class Base { public int N; public Base() { N = State; } } class Item : Base { } static bool Check(string text) { Item i = new(); return i.N > 0; }", "State is changed in line 8")]
    [TestCase("static int State; static int Reset() { State = 1; return 1; } class Item { public static bool operator !(Item i) { int n = State; return n > 0; } } static bool Check(string text) { Item i = new(); return !i; }", "State is changed in line 8")]
    [TestCase("static int State; static int Reset() { State = 1; return 1; } sealed class Item { public override int GetHashCode() { int n = State; return n; } } static bool Check(string text) { Item i = new(); return i is not null; }", "State is changed in line 8")]
    [TestCase("static int State; static int Reset() { State = 1; return 1; } static int Read() { int n = State; return n; } static bool Check(string text) { Func<int> f = Read; return f() > 0; }", "State is changed in line 8")]
    [TestCase("class Items { public IEnumerator<int> GetEnumerator() => new List<int>().GetEnumerator(); } static bool Check(string text) { Items l = new(); foreach (int i in l) { return true; } return false; }", "l is not a collection of .NET")]
    [TestCase("static bool Check(string text) { object o = new(); lock (o) { return true; } }", "it contains lock")]
    [TestCase("static bool Check(string text) { using System.IO.StringReader r = new(text); return true; }", "it contains using")]
    [TestCase("static bool Check(string text) { int n = text.GetHashCode(); return n > 0; }", "the result of string.GetHashCode() is not known to depend only on its arguments")]
    [TestCase("static bool Check(string text) { DateTime d = DateTime.Now; return d.Year > 0; }", "the result of System.DateTime.Now.get is not known to depend only on its arguments")]
    [TestCase("static bool Check(string text) { ArgumentNullException.ThrowIfNull(DateTime.Now.ToString()); return true; }", "the result of System.DateTime.Now.get is not known to depend only on its arguments")]
    [TestCase("static bool Check(string text) { object o = System.Globalization.CultureInfo.CurrentCulture; return o is not null; }", "the result of System.Globalization.CultureInfo.CurrentCulture.get is not known to depend only on its arguments")]
    public void TestDependsOnState(string members, string reason)
        => Assert.That(Translate(members, "Proof.Succeeds(Check(text))"), Does.Contain($"CAWD6017: The call Check(text) is not supported in the contract helper Succeeds: {reason}."));

    [TestCase("Proof.Succeeds(CheckAll([text]))", "CheckAll([text])", "Succeeds: the argument [text] is not a value that cannot change")]
    [TestCase("Proof.Succeeds(CheckAny<string>(text))", "CheckAny<string>(text)", "Succeeds: CheckAny is generic")]
    [TestCase("Proof.Succeeds(Shared.Check(text))", "Shared.Check(text)", "Succeeds: Check is not a static method")]
    [TestCase("Proof.IsSafeCall(CheckAll([text]))", "CheckAll([text])", "IsSafeCall: the argument [text] is not a value that cannot change")]
    [TestCase("Proof.IsSafeCall(CheckState(text))", "CheckState(text)", "IsSafeCall: State is changed in line 8")]
    [TestCase("Proof.Succeeds(System.IO.File.Exists(text))", "System.IO.File.Exists(text)", "Succeeds: the result of System.IO.File.Exists(string?) is not known to depend only on its arguments")]
    [TestCase("Proof.Succeeds(int.TryParse(text, System.Globalization.NumberStyles.None, null, out _))", "int.TryParse(text, System.Globalization.NumberStyles.None, null, out _)", "Succeeds: the argument null is not a value that cannot change")]
    public void TestUnsupportedCall(string condition, string call, string reason)
    {
        const string Members = "static int State; static int Reset() { State = 1; return 1; } static bool CheckState(string t) { int n = State; return n > 0; } static bool CheckAll(ReadOnlySpan<string> t) { int n = t.Length; return n > 0; } static bool CheckAny<T>(T t) { bool b = true; return b; } static readonly Item Shared = new(); class Item { public bool Check(string t) { bool b = true; return b; } }";

        string[] Messages = Translate(Members, condition);

        Assert.That(Messages, Is.EqualTo([$"CAWD6017: The call {call} is not supported in the contract helper {reason}."]));
    }

    [Test]
    public void TestNoCall()
        => Assert.That(Translate(string.Empty, "Proof.IsSafeCall(text.Length)"), Is.EqualTo(["CAWD6017: The argument of Proof.IsSafeCall(text.Length) is not a call or a creation."]));

    // The objects that the method creates belong to it, and its result depends only on the text.
    [TestCase("static bool Check(string text) { System.Text.StringBuilder b = new(); return b.Length == text.Length; }")]
    [TestCase("static readonly int Limit = 3; const int Other = 2; static bool Check(string text) { int n = Limit + Other; return text.Length > n; }")]
    [TestCase("static int Limit { get; } = 3; static bool Check(string text) { int n = Limit; return text.Length > n; }")]
    [TestCase("class Item { public int N { get; set; } = 1; } static bool Check(string text) { Item i = new(); i.N = 2; List<Item> l = new(); l.Add(i); return l.Count == i.N; }")]
    [TestCase("static bool Check(string text) { int n = text.Length; return n > 3 || Check(text + \"a\"); }")]
    [TestCase("static bool Check(string text) { int n = Read(); return n > 3; int Read() { int m = text.Length; return m; } }")]
    [TestCase("static bool Check(string text) { ArgumentNullException.ThrowIfNull(text); ArgumentOutOfRangeException.ThrowIfNegative(text.Length); return text.Length > 3; }")]
    [TestCase("static bool Check(string text) { string s = string.Empty; return text.Length > s.Length; }")]
    [TestCase("static bool Check(string text) { string s = text[..^1]; return s.Length > 0 && text[^1] == 'a' && text[1..] == s; }")]
    [TestCase("static bool Check(string text) { bool b = int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n); return b && n > 0; }")]
    public void TestSupported(string members)
        => Assert.That(Translate(members, "Proof.Succeeds(Check(text))"), Has.None.StartsWith("CAWD60"));

    // A package can declare the types of the positions, whose constructors throw with a static method of their own.
    [Test]
    public void TestDeclaredPositions()
    {
        const string Positions = """
            namespace System;

            internal readonly struct Index
            {
                internal static int Created;
                private readonly int Value;
                public Index(int value, bool fromEnd = false) { Created++; Value = fromEnd ? ~value : value; }
                public int GetOffset(int length) { int n = Value < 0 ? Value + length + 1 : Value; return n; }
                public static implicit operator Index(int value) => new(value);
            }
            """;

        Assert.That(Translate("static bool Check(string text) { char c = text[^1]; return c == 'a'; }", "Proof.Succeeds(Check(text))", Positions), Has.None.StartsWith("CAWD60"));
    }

    // The value can change, by any kind of write, or from another assembly.
    [TestCase("internal static int State;", "State = 1;", "is changed in line 22")]
    [TestCase("internal static int State { get; set; }", "User.State = 1;", "is changed in line 22")]
    [TestCase("internal static int State;", "(State) += 1;", "is changed in line 22")]
    [TestCase("internal static string? State;", "State ??= string.Empty;", "is changed in line 22")]
    [TestCase("internal static int State;", "State++;", "is changed in line 22")]
    [TestCase("internal static int State;", "--State;", "is changed in line 22")]
    [TestCase("internal static int State;", "(State, int n) = (1, 2);", "is changed in line 22")]
    [TestCase("internal static int State;", "((int n, State), int m) = ((1, 2), 3);", "is changed in line 22")]
    [TestCase("internal static int State;", "int.TryParse(string.Empty, out State);", "is changed in line 22")]
    [TestCase("internal static int State;", "System.Threading.Interlocked.Increment(ref State);", "is changed in line 22")]
    [TestCase("internal static int State;", "ref int r = ref State;", "is changed in line 22")]
    [TestCase("internal static int State;", "unsafe { fixed (int* p = &State) { } }", "is changed in line 22")]
    [TestCase("internal static int State;", "TypedReference r = __makeref(State);", "is changed in line 22")]
    [TestCase("internal static int State;", "State.Increment();", "is changed in line 22")]
    [TestCase("internal static int State;", "State.Decrement();", "is changed in line 22")]
    [TestCase("internal static int State; static User() { Action a = () => State = 1; }", "", "is changed in line 9")]
    [TestCase("internal static int State; static User() { Set(); void Set() { State = 1; } }", "", "is changed in line 9")]
    [TestCase("public static int State;", "", "can be changed by another assembly")]
    [TestCase("public static int State { get; set; }", "", "can be changed by another assembly")]
    [TestCase("[ThreadStatic] internal static int State;", "", "has a different value for each thread")]
    [TestCase("[ThreadStatic] internal static readonly int State = 1;", "", "has a different value for each thread")]
    [TestCase("[field: ThreadStatic] internal static int State { get; } = 1;", "", "has a different value for each thread")]
    public void TestAssignedState(string declaration, string statement, string reason)
        => Assert.That(TranslateState(declaration, statement, string.Empty), Does.Contain($"CAWD6017: The call Check(text) is not supported in the contract helper Succeeds: State {reason}."));

    // The code reads the value, or assigns something else.
    [TestCase("internal static int State;", "")]
    [TestCase("public static int State { get; internal set; } = 64;", "")]
    [TestCase("public static int State { get; private set; } = 64;", "")]
    [TestCase("internal static int State; static User() { State = 1; }", "")]
    [TestCase("internal static int State;", "int n = State; n = State; n = -State; n += State + 1;")]
    [TestCase("internal static int State;", "(int n, int m) = (State, State); string s = State.ToString();")]
    [TestCase("internal static int State;", "int n = Math.Max(State, 1); n = State.Twice();")]
    [TestCase("internal static int State;", "foreach ((int n, int m) in new List<(int, int)> { (State, 1) }) { }")]
    [TestCase("internal static string? State;", "int n = State!.Length;")]
    [TestCase("internal static int State;", "int State = 1; State = 2;")]
    [TestCase("internal static int State;", "Holder h = new() { State = 1 }; h.State = 2;")]
    public void TestUnassignedState(string declaration, string statement)
        => Assert.That(TranslateState(declaration, statement, string.Empty), Is.Empty);

    [TestCase("App.Test", ExpectedResult = true)]
    [TestCase("App.Extensions", ExpectedResult = false)]
    public bool TestFriendAssembly(string friendName)
        => TranslateState("internal static int State;", string.Empty, $"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{friendName}\")]").Length == 0;

    // The name of the file is in the message when it is known.
    [Test]
    public void TestAssignedInOtherFile()
    {
        CSharpCompilation Compilation = CreateStateCompilation("internal static int State;", string.Empty, string.Empty);
        SyntaxTree Other = CSharpSyntaxTree.ParseText("namespace App; public static class Other { public static void Set() => User.State = 1; }", path: "C:\\Sources\\Other.cs");

        Assert.That(TranslateUser(Compilation.AddSyntaxTrees(Other)), Is.EqualTo(["CAWD6017: The call Check(text) is not supported in the contract helper Succeeds: State is changed in line 1 of Other.cs."]));
    }

    private static string[] Translate(string members, string condition, string otherSource = "")
    {
        string Source = $$"""
            namespace App;

            using System;
            using System.Collections.Generic;

            public static class User
            {
                {{members}}

                /// <precondition condition="{{condition.Replace("<", "&lt;", System.StringComparison.Ordinal)}}" cref="ArgumentException"/>
                private static int Use(string text) => text.Length;
            }
            """;

        return TranslateUser(Sample.CreateNetCompilation(Source).AddSyntaxTrees(CSharpSyntaxTree.ParseText(otherSource)));
    }

    private static string[] TranslateState(string declaration, string statement, string attribute)
        => TranslateUser(CreateStateCompilation(declaration, statement, attribute));

    // The statement is in a class that is not translated.
    private static CSharpCompilation CreateStateCompilation(string declaration, string statement, string attribute)
        => Sample.CreateNetCompilation($$"""
            {{attribute}}
            namespace App;

            using System;
            using System.Collections.Generic;

            public static class User
            {
                {{declaration}}

                private static bool Check(string text) { bool b = State == default; return b || text.Length > 0; }

                /// <precondition condition="Proof.Succeeds(Check(text))" cref="ArgumentException"/>
                private static int Use(string text) => text.Length;

                internal static class Writer
                {
                    public static void Write()
                    {
                        // The line of the statement is in the messages.

                        {{statement}}
                    }
                }
            }

            public class Holder
            {
                public int State { get; set; }
            }

            public static class Extensions
            {
                public static void Increment(this ref int n) => n++;

                public static int Twice(this int n) => n * 2;

                extension(ref int n)
                {
                    public void Decrement() => n--;
                }
            }
            """).WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

    private static string[] TranslateUser(Compilation compilation)
    {
        INamedTypeSymbol User = compilation.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

        Assert.That(compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return [.. new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([compilation], [User]).UnsupportedFeatures.Select(p => p.Message)];
    }
}
