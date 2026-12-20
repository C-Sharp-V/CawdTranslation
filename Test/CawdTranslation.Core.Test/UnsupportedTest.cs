namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

[TestFixture]
internal class UnsupportedTest
{
    [Test]
    public void TestEmpty()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Unsupported.Empty.Code, Is.EqualTo(UnsupportedCode.None));
        Assert.That(Unsupported.Empty.Message, Is.Empty);
        Assert.That(Unsupported.Empty.Location, Is.EqualTo(Location.None));
    }

    [Test]
    public void TestCreate()
    {
        Location FeatureLocation = Location.Create("Foo.cs", new TextSpan(5, 10), new LinePositionSpan(new LinePosition(1, 5), new LinePosition(1, 15)));

        Unsupported Feature = Unsupported.Create(UnsupportedCode.GotoCase, "goto case is not supported.", FeatureLocation);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Feature.Code, Is.EqualTo(UnsupportedCode.GotoCase));
        Assert.That(Feature.Message, Is.EqualTo("CAWD4002: goto case is not supported."));
        Assert.That(Feature.Location, Is.SameAs(FeatureLocation));
    }

    [TestCase(UnsupportedCode.None, "CAWD0000")]
    [TestCase(UnsupportedCode.UnsupportedSymbolKind, "CAWD1001")]
    [TestCase(UnsupportedCode.UnsupportedNotNullMember, "CAWD6008")]
    public void TestIdentifier(UnsupportedCode code, string expected)
        => Assert.That(Unsupported.GetIdentifier(code), Is.EqualTo(expected));

    [Test]
    public void TestNull()
    {
        string NullString = Sample.CreateNull<string>();
        Location NullLocation = Sample.CreateNull<Location>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => new Unsupported { Message = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new Unsupported { Location = NullLocation }, Throws.ArgumentNullException);
    }

    [Test]
    public void TestCodeValues()
    {
        List<int> ValueList = [.. Enum.GetValues<UnsupportedCode>().Select(p => (int)p)];
        List<int> InvalidList = [.. ValueList.Where(p => p != 0 && (p < 1001 || p > 6999 || p % 1000 == 0))];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ValueList, Is.Unique);
        Assert.That(InvalidList, Is.Empty);
        Assert.That(ValueList, Has.Count.EqualTo(133));
    }
}
