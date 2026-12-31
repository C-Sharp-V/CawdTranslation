namespace CSharpV.Cawd.Translation.Test;

using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

// Tests which calls the contract helpers Succeeds and IsSafeCall can name.
[TestFixture]
internal class ProofCallTest
{
    // The method Check reads or calls something whose result can depend on more than the text.
    [TestCase("static int State; static bool Check(string text) { int n = State; return n > 0; }", "State can change")]
    [TestCase("static readonly int[] Table = [1]; static bool Check(string text) { int n = Table.Length; return n > 0; }", "Table can change")]
    [TestCase("static int State { get; set; } static bool Check(string text) { int n = State; return n > 0; }", "get_State has no body, or is the accessor of a static property that can change")]
    [TestCase("static int State; static int Read() { State = 1; return 1; } static bool Check(string text) { int n = Read(); return n > 0; }", "State can change")]
    [TestCase("class Item { public virtual int Read() { int n = 1; return n; } } static bool Check(string text) { Item i = new(); int n = i.Read(); return n > 0; }", "Read can be overridden")]
    [TestCase("static int State; class Item { public int N { get { return 1; } set { State = value; } } } static bool Check(string text) { Item i = new(); i.N = 2; return true; }", "State can change")]
    [TestCase("static int State; class Item { public int N = State; } static bool Check(string text) { Item i = new(); return i.N > 0; }", "State can change")]
    [TestCase("static int State; class Base { public int N; public Base() { N = State; } } class Item : Base { } static bool Check(string text) { Item i = new(); return i.N > 0; }", "State can change")]
    [TestCase("static int State; class Item { public static bool operator !(Item i) { int n = State; return n > 0; } } static bool Check(string text) { Item i = new(); return !i; }", "State can change")]
    [TestCase("static int State; sealed class Item { public override int GetHashCode() { int n = State; return n; } } static bool Check(string text) { Item i = new(); return i is not null; }", "State can change")]
    [TestCase("static int State; static int Read() { int n = State; return n; } static bool Check(string text) { Func<int> f = Read; return f() > 0; }", "State can change")]
    [TestCase("class Items { public IEnumerator<int> GetEnumerator() => new List<int>().GetEnumerator(); } static bool Check(string text) { Items l = new(); foreach (int i in l) { return true; } return false; }", "l is not a collection of .NET")]
    [TestCase("static bool Check(string text) { object o = new(); lock (o) { return true; } }", "it contains lock")]
    [TestCase("static bool Check(string text) { using System.IO.StringReader r = new(text); return true; }", "it contains using")]
    [TestCase("static bool Check(string text) { int n = text.GetHashCode(); return n > 0; }", "the result of string.GetHashCode() is not known to depend only on its arguments")]
    [TestCase("static bool Check(string text) { DateTime d = DateTime.Now; return d.Year > 0; }", "the result of System.DateTime.Now.get is not known to depend only on its arguments")]
    public void TestDependsOnState(string members, string reason)
        => Assert.That(Translate(members, "Proof.Succeeds(Check(text))"), Does.Contain($"CAWD6017: The call Check(text) is not supported in the contract helper Succeeds: {reason}."));

    [TestCase("Proof.Succeeds(CheckAll([text]))", "CheckAll([text])", "Succeeds: the argument [text] is not a value that cannot change")]
    [TestCase("Proof.Succeeds(CheckAny<string>(text))", "CheckAny<string>(text)", "Succeeds: CheckAny is generic")]
    [TestCase("Proof.Succeeds(Shared.Check(text))", "Shared.Check(text)", "Succeeds: Check is not a static method")]
    [TestCase("Proof.IsSafeCall(CheckAll([text]))", "CheckAll([text])", "IsSafeCall: the argument [text] is not a value that cannot change")]
    [TestCase("Proof.IsSafeCall(CheckState(text))", "CheckState(text)", "IsSafeCall: State can change")]
    [TestCase("Proof.Succeeds(System.IO.File.Exists(text))", "System.IO.File.Exists(text)", "Succeeds: the result of System.IO.File.Exists(string?) is not known to depend only on its arguments")]
    [TestCase("Proof.Succeeds(int.TryParse(text, System.Globalization.NumberStyles.None, null, out _))", "int.TryParse(text, System.Globalization.NumberStyles.None, null, out _)", "Succeeds: the argument null is not a value that cannot change")]
    public void TestUnsupportedCall(string condition, string call, string reason)
    {
        const string Members = "static int State; static bool CheckState(string t) { int n = State; return n > 0; } static bool CheckAll(ReadOnlySpan<string> t) { int n = t.Length; return n > 0; } static bool CheckAny<T>(T t) { bool b = true; return b; } static readonly Item Shared = new(); class Item { public bool Check(string t) { bool b = true; return b; } }";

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
    public void TestSupported(string members)
        => Assert.That(Translate(members, "Proof.Succeeds(Check(text))"), Has.None.StartsWith("CAWD60"));

    private static string[] Translate(string members, string condition)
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

        Compilation Compilation = Sample.CreateNetCompilation(Source);
        INamedTypeSymbol User = Compilation.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return [.. new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Compilation], [User]).UnsupportedFeatures.Select(p => p.Message)];
    }
}
