namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class UnverifiedSymbolTest
{
    [Test]
    public void TestEmpty()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(UnverifiedSymbol.Empty.Name, Is.Empty);
        Assert.That(UnverifiedSymbol.Empty.Description, Is.Empty);
        Assert.That(UnverifiedSymbol.Empty.Location, Is.EqualTo(Location.None));
    }

    [Test]
    public void TestNull()
    {
        string NullString = Sample.CreateNull<string>();
        Location NullLocation = Sample.CreateNull<Location>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => new UnverifiedSymbol { Name = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new UnverifiedSymbol { Description = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new UnverifiedSymbol { Location = NullLocation }, Throws.ArgumentNullException);
    }
}
