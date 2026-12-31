namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation.Analysis;
using NUnit.Framework;

[TestFixture]
internal class SafeCallsTest
{
    [TestCase("M:System.Text.RegularExpressions.Regex.#ctor(System.String)", "a+", true)]
    [TestCase("M:System.Text.RegularExpressions.Regex.#ctor(System.String)", "(", false)]
    [TestCase("M:System.Text.RegularExpressions.Regex.#ctor(System.String)", null, false)]
    [TestCase("M:System.Text.CompositeFormat.Parse(System.String)", "{0}", true)]
    [TestCase("M:System.Text.CompositeFormat.Parse(System.String)", "{", false)]
    [TestCase("M:System.Guid.#ctor(System.String)", "3f2504e0-4f89-11d3-9a0c-0305e82c3301", true)]
    [TestCase("M:System.Guid.#ctor(System.String)", "3f25", false)]
    [TestCase("M:System.Guid.Parse(System.String)", "3f2504e0-4f89-11d3-9a0c-0305e82c3301", true)]
    [TestCase("M:System.Guid.Parse(System.String)", "3f25", false)]
    [TestCase("M:System.Version.#ctor(System.String)", "1.2", true)]
    [TestCase("M:System.Version.#ctor(System.String)", "1", false)]
    [TestCase("M:System.Version.Parse(System.String)", "1.2.3", true)]
    [TestCase("M:System.Version.Parse(System.String)", "1.99999999999", false)]
    public void TestRun(string methodId, string? argument, bool expected)
    {
        bool HasRun = SafeCalls.TryRun(methodId, [argument], out bool IsSafe);

        using System.IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(HasRun, Is.True);
        Assert.That(IsSafe, Is.EqualTo(expected));
    }

    // The options are given as the integer of the constant. Some of them don't accept all patterns.
    [TestCase("(a)\\1", RegexOptions.None, true)]
    [TestCase("(a)\\1", RegexOptions.Compiled, true)]
    [TestCase("(a)\\1", RegexOptions.NonBacktracking, false)]
    [TestCase("a", (RegexOptions)0x10000, false)]
    public void TestRegexOptions(string pattern, RegexOptions options, bool expected)
    {
        bool HasRun = SafeCalls.TryRun("M:System.Text.RegularExpressions.Regex.#ctor(System.String,System.Text.RegularExpressions.RegexOptions)", [pattern, (int)options], out bool IsSafe);

        using System.IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(HasRun, Is.True);
        Assert.That(IsSafe, Is.EqualTo(expected));
    }

    [Test]
    public void TestOtherMethod()
    {
        bool HasRun = SafeCalls.TryRun("M:System.IO.File.Delete(System.String)", ["a"], out bool IsSafe);

        using System.IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(HasRun, Is.False);
        Assert.That(IsSafe, Is.False);
    }
}
