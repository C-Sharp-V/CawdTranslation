namespace CSharpV.Cawd.Translation.Test;

using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using CSharpV.Cawd.Translation.Core;
using NUnit.Framework;

[TestFixture]
internal class TranslatorFactoryTest
{
    [Test]
    public void TestCreateWithManifest()
    {
        TranslatorOptions Options = new() { NativeIntegerSize = NativeIntegerSize.Bits32 };
        using MemoryStream Manifest = TestFramework.ToStream(TestFramework.ToJson(TestFramework.CreateManifest()));

        Translator Translator = TranslatorFactory.Create(Options, Manifest, TestFramework.CatalogVersion);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translator.Options, Is.SameAs(Options));
        Assert.That(Translator.Framework.CatalogVersion, Is.EqualTo(TestFramework.CatalogVersion));
    }

    [Test]
    public void TestCreateWithOtherCatalogVersion()
    {
        using MemoryStream Manifest = TestFramework.ToStream(TestFramework.ToJson(TestFramework.CreateManifest()));

        Assert.That(() => TranslatorFactory.Create(new TranslatorOptions(), Manifest, "3.0.2"),
                    Throws.InvalidOperationException.With.Message.EqualTo("The framework was built with version 3.0.1 of the contract catalog, but version 3.0.2 is loaded."));
    }

    [Test]
    public void TestLoadedCatalogVersion()
    {
        using Stream Manifest = FrameworkResources.Open(FrameworkResources.ManifestName);
        FrameworkManifest Content = FrameworkManifestReader.Read(Manifest);

        Assert.That(TranslatorFactory.LoadedCatalogVersion, Is.EqualTo(Content.CatalogVersion), "The embedded framework was built with another version of the contract catalog: run the framework builder.");
    }

    [Test]
    public void TestPackageVersionWithMetadata()
        => Assert.That(TranslatorFactory.GetPackageVersion(CreateAssembly("2.1.0+0123456789abcdef")), Is.EqualTo("2.1.0"));

    [Test]
    public void TestPackageVersionWithoutMetadata()
        => Assert.That(TranslatorFactory.GetPackageVersion(CreateAssembly("2.1.0-beta")), Is.EqualTo("2.1.0-beta"));

    [Test]
    public void TestPackageVersionMissing()
    {
        AssemblyBuilder Assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Sample.NoVersion"), AssemblyBuilderAccess.Run);

        Assert.That(TranslatorFactory.GetPackageVersion(Assembly), Is.Empty);
    }

    private static AssemblyBuilder CreateAssembly(string informationalVersion)
    {
        ConstructorInfo Constructor = typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)]) ?? throw new AssertionException("No constructor.");
        CustomAttributeBuilder Attribute = new(Constructor, [informationalVersion]);

        return AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Sample.Versioned"), AssemblyBuilderAccess.Run, [Attribute]);
    }
}
