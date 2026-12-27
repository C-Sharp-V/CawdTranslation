namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate calls of members of .NET that the framework doesn't declare, and check the clauses that the contract catalog gives to their declarations,
// without Dafny. The names of the parameters are replaced by p.
[TestFixture]
internal partial class CatalogConditionTest
{
    private const string LastIndex = "((ArrayLength(p) as int) - (1 as int))";

    [TestCase("public static int Use(byte[] b, int i) => System.BitConverter.ToInt32(b, i);",
              "requires !(((p as int) >= ((ArrayLength(p) as int) - (3 as int)) && (p as int) <= " + LastIndex + "))",
              TestName = "A negation and a conjunction of comparisons with a subtraction.")]
    [TestCase("public static bool Use(byte[] b, int i) => System.BitConverter.ToBoolean(b, i);",
              "requires (p >= 0) && (p as int) <= " + LastIndex,
              TestName = "A comparison without arithmetic, and one with a subtraction.")]
    [TestCase("public static char Use(byte[] b, int i) => System.BitConverter.ToChar(b, i);",
              "requires (p as int) != " + LastIndex,
              TestName = "A difference with a subtraction.")]
    [TestCase("public static string Use(byte b) => System.Convert.ToString(b, 2);",
              "requires ((((p == 2) || (p == 8)) || (p == 10)) || (p == 16))",
              TestName = "A disjunction.")]
    [TestCase("public static void Use(System.IO.Stream s) { _ = new System.IO.StreamReader(s, null, true, 5); }",
              "requires ((p > 0) || (p == (-1)))",
              TestName = "A disjunction with a negative constant.")]
    [TestCase("public static string? Use(byte[] b) => System.Web.HttpUtility.UrlDecode(b, 0, 1, System.Text.Encoding.UTF8);",
              "requires (!((p == null)) || (p == 0))",
              TestName = "A null test in a disjunction.")]
    [TestCase("public static void Use(System.Xml.XmlTextReader r, byte[] b) { _ = r.ReadBase64(b, 0, 1); }",
              "requires (p >= 0) && (p >= 0) && (p as int) <= ((ArrayLength(p) as int) - (p as int))",
              TestName = "A subtraction of two parameters.")]
    [TestCase("public static void Use(System.IO.UnmanagedMemoryStream s) { s.Flush(); }",
              "requires (p >= 0) && (p >= 0) && ((p as int) + (p as int)) <= (ArrayLength(p) as int)",
              TestName = "An addition of two parameters, in a member that a type inherits from the framework.")]
    public void TestCondition(string method, string expected)
        => Assert.That(GetClauses(method), Does.Contain(expected));

    // The null tests always hold for parameters that cannot be null, whether they are written with is not or with !=.
    [Test]
    public void TestNullTests()
    {
        const string Method = "public static int Use(System.Text.UnicodeEncoding e, char[] c) => e.GetByteCount(c, 0, 1);";

        Assert.That(GetClauses(Method), Has.None.Contains("null"));
    }

    // The conditions of generic methods are bound in methods that have the same constraints.
    [TestCase("public static void Use(System.IO.UnmanagedMemoryAccessor a, int[] b) { a.WriteArray(0, b, 0, 1); }", TestName = "The struct constraint.")]
    [TestCase("public static void Use(System.Collections.Generic.IDictionary<string, int> d) { _ = System.Collections.Generic.CollectionExtensions.AsReadOnly(d); }", TestName = "The notnull constraint.")]
    [TestCase("public static void Use(System.Runtime.CompilerServices.ConditionalWeakTable<System.Text.StringBuilder, System.Text.StringBuilder> t, System.Text.StringBuilder b) { t.Add(b, b); }", TestName = "The class and allows ref struct constraints.")]
    public void TestConstraints(string method)
        => Assert.That(Translate(method).UnsupportedFeatures.Select(p => p.Message), Is.Empty);

    [GeneratedRegex("p_[0-9a-f]{16}")]
    private static partial Regex ParameterPattern { get; }

    private static ImmutableArray<string> GetClauses(string method)
    {
        TranslationResult Result = Translate(method);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        return [.. Result.DafnyFiles.SelectMany(p => p.Content.Split('\n')).Select(p => ParameterPattern.Replace(p.Trim(), "p")).Where(p => p.StartsWith("requires ", StringComparison.Ordinal))];
    }

    private static TranslationResult Translate(string method)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText($"#nullable enable\npublic static class User {{ {method} }}")];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return EndToEnd.Translate(Compilation, Trees);
    }
}
