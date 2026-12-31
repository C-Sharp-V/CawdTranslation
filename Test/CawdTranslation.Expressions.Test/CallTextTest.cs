namespace CSharpV.Cawd.Translation.Expressions.Test;

using CSharpV.Cawd.Translation.Expressions;
using NUnit.Framework;

[TestFixture]
internal class CallTextTest
{
    // The marks in a literal, in parentheses and in brackets are not those of the call.
    [TestCase("a.m(x)", "a")]
    [TestCase("m(x)", "this")]
    [TestCase("a.b.m(x.y)", "a.b")]
    [TestCase("(a as t).m()", "(a as t)")]
    [TestCase("a[b.c].m(x)", "a[b.c]")]
    [TestCase("f(\"(.\").m(\".x(\")", "f(\"(.\")")]
    [TestCase("f(\"\\\"(.\").m(x)", "f(\"\\\"(.\")")]
    [TestCase("f('(').m('.')", "f('(')")]
    public void TestReceiver(string call, string expected)
        => Assert.That(CallText.GetReceiver(call), Is.EqualTo(expected));

    [TestCase("m()", new string[0])]
    [TestCase("a.m(x)", new[] { "x" })]
    [TestCase("a.m(x, y)", new[] { "x", "y" })]
    [TestCase("a.m(f(x, y), [z, t], \"u, v\", ',')", new[] { "f(x, y)", "[z, t]", "\"u, v\"", "','" })]
    public void TestArguments(string call, string[] expected)
        => Assert.That(CallText.GetArguments(call), Is.EqualTo(expected));
}
