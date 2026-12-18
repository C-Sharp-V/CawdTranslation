namespace CSharpV.Cawd.Translation.Analysis.Test;

using CSharpV.Cawd.Translation.Analysis;
using NUnit.Framework;

[TestFixture]
internal class ValueTextTest
{
    [Test]
    public void TestUnsupportedConstant()
        => Assert.That(() => ValueText.FormatConstant(new object()), Throws.InvalidOperationException.With.Message.EqualTo("The constant System.Object has a type that is not supported."));
}
